using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Accounting.Contracts.Inventory;
using LealControl.Modules.Sales.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Sales.Infrastructure.Accounting;

/// <summary>
/// Existencias a una fecha: el stock de hoy menos lo que se movió después, valuado con <see cref="StockCosts"/>. Un movimiento
/// cuenta el día de su comprobante, no el de carga: igual que el informe anual de stock.
/// </summary>
internal sealed class SalesInventoryValuationSource(SalesDbContext db, ITenantContext tenant) : IInventoryValuationSource
{
    public async Task<IReadOnlyList<InventoryValuationLine>> ValueAsync(DateTime untilUtc, decimal? usdRate, CancellationToken cancellationToken = default)
    {
        var tenantId = tenant.TenantId;
        var day = DateOnly.FromDateTime(untilUtc);
        var products = await db.Products.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.TrackStock)
            .Select(p => new { p.Id, p.Code, p.Name })
            .ToListAsync(cancellationToken);
        var current = await StockTrace.OnHandAsync(db, tenantId, cancellationToken);
        var after = await StockTrace.MovedSinceAsync(db, tenantId, day.AddDays(1), cancellationToken);
        var costs = await StockCosts.LoadAsync(db, tenantId, usdRate, cancellationToken);

        var lines = new List<InventoryValuationLine>();
        foreach (var p in products)
        {
            var id = p.Id.Value;
            var quantity = current.GetValueOrDefault(id) - after.GetValueOrDefault(id);
            // Un faltante no es un valor negativo: es stock que falta contar.
            if (quantity <= 0m) continue;
            var (unitCost, source) = costs.At(id, day);
            lines.Add(new InventoryValuationLine(id, p.Code, p.Name, quantity, unitCost,
                Math.Round(quantity * unitCost, 2, MidpointRounding.AwayFromZero), source));
        }
        return lines.OrderBy(l => l.Code).ToList();
    }
}
