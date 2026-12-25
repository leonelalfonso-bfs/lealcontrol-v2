using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Sales.Domain.Products;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Sales.Infrastructure.Persistence;

public sealed record StockReportMove(string Kind, decimal Quantity, decimal Value);

/// <summary>PriceDifference: lo que cambió el valor sin que se moviera nada (subió o bajó el precio de compra).</summary>
public sealed record StockReportProduct(
    Guid ProductId, string Code, string Name, string Unit, decimal OpeningQuantity, decimal OpeningValue, IReadOnlyList<StockReportMove> Moves,
    decimal PriceDifference, decimal ClosingQuantity, decimal ClosingUnitCost, decimal ClosingValue, string CostSource);

public sealed record StockReportMovement(StockTraceRow Row, decimal UnitCost, decimal Value);

public sealed record StockReport(DateOnly From, DateOnly To, IReadOnlyList<StockReportProduct> Products, IReadOnlyList<StockReportMovement> Movements);

/// <summary>El informe para la contadora: con cuánto se empezó, qué entró, en qué se usó y con cuánto se terminó, en unidades y en pesos.</summary>
internal static class StockAnnualReport
{
    public static async Task<StockReport> BuildAsync(SalesDbContext db, TenantId tenantId, DateOnly from, DateOnly to, decimal? usdRate, CancellationToken ct)
    {
        // Todo sale de la misma foto: si alguien carga algo mientras tanto, el informe igual cierra.
        await using var snapshot = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var costs = await StockCosts.LoadAsync(db, tenantId, usdRate, ct);
        var products = await db.Products.AsNoTracking().Where(p => p.TenantId == tenantId).ToListAsync(ct);
        var current = await StockTrace.OnHandAsync(db, tenantId, ct);
        var since = await StockTrace.MovedSinceAsync(db, tenantId, from, ct);
        var after = await StockTrace.MovedSinceAsync(db, tenantId, to.AddDays(1), ct);
        var rows = await StockTrace.RowsAsync(db, tenantId, new StockTraceFilter(null, null, null, null, null, from, to, 0), null, ct);
        // Una compra vale lo que se pagó; lo demás, el último precio de compra a ese día.
        var paid = await db.StockMovements.AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.MovementType.StartsWith("PurchaseReception") && m.UnitCostArs > 0m)
            .Select(m => new { m.Id, Cost = m.UnitCostArs!.Value }).ToDictionaryAsync(m => m.Id, m => m.Cost, ct);

        var movements = rows.Select(r =>
        {
            var unit = paid.TryGetValue(r.Id, out var cost) ? cost : costs.At(r.ProductId, r.Day).UnitCost;
            return new StockReportMovement(r, unit, Money(r.Quantity * unit));
        }).ToList();
        var moved = movements.ToLookup(m => m.Row.ProductId);

        var lines = new List<StockReportProduct>();
        foreach (var p in products.OrderBy(p => p.Code, StringComparer.OrdinalIgnoreCase))
        {
            var id = p.Id.Value;
            if (!p.TrackStock && !moved.Contains(id)) continue;
            var opening = current.GetValueOrDefault(id) - since.GetValueOrDefault(id);
            var closing = current.GetValueOrDefault(id) - after.GetValueOrDefault(id);
            if (opening == 0m && closing == 0m && !moved.Contains(id)) continue;

            var (closingCost, source) = costs.At(id, to);
            // Un faltante no es un valor negativo: es stock que falta contar.
            var openingValue = Money(Math.Max(0m, opening) * costs.At(id, from.AddDays(-1)).UnitCost);
            var closingValue = Money(Math.Max(0m, closing) * closingCost);
            var moves = moved[id].GroupBy(m => m.Row.Kind).Select(g => new StockReportMove(g.Key, g.Sum(m => m.Row.Quantity), g.Sum(m => m.Value))).ToList();
            lines.Add(new StockReportProduct(id, p.Code, p.Name, p.BaseUnit.ToString() ?? "", opening, openingValue, moves,
                closingValue - openingValue - moves.Sum(m => m.Value), closing, closingCost, closingValue, source));
        }
        return new StockReport(from, to, lines, movements.OrderBy(m => m.Row.Day).ThenBy(m => m.Row.LoadedAtUtc).ToList());
    }

    private static decimal Money(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
