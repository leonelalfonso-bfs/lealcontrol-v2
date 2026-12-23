using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LealControl.Api.Ai;
using LealControl.Api.Security;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Crm.Domain.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LealControl.Api.Automation;

public sealed record CustomerMergeRequest(Guid KeepId, Guid RemoveId);
public sealed record MergeParty(Guid Id, string Name, string? Cuit);
public sealed record MergeMove(string Table, string Label, long Count);
public sealed record CustomerMergePreview(MergeParty Keep, MergeParty Remove, IReadOnlyList<MergeMove> Moves, string? Error);

/// <summary>
/// Unir dos clientes repetidos: todo lo del repetido (presupuestos, pedidos, facturas, cobros, cheques, contactos,
/// sucursales, oportunidades, mails, equipos…) pasa al que queda y el repetido se da de baja. Las columnas que guardan un
/// cliente se descubren en la base (todas las uuid llamadas CustomerId / customer_id y variantes), así ningún módulo queda
/// con referencias colgadas. Todo en una transacción: o se pasa todo, o no se toca nada. Queda registrado en crm.customer_merges.
/// </summary>
public static class CustomerMerge
{
    private static readonly string[] ColumnNames = ["customerid", "relatedcustomerid", "convertedcustomerid", "sellercustomerid", "buyercustomerid"];

