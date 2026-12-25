using LealControl.BuildingBlocks.Tenancy;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LealControl.Modules.Sales.Infrastructure.Persistence;

/// <summary>
/// Un movimiento de stock contado como lo pregunta una persona: qué día fue, para quién y con qué comprobante.
/// Balance: lo que quedó del producto (en el depósito filtrado o en total) después de este movimiento.
/// </summary>
public sealed record StockTraceRow(
    Guid Id, DateOnly Day, DateTime LoadedAtUtc, Guid ProductId, string ProductCode, string ProductName, string Kind, string MovementType,
    decimal Quantity, decimal Balance, string? PartyKind, Guid? PartyId, string? PartyName, string WarehouseName,
    string? DocumentType, Guid? DocumentId, string? DocumentNumber, Guid? ServiceOrderId, int? ServiceOrderNumber,
    Guid? RemitoId, string? RemitoNumber, Guid? InvoiceId, string? InvoiceNumber,
    string? SerialNumbers, string? LotNumber, string? OperatorName, string? Notes);

internal sealed record ProductQuantity(Guid ProductId, decimal Quantity);

public sealed record StockTraceTotal(string Kind, decimal Quantity);

public sealed record StockTraceFilter(Guid? ProductId, Guid? WarehouseId, Guid? CustomerId, string? Kind, string? Serial, DateOnly? From, DateOnly? To, int Limit);

public sealed record StockTraceResult(IReadOnlyList<StockTraceRow> Rows, IReadOnlyList<StockTraceTotal> Totals, bool Truncated);

/// <summary>
/// ¿Dónde se usó? Cruza el libro de stock con su comprobante. Kind: Purchase, Sale, Service, Warranty, Courtesy, Internal,
/// Initial, Count, Breakage, Loss, LoadError, Production, Transfer u Other. Lo que deshace a otro (anulación, devolución) lleva el mismo Kind, así los totales son netos.
/// </summary>
internal static class StockTrace
{
    // Medianoche UTC exacta es un día elegido por una persona; lo demás es un momento y se lee en hora argentina.
    private static string Day(string column) =>
        "(CASE WHEN (" + column + " AT TIME ZONE 'UTC')::time = '00:00' THEN (" + column + " AT TIME ZONE 'UTC')::date" +
        " ELSE (" + column + " AT TIME ZONE 'America/Argentina/Buenos_Aires')::date END)";

