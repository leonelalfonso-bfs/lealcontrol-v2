using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Sales.Domain.Products;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Sales.Infrastructure.Persistence;

public sealed record StockCheckItem(Guid? ProductId, string? Code, decimal Quantity);
public sealed record StockCheckRequest(IReadOnlyList<StockCheckItem>? Items);

/// <summary>Sale más de lo que hay: <paramref name="Elsewhere"/> es lo que queda en otros depósitos.</summary>
public sealed record StockShortage(Guid ProductId, string Code, string Name, string Unit, decimal Requested, decimal Available, decimal Elsewhere);

internal static class StockShortages
{
    public static async Task<IReadOnlyList<StockShortage>> FindAsync(SalesDbContext db, TenantId tenantId, IReadOnlyList<StockCheckItem> items, CancellationToken ct)
    {
        var ids = items.Where(i => i.ProductId is not null).Select(i => new ProductId(i.ProductId!.Value)).Distinct().ToList();
        var codes = items.Where(i => i.ProductId is null && !string.IsNullOrWhiteSpace(i.Code)).Select(i => i.Code!.Trim().ToLower()).Distinct().ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => p.TenantId == tenantId && (ids.Contains(p.Id) || codes.Contains(p.Code.ToLower()))).ToListAsync(ct);
        var tracked = products.Where(StockLedger.Tracks).ToList();
        var productIds = tracked.Select(p => p.Id.Value).ToList();
        var stock = (await db.StockItems.AsNoTracking().Where(s => s.TenantId == tenantId && productIds.Contains(s.ProductId)).ToListAsync(ct)).ToLookup(s => s.ProductId);
        var main = await StockLedger.MainWarehouseAsync(db, tenantId, ct);
        var shortages = new List<StockShortage>();
        foreach (var p in tracked)
        {
            var requested = items.Where(i => i.ProductId == p.Id.Value || (i.ProductId is null && string.Equals(i.Code?.Trim(), p.Code, StringComparison.OrdinalIgnoreCase)))
                .Sum(i => i.Quantity);
            var here = StockLedger.Pick(stock[p.Id.Value], null, main);
            var available = here?.PhysicalStock ?? 0m;
            if (requested <= available) continue;
            shortages.Add(new StockShortage(p.Id.Value, p.Code, p.Name, p.BaseUnit, requested, available,
                stock[p.Id.Value].Where(s => s != here).Sum(s => Math.Max(0m, s.PhysicalStock))));
        }
        return shortages.OrderBy(s => s.Name).ToList();
    }
}