    private static readonly Dictionary<string, string> Labels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["sales.quotes"] = "Presupuestos", ["sales.orders"] = "Pedidos", ["sales.invoices"] = "Facturas y notas",
        ["crm.opportunities"] = "Oportunidades", ["crm.activities"] = "Actividades", ["crm.leads"] = "Prospectos convertidos",
        ["crm.customer_contacts"] = "Contactos", ["crm.customer_locations"] = "Sucursales / plantas",
        ["crm.customer_equipments"] = "Equipos", ["crm.customer_fiscal_rates"] = "Alícuotas fiscales",
        ["communications.conversations"] = "Conversaciones (mails)",
    };

    private sealed record Column(string Schema, string Table, string Name)
    {
        public string Key => $"{Schema}.{Table}";
        public string Sql => $"\"{Schema}\".\"{Table}\"";
        public string Col => $"\"{Name}\"";
    }

    private static async Task<List<Column>> ColumnsAsync(NpgsqlConnection db, NpgsqlTransaction? tx, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            SELECT c.table_schema, c.table_name, c.column_name
            FROM information_schema.columns c
            JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
            WHERE c.data_type = 'uuid' AND lower(replace(c.column_name, '_', '')) = ANY(@names)
              AND c.table_schema NOT IN ('pg_catalog', 'information_schema')
              AND NOT (c.table_schema = 'crm' AND c.table_name = 'customers')
            ORDER BY 1, 2, 3
            """, db, tx);
        cmd.Parameters.AddWithValue("names", ColumnNames);
        var list = new List<Column>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) list.Add(new Column(reader.GetString(0), reader.GetString(1), reader.GetString(2)));
        return list;
    }

    private static async Task<MergeParty?> PartyAsync(NpgsqlConnection db, NpgsqlTransaction? tx, Guid id, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            SELECT "Id", COALESCE(NULLIF("TradeName", ''), "LegalName"), NULLIF(document_number, '')
            FROM crm.customers WHERE "Id" = @id AND deleted_at_utc IS NULL
            """, db, tx);
        cmd.Parameters.AddWithValue("id", id);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new MergeParty(reader.GetGuid(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2)) : null;
    }

    private static string? Problem(MergeParty? keep, MergeParty? remove)
    {
        if (keep is null || remove is null) return "Alguno de los dos clientes no existe o ya fue dado de baja (¿ya se unió?).";
        if (keep.Id == remove.Id) return "Elegí dos clientes distintos.";
        static string Digits(string? s) => new((s ?? "").Where(char.IsDigit).ToArray());
        if (Digits(keep.Cuit).Length > 0 && Digits(remove.Cuit).Length > 0 && Digits(keep.Cuit) != Digits(remove.Cuit))
            return $"Tienen CUIT distintos ({keep.Cuit} y {remove.Cuit}): son empresas distintas y no se unen.";
        if (Digits(keep.Cuit).Length == 0 && Digits(remove.Cuit).Length > 0)
            return "Quedate con el que tiene CUIT: elegí ese como el cliente que queda.";
        return null;
    }

    public static async Task<CustomerMergePreview> PreviewAsync(string cs, Guid keepId, Guid removeId, CancellationToken ct)
    {
        await using var db = new NpgsqlConnection(cs);
        await db.OpenAsync(ct);
        var keep = await PartyAsync(db, null, keepId, ct);
        var remove = await PartyAsync(db, null, removeId, ct);
        var moves = new List<MergeMove>();
        foreach (var column in await ColumnsAsync(db, null, ct))
        {
            await using var cmd = new NpgsqlCommand($"SELECT count(*) FROM {column.Sql} WHERE {column.Col} = @id", db);
            cmd.Parameters.AddWithValue("id", removeId);
            var count = (long)(await cmd.ExecuteScalarAsync(ct))!;
            if (count > 0) moves.Add(new MergeMove(column.Key, Labels.GetValueOrDefault(column.Key, column.Key), count));
        }
        return new CustomerMergePreview(keep ?? new MergeParty(keepId, "?", null), remove ?? new MergeParty(removeId, "?", null),
            moves.GroupBy(m => m.Label).Select(g => new MergeMove(g.First().Table, g.Key, g.Sum(m => m.Count))).ToList(), Problem(keep, remove));
    }

    /// <summary>Une los dos clientes. Devuelve el error, o null si quedó unido.</summary>
    public static async Task<string?> MergeAsync(string cs, Guid tenantId, Guid keepId, Guid removeId, Guid? userId, CancellationToken ct)
    {
        await using var db = new NpgsqlConnection(cs);
        await db.OpenAsync(ct);
        await using (var who = LealControl.BuildingBlocks.Persistence.ChangeLog.IdentifyCommand(db, userId?.ToString(), null, "Unión de clientes repetidos", null))
            await who.ExecuteNonQueryAsync(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var keep = await PartyAsync(db, tx, keepId, ct);
        var remove = await PartyAsync(db, tx, removeId, ct);
        if (Problem(keep, remove) is { } problem) return problem;

        var moved = new Dictionary<string, long>();
        var skipped = new List<string>();
        foreach (var column in await ColumnsAsync(db, tx, ct))
        {
            await using (var save = new NpgsqlCommand("SAVEPOINT merge_column", db, tx)) await save.ExecuteNonQueryAsync(ct);
            try
            {
                await using var cmd = new NpgsqlCommand($"UPDATE {column.Sql} SET {column.Col} = @keep WHERE {column.Col} = @remove", db, tx);
                cmd.Parameters.AddWithValue("keep", keepId);
                cmd.Parameters.AddWithValue("remove", removeId);
                var rows = await cmd.ExecuteNonQueryAsync(ct);
                if (rows > 0) moved[column.Key] = moved.GetValueOrDefault(column.Key) + rows;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                // El que queda ya tiene ese dato (por ejemplo, la misma alícuota): se conserva el suyo.
                await using var back = new NpgsqlCommand("ROLLBACK TO SAVEPOINT merge_column", db, tx);
                await back.ExecuteNonQueryAsync(ct);
                skipped.Add(Labels.GetValueOrDefault(column.Key, column.Key));
            }
        }

        await using (var delete = new NpgsqlCommand("""
            UPDATE crm.customers SET deleted_at_utc = now() WHERE "Id" = @remove;
            CREATE TABLE IF NOT EXISTS crm.customer_merges (
                "Id" uuid PRIMARY KEY, "TenantId" uuid NOT NULL, "KeptId" uuid NOT NULL, "RemovedId" uuid NOT NULL,
                "KeptName" text NOT NULL, "RemovedName" text NOT NULL, "MergedAtUtc" timestamp with time zone NOT NULL,
                "MergedBy" uuid, "DetailJson" text NOT NULL);
            INSERT INTO crm.customer_merges VALUES (@mid, @tenant, @keep, @remove, @keepName, @removeName, now(), @user, @detail);
            """, db, tx))
        {
            delete.Parameters.AddWithValue("remove", removeId);
            delete.Parameters.AddWithValue("mid", Guid.NewGuid());
            delete.Parameters.AddWithValue("tenant", tenantId);
            delete.Parameters.AddWithValue("keep", keepId);
            delete.Parameters.AddWithValue("keepName", keep!.Name);
            delete.Parameters.AddWithValue("removeName", remove!.Name);
            delete.Parameters.AddWithValue("user", (object?)userId ?? DBNull.Value);
            delete.Parameters.AddWithValue("detail", JsonSerializer.Serialize(new { moved, skipped }));
            await delete.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        return null;
    }

    public static IEndpointRouteBuilder MapCustomerMerge(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/crm/customer-merge").RequireAuthorization();

        group.MapGet("/preview", async (Guid keepId, Guid removeId, ITenantContext tenant, ITenantConnectionProvider connections, CancellationToken ct) =>
            Results.Ok(await PreviewAsync(await connections.GetConnectionStringAsync(tenant.TenantId, ct), keepId, removeId, ct)));

        group.MapPost("", async (CustomerMergeRequest body, HttpContext http, PermissionResolver resolver, ITenantContext tenant,
            ITenantConnectionProvider connections, CancellationToken ct) =>
        {
            if (!(await resolver.ResolveAsync(http, ct)).Allows("sales", PermissionLevel.Admin))
                return Results.Json(new { message = "Unir clientes pide nivel Administrar en Ventas." }, statusCode: StatusCodes.Status403Forbidden);
            var cs = await connections.GetConnectionStringAsync(tenant.TenantId, ct);
            var userId = Guid.TryParse(http.User.FindFirst("sub")?.Value ?? http.User.FindFirst("user_id")?.Value, out var u) ? u : (Guid?)null;
            if (await MergeAsync(cs, tenant.TenantId.Value, body.KeepId, body.RemoveId, userId, ct) is { } error)
                return Results.BadRequest(new { error });

            // Las propuestas de la revisión del CRM sobre el cliente dado de baja quedan resueltas.
            await using var aiDb = await AiEndpoints.OpenAsync(cs, ct);
            var removed = body.RemoveId.ToString();
            foreach (var item in (await aiDb.ReviewItems.Where(i => i.TenantId == tenant.TenantId.Value && i.Kind == "customer-duplicate" && i.Status == "Proposed").ToListAsync(ct))
                         .Where(i => i.PayloadJson.Contains(removed, StringComparison.OrdinalIgnoreCase)))
                item.Resolve("Approved", [], userId, DateTime.UtcNow);
            await aiDb.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        return app;
    }
}