    /// <summary>El libro entero de la empresa con su comprobante. Usa @tenant, @product y @warehouse.</summary>
    private static string Ledger(bool withServiceOrders) => $"""
        WITH ledger AS (
            SELECT m."Id", m."ProductId", m."MovementType", m."Quantity", m."WarehouseName", m."CreatedAtUtc", m."SerialNumbers", m."LotNumber",
                m."OperatorName", m."Notes", m."ReferenceType", m."ReferenceId", m."ReferenceNumber",
                so."Id" AS so_id, so."Number" AS so_number, r."Id" AS remito_id, r."RemitoNumber" AS remito_number,
                COALESCE(i."Id", r."InvoiceId") AS invoice_id, COALESCE(i."InvoiceType" || ' ' || i."FormattedNumber", r."InvoiceNumber") AS invoice_number,
                CASE WHEN p."Id" IS NOT NULL THEN 'Supplier' WHEN COALESCE(r."CustomerName", i."CustomerName", so."CustomerName", '') <> '' THEN 'Customer' END AS party_kind,
                COALESCE(p."SupplierId", r."CustomerId", i."CustomerId", so."CustomerId") AS party_id,
                COALESCE(p."SupplierName", r."CustomerName", i."CustomerName", NULLIF(so."CustomerName", '')) AS party_name,
                CASE
                    WHEN m."MovementType" LIKE 'PurchaseReception%' THEN 'Purchase'
                    -- Antes de que se eligiera el motivo, el stock inicial era el primer recuento del depósito.
                    WHEN m."MovementType" = 'PhysicalCountAdjustment' THEN CASE WHEN EXISTS (SELECT 1 FROM sales."StockMovements" x
                        WHERE x."TenantId" = m."TenantId" AND x."ProductId" = m."ProductId" AND x."WarehouseId" IS NOT DISTINCT FROM m."WarehouseId"
                            AND x."CreatedAtUtc" < m."CreatedAtUtc") THEN 'Count' ELSE 'Initial' END
                    WHEN m."MovementType" LIKE 'Adjust%' THEN substr(m."MovementType", 7)
                    WHEN m."MovementType" LIKE 'Transfer%' THEN 'Transfer'
                    WHEN so."NoOrderReason" = 1 THEN 'Warranty'
                    WHEN so."NoOrderReason" = 3 THEN 'Courtesy'
                    WHEN so."NoOrderReason" = 4 OR m."MovementType" = 'Consumption' THEN 'Internal'
                    WHEN parts.used THEN 'Service'
                    WHEN r."Id" IS NOT NULL OR i."Id" IS NOT NULL OR m."MovementType" LIKE 'Sale%' OR m."MovementType" = 'CreditNoteReturn' THEN 'Sale'
                    ELSE 'Other' END AS kind,
                -- Nada pudo moverse después de cargarse: una entrega prevista para más adelante cuenta el día que salió.
                LEAST({Day("m.\"CreatedAtUtc\"")}, COALESCE(
                    {Day("rr.\"ReceivedAtUtc\"")}, {Day("p.\"ReceptionDate\"")}, {Day("i.\"IssueDate\"")},
                    CASE WHEN parts.used OR m."MovementType" = 'Consumption' THEN {Day("LEAST(so.\"EndUtc\", so.\"CompletedAtUtc\")")} END,
                    {Day("r.\"DeliveryDate\"")}, {Day("m.\"CreatedAtUtc\"")})) AS day
            FROM sales."StockMovements" m
            LEFT JOIN sales.remito_returns rr ON m."ReferenceType" = 'RemitoReturn' AND rr."Id" = m."ReferenceId" AND rr."TenantId" = m."TenantId"
            LEFT JOIN sales.remitos r ON r."TenantId" = m."TenantId" AND r."Id" = CASE m."ReferenceType" WHEN 'Remito' THEN m."ReferenceId" WHEN 'RemitoReturn' THEN rr."RemitoId" END
            LEFT JOIN sales.invoices i ON m."ReferenceType" IN ('Invoice', 'CreditNote') AND i."Id" = m."ReferenceId" AND i."TenantId" = m."TenantId"
            LEFT JOIN purchases.purchase_receptions p ON m."ReferenceType" = 'PurchaseReception' AND p."Id" = m."ReferenceId" AND p."TenantId" = m."TenantId"
            LEFT JOIN LATERAL ({(withServiceOrders
                ? """
                  SELECT o."Id", o."Number", o."CustomerId", o."CustomerName", o."NoOrderReason", o."EndUtc", o."CompletedAtUtc" FROM fleet."ServiceOrders" o
                  WHERE o."TenantId" = m."TenantId" AND (o."RemitoId" = r."Id" OR (m."ReferenceType" = 'ServiceOrder' AND o."Id" = m."ReferenceId"))
                  ORDER BY (o."Status" = 4), o."RemitoGenerated" DESC, o."Number" LIMIT 1
                  """
                : """
                  SELECT NULL::uuid AS "Id", NULL::int AS "Number", NULL::uuid AS "CustomerId", NULL::text AS "CustomerName", NULL::int AS "NoOrderReason",
                      NULL::timestamptz AS "EndUtc", NULL::timestamptz AS "CompletedAtUtc"
                  """)}) so ON true
            CROSS JOIN LATERAL (SELECT m."MovementType" = 'ServiceParts' OR (r."Id" IS NOT NULL AND m."MovementType" IN ('RemitoReverted', 'SaleDeliveryReturn')
                AND EXISTS (SELECT 1 FROM sales."StockMovements" x WHERE x."TenantId" = m."TenantId" AND x."ReferenceId" = r."Id"
                    AND x."ProductId" = m."ProductId" AND x."MovementType" = 'ServiceParts')) AS used) parts
            WHERE m."TenantId" = @tenant AND (@product IS NULL OR m."ProductId" = @product) AND (@warehouse IS NULL OR m."WarehouseId" = @warehouse)
        ), traced AS (
            SELECT l.*,
                -- Desde lo que hay hoy hacia atrás: lo que quedó después de cada movimiento.
                COALESCE((SELECT sum(s."PhysicalStock") FROM sales."StockItems" s
                    WHERE s."TenantId" = @tenant AND s."ProductId" = l."ProductId" AND (@warehouse IS NULL OR s."WarehouseId" = @warehouse)), 0)
                - COALESCE(sum(l."Quantity") OVER (PARTITION BY l."ProductId" ORDER BY l.day DESC, l."CreatedAtUtc" DESC, l."Id" DESC
                    ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING), 0) AS balance
            FROM ledger l
        ), wanted AS (
            SELECT * FROM traced
            WHERE (@customer IS NULL OR (party_id = @customer AND party_kind = 'Customer')) AND (@kind IS NULL OR kind = @kind) AND (@from IS NULL OR day >= @from) AND (@to IS NULL OR day <= @to)
                AND (@serial IS NULL OR strpos(lower(concat_ws(' ', "SerialNumbers", "LotNumber")), lower(@serial)) > 0)
        )

        """;

