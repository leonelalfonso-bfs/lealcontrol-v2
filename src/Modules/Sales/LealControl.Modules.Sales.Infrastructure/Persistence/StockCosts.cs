using LealControl.BuildingBlocks.Domain;
using LealControl.BuildingBlocks.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Sales.Infrastructure.Persistence;

/// <summary>
/// Cuánto valía una unidad un día, en pesos: el precio de la última factura de compra hasta ese día o, sin compras, el costo
/// cargado en el producto. Es la misma cuenta para Contabilidad y para el informe anual, así los dos cierran igual.
/// </summary>
internal sealed class StockCosts
{
    private sealed record Purchase(DateTime IssueDate, DateTime CreatedAtUtc, decimal UnitCost);

    private readonly Dictionary<Guid, List<Purchase>> _purchases;
    private readonly Dictionary<Guid, (decimal Cost, CurrencyCode Currency)> _products;
    private readonly decimal? _usdRate;

    private StockCosts(Dictionary<Guid, List<Purchase>> purchases, Dictionary<Guid, (decimal, CurrencyCode)> products, decimal? usdRate) =>
        (_purchases, _products, _usdRate) = (purchases, products, usdRate);

    public static async Task<StockCosts> LoadAsync(SalesDbContext db, TenantId tenantId, decimal? usdRate, CancellationToken ct)
    {
        // Facturas, no notas de crédito.
        var purchases = await db.PurchaseInvoices.AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.Status != "Cancelled" && !i.InvoiceType.StartsWith("NC"))
            .SelectMany(i => i.Items.Where(x => x.ProductId != null && x.UnitPrice > 0m)
                .Select(x => new { ProductId = x.ProductId!.Value, i.IssueDate, i.CreatedAtUtc, x.UnitPrice, i.Currency, i.ExchangeRate }))
            .ToListAsync(ct);
        var products = await db.Products.AsNoTracking().Where(p => p.TenantId == tenantId)
            .Select(p => new { p.Id, p.CostPrice, p.PurchaseCurrency }).ToListAsync(ct);
        return new StockCosts(
            purchases.GroupBy(p => p.ProductId).ToDictionary(g => g.Key, g => g
                .OrderByDescending(p => p.IssueDate).ThenByDescending(p => p.CreatedAtUtc)
                .Select(p => new Purchase(p.IssueDate, p.CreatedAtUtc, p.Currency == "ARS" ? p.UnitPrice : p.UnitPrice * (p.ExchangeRate > 0m ? p.ExchangeRate : 1m)))
                .ToList()),
            products.ToDictionary(p => p.Id.Value, p => (p.CostPrice, p.PurchaseCurrency)), usdRate);
    }

    /// <summary>Source: "LastPurchase", "ProductCost" o "Missing" (sin costo: vale cero y se avisa).</summary>
    public (decimal UnitCost, string Source) At(Guid productId, DateOnly day)
    {
        var until = day.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var last = _purchases.GetValueOrDefault(productId)?.FirstOrDefault(p => p.IssueDate < until);
        if (last is not null) return (Round(last.UnitCost), "LastPurchase");
        var product = _products.GetValueOrDefault(productId);
        if (product.Cost > 0m && product.Currency == CurrencyCode.ARS) return (Round(product.Cost), "ProductCost");
        if (product.Cost > 0m && _usdRate is > 1m) return (Round(product.Cost * _usdRate.Value), "ProductCost");
        return (0m, "Missing");
    }

    private static decimal Round(decimal cost) => Math.Round(cost, 4, MidpointRounding.AwayFromZero);
}
