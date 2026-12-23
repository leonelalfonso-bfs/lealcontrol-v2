using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Sales.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Api.Settings;

public sealed record DocumentNumberView(string Kind, string Label, bool UsesPointOfSale, string? PointOfSale, long NextNumber, string Example,
    string? LastUsed, string? ChangedBy, DateTime? ChangedAtUtc);

public sealed record DocumentNumberRequest(string? PointOfSale, long NextNumber);

/// <summary>
/// Con qué número sigue cada documento: para continuar la numeración del sistema anterior. Nunca se puede poner uno que ya
/// exista, y cada cambio queda registrado con quién lo hizo.
/// </summary>
public static class DocumentNumbers
{
    /// <summary>Los de Finanzas tienen su contador en otra tabla, con el prefijo como parte del número.</summary>
    private sealed record FinanceKind(string Key, string Label, string Prefix, string Table, string Column);

    private static readonly FinanceKind[] Finance =
    [
        new("RC", "Recibo de cobro", "RC-0001", "CollectionReceipts", "ReceiptNumber"),
        new("OP", "Orden de pago", "OP-0001", "PaymentOrders", "OrderNumber"),
        new("RETGAN", "Certificado de retención de Ganancias", "RG-0001", "Withholdings", "CertificateNumber"),
        new("ExpenseReport", "Rendición de gastos", "RND", "ExpenseReports", "Number")
    ];

    private const long Highest = 99_999_999;

    private sealed record Change(string Kind, string ChangedBy, DateTime ChangedAtUtc);

    public static void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/document-numbers").WithTags("Settings").RequireAuthorization("RequireAdmin");
        group.MapGet("", async (SalesDbContext db, ITenantContext tenant, CancellationToken ct) => Results.Ok(await ReadAsync(db, tenant.TenantId.Value, ct)));

        group.MapPut("/{kind}", async (string kind, DocumentNumberRequest req, SalesDbContext db, ITenantContext tenant, HttpContext http, CancellationToken ct) =>
        {
            var t = tenant.TenantId.Value;
            var document = DocumentKind.All.FirstOrDefault(d => d.Key == kind);
            var finance = Finance.FirstOrDefault(d => d.Key == kind);
            if (document is null && finance is null) return Results.NotFound(new { message = "Ese documento no se numera desde acá." });
            if (req.NextNumber is < 1 or > Highest) return Invalid("El próximo número va de 1 a 99.999.999.");

            var prefix = finance?.Prefix ?? DocumentNumbering.DefaultPointOfSale;
            if (document is { UsesPointOfSale: true })
            {
                var typed = req.PointOfSale?.Trim() ?? "";
                if (typed.Length is 0 or > 5 || !typed.All(char.IsAsciiDigit) || int.Parse(typed) == 0) return Invalid("El punto de venta va de 1 a 99999.");
                prefix = int.Parse(typed).ToString("D4");
            }

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            string before;
            long used;
            if (document is not null)
            {
                var current = await DocumentNumbering.LockAsync(db, t, document.Key, ct);
                var next = Math.Max(current.NextNumber, await DocumentNumbering.LastUsedAsync(db, t, document, current.Prefix, ct) + 1);
                before = document.Format(current.Prefix, next, DocumentNumbering.ArgentinaYear());
                used = await DocumentNumbering.LastUsedAsync(db, t, document, prefix, ct);
            }
            else
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({$"sequence:{t}:{finance!.Key}:{finance.Prefix}"}, 0))", ct);
                before = Format(finance, await FinanceNextAsync(db, t, finance, ct));
                used = await FinanceUsedAsync(db, t, finance, ct);
            }
            if (req.NextNumber <= used)
                return Invalid($"Ya existe el {(document is not null ? document.Format(prefix, used, DocumentNumbering.ArgentinaYear()) : Format(finance!, used))}: el próximo tiene que ser mayor.");