    public static async Task<StockTraceResult> QueryAsync(SalesDbContext db, TenantId tenantId, StockTraceFilter filter, CancellationToken ct)
    {
        var limit = Math.Clamp(filter.Limit, 1, 5000);
        var rows = await RowsAsync(db, tenantId, filter, limit + 1, ct);
        var totalsSql = await LedgerAsync(db, ct) + """
            SELECT kind AS "Kind", sum("Quantity") AS "Quantity" FROM wanted GROUP BY kind
            """;
        var totals = await db.Database.SqlQueryRaw<StockTraceTotal>(totalsSql, Parameters(tenantId, filter, null)).ToListAsync(ct);
        return new StockTraceResult(rows.Take(limit).ToList(), totals, rows.Count > limit);
    }

    /// <summary>Lo que hay hoy de cada producto, sumando todos los depósitos.</summary>
    public static Task<Dictionary<Guid, decimal>> OnHandAsync(SalesDbContext db, TenantId tenantId, CancellationToken ct) =>
        db.StockItems.AsNoTracking().Where(s => s.TenantId == tenantId).GroupBy(s => s.ProductId)
            .Select(g => new { ProductId = g.Key, Quantity = g.Sum(s => s.PhysicalStock) }).ToDictionaryAsync(x => x.ProductId, x => x.Quantity, ct);

    /// <summary>Lo que se movió de cada producto desde ese día inclusive, por la fecha del comprobante.</summary>
    public static async Task<Dictionary<Guid, decimal>> MovedSinceAsync(SalesDbContext db, TenantId tenantId, DateOnly from, CancellationToken ct)
    {
        var sql = await LedgerAsync(db, ct) + """
            SELECT "ProductId", sum("Quantity") AS "Quantity" FROM wanted GROUP BY "ProductId"
            """;
        return (await db.Database.SqlQueryRaw<ProductQuantity>(sql, Parameters(tenantId, new StockTraceFilter(null, null, null, null, null, from, null, 0), null))
            .ToListAsync(ct)).ToDictionary(x => x.ProductId, x => x.Quantity);
    }

    private static async Task<string> LedgerAsync(SalesDbContext db, CancellationToken ct) =>
        Ledger(await db.Database.SqlQuery<bool>($"""SELECT to_regclass('fleet."ServiceOrders"') IS NOT NULL AS "Value" """).SingleAsync(ct));

    private static object[] Parameters(TenantId tenantId, StockTraceFilter filter, int? take) =>
        [
            Typed("tenant", NpgsqlDbType.Uuid, tenantId.Value), Typed("product", NpgsqlDbType.Uuid, filter.ProductId), Typed("warehouse", NpgsqlDbType.Uuid, filter.WarehouseId),
            Typed("customer", NpgsqlDbType.Uuid, filter.CustomerId), Typed("kind", NpgsqlDbType.Text, Clean(filter.Kind)), Typed("serial", NpgsqlDbType.Text, Clean(filter.Serial)),
            Typed("from", NpgsqlDbType.Date, filter.From), Typed("to", NpgsqlDbType.Date, filter.To), Typed("take", NpgsqlDbType.Integer, take)
        ];

    /// <summary>Los movimientos, del más nuevo al más viejo. Sin tope, todos.</summary>
    public static async Task<List<StockTraceRow>> RowsAsync(SalesDbContext db, TenantId tenantId, StockTraceFilter filter, int? take, CancellationToken ct)
    {
        // Texto fijo: todo lo que elige la persona va como parámetro.
        var sql = await LedgerAsync(db, ct) + """
            SELECT w."Id", w.day AS "Day", w."CreatedAtUtc" AS "LoadedAtUtc", w."ProductId", COALESCE(pr."Code", '') AS "ProductCode", COALESCE(pr."Name", 'Producto eliminado') AS "ProductName",
                w.kind AS "Kind", w."MovementType", w."Quantity", w.balance AS "Balance", w.party_kind AS "PartyKind", w.party_id AS "PartyId", w.party_name AS "PartyName",
                w."WarehouseName", w."ReferenceType" AS "DocumentType", w."ReferenceId" AS "DocumentId", w."ReferenceNumber" AS "DocumentNumber",
                w.so_id AS "ServiceOrderId", w.so_number AS "ServiceOrderNumber", w.remito_id AS "RemitoId", w.remito_number AS "RemitoNumber",
                w.invoice_id AS "InvoiceId", w.invoice_number AS "InvoiceNumber", w."SerialNumbers", w."LotNumber", w."OperatorName", w."Notes"
            FROM wanted w LEFT JOIN sales.products pr ON pr."Id" = w."ProductId"
            ORDER BY w.day DESC, w."CreatedAtUtc" DESC, w."Id" DESC LIMIT @take
            """;
        return await db.Database.SqlQueryRaw<StockTraceRow>(sql, Parameters(tenantId, filter, take)).ToListAsync(ct);
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    private static NpgsqlParameter Typed(string name, NpgsqlDbType type, object? value) => new(name, type) { Value = value ?? DBNull.Value };
}
