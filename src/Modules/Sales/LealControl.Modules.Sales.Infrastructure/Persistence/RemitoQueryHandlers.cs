using LealControl.Modules.Sales.Application.Orders;
using LealControl.BuildingBlocks.Persistence;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using LealControl.BuildingBlocks.Results;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Sales.Application.Remitos;
using LealControl.Modules.Sales.Domain.Remitos;
using LealControl.Modules.Sales.Domain.Inventory;
using LealControl.Modules.Sales.Domain.Orders;
using LealControl.Modules.Sales.Domain.Products;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LealControl.Modules.Sales.Infrastructure.Persistence;

internal sealed class RemitoConfiguration : IEntityTypeConfiguration<Remito>
{
    public void Configure(EntityTypeBuilder<Remito> builder)
    {
        builder.ToTable("remitos", "sales");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.TenantId).HasConversion(id => id.Value, value => new TenantId(value));
        builder.Property(r => r.RemitoNumber).HasMaxLength(32).IsRequired();
        builder.Property(r => r.CustomerName).HasMaxLength(256).IsRequired();
        builder.Property(r => r.CustomerDocument).HasMaxLength(32).IsRequired();
        builder.Property(r => r.DeliveryAddress).HasMaxLength(512);
        builder.Property(r => r.CarrierName).HasMaxLength(128);
        builder.Property(r => r.DriverLicense).HasMaxLength(64);
        builder.Property(r => r.Status).HasMaxLength(32).IsRequired();
        builder.Property(r => r.InvoiceNumber).HasMaxLength(32);
        builder.Property(r => r.CancelReason).HasMaxLength(400);
        builder.Property(r => r.CancelledBy).HasMaxLength(200);

        builder.HasMany(r => r.Items)
            .WithOne()
            .HasForeignKey(i => i.RemitoId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RemitoItemConfiguration : IEntityTypeConfiguration<RemitoItem>
{
    public void Configure(EntityTypeBuilder<RemitoItem> builder)
    {
        builder.ToTable("remito_items", "sales");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Code).HasMaxLength(80).IsRequired();
        builder.Property(i => i.Description).HasMaxLength(512).IsRequired();
        builder.Property(i => i.UnitMeasure).HasMaxLength(32).IsRequired();
        builder.Property(i => i.UnitPrice).HasPrecision(18, 4);
        builder.Property(i => i.DiscountPercent).HasPrecision(8, 4);
        builder.Property(i => i.TaxRate).HasPrecision(8, 4);
    }
}

internal sealed class RemitoQueryHandlers
    : IRequestHandler<ListRemitosQuery, Result<IReadOnlyList<RemitoDto>>>,
      IRequestHandler<GetRemitoByIdQuery, Result<RemitoDto>>,
      IRequestHandler<CreateRemitoCommand, Result<RemitoDto>>
{
    private readonly SalesDbContext _dbContext;
    private readonly ITenantContext _tenantContext;
    private readonly OrderProgress _progress;

    public RemitoQueryHandlers(SalesDbContext dbContext, ITenantContext tenantContext, OrderProgress progress)
    {
        _progress = progress;
        _dbContext = dbContext;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<RemitoDto>>> Handle(ListRemitosQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var query = _dbContext.Remitos
            .Include(r => r.Items)
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId);

        foreach (var token in SearchText.Parse(request.Search))
        {
            var text = token.Text;
            var digits = token.HasDigits ? token.Digits : null;
            query = query.Where(r => SearchText.Fold(r.RemitoNumber).Contains(text)
                                  || SearchText.Fold(r.CustomerName).Contains(text)
                                  || (digits != null && (r.CustomerDocument.Replace("-", "").Replace(" ", "").Contains(digits)
                                                         || r.RemitoNumber.Replace("-", "").Replace(" ", "").Contains(digits))));
        }

        if (!string.IsNullOrWhiteSpace(request.Status) && request.Status != "All")
        {
            query = query.Where(r => r.Status == request.Status);
        }

        var list = await query.OrderByDescending(r => r.IssueDate).ToListAsync(cancellationToken);
        IReadOnlyList<RemitoDto> dtos = list.Select(MapToDto).ToList();
        return Result<IReadOnlyList<RemitoDto>>.Success(dtos);
    }

    public async Task<Result<RemitoDto>> Handle(GetRemitoByIdQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var remito = await _dbContext.Remitos
            .Include(r => r.Items)
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == request.Id && r.TenantId == tenantId, cancellationToken);

        if (remito == null)
        {
            return Result<RemitoDto>.Failure(Error.NotFound("Sales.Remito.NotFound", $"Remito {request.Id} no encontrado."));
        }

        return Result<RemitoDto>.Success(MapToDto(remito));
    }

