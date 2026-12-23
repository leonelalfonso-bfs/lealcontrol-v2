using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LealControl.BuildingBlocks.Results;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Sales.Application.Inventory;
using LealControl.Modules.Sales.Domain.Inventory;
using LealControl.Modules.Sales.Domain.Products;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Sales.Infrastructure.Persistence;

/// <summary>
/// Salida de stock por consumo, con el mismo libro de movimientos que el remito. Solo mueve
/// productos con control de stock; los servicios y los productos sin control se ignoran.
/// </summary>
internal sealed class StockConsumptionHandler(SalesDbContext dbContext, ITenantContext tenantContext)
    : IRequestHandler<ConsumeStockCommand, Result<int>>
{
    public const string MovementType = "Consumption";

    public async Task<Result<int>> Handle(ConsumeStockCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId;
        if (request.Items.Any(i => i.Quantity <= 0))
            return Result<int>.Failure(Error.Validation("Sales.Stock.InvalidQuantity", "Las cantidades consumidas tienen que ser positivas."));

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await StockLedger.LockAsync(dbContext, tenantId, cancellationToken);
        // Una referencia (por ejemplo, una orden de servicio) se descuenta una sola vez.
        if (await dbContext.StockMovements.AnyAsync(m => m.TenantId == tenantId && m.ReferenceId == request.ReferenceId
                && m.ReferenceType == request.ReferenceType && m.MovementType == MovementType, cancellationToken))
            return Result<int>.Success(0);

        var moved = 0;
        foreach (var item in request.Items.GroupBy(i => i.ProductId)
                     .Select(g => new ConsumeStockItem(g.Key, g.Sum(i => i.Quantity),
                         string.Join(", ", g.Select(i => i.SerialNumbers).Where(s => !string.IsNullOrWhiteSpace(s))))))
        {
            var product = await dbContext.Products.FirstOrDefaultAsync(p => p.Id == new ProductId(item.ProductId) && p.TenantId == tenantId, cancellationToken);
            if (product is null)
                return Result<int>.Failure(Error.NotFound("Sales.Stock.ProductNotFound", "Un producto consumido no existe."));
            if (await StockLedger.MoveAsync(dbContext, tenantId, new StockChange(item.ProductId, MovementType, -item.Quantity, null, null,
                    request.ReferenceId, request.ReferenceType, request.ReferenceNumber, request.OperatorName ?? "Consumo", request.Notes, item.SerialNumbers), cancellationToken) is null)
                continue;
            moved++;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result<int>.Success(moved);
    }
}
