using System.Globalization;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Sales.Domain.Inventory;
using LealControl.Modules.Sales.Domain.Orders;
using LealControl.Modules.Sales.Domain.Production;
using LealControl.Modules.Sales.Domain.Purchases;
using LealControl.Modules.Sales.Domain.Quotes;
using LealControl.Modules.Sales.Domain.Remitos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LealControl.Modules.Sales.Infrastructure.Persistence;

/// <summary>Un documento que se numera solo. <paramref name="UsesPointOfSale"/>: el número lleva adelante el punto de venta.</summary>
public sealed record DocumentKind(string Key, string Label, Type Entity, string Property, bool UsesPointOfSale = false)
{
    public static readonly DocumentKind Quote = new("Quote", "Presupuesto", typeof(Quote), nameof(Domain.Quotes.Quote.QuoteNumber));
    public static readonly DocumentKind Order = new("Order", "Pedido de venta", typeof(Order), nameof(Domain.Orders.Order.OrderNumber));
    public static readonly DocumentKind Remito = new("Remito", "Remito", typeof(Remito), nameof(Domain.Remitos.Remito.RemitoNumber), true);
    public static readonly DocumentKind PurchaseRequest = new("PurchaseRequest", "Solicitud de compra", typeof(PurchaseRequest), nameof(Domain.Purchases.PurchaseRequest.RequestNumber));
    public static readonly DocumentKind PurchaseOrder = new("PurchaseOrder", "Orden de compra", typeof(PurchaseOrder), nameof(Domain.Purchases.PurchaseOrder.OrderNumber));
    public static readonly DocumentKind Reception = new("Reception", "Recepción de compra", typeof(PurchaseReception), nameof(PurchaseReception.ReceptionNumber));
    public static readonly DocumentKind Transfer = new("Transfer", "Transferencia entre depósitos", typeof(StockTransfer), nameof(StockTransfer.TransferNumber));
    public static readonly DocumentKind Production = new("Production", "Orden de producción", typeof(ProductionOrder), nameof(ProductionOrder.Number));

    public static readonly IReadOnlyList<DocumentKind> All = [Quote, Order, Remito, PurchaseRequest, PurchaseOrder, Reception, Transfer, Production];

    public string Format(string pointOfSale, long number, int year) => Key switch
    {
        "Quote" => string.Create(CultureInfo.InvariantCulture, $"P-{year}-{number:D4}"),
        "Order" => string.Create(CultureInfo.InvariantCulture, $"PED-{number:D4}"),
        "Remito" => string.Create(CultureInfo.InvariantCulture, $"{pointOfSale}-{number:D8}"),
        "PurchaseRequest" => string.Create(CultureInfo.InvariantCulture, $"SOL-{number:D4}"),
        "PurchaseOrder" => string.Create(CultureInfo.InvariantCulture, $"OC-{number:D4}"),
        "Reception" => string.Create(CultureInfo.InvariantCulture, $"REC-{number:D4}"),
        "Production" => string.Create(CultureInfo.InvariantCulture, $"PROD-{number:D4}"),
        _ => string.Create(CultureInfo.InvariantCulture, $"TRF-{number:D5}")
    };
}

public sealed record DocumentCounter(string Prefix, long NextNumber);

/// <summary>
/// Un contador por tipo de documento. Se toma con la fila bloqueada, dentro de la misma transacción que guarda el documento:
/// dos personas a la vez no repiten número, si algo falla el número no se pierde, y borrar el último no lo vuelve a usar.
/// </summary>
public static class DocumentNumbering
{
    public const string DefaultPointOfSale = "0001";

    /// <summary>El próximo número. Se confirma con el primer SaveChanges (o con la transacción que ya estuviera abierta).</summary>
    public static async Task<string> NextNumberAsync(this SalesDbContext db, TenantId tenantId, DocumentKind kind, int year, CancellationToken ct)
    {
        await db.JoinNumberingTransactionAsync(ct);
        var (prefix, number) = await LockAsync(db, tenantId.Value, kind.Key, ct);
        number = Math.Max(number, await LastUsedAsync(db, tenantId.Value, kind, prefix, ct) + 1);
        var next = number + 1;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $@"UPDATE sales.document_numbers SET ""NextNumber"" = {next}, ""UpdatedAtUtc"" = now() WHERE ""TenantId"" = {tenantId.Value} AND ""Kind"" = {kind.Key}", ct);
        return kind.Format(prefix, number, year);
    }

    public static Task<string> NextNumberAsync(this SalesDbContext db, TenantId tenantId, DocumentKind kind, CancellationToken ct) =>
        db.NextNumberAsync(tenantId, kind, ArgentinaYear(), ct);

    public static int ArgentinaYear() => DateTime.UtcNow.AddHours(-3).Year;

    /// <summary>Para los que calculan su número por otra vía: el segundo espera a que el primero termine de guardar.</summary>
    public static async Task LockNumberingAsync(this SalesDbContext db, TenantId tenantId, string series, CancellationToken ct)
    {
        await db.JoinNumberingTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({$"numbering:{tenantId.Value}:{series}"}, 0))", ct);
    }

    /// <summary>La fila del contador, bloqueada hasta terminar la transacción.</summary>
    public static async Task<DocumentCounter> LockAsync(SalesDbContext db, Guid tenantId, string kind, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $@"INSERT INTO sales.document_numbers (""TenantId"", ""Kind"", ""Prefix"", ""NextNumber"") VALUES ({tenantId}, {kind}, {DefaultPointOfSale}, 1) ON CONFLICT DO NOTHING", ct);
        return (await db.Database.SqlQuery<DocumentCounter>(
            $@"SELECT ""Prefix"", ""NextNumber"" FROM sales.document_numbers WHERE ""TenantId"" = {tenantId} AND ""Kind"" = {kind} FOR UPDATE").ToListAsync(ct)).Single();
    }

    /// <summary>El número más alto que ya existe, por si hay documentos importados o anteriores al contador.</summary>
    public static async Task<long> LastUsedAsync(SalesDbContext db, Guid tenantId, DocumentKind kind, string prefix, CancellationToken ct)
    {
        var entity = db.Model.FindEntityType(kind.Entity)!;
        var table = StoreObjectIdentifier.Create(entity, StoreObjectType.Table)!.Value;
        string Column(string property) => $"\"{entity.FindProperty(property)!.GetColumnName(table)}\"";
        var number = Column(kind.Property);
        // Los nombres salen del modelo, no del usuario; los valores van como parámetros.
        var sql = $"SELECT COALESCE(MAX(substring({number} from '([0-9]{{{{1,9}}}})$')::bigint), 0) AS \"Value\" FROM \"{table.Schema ?? SalesDbContext.Schema}\".\"{table.Name}\" WHERE {Column("TenantId")} = {{0}}"
            + (kind.UsesPointOfSale ? $" AND {number} LIKE {{1}}" : "");
        return await db.Database.SqlQueryRaw<long>(sql, kind.UsesPointOfSale ? [tenantId, prefix + "-%"] : [tenantId]).SingleAsync(ct);
    }
}