    public async Task<Result<RemitoDto>> Handle(CreateRemitoCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        if (request.Items == null || request.Items.Count == 0 || request.Items.Any(item => item.Quantity <= 0))
        {
            return Result<RemitoDto>.Failure(Error.Validation("Sales.Remito.InvalidItems", "El remito debe tener al menos un ítem con cantidad positiva."));
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        // Lo que ya se facturó directo desde el pedido, por renglón: se entrega sin facturarlo ni descontarlo de nuevo.
        var invoicedAhead = new Dictionary<string, decimal>();
        if (request.OrderId is Guid orderId)
        {
            // Lock the source order until the delivery and stock movements are saved.
            // A second request for the same order waits and then sees the first remito.
            await _dbContext.Database.ExecuteSqlInterpolatedAsync(
                $@"SELECT 1 FROM sales.orders WHERE ""Id"" = {orderId} AND ""TenantId"" = {tenantId.Value} FOR UPDATE",
                cancellationToken);
            var order = await _dbContext.Orders
                .Include(o => o.Lines)
                .AsNoTracking()
                .FirstOrDefaultAsync(o => o.Id == new OrderId(orderId) && o.TenantId == tenantId, cancellationToken);
            if (order == null)
            {
                return Result<RemitoDto>.Failure(Error.NotFound("Sales.Remito.OrderNotFound", "El pedido vinculado no existe."));
            }
            if (order.Status == OrderStatus.Cancelled || order.CustomerId != request.CustomerId)
            {
                return Result<RemitoDto>.Failure(Error.Validation("Sales.Remito.InvalidOrder", "El pedido está cancelado o pertenece a otro cliente."));
            }

            // Los opcionales son repuestos posibles: no se entregan con el pedido, se cargan al cerrar el servicio.
            var ordered = order.Lines.Where(line => !line.IsOptional)
                .GroupBy(OrderLineKey.For)
                .ToDictionary(group => group.Key, group => group.Sum(line => line.Quantity));
            var progress = (await _progress.ForAsync([order], cancellationToken))[orderId];
            foreach (var (key, done) in progress) invoicedAhead[key] = done.InvoicedAhead;

            var requested = request.Items
                .GroupBy(item => OrderLineKey.For(item.ProductId, item.Description))
                .ToDictionary(group => group.Key, group => group.Sum(item => item.Quantity));

            foreach (var (key, quantity) in requested)
            {
                if (!ordered.TryGetValue(key, out var orderedQuantity))
                {
                    return Result<RemitoDto>.Failure(Error.Validation("Sales.Remito.ItemNotInOrder", "El remito contiene un ítem que no pertenece al pedido."));
                }
                var remaining = Math.Max(0m, orderedQuantity - (progress.GetValueOrDefault(key) ?? OrderKeyProgress.None).Remitted);
                if (quantity > remaining)
                {
                    return Result<RemitoDto>.Failure(Error.Validation("Sales.Remito.ExceedsPending", "La cantidad a remitir supera el saldo pendiente del pedido. Pendiente: " + remaining + "."));
                }
            }
        }

        // Auto calculate next Remito number
        var lastRemito = await _dbContext.Remitos
            .Where(r => r.TenantId == tenantId)
            .OrderByDescending(r => r.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

        int nextSeq = 1;
        if (lastRemito != null && lastRemito.RemitoNumber.Contains("-"))
        {
            var parts = lastRemito.RemitoNumber.Split('-');
            if (parts.Length == 2 && int.TryParse(parts[1], out int currentNum))
            {
                nextSeq = currentNum + 1;
            }
        }

        var remitoNum = $"0001-{nextSeq:D8}";

        var remito = Remito.Create(
            tenantId,
            remitoNum,
            request.OrderId,
            request.CustomerId,
            request.CustomerName,
            request.CustomerDocument,
            request.DeliveryAddress,
            request.DeliveryDate,
            request.CarrierName,
            request.DriverLicense,
            request.Notes,
            request.ForService);

        var toDispatch = new List<RemitoItemWriteDto>();
        foreach (var item in request.Items)
        {
            var key = OrderLineKey.For(item.ProductId, item.Description);
            var ahead = Math.Min(item.Quantity, invoicedAhead.GetValueOrDefault(key));
            if (ahead > 0)
            {
                invoicedAhead[key] -= ahead;
                remito.AddItem(item.ProductId, item.Code, item.Description, ahead, item.UnitMeasure, alreadyInvoiced: true);
            }
            if (item.Quantity - ahead is not (> 0 and var rest)) continue;
            remito.AddItem(item.ProductId, item.Code, item.Description, rest, item.UnitMeasure, item.Billable);
            toDispatch.Add(item with { Quantity = rest });
        }

        _dbContext.Remitos.Add(remito);
        var warehouse = await _dbContext.Warehouses.FirstOrDefaultAsync(w => w.TenantId == tenantId && w.Type == WarehouseType.MainWarehouse, cancellationToken)
            ?? await _dbContext.Warehouses.FirstOrDefaultAsync(w => w.TenantId == tenantId, cancellationToken);

        // A dispatch changes the balance and writes the same immutable ledger used by every stock circuit.
        foreach (var item in toDispatch)
        {
            Guid? prodId = item.ProductId;
            Product? product = null;
            if (prodId.HasValue && prodId.Value != Guid.Empty)
            {
                product = await _dbContext.Products.FirstOrDefaultAsync(p => p.Id == new ProductId(prodId.Value) && p.TenantId == tenantId, cancellationToken);
            }
            else if (!string.IsNullOrWhiteSpace(item.Code))
            {
                var normCode = item.Code.Trim().ToLower();
                product = await _dbContext.Products.FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Code.ToLower() == normCode, cancellationToken);
                if (product != null) prodId = product.Id.Value;
            }

            if (prodId.HasValue && prodId.Value != Guid.Empty)
            {
                await RemitoStock.MoveAsync(_dbContext, remito, prodId.Value, product, warehouse, "SaleDelivery", -item.Quantity, null, "Despacho",
                    $"Salida por remito {remito.RemitoNumber} para {remito.CustomerName}", cancellationToken);
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        await _progress.RefreshAsync(remito.OrderId, undone: false, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result<RemitoDto>.Success(MapToDto(remito));
    }

    internal static RemitoDto MapToDto(Remito r)
    {
        return new RemitoDto(
            r.Id,
            r.RemitoNumber,
            r.OrderId,
            r.InvoiceId,
            r.InvoiceNumber,
            r.CustomerId,
            r.CustomerName,
            r.CustomerDocument,
            r.DeliveryAddress,
            r.IssueDate,
            r.DeliveryDate,
            r.CarrierName,
            r.DriverLicense,
            r.Status,
            r.Notes,
            r.Items.Select(i => new RemitoItemDto(
                i.Id,
                i.ProductId,
                i.Code,
                i.Description,
                i.Quantity,
                i.UnitMeasure,
                i.Billable,
                i.UsedInService,
                i.UnitPrice,
                i.DiscountPercent,
                i.TaxRate,
                i.AlreadyInvoiced)).ToList(),
            r.CreatedAtUtc,
            r.CancelReason,
            r.CancelledBy,
            r.CancelledAtUtc);
    }
}
