using System.Text.Json;
using System.Text.RegularExpressions;
using LealControl.Api.Security;
using LealControl.BuildingBlocks.Persistence;
using LealControl.BuildingBlocks.Security;
using LealControl.Modules.Crm.Domain.Settings;
using LealControl.BuildingBlocks.Tenancy;
using Npgsql;

namespace LealControl.Api.History;

public sealed record ChangeField(string Field, JsonElement? Before, JsonElement? After);

public sealed record ChangeEntry(long Id, DateTime AtUtc, string? UserName, string? Origin, string? Reason, string Action, string Entity, string? EntityId, string? ParentId,
    string? Label, IReadOnlyList<ChangeField> Changes);

/// <summary>
/// Consulta del historial de cambios. El general es de quien administra la empresa; el de un documento lo ve quien puede
/// ver su módulo. Los importes, costos y sueldos siguen reservados a quien tiene ese permiso.
/// </summary>
public static class ChangeHistory
{
    private const int PageSize = 100;

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/change-history", async (string? entity, string? entityId, string? action, string? search, DateTimeOffset? from, DateTimeOffset? to, long? before,
            HttpContext http, PermissionResolver resolver, ITenantConnectionProvider connections, ITenantContext tenant, CancellationToken ct) =>
        {
            var permissions = await resolver.ResolveAsync(http, ct);
            if (string.IsNullOrWhiteSpace(entityId))
            {
                if (!permissions.IsSuperAdmin && !permissions.Allows("administration", PermissionLevel.Admin))
                    return Results.Json(new { message = "El historial general lo ve quien administra la empresa." }, statusCode: StatusCodes.Status403Forbidden);
            }
            var entries = await ReadAsync(await connections.GetConnectionStringAsync(tenant.TenantId, ct), tenant.TenantId.Value, entity, entityId, action, search, from, to, before, ct);
            var visible = entries.Where(e => CanSee(permissions, e.Entity)).Select(e => Mask(permissions, e)).ToList();
            return Results.Ok(new { items = visible, next = entries.Count == PageSize ? entries[^1].Id : (long?)null });
        }).WithTags("History").RequireAuthorization();
    }

    /// <summary>Módulo que manda sobre cada tabla.</summary>
    public static string ModuleOf(string entity)
    {
        var (schema, table) = entity.Split('.', 2) is [var s, var t] ? (s, t) : (entity, "");
        return schema switch
        {
            "sales" when table.StartsWith("Stock") || table.StartsWith("Production") || table.StartsWith("product") || table is "Warehouses" or "ProductSuppliers" => "inventory",
            "sales" when table.StartsWith("Grain") => "grains",
            "sales" or "crm" => "sales",
            "public" when table.StartsWith("people") => "hr",
            "public" => "administration",
            _ => schema
        };
    }

    private static PermissionRules.Sensitive? SensitiveOf(string entity) => entity switch
    {
        _ when entity.StartsWith("finance.") || entity.StartsWith("accounting.") => PermissionRules.Sensitive.Amounts,
        _ when entity.StartsWith("purchases.") || entity == "sales.ProductSuppliers" => PermissionRules.Sensitive.Costs,
        _ when entity.StartsWith("hr.Pay") || entity.StartsWith("hr.Agreement") => PermissionRules.Sensitive.Salaries,
        _ => null
    };

    public static bool CanSee(UserPermissions permissions, string entity) =>
        permissions.IsSuperAdmin
        || permissions.Allows(ModuleOf(entity), PermissionLevel.View)
           && (SensitiveOf(entity) is not { } kind || PermissionRules.Sees(permissions.Sensitive, kind));

    private static readonly (Regex Field, PermissionRules.Sensitive Kind)[] Reserved =
    [
        (new Regex("salary|hourlyrate|sueldo", RegexOptions.IgnoreCase | RegexOptions.Compiled), PermissionRules.Sensitive.Salaries),
        (new Regex("cost|purchaseprice|priceperliter", RegexOptions.IgnoreCase | RegexOptions.Compiled), PermissionRules.Sensitive.Costs)
    ];

    private static ChangeEntry Mask(UserPermissions permissions, ChangeEntry entry) => permissions.IsSuperAdmin
        ? entry
        : entry with { Changes = entry.Changes.Where(c => !Reserved.Any(r => !PermissionRules.Sees(permissions.Sensitive, r.Kind) && r.Field.IsMatch(c.Field))).ToList() };

    private static async Task<List<ChangeEntry>> ReadAsync(string connectionString, Guid tenantId, string? entity, string? entityId, string? action, string? search,
        DateTimeOffset? from, DateTimeOffset? to, long? before, CancellationToken ct)
    {
        await using var db = new NpgsqlConnection(connectionString);
        await db.OpenAsync(ct);
        await using var command = new NpgsqlCommand($"""
            SELECT l.id, l.at, coalesce(l.user_name, u."FullName"), l.origin, l.reason, l.action::text, l.entity, l.entity_id, l.parent_id, l.label, l.before::text, l.after::text
              FROM public.change_log l
              LEFT JOIN public.tenant_users u ON u."Id"::text = l.user_id
             WHERE (l.tenant_id = @tenant
                    -- Un renglón no lleva la empresa: se muestra si la base es de una sola.
                    OR l.tenant_id IS NULL AND NOT EXISTS (SELECT 1 FROM public.tenant_users x WHERE x."TenantId"::text <> @tenant))
               AND (@entity::text IS NULL OR l.entity = @entity)
               AND (@id::text IS NULL OR l.entity_id = @id OR l.parent_id = @id)
               AND (@action::text IS NULL OR l.action::text = @action)
               AND (@search::text IS NULL OR l.label ILIKE @search OR l.user_name ILIKE @search OR l.reason ILIKE @search)
               AND (@from::timestamptz IS NULL OR l.at >= @from)
               AND (@to::timestamptz IS NULL OR l.at < @to)
               AND (@before::bigint IS NULL OR l.id < @before)
             ORDER BY l.id DESC LIMIT {PageSize}
            """, db);
        void Add(string name, NpgsqlTypes.NpgsqlDbType type, object? value) => command.Parameters.Add(new NpgsqlParameter(name, type) { Value = value ?? DBNull.Value });
        static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        Add("tenant", NpgsqlTypes.NpgsqlDbType.Text, tenantId.ToString());
        // El general puede filtrar por tabla; el de un documento trae también sus renglones, que son de otra.
        Add("entity", NpgsqlTypes.NpgsqlDbType.Text, Text(entityId) is null ? Text(entity) : null);
        Add("id", NpgsqlTypes.NpgsqlDbType.Text, Text(entityId)?.ToLowerInvariant());
        Add("action", NpgsqlTypes.NpgsqlDbType.Text, action is "I" or "U" or "D" ? action : null);
        Add("search", NpgsqlTypes.NpgsqlDbType.Text, Text(search) is { } s ? $"%{s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%" : null);
        Add("from", NpgsqlTypes.NpgsqlDbType.TimestampTz, from?.UtcDateTime);
        Add("to", NpgsqlTypes.NpgsqlDbType.TimestampTz, to?.UtcDateTime);
        Add("before", NpgsqlTypes.NpgsqlDbType.Bigint, before);

        var list = new List<ChangeEntry>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        string? Str(int i) => reader.IsDBNull(i) ? null : reader.GetString(i);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new ChangeEntry(reader.GetInt64(0), reader.GetDateTime(1), Str(2), Str(3), Str(4), reader.GetString(5), reader.GetString(6), Str(7), Str(8), Str(9),
                Fields(Str(10), Str(11))));
        }
        return list;
    }

    private static List<ChangeField> Fields(string? before, string? after)
    {
        var old = before is null ? [] : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(before)!;
        var now = after is null ? [] : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(after)!;
        return old.Keys.Union(now.Keys).Order(StringComparer.Ordinal)
            .Select(k => new ChangeField(k, old.TryGetValue(k, out var b) ? b : null, now.TryGetValue(k, out var a) ? a : null)).ToList();
    }
}

/// <summary>Lo que se borra de verdad pide un motivo, que queda en el historial con quién lo borró y qué decía.</summary>
public sealed class DeletionReasonMiddleware(RequestDelegate next)
{
    private const string Id = "/[0-9a-f-]{36}";

    private static readonly Regex Paths = new(
        $"^/api/v1/(sales/quotes{Id}|communications/(messages|conversations){Id}|fleet/(fuel-logs|maintenances|documents){Id}|hr/epp{Id}|hr/documents{Id}(/file)?"
        + $"|finance/movements{Id}/bank-duplicate|metrology/(weights|equipment|instruments){Id})/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool Applies(string method, string? path) => HttpMethods.IsDelete(method) && path is not null && Paths.IsMatch(path);

    public async Task InvokeAsync(HttpContext context)
    {
        if (Applies(context.Request.Method, context.Request.Path.Value) && ChangeLog.Reason(context.Request) is null)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new { message = "Contá por qué se borra: queda en el historial con tu nombre." });
            return;
        }
        await next(context);
    }
}
