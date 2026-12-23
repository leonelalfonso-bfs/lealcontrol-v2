using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LealControl.BuildingBlocks.Results;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Sales.Application.Remitos;
using LealControl.Modules.Sales.Domain.Inventory;
using LealControl.Modules.Sales.Domain.Products;
using LealControl.Modules.Sales.Domain.Remitos;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Sales.Infrastructure.Persistence;

/// <summary>Movimientos de stock de un remito, siempre con su renglón en el kardex.</summary>
internal static class RemitoStock
{
    public const string Parts = "ServiceParts";
    public const string Reverted = "RemitoReverted";

    public static async Task<Warehouse?> MainWarehouseAsync(SalesDbContext db, TenantId tenantId, CancellationToken ct) =>
        await db.Warehouses.FirstOrDefaultAsync(w => w.TenantId == tenantId && w.Type == WarehouseType.MainWarehouse, ct)
        ?? await db.Warehouses.FirstOrDefaultAsync(w => w.TenantId == tenantId, ct);

    public static Task MoveAsync(SalesDbContext db, Remito remito, Guid productId, Product? product, Warehouse? warehouse, string type,
        decimal delta, string? serialNumbers, string operatorName, string notes, CancellationToken ct) =>
        MoveAsync(db, remito.TenantId, (remito.Id, "Remito", remito.RemitoNumber), productId, product, warehouse, type, delta, serialNumbers, operatorName, notes, ct);

    /// <summary>Devuelve lo que movieron esos comprobantes y todavía no se deshizo, cada cosa a su depósito.</summary>
    public static async Task RevertAsync(SalesDbContext db, TenantId tenantId, IReadOnlyCollection<Guid> referenceIds, IReadOnlyCollection<string> referenceTypes,
        (Guid Id, string Type, string Number) document, string operatorName, string notes, CancellationToken ct)
    {
        var movements = await db.StockMovements.AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.ReferenceId != null && referenceIds.Contains(m.ReferenceId.Value) && referenceTypes.Contains(m.ReferenceType!))
            .ToListAsync(ct);
        foreach (var g in movements.GroupBy(m => new { m.ProductId, m.WarehouseId }))
        {
            var net = g.Sum(m => m.Quantity);
            if (net == 0) continue;
            var warehouse = g.Key.WarehouseId is { } id
                ? await db.Warehouses.FirstOrDefaultAsync(w => w.Id == id && w.TenantId == tenantId, ct) : await MainWarehouseAsync(db, tenantId, ct);
            var product = await db.Products.FirstOrDefaultAsync(p => p.Id == new ProductId(g.Key.ProductId) && p.TenantId == tenantId, ct);
            await MoveAsync(db, tenantId, document, g.Key.ProductId, product, warehouse, Reverted, -net, null, operatorName, notes, ct);
        }
    }

    private static async Task MoveAsync(SalesDbContext db, TenantId tenantId, (Guid Id, string Type, string Number) document, Guid productId, Product? product,
        Warehouse? warehouse, string type, decimal delta, string? serialNumbers, string operatorName, string notes, CancellationToken ct)
    {
        // Primero lo ya cargado: dos renglones del mismo producto en un remito comparten la existencia.
        bool Matches(StockItem s) => s.ProductId == productId && s.TenantId == tenantId && (warehouse == null || s.WarehouseId == warehouse.Id || s.WarehouseId == null);
        var stock = db.StockItems.Local.FirstOrDefault(Matches)
            ?? await db.StockItems.FirstOrDefaultAsync(s => s.ProductId == productId && s.TenantId == tenantId
                && (warehouse == null || s.WarehouseId == warehouse.Id || s.WarehouseId == null), ct);
        if (stock is null)
        {
            stock = StockItem.Create(tenantId, productId, 0, 0, "Depósito Central", warehouse?.Id, warehouse?.Name);
            db.StockItems.Add(stock);
        }

        var previous = stock.PhysicalStock;
        stock.AdjustStock(previous + delta, stock.MinimumStock, warehouse?.Name ?? "Depósito Central");
        if (product is { TrackStock: true }) product.AdjustStock(delta);
        db.StockMovements.Add(StockMovement.Create(tenantId, productId, type, delta, previous, stock.PhysicalStock, warehouse?.Id, warehouse?.Name,
            null, null, serialNumbers, null, document.Id, document.Type, document.Number, operatorName, notes));
    }
}