            string after;
            if (document is not null)
            {
                after = document.Format(prefix, req.NextNumber, DocumentNumbering.ArgentinaYear());
                await db.Database.ExecuteSqlInterpolatedAsync($@"UPDATE sales.document_numbers SET ""Prefix"" = {prefix}, ""NextNumber"" = {req.NextNumber}, ""UpdatedAtUtc"" = now()
                    WHERE ""TenantId"" = {t} AND ""Kind"" = {document.Key}", ct);
            }
            else
            {
                after = Format(finance!, req.NextNumber);
                await db.Database.ExecuteSqlInterpolatedAsync($@"INSERT INTO finance.""DocumentSequences"" (""Id"", ""TenantId"", ""DocumentType"", ""Prefix"", ""NextNumber"", ""UpdatedAtUtc"")
                    VALUES ({Guid.NewGuid()}, {t}, {finance!.Key}, {finance.Prefix}, {(int)req.NextNumber}, now())
                    ON CONFLICT (""TenantId"", ""DocumentType"", ""Prefix"") DO UPDATE SET ""NextNumber"" = EXCLUDED.""NextNumber"", ""UpdatedAtUtc"" = now()", ct);
            }
            if (after != before)
            {
                var by = http.User.FindFirst("name")?.Value ?? http.User.FindFirst("email")?.Value ?? "Usuario";
                var text = $"{document?.Label ?? finance!.Label}: de {before} a {after}";
                await db.Database.ExecuteSqlInterpolatedAsync($@"INSERT INTO sales.document_number_changes (""Id"", ""TenantId"", ""Kind"", ""Name"", ""ChangedBy"")
                    VALUES ({Guid.NewGuid()}, {t}, {kind}, {text}, {by})", ct);
            }
            await tx.CommitAsync(ct);
            return Results.Ok((await ReadAsync(db, t, ct)).First(x => x.Kind == kind));
        });
    }

    private static IResult Invalid(string message) => Results.BadRequest(new { message });

    private static string Format(FinanceKind kind, long number) => $"{kind.Prefix}-{number:D8}";

    private static async Task<List<DocumentNumberView>> ReadAsync(SalesDbContext db, Guid t, CancellationToken ct)
    {
        var changes = (await db.Database.SqlQuery<Change>($@"SELECT DISTINCT ON (""Kind"") ""Kind"", ""ChangedBy"", ""ChangedAtUtc"" FROM sales.document_number_changes
            WHERE ""TenantId"" = {t} ORDER BY ""Kind"", ""ChangedAtUtc"" DESC").ToListAsync(ct)).ToDictionary(c => c.Kind);
        var year = DocumentNumbering.ArgentinaYear();
        var views = new List<DocumentNumberView>();
        foreach (var kind in DocumentKind.All)
        {
            var saved = (await db.Database.SqlQuery<DocumentCounter>(
                $@"SELECT ""Prefix"", ""NextNumber"" FROM sales.document_numbers WHERE ""TenantId"" = {t} AND ""Kind"" = {kind.Key}").ToListAsync(ct)).SingleOrDefault()
                ?? new DocumentCounter(DocumentNumbering.DefaultPointOfSale, 1);
            var used = await DocumentNumbering.LastUsedAsync(db, t, kind, saved.Prefix, ct);
            var next = Math.Max(saved.NextNumber, used + 1);
            views.Add(View(kind.Key, kind.Label, kind.UsesPointOfSale ? saved.Prefix : null, next, kind.Format(saved.Prefix, next, year), used, changes.GetValueOrDefault(kind.Key)));
        }
        foreach (var kind in Finance)
        {
            var next = await FinanceNextAsync(db, t, kind, ct);
            views.Add(View(kind.Key, kind.Label, null, next, Format(kind, next), await FinanceUsedAsync(db, t, kind, ct), changes.GetValueOrDefault(kind.Key)));
        }
        return views;
    }

    private static DocumentNumberView View(string kind, string label, string? pointOfSale, long next, string example, long used, Change? change) =>
        new(kind, label, pointOfSale is not null, pointOfSale, next, example, used == 0 ? null : used.ToString(), change?.ChangedBy, change?.ChangedAtUtc);

    private static async Task<long> FinanceNextAsync(SalesDbContext db, Guid t, FinanceKind kind, CancellationToken ct) =>
        (await db.Database.SqlQuery<long>($@"SELECT ""NextNumber""::bigint AS ""Value"" FROM finance.""DocumentSequences""
            WHERE ""TenantId"" = {t} AND ""DocumentType"" = {kind.Key} AND ""Prefix"" = {kind.Prefix}").ToListAsync(ct)).FirstOrDefault(1);

    // Tabla y columna salen de la lista de arriba, no del usuario.
    private static Task<long> FinanceUsedAsync(SalesDbContext db, Guid t, FinanceKind kind, CancellationToken ct)
    {
        var sql = "SELECT COALESCE(MAX(substring(\"" + kind.Column + "\" from '([0-9]{{1,9}})$')::bigint), 0) AS \"Value\" FROM finance.\"" + kind.Table
            + "\" WHERE \"TenantId\" = {0} AND \"" + kind.Column + "\" LIKE {1}";
        return db.Database.SqlQueryRaw<long>(sql, t, kind.Prefix + "-%").SingleAsync(ct);
    }
}
