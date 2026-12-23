using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Sales.Domain.Inventory;
using LealControl.Modules.Sales.Domain.Products;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Sales.Infrastructure.Persistence;

/// <summary>Un movimiento de stock. Sin depósito, es el principal.</summary>
internal sealed record StockChange(Guid ProductId, string Type, decimal Quantity, Guid? WarehouseId, string? WarehouseName,
    Guid? ReferenceId, string? ReferenceType, string? ReferenceNumber, string? OperatorName, string? Notes,
    string? SerialNumbers = null, string? LotNumber = null, decimal? UnitCostArs = null, decimal? UnitCostUsd = null);

/// <summary>
/// El único lugar que mueve stock: depósito, producto y kardex cambian juntos y siempre dicen lo mismo. El stock del
/// producto es la suma de sus depósitos. Si sale más de lo que hay queda en negativo, para que el faltante se vea.
/// </summary>
internal static class StockLedger
{
    /// <summary>De a uno por vez, hasta terminar de guardar: dos salidas juntas no pisan el saldo.</summary>
    public static Task LockAsync(SalesDbContext db, TenantId tenantId, CancellationToken ct) => db.LockNumberingAsync(tenantId, "stock", ct);

    /// <summary>Lo que no lleva stock (servicios, gastos) no se mueve: devuelve null.</summary>
    public static async Task<StockItem?> MoveAsync(SalesDbContext db, TenantId tenantId, StockChange change, CancellationToken ct)
    {
        await LockAsync(db, tenantId, ct);
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == new ProductId(change.ProductId) && p.TenantId == tenantId, ct);
        if (product is null || !Tracks(product)) return null;

        var items = await ItemsAsync(db, tenantId, change.ProductId, ct);
        var stock = await ResolveAsync(db, tenantId, items, change.ProductId, change.WarehouseId, change.WarehouseName, ct);
        if (!items.Contains(stock)) items.Add(stock);

        var before = stock.PhysicalStock;
        stock.Move(change.Quantity);
        product.SetStock(items.Sum(i => i.PhysicalStock));
        // Otro pudo haberlo cambiado desde que se leyó: se escribe siempre.
        db.Entry(product).Property(p => p.Stock).IsModified = true;
        db.StockMovements.Add(StockMovement.Create(tenantId, change.ProductId, change.Type, change.Quantity, before, stock.PhysicalStock,
            stock.WarehouseId, stock.WarehouseName, change.UnitCostArs, change.UnitCostUsd,
            string.IsNullOrWhiteSpace(change.SerialNumbers) ? null : change.SerialNumbers, change.LotNumber,
            change.ReferenceId, change.ReferenceType, change.ReferenceNumber, change.OperatorName, change.Notes));
        return stock;
    }

    public static bool Tracks(Product product) => product.TrackStock && product.Type != ProductType.Service;

    /// <summary>Lo que hay en ese depósito ahora, ya con el stock bloqueado.</summary>
    public static async Task<decimal> OnHandAsync(SalesDbContext db, TenantId tenantId, Guid productId, Guid? warehouseId, CancellationToken ct)
    {
        await LockAsync(db, tenantId, ct);
        return Pick(await ItemsAsync(db, tenantId, productId, ct), warehouseId, await MainWarehouseAsync(db, tenantId, ct))?.PhysicalStock ?? 0m;
    }

    /// <summary>El principal, siempre el mismo aunque haya más de uno: el activo más antiguo.</summary>
    public static Task<Warehouse?> MainWarehouseAsync(SalesDbContext db, TenantId tenantId, CancellationToken ct) =>
        db.Warehouses.Where(w => w.TenantId == tenantId)
            .OrderByDescending(w => w.IsActive).ThenByDescending(w => w.Type == WarehouseType.MainWarehouse).ThenBy(w => w.CreatedAtUtc).ThenBy(w => w.Id)
            .FirstOrDefaultAsync(ct);

    private static async Task<List<StockItem>> ItemsAsync(SalesDbContext db, TenantId tenantId, Guid productId, CancellationToken ct)
    {
        // Lo que se leyó antes de bloquear puede estar viejo; lo que ya movimos nosotros, no.
        foreach (var entry in db.ChangeTracker.Entries<StockItem>().Where(e => e.State == EntityState.Unchanged && e.Entity.ProductId == productId).ToList())
            await entry.ReloadAsync(ct);
        await db.StockItems.Where(s => s.TenantId == tenantId && s.ProductId == productId).LoadAsync(ct);
        return db.StockItems.Local.Where(s => s.TenantId == tenantId && s.ProductId == productId).ToList();
    }

    /// <summary>La existencia sin depósito (de antes de que hubiera depósitos) es del principal.</summary>
    public static StockItem? Pick(IEnumerable<StockItem> items, Guid? warehouseId, Warehouse? main)
    {
        var wanted = warehouseId ?? main?.Id;
        return items.FirstOrDefault(i => i.WarehouseId == wanted)
            ?? (wanted == main?.Id ? items.FirstOrDefault(i => i.WarehouseId is null) : null);
    }

    private static async Task<StockItem> ResolveAsync(SalesDbContext db, TenantId tenantId, List<StockItem> items, Guid productId, Guid? warehouseId,
        string? warehouseName, CancellationToken ct)
    {
        var main = await MainWarehouseAsync(db, tenantId, ct);
        var id = warehouseId ?? main?.Id;
        var name = warehouseId is null ? main?.Name : warehouseName ?? (await db.Warehouses.FirstOrDefaultAsync(w => w.Id == warehouseId && w.TenantId == tenantId, ct))?.Name;
        var stock = Pick(items, id, main);
        if (stock is null)
        {
            stock = StockItem.Create(tenantId, productId, 0, 0, "Sin ubicación", id, name);
            db.StockItems.Add(stock);
        }
        else if (stock.WarehouseId is null && id is { } assigned) stock.AssignWarehouse(assigned, name);
        return stock;
    }
}