/// <summary>El remito previo a un servicio: cierre con los repuestos usados, reapertura y anulación.</summary>
internal sealed class ServiceRemitoHandlers(SalesDbContext db, ITenantContext tenant, OrderProgress progress)
    : IRequestHandler<CloseServiceRemitoCommand, Result<RemitoDto>>,
      IRequestHandler<ReopenServiceRemitoCommand, Result<RemitoDto>>,
      IRequestHandler<CancelServiceRemitoCommand, Result<RemitoDto>>,
      IRequestHandler<CancelRemitoCommand, Result<RemitoDto>>
{
    private static Result<RemitoDto> Fail(string code, string message) => Result<RemitoDto>.Failure(Error.Validation("Sales.ServiceRemito." + code, message));

    /// <summary>El remito, bloqueado hasta terminar: dos cierres a la vez no descuentan dos veces.</summary>
    private async Task<Remito?> LockAsync(Guid id, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $@"SELECT 1 FROM sales.remitos WHERE ""Id"" = {id} AND ""TenantId"" = {tenant.TenantId.Value} FOR UPDATE", ct);
        return await db.Remitos.Include(r => r.Items).FirstOrDefaultAsync(r => r.Id == id && r.TenantId == tenant.TenantId, ct);
    }

    private Task<Product?> ProductAsync(Guid id, CancellationToken ct) =>
        db.Products.FirstOrDefaultAsync(p => p.Id == new ProductId(id) && p.TenantId == tenant.TenantId, ct);

    /// <summary>Devuelve lo que salió con el remito y todavía no volvió, de los tipos de movimiento indicados (todos si no se indican).</summary>
    private async Task RevertAsync(Remito remito, string? only, string operatorName, string notes, CancellationToken ct)
    {
        var movements = await db.StockMovements.AsNoTracking()
            .Where(m => m.TenantId == tenant.TenantId && m.ReferenceId == remito.Id && m.ReferenceType == "Remito").ToListAsync(ct);
        var warehouse = await RemitoStock.MainWarehouseAsync(db, tenant.TenantId, ct);
        foreach (var g in movements.Where(m => only is null || m.MovementType == only || m.MovementType == RemitoStock.Reverted).GroupBy(m => m.ProductId))
        {
            var net = g.Sum(m => m.Quantity);
            if (net < 0)
                await RemitoStock.MoveAsync(db, remito, g.Key, await ProductAsync(g.Key, ct), warehouse, RemitoStock.Reverted, -net, null, operatorName, notes, ct);
        }
    }

    public async Task<Result<RemitoDto>> Handle(CloseServiceRemitoCommand request, CancellationToken ct)
    {
        if (request.Parts.Any(p => p.Quantity <= 0 || string.IsNullOrWhiteSpace(p.Description)))
            return Fail("Quantity", "Cada repuesto usado necesita descripción y una cantidad mayor a cero.");
        if (request.Parts.Any(p => p.Billable && (p.UnitPrice is not > 0 || p.TaxRate is null or < 0 || p.DiscountPercent is < 0 or > 100)))
            return Fail("Price", "Cada repuesto que se cobra necesita precio e IVA.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var remito = await LockAsync(request.RemitoId, ct);
        if (remito is null) return Result<RemitoDto>.Failure(Error.NotFound("Sales.Remito.NotFound", "Remito no encontrado."));
        if (remito.Status != Remito.InService) return Fail("NotInService", $"El remito {remito.RemitoNumber} ya no está en servicio.");

        var warehouse = await RemitoStock.MainWarehouseAsync(db, tenant.TenantId, ct);
        foreach (var part in request.Parts)
        {
            var description = string.IsNullOrWhiteSpace(part.SerialNumbers) ? part.Description : $"{part.Description} (S/N: {part.SerialNumbers})";
            db.Set<RemitoItem>().Add(RemitoItem.ForUsedPart(remito.Id, part.ProductId, string.IsNullOrWhiteSpace(part.Code) ? "ITEM" : part.Code,
                description.Length > 512 ? description[..512] : description, part.Quantity, part.UnitMeasure, part.Billable, part.UnitPrice, part.DiscountPercent, part.TaxRate));
            if (part.ProductId is not { } productId) continue;
            var product = await ProductAsync(productId, ct);
            if (product is null) return Fail("Product", $"El producto \"{part.Description}\" ya no existe.");
            if (!product.TrackStock || product.Type == ProductType.Service) continue;
            await RemitoStock.MoveAsync(db, remito, productId, product, warehouse, RemitoStock.Parts, -part.Quantity, part.SerialNumbers,
                request.OperatorName ?? "Servicio", $"Repuesto usado en el servicio del remito {remito.RemitoNumber} para {remito.CustomerName}", ct);
        }
        remito.CloseService();
        await db.SaveChangesAsync(ct);
        await progress.RefreshAsync(remito.OrderId, undone: false, ct);
        await transaction.CommitAsync(ct);
        return Result<RemitoDto>.Success(RemitoQueryHandlers.MapToDto(remito));
    }

    public async Task<Result<RemitoDto>> Handle(ReopenServiceRemitoCommand request, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var remito = await LockAsync(request.RemitoId, ct);
        if (remito is null) return Result<RemitoDto>.Failure(Error.NotFound("Sales.Remito.NotFound", "Remito no encontrado."));
        if (remito.InvoiceId is not null) return Fail("Invoiced", $"El remito {remito.RemitoNumber} ya está en la factura {remito.InvoiceNumber}: no se puede reabrir.");
        if (remito.Status != Remito.DeliveredStatus) return Fail("NotClosed", $"El remito {remito.RemitoNumber} no está cerrado.");
        if (await db.RemitoReturns.AnyAsync(r => r.TenantId == tenant.TenantId && r.RemitoId == remito.Id, ct))
            return Fail("Returned", $"El remito {remito.RemitoNumber} tiene devoluciones: no se puede reabrir.");

        await RevertAsync(remito, RemitoStock.Parts, request.OperatorName ?? "Servicio", $"Orden reabierta: {request.Reason}", ct);
        db.Set<RemitoItem>().RemoveRange(remito.Items.Where(i => i.UsedInService).ToList());
        remito.ReopenService();
        await db.SaveChangesAsync(ct);
        await progress.RefreshAsync(remito.OrderId, undone: true, ct);
        await transaction.CommitAsync(ct);
        return Result<RemitoDto>.Success(RemitoQueryHandlers.MapToDto(remito));
    }

    public async Task<Result<RemitoDto>> Handle(CancelServiceRemitoCommand request, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var remito = await LockAsync(request.RemitoId, ct);
        if (remito is null) return Result<RemitoDto>.Failure(Error.NotFound("Sales.Remito.NotFound", "Remito no encontrado."));
        if (remito.Status != Remito.InService) return Fail("NotInService", $"El remito {remito.RemitoNumber} ya no está en servicio.");
        await RevertAsync(remito, null, request.OperatorName ?? "Servicio", $"Remito anulado: {request.Reason}", ct);
        remito.Cancel(Short(request.Reason), request.OperatorName ?? "Servicio");
        await db.SaveChangesAsync(ct);
        await progress.RefreshAsync(remito.OrderId, undone: true, ct);
        await transaction.CommitAsync(ct);
        return Result<RemitoDto>.Success(RemitoQueryHandlers.MapToDto(remito));
    }

    private static string Short(string reason) => reason.Trim() is { Length: > 400 } text ? text[..400] : reason.Trim();

    private sealed record LinkedOrder(int Number);

    /// <summary>Un remito común mal hecho. El de una orden de servicio se corrige desde la orden.</summary>
    public async Task<Result<RemitoDto>> Handle(CancelRemitoCommand request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Reason)) return Fail("Reason", "Contá por qué se anula el remito.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var remito = await LockAsync(request.Id, ct);
        if (remito is null) return Result<RemitoDto>.Failure(Error.NotFound("Sales.Remito.NotFound", "Remito no encontrado."));
        if (remito.Status == "Cancelled") return Fail("Cancelled", $"El remito {remito.RemitoNumber} ya está anulado.");
        if (remito.InvoiceId is not null) return Fail("Invoiced", $"El remito {remito.RemitoNumber} está en la factura {remito.InvoiceNumber}: descartá el borrador o hacé una nota de crédito.");
        if (await db.RemitoReturns.AnyAsync(r => r.TenantId == tenant.TenantId && r.RemitoId == remito.Id, ct))
            return Fail("Returned", $"El remito {remito.RemitoNumber} tiene devoluciones: si no volvió todo, registrá la devolución del resto.");
        if (await db.Database.SqlQuery<bool>($"""SELECT to_regclass('fleet."ServiceOrders"') IS NOT NULL AS "Value" """).SingleAsync(ct))
        {
            var linked = await db.Database.SqlQuery<LinkedOrder>(
                $"""SELECT "Number" FROM fleet."ServiceOrders" WHERE "TenantId" = {tenant.TenantId.Value} AND "RemitoId" = {remito.Id} AND "Status" <> 4 LIMIT 1""").ToListAsync(ct);
            if (linked.Count > 0 || remito.Status == Remito.InService)
                return Fail("ServiceOrder", $"El remito {remito.RemitoNumber} es de una orden de servicio: reabrila o cancelala desde la orden.");
        }
        await RevertAsync(remito, null, request.By, $"Remito anulado: {Short(request.Reason)}", ct);
        remito.Cancel(Short(request.Reason), request.By);
        await db.SaveChangesAsync(ct);
        await progress.RefreshAsync(remito.OrderId, undone: true, ct);
        await transaction.CommitAsync(ct);
        return Result<RemitoDto>.Success(RemitoQueryHandlers.MapToDto(remito));
    }
}
