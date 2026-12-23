using LealControl.Modules.Sales.Contracts.Purchases;
using LealControl.BuildingBlocks.Persistence;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using LealControl.BuildingBlocks.Domain;
using LealControl.BuildingBlocks.Results;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Accounting.Contracts.Posting;
using LealControl.Modules.Sales.Application.Purchases;
using LealControl.Modules.Sales.Domain.Inventory;
using LealControl.Modules.Sales.Domain.Purchases;
using LealControl.Modules.Sales.Domain.Products;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LealControl.Modules.Sales.Infrastructure.Persistence.Purchases;

// EF Core Configurations
public sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.ToTable("purchase_orders", "purchases");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.TenantId).HasConversion(id => id.Value, value => new TenantId(value));
        builder.HasMany(o => o.Items).WithOne().HasForeignKey(i => i.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PurchaseOrderItemConfiguration : IEntityTypeConfiguration<PurchaseOrderItem>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderItem> builder)
    {
        builder.ToTable("purchase_order_items", "purchases");
        builder.HasKey(i => i.Id);
    }
}

public sealed class PurchaseReceptionConfiguration : IEntityTypeConfiguration<PurchaseReception>
{
    public void Configure(EntityTypeBuilder<PurchaseReception> builder)
    {
        builder.ToTable("purchase_receptions", "purchases");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.TenantId).HasConversion(id => id.Value, value => new TenantId(value));
        builder.HasMany(r => r.Items).WithOne().HasForeignKey(i => i.PurchaseReceptionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PurchaseReceptionItemConfiguration : IEntityTypeConfiguration<PurchaseReceptionItem>
{
    public void Configure(EntityTypeBuilder<PurchaseReceptionItem> builder)
    {
        builder.ToTable("purchase_reception_items", "purchases");
        builder.HasKey(i => i.Id);
    }
}

public sealed class PurchaseInvoiceConfiguration : IEntityTypeConfiguration<PurchaseInvoice>
{
    public void Configure(EntityTypeBuilder<PurchaseInvoice> builder)
    {
        builder.ToTable("purchase_invoices", "purchases");
        builder.HasKey(i => i.Id);
        builder.Ignore(i => i.AccountingDate);
        builder.Property(i => i.TenantId).HasConversion(id => id.Value, value => new TenantId(value));
        builder.HasMany(i => i.Items).WithOne().HasForeignKey(it => it.PurchaseInvoiceId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PurchaseInvoiceItemConfiguration : IEntityTypeConfiguration<PurchaseInvoiceItem>
{
    public void Configure(EntityTypeBuilder<PurchaseInvoiceItem> builder)
    {
        builder.ToTable("purchase_invoice_items", "purchases");
        builder.HasKey(i => i.Id);
    }
}

public sealed class ExpenseCategoryConfiguration : IEntityTypeConfiguration<ExpenseCategory>
{
    public void Configure(EntityTypeBuilder<ExpenseCategory> builder)
    {
        builder.ToTable("expense_categories", "purchases");
        builder.HasKey(c => c.Id);
        builder.Ignore(c => c.Label);
        builder.Property(c => c.TenantId).HasConversion(id => id.Value, value => new TenantId(value));
        builder.HasIndex(c => new { c.TenantId, c.Code }).IsUnique();
    }
}

public sealed class PurchaseArcaVoucherConfiguration : IEntityTypeConfiguration<PurchaseArcaVoucher>
{
    public void Configure(EntityTypeBuilder<PurchaseArcaVoucher> builder)
    {
        builder.ToTable("purchase_arca_vouchers", "purchases");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.TenantId).HasConversion(id => id.Value, value => new TenantId(value));
    }
}

public sealed class PurchaseRequestConfiguration : IEntityTypeConfiguration<PurchaseRequest>
{
    public void Configure(EntityTypeBuilder<PurchaseRequest> builder)
    {
        builder.ToTable("purchase_requests", "purchases");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.TenantId).HasConversion(id => id.Value, value => new TenantId(value));
        builder.HasMany(r => r.Items).WithOne().HasForeignKey(i => i.PurchaseRequestId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(r => r.Quotations).WithOne().HasForeignKey(q => q.PurchaseRequestId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PurchaseRequestItemConfiguration : IEntityTypeConfiguration<PurchaseRequestItem>
{
    public void Configure(EntityTypeBuilder<PurchaseRequestItem> builder)
    {
        builder.ToTable("purchase_request_items", "purchases");
        builder.HasKey(i => i.Id);
    }
}

public sealed class PurchaseQuotationConfiguration : IEntityTypeConfiguration<PurchaseQuotation>
{
    public void Configure(EntityTypeBuilder<PurchaseQuotation> builder)
    {
        builder.ToTable("purchase_quotations", "purchases");
        builder.HasKey(q => q.Id);
        builder.Property(q => q.TenantId).HasConversion(id => id.Value, value => new TenantId(value));
    }
}

// Handlers Implementation
public sealed class PurchaseQueryHandlers :
    IRequestHandler<ListPurchaseOrdersQuery, Result<IReadOnlyList<PurchaseOrderDto>>>,
    IRequestHandler<GetPurchaseOrderQuery, Result<PurchaseOrderDto>>,
    IRequestHandler<CreatePurchaseOrderCommand, Result<PurchaseOrderDto>>,
    IRequestHandler<UpdatePurchaseOrderStatusCommand, Result<PurchaseOrderDto>>,
    IRequestHandler<ListPurchaseReceptionsQuery, Result<IReadOnlyList<PurchaseReceptionDto>>>,
    IRequestHandler<GetPurchaseReceptionQuery, Result<PurchaseReceptionDto>>,
    IRequestHandler<CreatePurchaseReceptionCommand, Result<PurchaseReceptionDto>>,
    IRequestHandler<CancelPurchaseReceptionCommand, Result<PurchaseReceptionDto>>,
    IRequestHandler<ListPurchaseInvoicesQuery, Result<IReadOnlyList<PurchaseInvoiceDto>>>,
    IRequestHandler<GetPurchaseInvoiceQuery, Result<PurchaseInvoiceDto>>,
    IRequestHandler<CreatePurchaseInvoiceCommand, Result<PurchaseInvoiceDto>>,
    IRequestHandler<CancelPurchaseInvoiceCommand, Result<PurchaseInvoiceDto>>,
    IRequestHandler<LinkPurchaseInvoiceReceptionCommand, Result<PurchaseInvoiceDto>>,
    IRequestHandler<UnlinkPurchaseReceptionCommand, Result<PurchaseReceptionDto>>,
    IRequestHandler<ClosePurchaseInvoiceReceptionCommand, Result<PurchaseInvoiceDto>>,
    IRequestHandler<ListArcaVouchersQuery, Result<IReadOnlyList<PurchaseArcaVoucherDto>>>,
    IRequestHandler<ImportArcaCsvCommand, Result<ImportArcaCsvResult>>,
    IRequestHandler<IgnoreArcaVoucherCommand, Result<bool>>,
    IRequestHandler<ListPurchaseRequestsQuery, Result<IReadOnlyList<PurchaseRequestDto>>>,
    IRequestHandler<GetPurchaseRequestQuery, Result<PurchaseRequestDto>>,
    IRequestHandler<CreatePurchaseRequestCommand, Result<PurchaseRequestDto>>,
    IRequestHandler<ApprovePurchaseRequestCommand, Result<PurchaseRequestDto>>,
    IRequestHandler<RejectPurchaseRequestCommand, Result<PurchaseRequestDto>>,
    IRequestHandler<AddPurchaseQuotationCommand, Result<PurchaseRequestDto>>,
    IRequestHandler<SelectPurchaseQuotationCommand, Result<PurchaseRequestDto>>,
    IRequestHandler<DeletePurchaseQuotationCommand, Result<PurchaseRequestDto>>
{
    private readonly SalesDbContext _dbContext;
    private readonly ITenantContext _tenantContext;
    private readonly IAccountingPostingGateway _accounting;
    private readonly IPurchaseInvoicePayments? _payments;

    public PurchaseQueryHandlers(SalesDbContext dbContext, ITenantContext tenantContext, IAccountingPostingGateway accounting,
        IPurchaseInvoicePayments? payments = null)
    {
        _dbContext = dbContext;
        _tenantContext = tenantContext;
        _accounting = accounting;
        _payments = payments;
    }

    /// <summary>
    /// Período de imputación de una compra: el pedido (si está abierto y no es anterior a la factura) o, por defecto,
    /// el mes de la factura salteando los meses cerrados en Contabilidad. Devuelve el motivo si no se puede.
    /// </summary>
    internal static (DateTime Period, string? Error) ResolveImputation(DateTime issueDate, DateTime? requested, IReadOnlySet<DateOnly> locked)
    {
        static bool IsLocked(IReadOnlySet<DateOnly> l, DateTime m) => l.Contains(new DateOnly(m.Year, m.Month, 1));
        var issueMonth = PurchaseInvoice.MonthOf(issueDate);
        if (requested is { } r)
        {
            var month = PurchaseInvoice.MonthOf(r);
            if (month < issueMonth) return (month, "El período de imputación no puede ser anterior al mes de la factura.");
            return IsLocked(locked, month)
                ? (month, $"El período {month:MM/yyyy} está cerrado en Contabilidad: elegí un mes abierto.")
                : (month, null);
        }
        var open = issueMonth;
        while (IsLocked(locked, open)) open = open.AddMonths(1);
        return (open, null);
    }

    // Purchase Orders Handlers
    public async Task<Result<IReadOnlyList<PurchaseOrderDto>>> Handle(ListPurchaseOrdersQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var query = _dbContext.Set<PurchaseOrder>()
            .Include(o => o.Items)
            .Where(o => o.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            foreach (var token in SearchText.Parse(request.Search))
            {
                var text = token.Text;
                var digits = token.HasDigits ? token.Digits : null;
                query = query.Where(o => SearchText.Fold(o.OrderNumber).Contains(text)
                    || SearchText.Fold(o.SupplierName).Contains(text)
                    || (digits != null && o.SupplierDocument.Replace("-", "").Replace(" ", "").Contains(digits)));
            }
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            query = query.Where(o => o.Status == request.Status);
        }

        var list = await query.OrderByDescending(o => o.CreatedAtUtc).ToListAsync(cancellationToken);
        return Result<IReadOnlyList<PurchaseOrderDto>>.Success(list.Select(MapOrderToDto).ToList());
    }

    public async Task<Result<PurchaseOrderDto>> Handle(GetPurchaseOrderQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var order = await _dbContext.Set<PurchaseOrder>()
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == request.Id && o.TenantId == tenantId, cancellationToken);

        if (order == null)
            return Result<PurchaseOrderDto>.Failure(Error.NotFound("Purchases.Order.NotFound", $"Orden de compra {request.Id} no encontrada."));

        return Result<PurchaseOrderDto>.Success(MapOrderToDto(order));
    }

    public async Task<Result<PurchaseOrderDto>> Handle(CreatePurchaseOrderCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var orderNum = await _dbContext.NextNumberAsync(tenantId, DocumentKind.PurchaseOrder, cancellationToken);

        var order = PurchaseOrder.Create(
            tenantId,
            orderNum,
            request.SupplierId,
            request.SupplierName,
            request.SupplierDocument,
            request.ExpectedDeliveryDate,
            request.Currency,
            request.ExchangeRate,
            request.PaymentTerms,
            request.PaymentMethod,
            request.DeliveryAddress,
            request.Notes);

        foreach (var item in request.Items)
        {
            order.AddItem(
                item.ProductId,
                item.Code,
                item.Description,
                item.Quantity,
                item.UnitPrice,
                item.DiscountPercent,
                item.TaxRate);
        }

        _dbContext.Set<PurchaseOrder>().Add(order);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<PurchaseOrderDto>.Success(MapOrderToDto(order));
    }

    public async Task<Result<PurchaseOrderDto>> Handle(UpdatePurchaseOrderStatusCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var order = await _dbContext.Set<PurchaseOrder>()
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == request.Id && o.TenantId == tenantId, cancellationToken);

        if (order == null)
            return Result<PurchaseOrderDto>.Failure(Error.NotFound("Purchases.Order.NotFound", $"Orden de compra {request.Id} no encontrada."));

        if (!order.CanChangeStatus(request.Status))
            return Result<PurchaseOrderDto>.Failure(Error.Validation("Purchases.Order.InvalidTransition", $"No se puede pasar una orden de {order.Status} a {request.Status}."));

        // Con mercadería recibida la orden no se anula: lo que falta se cierra.
        if (request.Status == "Cancelled" && order.Items.Any(i => i.ReceivedQuantity > 0))
            return Result<PurchaseOrderDto>.Failure(Error.Validation("Purchases.Order.HasReceptions",
                "Esta orden ya tiene mercadería recibida: no se puede anular. Si no va a llegar más, cerrá el saldo; si la recepción está mal, anulá la recepción."));

        order.ChangeStatus(request.Status);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<PurchaseOrderDto>.Success(MapOrderToDto(order));
    }

    // Purchase Receptions Handlers
    public async Task<Result<IReadOnlyList<PurchaseReceptionDto>>> Handle(ListPurchaseReceptionsQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var query = _dbContext.Set<PurchaseReception>()
            .Include(r => r.Items)
            .Where(r => r.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            foreach (var token in SearchText.Parse(request.Search))
            {
                var text = token.Text;
                query = query.Where(r => SearchText.Fold(r.ReceptionNumber).Contains(text)
                    || SearchText.Fold(r.SupplierName).Contains(text)
                    || (r.SupplierRemitoNumber != null && SearchText.Fold(r.SupplierRemitoNumber).Contains(text)));
            }
        }

        var list = await query.OrderByDescending(r => r.CreatedAtUtc).ToListAsync(cancellationToken);
        var invoices = await PurchaseReceiving.InvoicesOfAsync(_dbContext, tenantId, list.Select(r => r.Id).ToList(), cancellationToken);
        return Result<IReadOnlyList<PurchaseReceptionDto>>.Success(list.Select(r => MapReceptionToDto(r, invoices[r.Id].ToList())).ToList());
    }

    public async Task<Result<PurchaseReceptionDto>> Handle(GetPurchaseReceptionQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var rec = await _dbContext.Set<PurchaseReception>()
            .Include(r => r.Items)
            .FirstOrDefaultAsync(r => r.Id == request.Id && r.TenantId == tenantId, cancellationToken);

        if (rec == null)
            return Result<PurchaseReceptionDto>.Failure(Error.NotFound("Purchases.Reception.NotFound", $"Recepción {request.Id} no encontrada."));

        return Result<PurchaseReceptionDto>.Success(await ReceptionDtoAsync(rec, cancellationToken));
    }

    public async Task<Result<PurchaseReceptionDto>> Handle(CreatePurchaseReceptionCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        if (!request.Items.Any() || request.Items.Any(x => x.Quantity <= 0))
            return Result<PurchaseReceptionDto>.Failure(Error.Validation("Purchases.Reception.InvalidQuantity", "La recepción debe contener cantidades mayores a cero."));

        // Resolver productos antes de grabar: sin producto no hay impacto de inventario.
        var unresolved = new List<string>();
        foreach (var it in request.Items)
        {
            Product? resolved = null;
            if (it.ProductId.HasValue && it.ProductId.Value != Guid.Empty)
            {
                resolved = await _dbContext.Products.AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == new ProductId(it.ProductId.Value) && p.TenantId == tenantId, cancellationToken);
            }
            else if (!string.IsNullOrWhiteSpace(it.Code))
            {
                var normCode = it.Code.Trim().ToLower();
                resolved = await _dbContext.Products.AsNoTracking()
                    .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Code.ToLower() == normCode, cancellationToken);
            }

            if (resolved == null)
            {
                unresolved.Add(string.IsNullOrWhiteSpace(it.Code) ? (string.IsNullOrWhiteSpace(it.Description) ? "(sin código)" : it.Description) : it.Code);
            }
        }

        if (unresolved.Count > 0)
        {
            return Result<PurchaseReceptionDto>.Failure(Error.Validation(
                "Purchases.Reception.ProductRequired",
                "Toda línea de recepción debe tener un producto del catálogo (código o productId). Sin producto no se genera inventario. Revisá: "
                + string.Join(", ", unresolved.Take(8))
                + (unresolved.Count > 8 ? "…" : "")));
        }

        // De a una por vez: dos recepciones juntas de la misma orden no se pisan.
        await StockLedger.LockAsync(_dbContext, tenantId, cancellationToken);

        PurchaseOrder? order = null;
        if (request.PurchaseOrderId.HasValue)
        {
            order = await _dbContext.Set<PurchaseOrder>()
                .Include(o => o.Items)
                .FirstOrDefaultAsync(x => x.Id == request.PurchaseOrderId.Value && x.TenantId == tenantId, cancellationToken);
            if (order == null) return Result<PurchaseReceptionDto>.Failure(Error.NotFound("Purchases.Order.NotFound", "La orden vinculada no existe."));
            if (order.Status is "Cancelled") return Result<PurchaseReceptionDto>.Failure(Error.Validation("Purchases.Reception.OrderNotReceivable", "La orden de compra vinculada se encuentra anulada."));
            if (order.SupplierId != request.SupplierId) return Result<PurchaseReceptionDto>.Failure(Error.Validation("Purchases.Reception.SupplierMismatch", "El proveedor de la recepción no coincide con la orden."));
        }

        PurchaseInvoice? invoice = null;
        if (request.PurchaseInvoiceId.HasValue)
        {
            invoice = await _dbContext.Set<PurchaseInvoice>()
                .Include(i => i.Items)
                .FirstOrDefaultAsync(x => x.Id == request.PurchaseInvoiceId.Value && x.TenantId == tenantId, cancellationToken);
            if (invoice == null) return Result<PurchaseReceptionDto>.Failure(Error.NotFound("Purchases.Invoice.NotFound", "La factura vinculada no existe."));
            if (invoice.Status == "Cancelled") return Result<PurchaseReceptionDto>.Failure(Error.Validation("Purchases.Reception.InvoiceCancelled", "La factura vinculada está anulada."));
            if (invoice.SupplierId != request.SupplierId) return Result<PurchaseReceptionDto>.Failure(Error.Validation("Purchases.Reception.SupplierMismatch", "El proveedor de la recepción no coincide con el de la factura."));
        }
        else if (order != null)
        {
            // La factura de la orden que todavía espera mercadería, si ya se cargó.
            var candidates = await _dbContext.Set<PurchaseInvoice>().Include(i => i.Items)
                .Where(i => i.TenantId == tenantId && i.PurchaseOrderId == order.Id && i.Status != "Cancelled")
                .OrderBy(i => i.CreatedAtUtc).ToListAsync(cancellationToken);
            var stock = await StockProductIdsAsync(candidates, cancellationToken);
            var arrived = await PurchaseReceiving.ReceptionsOfAsync(_dbContext, tenantId, candidates.Select(i => i.Id).ToList(), cancellationToken);
            invoice = candidates.FirstOrDefault(i => PurchaseReceiving.StatusOf(i, stock, arrived[i.Id].ToList()) is "Pending" or "Partial"
                && i.Items.Any(line => request.Items.Any(it => PurchaseReceiving.Same(line.ProductId, line.Code, it.ProductId, it.Code))));
        }

        var excess = await ExcessAsync(request, order, invoice, cancellationToken);
        if (excess.Count > 0 && !request.AllowExcess)
            return Result<PurchaseReceptionDto>.Failure(Error.Validation("Purchases.Reception.Excess", string.Join("\n", excess)));

        var recNum = await _dbContext.NextNumberAsync(tenantId, DocumentKind.Reception, cancellationToken);

        var reception = PurchaseReception.Create(
            tenantId,
            recNum,
            request.PurchaseOrderId,
            request.SupplierId,
            request.SupplierName,
            request.SupplierRemitoNumber,
            request.ReceptionDate,
            request.WarehouseLocation,
            request.ReceivedBy,
            request.Notes);

        foreach (var it in request.Items)
        {
            reception.AddItem(
                it.ProductId,
                it.Code,
                it.Description,
                it.Quantity,
                it.UnitMeasure,
                it.SerialNumber,
                it.PurchaseOrderItemId);
        }

        _dbContext.Set<PurchaseReception>().Add(reception);

        if (order != null)
        {
            foreach (var item in request.Items)
                PurchaseReceiving.Receive(order, item.PurchaseOrderItemId, item.ProductId, item.Code, item.Quantity);
            PurchaseReceiving.RefreshStatus(order, await PurchaseReceiving.WithoutStockAsync(_dbContext, tenantId, order.Items.Select(i => i.ProductId), cancellationToken));
        }

        if (invoice != null) AddReceptionLink(invoice, reception.Id);

        // Buscar depósito destino según ubicación indicada o principal
        var warehouse = await _dbContext.Warehouses.FirstOrDefaultAsync(w => w.TenantId == tenantId && (w.Name == request.WarehouseLocation || w.Code == request.WarehouseLocation), cancellationToken)
            ?? await StockLedger.MainWarehouseAsync(_dbContext, tenantId, cancellationToken);

        // Incrementar stock físico en inventario con costeo exacto
        foreach (var item in request.Items)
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

            // Un servicio o gasto (producto que no lleva stock) no suma existencias ni genera movimiento.
            if (product is { TrackStock: false }) continue;

            if (prodId.HasValue && prodId.Value != Guid.Empty)
            {
                var (costArs, costUsd) = UnitCost(invoice, order, item with { ProductId = prodId });

                await StockLedger.MoveAsync(_dbContext, tenantId, new StockChange(prodId.Value, "PurchaseReception", item.Quantity, warehouse?.Id, warehouse?.Name,
                    reception.Id, "PurchaseReception", reception.ReceptionNumber, request.ReceivedBy,
                    string.IsNullOrWhiteSpace(request.SupplierRemitoNumber)
                        ? $"Recepción directa #{reception.ReceptionNumber} ({request.SupplierName})"
                        : $"Remito Proveedor #{request.SupplierRemitoNumber} ({request.SupplierName})",
                    item.SerialNumber, UnitCostArs: costArs, UnitCostUsd: costUsd), cancellationToken);
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<PurchaseReceptionDto>.Success(await ReceptionDtoAsync(reception, cancellationToken));
    }

    public async Task<Result<PurchaseReceptionDto>> Handle(CancelPurchaseReceptionCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        await StockLedger.LockAsync(_dbContext, tenantId, cancellationToken);
        var reception = await _dbContext.Set<PurchaseReception>()
            .Include(r => r.Items)
            .FirstOrDefaultAsync(r => r.Id == request.Id && r.TenantId == tenantId, cancellationToken);
        if (reception == null)
            return Result<PurchaseReceptionDto>.Failure(Error.NotFound("Purchases.Reception.NotFound", $"Recepción {request.Id} no encontrada."));
        if (string.Equals(reception.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
            return Result<PurchaseReceptionDto>.Failure(Error.Validation("Purchases.Reception.AlreadyCancelled", "La recepción ya está anulada."));

        if (!request.EvenIfInvoiced)
        {
            var invoices = (await PurchaseReceiving.InvoicesOfAsync(_dbContext, tenantId, [reception.Id], cancellationToken))[reception.Id].ToList();
            if (invoices.Count > 0)
                return Result<PurchaseReceptionDto>.Failure(Error.Validation("Purchases.Reception.Invoiced",
                    $"La recepción {reception.ReceptionNumber} está en la factura {string.Join(", ", invoices.Select(i => i.Number))}. Desvinculala de la factura primero, y después anulala."));
        }

        // Revertir stock generado por esta recepción
        var movements = await _dbContext.StockMovements
            .Where(m => m.TenantId == tenantId
                && m.ReferenceId == reception.Id
                && m.MovementType == "PurchaseReception")
            .ToListAsync(cancellationToken);

        foreach (var mov in movements)
        {
            await StockLedger.MoveAsync(_dbContext, tenantId, new StockChange(mov.ProductId, "PurchaseReceptionVoid", -Math.Abs(mov.Quantity), mov.WarehouseId, mov.WarehouseName,
                reception.Id, "PurchaseReception", reception.ReceptionNumber, "Sistema", $"Anulación recepción #{reception.ReceptionNumber}",
                mov.SerialNumbers, mov.LotNumber, mov.UnitCostArs, mov.UnitCostUsd), cancellationToken);
        }

        // Si estaba vinculada a OC, restar cantidades recibidas
        if (reception.PurchaseOrderId.HasValue)
        {
            var order = await _dbContext.Set<PurchaseOrder>()
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.Id == reception.PurchaseOrderId.Value && o.TenantId == tenantId, cancellationToken);
            if (order != null)
            {
                foreach (var item in reception.Items)
                    PurchaseReceiving.Release(order, item.PurchaseOrderItemId, item.ProductId, item.Code, item.Quantity);
                PurchaseReceiving.RefreshStatus(order, await PurchaseReceiving.WithoutStockAsync(_dbContext, tenantId, order.Items.Select(i => i.ProductId), cancellationToken));
            }
        }

        reception.Cancel(request.Reason);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<PurchaseReceptionDto>.Success(await ReceptionDtoAsync(reception, cancellationToken));
    }

    // Purchase Invoices Handlers
    public async Task<Result<IReadOnlyList<PurchaseInvoiceDto>>> Handle(ListPurchaseInvoicesQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var query = _dbContext.Set<PurchaseInvoice>()
            .Include(i => i.Items)
            .Where(i => i.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            foreach (var token in SearchText.Parse(request.Search))
            {
                var text = token.Text;
                var digits = token.HasDigits ? token.Digits : null;
                query = query.Where(i => SearchText.Fold(i.FormattedNumber).Contains(text)
                    || SearchText.Fold(i.SupplierName).Contains(text)
                    || (digits != null && (i.SupplierDocument.Replace("-", "").Replace(" ", "").Contains(digits) || i.FormattedNumber.Replace("-", "").Replace(" ", "").Contains(digits))));
            }
        }

        if (!string.IsNullOrWhiteSpace(request.Status) && !string.Equals(request.Status, "all", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(i => i.Status == request.Status);
        }
        else
        {
            // Una anulada no se debe, no se paga ni se recibe: ninguna pantalla la ve salvo que la pida.
            query = query.Where(i => i.Status != "Cancelled");
        }

        var list = await query.OrderByDescending(i => i.CreatedAtUtc).ToListAsync(cancellationToken);

        var stockProducts = await StockProductIdsAsync(list, cancellationToken);
        var receptions = await PurchaseReceiving.ReceptionsOfAsync(_dbContext, tenantId, list.Select(i => i.Id).ToList(), cancellationToken);
        return Result<IReadOnlyList<PurchaseInvoiceDto>>.Success(list.Select(i => MapInvoiceToDto(i, stockProducts, receptions[i.Id].ToList())).ToList());
    }

    public async Task<Result<PurchaseInvoiceDto>> Handle(GetPurchaseInvoiceQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var inv = await _dbContext.Set<PurchaseInvoice>()
            .Include(i => i.Items)
            .FirstOrDefaultAsync(i => i.Id == request.Id && i.TenantId == tenantId, cancellationToken);

        if (inv == null)
            return Result<PurchaseInvoiceDto>.Failure(Error.NotFound("Purchases.Invoice.NotFound", $"Factura {request.Id} no encontrada."));

        return Result<PurchaseInvoiceDto>.Success(await InvoiceDtoAsync(inv, cancellationToken));
    }

    public async Task<Result<PurchaseInvoiceDto>> Handle(CreatePurchaseInvoiceCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        if (!request.Items.Any() || request.Items.Any(x => x.Quantity <= 0 || x.UnitPrice < 0))
            return Result<PurchaseInvoiceDto>.Failure(Error.Validation("Purchases.Invoice.InvalidLines", "La factura debe contener líneas válidas."));
        if (request.InvoiceType == PurchaseInvoice.NonFiscalType)
        {
            // Compra sin factura: sin IVA, sin percepciones ni CAE. Sin número, toma el siguiente interno.
            var number = request.InvoiceNumber;
            if (number < 1)
            {
                await _dbContext.LockNumberingAsync(tenantId, "purchase:X", cancellationToken);
                number = (await _dbContext.Set<PurchaseInvoice>()
                    .Where(x => x.TenantId == tenantId && x.InvoiceType == PurchaseInvoice.NonFiscalType)
                    .MaxAsync(x => (long?)x.InvoiceNumber, cancellationToken) ?? 0) + 1;
            }
            request = request with
            {
                PointOfSale = Math.Max(request.PointOfSale, 0), InvoiceNumber = number,
                IibbPerception = 0, IvaPerception = 0, OtherTaxes = 0, InternalTaxes = 0, GananciasPerception = 0, MunicipalTaxes = 0, Cae = null, CaeDueDate = null,
                Items = request.Items.Select(i => i with { VatRate = 0 }).ToList()
            };
        }
        // Una factura anulada (por ejemplo, cargada con un error) no impide volver a cargarla bien.
        var duplicate = await _dbContext.Set<PurchaseInvoice>().AnyAsync(x => x.TenantId == tenantId && x.SupplierId == request.SupplierId && x.PointOfSale == request.PointOfSale && x.InvoiceNumber == request.InvoiceNumber && x.InvoiceType == request.InvoiceType && x.Status != "Cancelled", cancellationToken);
        if (duplicate) return Result<PurchaseInvoiceDto>.Failure(Error.Validation("Purchases.Invoice.Duplicate", "Ya existe una factura con el mismo tipo, punto de venta y número para este proveedor."));

        var purchaseOrderId = request.PurchaseOrderId;
        var receptionIds = (request.PurchaseReceptionIds ?? []).ToList();
        if (request.PurchaseReceptionId is { } single && !receptionIds.Contains(single)) receptionIds.Add(single);
        receptionIds = receptionIds.Distinct().ToList();
        if (receptionIds.Count > 0 || purchaseOrderId.HasValue) await StockLedger.LockAsync(_dbContext, tenantId, cancellationToken);

        if (receptionIds.Count > 0)
        {
            if (await ReceptionsToLinkAsync(receptionIds, request.SupplierId, cancellationToken) is { IsFailure: true } invalid)
                return Result<PurchaseInvoiceDto>.Failure(invalid.Error);
            // Heredar OC de la recepción si la factura no trae una
            purchaseOrderId ??= (await _dbContext.Set<PurchaseReception>().AsNoTracking()
                .Where(r => r.TenantId == tenantId && receptionIds.Contains(r.Id) && r.PurchaseOrderId != null)
                .Select(r => r.PurchaseOrderId).Distinct().ToListAsync(cancellationToken)) is [var only] ? only : null;
        }

        if (purchaseOrderId.HasValue)
        {
            var order = await _dbContext.Set<PurchaseOrder>().FirstOrDefaultAsync(x => x.Id == purchaseOrderId.Value && x.TenantId == tenantId, cancellationToken);
            if (order == null) return Result<PurchaseInvoiceDto>.Failure(Error.NotFound("Purchases.Order.NotFound", "La orden vinculada no existe."));
            if (order.SupplierId != request.SupplierId) return Result<PurchaseInvoiceDto>.Failure(Error.Validation("Purchases.Invoice.SupplierMismatch", "El proveedor de la factura no coincide con la orden."));

            if (receptionIds.Count == 0 && request.PurchaseReceptionIds is null)
            {
                var arrived = await _dbContext.Set<PurchaseReception>().AsNoTracking()
                    .Where(r => r.PurchaseOrderId == purchaseOrderId.Value && r.TenantId == tenantId && r.Status != "Cancelled")
                    .OrderBy(r => r.CreatedAtUtc).Select(r => r.Id).ToListAsync(cancellationToken);
                var invoiced = await PurchaseReceiving.InvoicesOfAsync(_dbContext, tenantId, arrived, cancellationToken);
                receptionIds = arrived.Where(id => !invoiced.Contains(id)).ToList();
            }
        }

        // Jurisdicción del Libro IVA Compras: la provincia fiscal del proveedor en el directorio, al momento de la carga.
        var supplierProvince = string.IsNullOrWhiteSpace(request.SupplierProvince)
            ? (await _dbContext.Database.SqlQueryRaw<string>(
                    @"SELECT fiscal_province AS ""Value"" FROM crm.customers WHERE ""Id"" = {0} AND ""TenantId"" = {1}",
                    request.SupplierId, tenantId.Value)
                .ToListAsync(cancellationToken)).FirstOrDefault()
            : request.SupplierProvince;

        var invoice = PurchaseInvoice.Create(
            tenantId,
            request.InvoiceType,
            request.PointOfSale,
            request.InvoiceNumber,
            purchaseOrderId,
            null,
            request.SupplierId,
            request.SupplierName,
            request.SupplierDocument,
            request.SupplierTaxCondition,
            request.IssueDate,
            request.DueDate,
            request.Currency,
            request.ExchangeRate,
            request.IibbPerception,
            request.IvaPerception,
            request.OtherTaxes,
            request.Cae,
            request.CaeDueDate,
            request.Notes,
            supplierProvince,
            request.InternalTaxes,
            request.GananciasPerception,
            request.MunicipalTaxes);

        var (period, imputationError) = ResolveImputation(invoice.IssueDate, request.ImputationPeriod, await _accounting.LockedMonthsAsync(cancellationToken));
        if ((imputationError ?? invoice.ImputeTo(period)) is { } imputationFailure)
            return Result<PurchaseInvoiceDto>.Failure(Error.Validation("Purchases.Invoice.ImputationPeriod", imputationFailure));

        foreach (var it in request.Items)
        {
            invoice.AddItem(
                it.ProductId,
                it.Code,
                it.Description,
                it.Quantity,
                it.UnitPrice,
                it.VatRate,
                it.ExpenseCategoryId);
        }

        _dbContext.Set<PurchaseInvoice>().Add(invoice);
        foreach (var id in receptionIds) AddReceptionLink(invoice, id);

        // Si viene vinculada a un voucher importado de ARCA, marcarlo como registrado
        if (request.ArcaVoucherId.HasValue)
        {
            var voucher = await _dbContext.Set<PurchaseArcaVoucher>()
                .FirstOrDefaultAsync(v => v.Id == request.ArcaVoucherId.Value && v.TenantId == tenantId, cancellationToken);

            voucher?.LinkPurchase(invoice.Id);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<PurchaseInvoiceDto>.Success(await InvoiceDtoAsync(invoice, cancellationToken));
    }

    public async Task<Result<PurchaseInvoiceDto>> Handle(CancelPurchaseInvoiceCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var inv = await _dbContext.Set<PurchaseInvoice>()
            .Include(i => i.Items)
            .FirstOrDefaultAsync(i => i.Id == request.Id && i.TenantId == tenantId, cancellationToken);
        if (inv == null)
            return Result<PurchaseInvoiceDto>.Failure(Error.NotFound("Purchases.Invoice.NotFound", $"Factura {request.Id} no encontrada."));
        if (string.Equals(inv.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
            return Result<PurchaseInvoiceDto>.Failure(Error.Validation("Purchases.Invoice.AlreadyCancelled", "La factura ya está anulada."));
        if (string.IsNullOrWhiteSpace(request.Reason))
            return Result<PurchaseInvoiceDto>.Failure(Error.Validation("Purchases.Invoice.CancellationReason", "Escribí el motivo de la anulación: queda registrado junto con quién la anuló."));

        // La orden de pago manda: una factura pagada no se anula sola. Se anula primero la orden, o las dos juntas.
        var orders = _payments is null ? [] : await _payments.ActiveOrdersAsync(tenantId.Value, inv.Id, cancellationToken);
        if (orders.Count > 0)
        {
            var numbers = string.Join(", ", orders.Select(o => o.Number));
            if (!request.VoidPaymentOrders)
                return Result<PurchaseInvoiceDto>.Failure(Error.Conflict("Purchases.Invoice.Conflict.PaymentOrders",
                    $"La factura está en la orden de pago {numbers}: anulá primero la orden, o confirmá anularla junto con la factura."));
            var reason = $"Anulación de la factura {inv.FormattedNumber}: {request.Reason.Trim()}";
            if (await _payments!.VoidOrdersAsync(tenantId.Value, orders.Select(o => o.Id).ToList(), reason, cancellationToken) is { } failure)
                return Result<PurchaseInvoiceDto>.Failure(Error.Conflict("Purchases.Invoice.Conflict.PaymentOrders", failure));
        }

        inv.Cancel(request.Reason, request.CancelledBy);
        // Si vino de Mis Comprobantes ARCA, el comprobante vuelve a quedar pendiente de cargar.
        foreach (var voucher in await _dbContext.Set<PurchaseArcaVoucher>()
                     .Where(v => v.TenantId == tenantId && v.PurchaseInvoiceId == inv.Id).ToListAsync(cancellationToken))
            voucher.ReturnToPending();
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<PurchaseInvoiceDto>.Success(await InvoiceDtoAsync(inv, cancellationToken));
    }

    public async Task<Result<PurchaseInvoiceDto>> Handle(LinkPurchaseInvoiceReceptionCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var inv = await _dbContext.Set<PurchaseInvoice>()
            .Include(i => i.Items)
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId && i.TenantId == tenantId, cancellationToken);
        if (inv == null)
            return Result<PurchaseInvoiceDto>.Failure(Error.NotFound("Purchases.Invoice.NotFound", $"Factura {request.InvoiceId} no encontrada."));
        if (string.Equals(inv.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
            return Result<PurchaseInvoiceDto>.Failure(Error.Validation("Purchases.Invoice.Cancelled", "No se puede vincular una factura anulada."));
        await StockLedger.LockAsync(_dbContext, tenantId, cancellationToken);
        if (await ReceptionsToLinkAsync([request.ReceptionId], inv.SupplierId, cancellationToken) is { IsFailure: true } invalid)
            return Result<PurchaseInvoiceDto>.Failure(invalid.Error);

        AddReceptionLink(inv, request.ReceptionId);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<PurchaseInvoiceDto>.Success(await InvoiceDtoAsync(inv, cancellationToken));
    }

    public async Task<Result<PurchaseReceptionDto>> Handle(UnlinkPurchaseReceptionCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        await StockLedger.LockAsync(_dbContext, tenantId, cancellationToken);
        var reception = await _dbContext.Set<PurchaseReception>().Include(r => r.Items)
            .FirstOrDefaultAsync(r => r.Id == request.ReceptionId && r.TenantId == tenantId, cancellationToken);
        if (reception == null)
            return Result<PurchaseReceptionDto>.Failure(Error.NotFound("Purchases.Reception.NotFound", "La recepción no existe."));
        var active = (await PurchaseReceiving.InvoicesOfAsync(_dbContext, tenantId, [reception.Id], cancellationToken))[reception.Id].Select(i => i.Id).ToList();
        if (active.Count == 0)
            return Result<PurchaseReceptionDto>.Failure(Error.Validation("Purchases.Reception.NotInvoiced", "Esta recepción no está en ninguna factura."));

        _dbContext.RemoveRange(await _dbContext.Set<PurchaseInvoiceReception>()
            .Where(l => l.TenantId == tenantId && l.ReceptionId == reception.Id && active.Contains(l.PurchaseInvoiceId)).ToListAsync(cancellationToken));
        var others = (await _dbContext.Set<PurchaseInvoiceReception>().AsNoTracking()
                .Where(l => l.TenantId == tenantId && l.ReceptionId != reception.Id && active.Contains(l.PurchaseInvoiceId))
                .OrderBy(l => l.CreatedAtUtc).ToListAsync(cancellationToken))
            .ToLookup(l => l.PurchaseInvoiceId, l => (Guid?)l.ReceptionId);
        foreach (var inv in await _dbContext.Set<PurchaseInvoice>().Where(i => i.TenantId == tenantId && active.Contains(i.Id)).ToListAsync(cancellationToken))
            inv.LinkReception(others[inv.Id].FirstOrDefault());
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<PurchaseReceptionDto>.Success(await ReceptionDtoAsync(reception, cancellationToken));
    }

    public async Task<Result<PurchaseInvoiceDto>> Handle(ClosePurchaseInvoiceReceptionCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var inv = await _dbContext.Set<PurchaseInvoice>().Include(i => i.Items)
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId && i.TenantId == tenantId, cancellationToken);
        if (inv == null) return Result<PurchaseInvoiceDto>.Failure(Error.NotFound("Purchases.Invoice.NotFound", "La factura no existe."));
        if (inv.Status == "Cancelled") return Result<PurchaseInvoiceDto>.Failure(Error.Validation("Purchases.Invoice.Cancelled", "La factura está anulada."));
        if (request.Closed && string.IsNullOrWhiteSpace(request.Reason))
            return Result<PurchaseInvoiceDto>.Failure(Error.Validation("Purchases.Invoice.CloseReason", "Escribí por qué no se espera más mercadería."));
        if (inv.ReceptionClosed != request.Closed)
        {
            inv.CloseReception(request.Closed, request.Reason, request.By);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        return Result<PurchaseInvoiceDto>.Success(await InvoiceDtoAsync(inv, cancellationToken));
    }

    private void AddReceptionLink(PurchaseInvoice invoice, Guid receptionId)
    {
        _dbContext.Set<PurchaseInvoiceReception>().Add(new PurchaseInvoiceReception(invoice.TenantId, invoice.Id, receptionId));
        if (invoice.PurchaseReceptionId is null) invoice.LinkReception(receptionId);
    }

    /// <summary>Vigentes, del mismo proveedor y sin otra factura.</summary>
    private async Task<Result<bool>> ReceptionsToLinkAsync(IReadOnlyCollection<Guid> ids, Guid supplierId, CancellationToken ct)
    {
        var tenantId = _tenantContext.TenantId;
        var receptions = await _dbContext.Set<PurchaseReception>().AsNoTracking().Where(r => r.TenantId == tenantId && ids.Contains(r.Id)).ToListAsync(ct);
        if (receptions.Count != ids.Count)
            return Result<bool>.Failure(Error.NotFound("Purchases.Reception.NotFound", "La recepción a vincular no existe."));
        if (receptions.Any(r => string.Equals(r.Status, "Cancelled", StringComparison.OrdinalIgnoreCase)))
            return Result<bool>.Failure(Error.Validation("Purchases.Invoice.ReceptionCancelled", "No se puede vincular una recepción anulada."));
        if (receptions.Any(r => r.SupplierId != supplierId))
            return Result<bool>.Failure(Error.Validation("Purchases.Invoice.ReceptionSupplierMismatch", "El proveedor de la factura no coincide con el de la recepción."));
        var invoiced = await PurchaseReceiving.InvoicesOfAsync(_dbContext, tenantId, ids, ct);
        if (receptions.FirstOrDefault(r => invoiced.Contains(r.Id)) is { } taken)
            return Result<bool>.Failure(Error.Validation("Purchases.Invoice.ReceptionAlreadyLinked",
                $"La recepción {taken.ReceptionNumber} ya está vinculada a la factura {invoiced[taken.Id].First().Number}."));
        return Result<bool>.Success(true);
    }

    /// <summary>Lo que entraría de más, contra lo que falta de la orden y de la factura.</summary>
    private async Task<List<string>> ExcessAsync(CreatePurchaseReceptionCommand request, PurchaseOrder? order, PurchaseInvoice? invoice, CancellationToken ct)
    {
        var arriving = request.Items.GroupBy(i => i.ProductId is { } p && p != Guid.Empty ? p.ToString() : i.Code.Trim().ToLowerInvariant())
            .Select(g => (Item: g.First(), Quantity: g.Sum(i => i.Quantity))).ToList();
        var result = new List<string>();
        var culture = System.Globalization.CultureInfo.GetCultureInfo("es-AR");
        void Compare(string document, bool hasFreeLines, IReadOnlyList<(Guid? Id, Guid? ProductId, string Code, decimal Quantity, decimal Received)> lines)
        {
            foreach (var (item, quantity) in arriving)
            {
                var own = lines.Where(l => (item.PurchaseOrderItemId is { } id && l.Id == id) || PurchaseReceiving.Same(l.ProductId, l.Code, item.ProductId, item.Code)).ToList();
                if (own.Count == 0)
                {
                    if (!hasFreeLines) result.Add($"{item.Code}: no está en {document}.");
                    continue;
                }
                decimal asked = own.Sum(l => l.Quantity), already = own.Sum(l => l.Received), over = quantity - Math.Max(0, asked - already);
                if (over <= 0) continue;
                result.Add(string.Create(culture, $"{item.Code}: {document} tiene {asked:0.###}, ya se recibieron {already:0.###} y estás cargando {quantity:0.###} ({over:0.###} de más)."));
            }
        }
        if (order is not null)
            Compare($"la orden {order.OrderNumber}", order.Items.Any(i => i.ProductId is null),
                order.Items.Select(i => ((Guid?)i.Id, i.ProductId, i.Code, i.Quantity, i.ReceivedQuantity)).ToList());
        else if (invoice is not null)
        {
            var received = PurchaseReceiving.ReceivedByLine(invoice,
                (await PurchaseReceiving.ReceptionsOfAsync(_dbContext, invoice.TenantId, [invoice.Id], ct))[invoice.Id]);
            Compare($"la factura {invoice.FormattedNumber}", invoice.Items.Any(i => i.ProductId is null),
                invoice.Items.Select(i => ((Guid?)null, i.ProductId, i.Code, i.Quantity, received[i.Id])).ToList());
        }
        return result;
    }

    /// <summary>El costo de lo que entra: el de la factura o, si todavía no llegó, el de la orden.</summary>
    private static (decimal? Ars, decimal? Usd) UnitCost(PurchaseInvoice? invoice, PurchaseOrder? order, PurchaseReceptionItemWrite item)
    {
        if (invoice?.Items.FirstOrDefault(i => PurchaseReceiving.Same(i.ProductId, i.Code, item.ProductId, item.Code)) is { UnitPrice: > 0 } billed)
            return Convert(billed.UnitPrice, invoice.Currency, invoice.ExchangeRate);
        if (order?.Items.FirstOrDefault(i => i.Id == item.PurchaseOrderItemId || PurchaseReceiving.Same(i.ProductId, i.Code, item.ProductId, item.Code)) is { UnitPrice: > 0 } ordered)
            return Convert(ordered.UnitPrice * (1 - ordered.DiscountPercent / 100m), order.Currency, order.ExchangeRate);
        return (null, null);

        static (decimal?, decimal?) Convert(decimal price, string currency, decimal rate) =>
            currency is "ARS" or "" ? (price, null) : (price * (rate > 0 ? rate : 1), currency == "USD" ? price : null);
    }

    // ARCA Mis Comprobantes Handlers
    public async Task<Result<IReadOnlyList<PurchaseArcaVoucherDto>>> Handle(ListArcaVouchersQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var query = _dbContext.Set<PurchaseArcaVoucher>()
            .Where(v => v.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(request.Status) && request.Status != "All")
        {
            query = query.Where(v => v.Status == request.Status);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            foreach (var token in SearchText.Parse(request.Search))
            {
                var text = token.Text;
                var digits = token.HasDigits ? token.Digits : null;
                query = query.Where(v => SearchText.Fold(v.IssuerName).Contains(text)
                    || SearchText.Fold(v.FormattedNumber).Contains(text)
                    || (digits != null && (v.IssuerCuit.Replace("-", "").Replace(" ", "").Contains(digits) || v.FormattedNumber.Replace("-", "").Replace(" ", "").Contains(digits))));
            }
        }

        var list = await query.OrderByDescending(v => v.IssueDate).ThenByDescending(v => v.CreatedAtUtc).ToListAsync(cancellationToken);
        return Result<IReadOnlyList<PurchaseArcaVoucherDto>>.Success(list.Select(MapVoucherToDto).ToList());
    }

    public async Task<Result<bool>> Handle(IgnoreArcaVoucherCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var voucher = await _dbContext.Set<PurchaseArcaVoucher>()
            .FirstOrDefaultAsync(v => v.Id == request.Id && v.TenantId == tenantId, cancellationToken);

        if (voucher == null)
            return Result<bool>.Failure(Error.NotFound("Purchases.Arca.NotFound", $"Comprobante {request.Id} no encontrado."));

        voucher.Ignore();
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<bool>.Success(true);
    }

    public async Task<Result<ImportArcaCsvResult>> Handle(ImportArcaCsvCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        if (string.IsNullOrWhiteSpace(request.CsvContent))
            return Result<ImportArcaCsvResult>.Failure(Error.Validation("Purchases.Arca.Empty", "El archivo CSV está vacío."));

        var lines = request.CsvContent.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2)
            return Result<ImportArcaCsvResult>.Failure(Error.Validation("Purchases.Arca.Invalid", "El archivo CSV no contiene filas de datos."));

        char delimiter = lines[0].Contains(';') ? ';' : ',';
        var headers = lines[0].Split(delimiter).Select(h => h.Trim().Trim('"').ToLowerInvariant()).ToList();

        // Exact & Priority Column Detection for ARCA "Mis Comprobantes Emitidos / Recibidos"
        int idxDate = FindHeader(headers, "fecha de emisión", "fecha de emision", "fecha emision", "fecha");
        int idxType = FindHeader(headers, "tipo de comprobante", "tipo comprobante", "tipo de cbte", "tipo cbte", "tipo");
        int idxPtoVta = FindHeader(headers, "punto de venta", "pto vta", "pto. vta.", "pv");
        int idxNum = FindHeader(headers, "número desde", "numero desde", "nro desde", "nro. desde", "numero", "número", "nro");
        int idxCae = FindHeader(headers, "cód. autorización", "cod. autorizacion", "cod autorizacion", "autorizacion", "autorización", "cae");
        int idxCuit = FindHeader(headers, "nro. doc. emisor", "nro doc emisor", "nro. doc emisor", "doc. emisor", "cuit emisor", "cuit");
        int idxName = FindHeader(headers, "denominación emisor", "denominacion emisor", "denominación", "denominacion", "razón social", "razon social", "nombre emisor", "emisor");
        int idxNet = FindHeader(headers, "imp. neto gravado total", "neto gravado total", "imp neto gravado total", "neto total", "imp. neto gravado", "neto gravado", "neto");
        int idxExempt = FindHeader(headers, "imp. op. exentas", "op. exentas", "exentas", "imp exentas", "exento");
        int idxVat = FindHeader(headers, "total iva", "iva total", "imp. iva", "imp iva", "iva");
        int idxOther = FindHeader(headers, "otros tributos", "tributos", "percepciones");
        int idxTotal = FindHeader(headers, "imp. total", "importe total", "total");
        int idxCurr = FindHeader(headers, "moneda");
        int idxRate = FindHeader(headers, "tipo cambio", "tipo de cambio", "cotizacion", "cambio");

        var batchId = $"ARCA-{DateTime.UtcNow:yyyyMMddHHmmss}";
        int imported = 0;
        int updated = 0;
        int skipped = 0;
        int linked = 0;
        int brokenCae = 0, repairedCae = 0, badDates = 0;

        for (int i = 1; i < lines.Length; i++)
        {
            var rawLine = lines[i].Trim();
            if (string.IsNullOrWhiteSpace(rawLine)) continue;

            var cols = ParseCsvLine(rawLine, delimiter);
            if (cols.Count <= Math.Max(idxDate, Math.Max(idxCuit, idxNum)))
            {
                skipped++;
                continue;
            }

            string dateStr = GetCol(cols, idxDate);
            string cuit = Regex.Replace(GetCol(cols, idxCuit), @"\D", "");
            string name = GetCol(cols, idxName);
            string typeRaw = GetCol(cols, idxType);
            string cae = GetCol(cols, idxCae).Trim();
            // Excel convierte el CAE (14 dígitos) a notación científica ("8,64854E+13") y pierde los últimos dígitos:
            // ese texto no sirve para constatar, así que no se guarda.
            if (cae.Length > 0 && !PurchaseInvoice.IsValidCae(cae))
            {
                cae = "";
                brokenCae++;
            }

            if (string.IsNullOrWhiteSpace(cuit) || cuit.Length < 10)
            {
                skipped++;
                continue;
            }

            int ptoVta = int.TryParse(GetCol(cols, idxPtoVta), out var pv) ? pv : 1;
            long num = long.TryParse(GetCol(cols, idxNum), out var n) ? n : 0;
            decimal net = ParseDecimal(GetCol(cols, idxNet));
            decimal exempt = ParseDecimal(GetCol(cols, idxExempt));
            decimal vat = ParseDecimal(GetCol(cols, idxVat));
            decimal other = ParseDecimal(GetCol(cols, idxOther));
            decimal total = ParseDecimal(GetCol(cols, idxTotal));
            if (total == 0 && (net > 0 || vat > 0)) total = net + exempt + vat + other;
            var vatBreakdown = ArcaVatLines.FromCsv(headers, idx => ParseDecimal(GetCol(cols, idx)), exempt);

            string curr = GetCol(cols, idxCurr);
            if (string.IsNullOrWhiteSpace(curr) || curr.Contains("PES") || curr.Contains("$")) curr = "ARS";
            else if (curr.Contains("DOL") || curr.Contains("USD")) curr = "USD";

            decimal rate = ParseDecimal(GetCol(cols, idxRate));
            if (rate <= 0) rate = 1;

            // Sin una fecha que se entienda no se carga: con otra iría al mes equivocado del libro de IVA.
            if (!DateTime.TryParseExact(dateStr.Trim(), new[] { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "dd-MM-yyyy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDt))
            {
                badDates++;
                continue;
            }
            var issueDate = DateTime.SpecifyKind(parsedDt, DateTimeKind.Utc);

            var (typeDisplayName, typeCode, letter) = ResolveVoucherTypeInfo(typeRaw);

            // Verificar si ya existe en purchase_arca_vouchers
            var existing = await _dbContext.Set<PurchaseArcaVoucher>()
                .FirstOrDefaultAsync(v => v.TenantId == tenantId && v.IssuerCuit == cuit && v.PointOfSale == ptoVta && v.VoucherNumber == num, cancellationToken);

            // La factura de compra de este comprobante (mismo CUIT, punto de venta y número), se haya cargado como se haya
            // cargado: a mano, desde una planilla o desde ARCA. El CUIT puede estar guardado con guiones.
            var matchedInv = await _dbContext.Set<PurchaseInvoice>()
                .FirstOrDefaultAsync(inv => inv.TenantId == tenantId && inv.PointOfSale == ptoVta && inv.InvoiceNumber == num && inv.Status != "Cancelled"
                    && inv.SupplierDocument.Replace("-", "").Replace(" ", "").Replace(".", "") == cuit, cancellationToken);

            // Un CAE válido de ARCA repara el dañado ("8,64854E+13") o vacío del comprobante y de su factura.
            if (cae.Length > 0)
            {
                var repaired = false;
                if (matchedInv != null && !PurchaseInvoice.IsValidCae(matchedInv.Cae)) { matchedInv.RepairCae(cae); repaired = true; }
                if (existing != null && !PurchaseInvoice.IsValidCae(existing.Cae)) { existing.RepairCae(cae); repaired = true; }
                if (repaired) repairedCae++;
            }

            if (existing != null)
            {
                // Si el comprobante existente tenía la razón social dañada o importes en 0, actualizarlo
                var changed = false;
                if (existing.IssuerName == "80" || string.IsNullOrWhiteSpace(existing.IssuerName) || (existing.NetAmount == 0 && net > 0))
                {
                    existing.UpdateImportedData(name, typeDisplayName, typeCode, letter, curr, rate, net, exempt, vat, other, total);
                    changed = true;
                }
                // Los importados antes de guardar el IVA por alícuota lo toman al volver a subir el archivo.
                if (existing.VatBreakdown is null && vatBreakdown is not null)
                {
                    existing.SetVatBreakdown(vatBreakdown);
                    changed = true;
                }
                if (changed) updated++;
                else skipped++;
                continue;
            }

            var voucher = PurchaseArcaVoucher.Create(
                tenantId,
                issueDate,
                typeDisplayName,
                typeCode,
                letter,
                ptoVta,
                num,
                cae,
                "80",
                cuit,
                name,
                curr,
                rate,
                net,
                exempt,
                vat,
                other,
                total,
                null,
                batchId);
            voucher.SetVatBreakdown(vatBreakdown);

            if (matchedInv != null)
            {
                voucher.LinkPurchase(matchedInv.Id);
                linked++;
            }
            else
            {
                imported++;
            }

            _dbContext.Set<PurchaseArcaVoucher>().Add(voucher);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<ImportArcaCsvResult>.Success(new ImportArcaCsvResult(
            batchId,
            imported + updated + skipped + badDates + linked,
            imported + updated,
            skipped + badDates,
            linked,
            $"Importación ARCA procesada con éxito: {imported} comprobantes nuevos, {updated} actualizados con datos oficiales, {linked} conciliados con facturas existentes, {skipped} omitidos/duplicados."
            + (repairedCae > 0 ? $" Se repararon {repairedCae} CAE dañados." : "")
            + (badDates > 0 ? $" Atención: {badDates} no se cargaron porque no se entiende su fecha de emisión: descargá el archivo de ARCA de nuevo y subilo sin abrirlo con Excel." : "")
            + (brokenCae > 0 ? $" Atención: {brokenCae} comprobantes traían el CAE en notación científica (el archivo se abrió y guardó con Excel) y quedaron sin CAE: descargá el archivo de ARCA de nuevo y subilo sin abrirlo." : "")));
    }

    private static int FindHeader(List<string> headers, params string[] patterns)
    {
        // 1. Pass 1: exact match
        foreach (var pattern in patterns)
        {
            for (int i = 0; i < headers.Count; i++)
            {
                if (string.Equals(headers[i], pattern, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
        }

        // 2. Pass 2: substring match
        foreach (var pattern in patterns)
        {
            for (int i = 0; i < headers.Count; i++)
            {
                if (headers[i].Contains(pattern, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
        }

        return -1;
    }

    private static (string DisplayName, int TypeCode, string Letter) ResolveVoucherTypeInfo(string typeStr)
    {
        var clean = typeStr.Trim();
        if (int.TryParse(clean, out var code))
        {
            return code switch
            {
                1 => ("01 - FACTURA A", 1, "A"),
                2 => ("02 - NOTA DE DÉBITO A", 2, "A"),
                3 => ("03 - NOTA DE CRÉDITO A", 3, "A"),
                4 => ("04 - RECIBO A", 4, "A"),
                6 => ("06 - FACTURA B", 6, "B"),
                7 => ("07 - NOTA DE DÉBITO B", 7, "B"),
                8 => ("08 - NOTA DE CRÉDITO B", 8, "B"),
                9 => ("09 - RECIBO B", 9, "B"),
                11 => ("11 - FACTURA C", 11, "C"),
                12 => ("12 - NOTA DE DÉBITO C", 12, "C"),
                13 => ("13 - NOTA DE CRÉDITO C", 13, "C"),
                15 => ("15 - RECIBO C", 15, "C"),
                51 => ("51 - FACTURA M", 51, "M"),
                52 => ("52 - NOTA DE DÉBITO M", 52, "M"),
                53 => ("53 - NOTA DE CRÉDITO M", 53, "M"),
                63 => ("63 - LIQUIDACIÓN A", 63, "A"),
                64 => ("64 - LIQUIDACIÓN B", 64, "B"),
                81 => ("81 - TIQUE FACTURA A", 81, "A"),
                82 => ("82 - TIQUE FACTURA B", 82, "B"),
                111 => ("111 - TIQUE FACTURA C", 111, "C"),
                _ => ($"COMPROBANTE {code}", code, "A")
            };
        }

        var t = clean.ToLowerInvariant();
        int resolvedCode = 1;
        string resolvedLetter = "A";
        string resolvedName = clean.ToUpperInvariant();

        if (t.Contains("liquidaci") && (t.EndsWith(" b") || t.StartsWith("64"))) { resolvedCode = 64; resolvedLetter = "B"; resolvedName = "64 - LIQUIDACIÓN B"; }
        else if (t.Contains("liquidaci")) { resolvedCode = 63; resolvedLetter = "A"; resolvedName = "63 - LIQUIDACIÓN A"; }
        else if (t.Contains("factura a") || t.Contains("01 -")) { resolvedCode = 1; resolvedLetter = "A"; resolvedName = "01 - FACTURA A"; }
        else if (t.Contains("nota de débito a") || t.Contains("02 -")) { resolvedCode = 2; resolvedLetter = "A"; resolvedName = "02 - NOTA DE DÉBITO A"; }
        else if (t.Contains("nota de crédito a") || t.Contains("03 -")) { resolvedCode = 3; resolvedLetter = "A"; resolvedName = "03 - NOTA DE CRÉDITO A"; }
        else if (t.Contains("factura b") || t.Contains("06 -")) { resolvedCode = 6; resolvedLetter = "B"; resolvedName = "06 - FACTURA B"; }
        else if (t.Contains("nota de crédito b") || t.Contains("08 -")) { resolvedCode = 8; resolvedLetter = "B"; resolvedName = "08 - NOTA DE CRÉDITO B"; }
        else if (t.Contains("factura c") || t.Contains("11 -")) { resolvedCode = 11; resolvedLetter = "C"; resolvedName = "11 - FACTURA C"; }
        else if (t.Contains("nota de crédito c") || t.Contains("13 -")) { resolvedCode = 13; resolvedLetter = "C"; resolvedName = "13 - NOTA DE CRÉDITO C"; }
        else if (t.Contains("factura m") || t.Contains("51 -")) { resolvedCode = 51; resolvedLetter = "M"; resolvedName = "51 - FACTURA M"; }

        return (resolvedName, resolvedCode, resolvedLetter);
    }

    private static string GetCol(List<string> cols, int idx)
    {
        if (idx >= 0 && idx < cols.Count) return cols[idx].Trim().Trim('"');
        return string.Empty;
    }

    private static List<string> ParseCsvLine(string line, char delimiter)
    {
        var result = new List<string>();
        bool inQuotes = false;
        var cur = new System.Text.StringBuilder();

        foreach (char c in line)
        {
            if (c == '"')
            {
                inQuotes = !inQuotes;
            }
            else if (c == delimiter && !inQuotes)
            {
                result.Add(cur.ToString());
                cur.Clear();
            }
            else
            {
                cur.Append(c);
            }
        }
        result.Add(cur.ToString());
        return result;
    }

    private static decimal ParseDecimal(string val)
    {
        if (string.IsNullOrWhiteSpace(val)) return 0;
        val = val.Replace("$", "").Replace(" ", "").Trim();
        if (val.Contains(',') && val.Contains('.'))
        {
            val = val.Replace(".", "").Replace(',', '.');
        }
        else if (val.Contains(','))
        {
            val = val.Replace(',', '.');
        }
        return decimal.TryParse(val, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? d : 0;
    }

    // Mapping Helpers
    private static PurchaseOrderDto MapOrderToDto(PurchaseOrder o) =>
        new(
            o.Id,
            o.OrderNumber,
            o.SupplierId,
            o.SupplierName,
            o.SupplierDocument,
            o.IssueDate,
            o.ExpectedDeliveryDate,
            o.Currency,
            o.ExchangeRate,
            o.PaymentTerms,
            o.PaymentMethod,
            o.DeliveryAddress,
            o.Subtotal,
            o.TaxAmount,
            o.Total,
            o.Status,
            o.Notes,
            o.CreatedAtUtc,
            o.Items.Select(i => new PurchaseOrderItemDto(
                i.Id,
                i.ProductId,
                i.Code,
                i.Description,
                i.Quantity,
                i.ReceivedQuantity,
                i.UnitPrice,
                i.DiscountPercent,
                i.TaxRate,
                i.NetSubtotal,
                i.Total)).ToList());

    private async Task<PurchaseReceptionDto> ReceptionDtoAsync(PurchaseReception r, CancellationToken ct) =>
        MapReceptionToDto(r, (await PurchaseReceiving.InvoicesOfAsync(_dbContext, r.TenantId, [r.Id], ct))[r.Id].ToList());

    private static PurchaseReceptionDto MapReceptionToDto(PurchaseReception r, IReadOnlyList<PurchaseDocumentRef> invoices) =>
        new(
            r.Id,
            r.ReceptionNumber,
            r.PurchaseOrderId,
            r.SupplierId,
            r.SupplierName,
            r.SupplierRemitoNumber,
            r.ReceptionDate,
            r.WarehouseLocation,
            r.ReceivedBy,
            r.Notes,
            r.Status,
            r.CreatedAtUtc,
            r.Items.Select(i => new PurchaseReceptionItemDto(
                i.Id,
                i.ProductId,
                i.Code,
                i.Description,
                i.Quantity,
                i.UnitMeasure,
                i.SerialNumber)).ToList(),
            invoices);

    /// <summary>Los productos de estas facturas que llevan stock (los únicos que se reciben con remito).</summary>
    private async Task<HashSet<Guid>> StockProductIdsAsync(IEnumerable<PurchaseInvoice> invoices, CancellationToken ct)
    {
        var ids = invoices.SelectMany(i => i.Items).Where(it => it.ProductId is { } p && p != Guid.Empty)
            .Select(it => new ProductId(it.ProductId!.Value)).Distinct().ToList();
        if (ids.Count == 0) return [];
        var tenantId = _tenantContext.TenantId;
        return (await _dbContext.Products.AsNoTracking().Where(p => p.TenantId == tenantId && ids.Contains(p.Id) && p.TrackStock)
            .Select(p => p.Id).ToListAsync(ct)).Select(p => p.Value).ToHashSet();
    }

    private async Task<PurchaseInvoiceDto> InvoiceDtoAsync(PurchaseInvoice invoice, CancellationToken ct) =>
        MapInvoiceToDto(invoice, await StockProductIdsAsync([invoice], ct),
            (await PurchaseReceiving.ReceptionsOfAsync(_dbContext, invoice.TenantId, [invoice.Id], ct))[invoice.Id].ToList());

    private static PurchaseInvoiceDto MapInvoiceToDto(PurchaseInvoice i, IReadOnlySet<Guid> stockProducts, IReadOnlyList<PurchaseReception> receptions)
    {
        var received = PurchaseReceiving.ReceivedByLine(i, receptions);
        var status = PurchaseReceiving.StatusOf(i, stockProducts, receptions);
        return new(
            i.Id,
            i.InvoiceType,
            i.PointOfSale,
            i.InvoiceNumber,
            i.FormattedNumber,
            i.PurchaseOrderId,
            receptions.FirstOrDefault()?.Id,
            i.SupplierId,
            i.SupplierName,
            i.SupplierDocument,
            i.SupplierTaxCondition,
            i.IssueDate,
            i.DueDate,
            i.Currency,
            i.ExchangeRate,
            i.Subtotal,
            i.Iva21,
            i.Iva105,
            i.Iva27,
            i.ExemptAmount,
            i.IibbPerception,
            i.IvaPerception,
            i.OtherTaxes,
            i.Total,
            i.Cae,
            i.CaeDueDate,
            i.Status,
            i.Notes,
            i.CreatedAtUtc,
            i.Items.Select(it => new PurchaseInvoiceItemDto(
                it.Id,
                it.ProductId,
                it.Code,
                it.Description,
                it.Quantity,
                it.UnitPrice,
                it.VatRate,
                it.NetSubtotal,
                it.VatAmount,
                it.Total,
                it.ExpenseCategoryId,
                it.ProductId is { } p && stockProducts.Contains(p),
                received[it.Id])).ToList(),
            i.ImputationPeriod,
            i.SupplierProvince,
            i.InternalTaxes,
            i.GananciasPerception,
            i.MunicipalTaxes,
            status != "None",
            i.CancelledAtUtc,
            i.CancelledBy,
            i.CancellationReason,
            status,
            receptions.Select(r => new PurchaseDocumentRef(r.Id, r.ReceptionNumber)).ToList());
    }

    // Purchase Requests Handlers
    public async Task<Result<IReadOnlyList<PurchaseRequestDto>>> Handle(ListPurchaseRequestsQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var query = _dbContext.Set<PurchaseRequest>()
            .Include(r => r.Items)
            .Include(r => r.Quotations)
            .Where(r => r.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            foreach (var token in SearchText.Parse(request.Search))
            {
                var text = token.Text;
                query = query.Where(r => SearchText.Fold(r.RequestNumber).Contains(text)
                    || SearchText.Fold(r.RequestedBy).Contains(text)
                    || SearchText.Fold(r.Reason).Contains(text));
            }
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            query = query.Where(r => r.Status == request.Status);
        }

        var list = await query.OrderByDescending(r => r.CreatedAtUtc).ToListAsync(cancellationToken);
        return Result<IReadOnlyList<PurchaseRequestDto>>.Success(list.Select(MapRequestToDto).ToList());
    }

    public async Task<Result<PurchaseRequestDto>> Handle(GetPurchaseRequestQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var req = await _dbContext.Set<PurchaseRequest>()
            .Include(r => r.Items)
            .Include(r => r.Quotations)
            .FirstOrDefaultAsync(r => r.Id == request.Id && r.TenantId == tenantId, cancellationToken);

        if (req == null)
            return Result<PurchaseRequestDto>.Failure(Error.NotFound("Purchases.Request.NotFound", $"Solicitud de compra {request.Id} no encontrada."));

        return Result<PurchaseRequestDto>.Success(MapRequestToDto(req));
    }

    public async Task<Result<PurchaseRequestDto>> Handle(CreatePurchaseRequestCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var reqNum = await _dbContext.NextNumberAsync(tenantId, DocumentKind.PurchaseRequest, cancellationToken);

        var purReq = PurchaseRequest.Create(
            tenantId,
            reqNum,
            request.RequestedBy,
            request.Department,
            request.Priority,
            request.RequiredDate,
            request.Reason);

        foreach (var item in request.Items)
        {
            purReq.AddItem(
                item.ProductId,
                item.Code,
                item.Description,
                item.Quantity,
                item.UnitMeasure,
                item.EstimatedUnitPrice,
                item.Notes);
        }

        _dbContext.Set<PurchaseRequest>().Add(purReq);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<PurchaseRequestDto>.Success(MapRequestToDto(purReq));
    }

    public async Task<Result<PurchaseRequestDto>> Handle(ApprovePurchaseRequestCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var req = await _dbContext.Set<PurchaseRequest>()
            .Include(r => r.Items)
            .Include(r => r.Quotations)
            .FirstOrDefaultAsync(r => r.Id == request.Id && r.TenantId == tenantId, cancellationToken);

        if (req == null)
            return Result<PurchaseRequestDto>.Failure(Error.NotFound("Purchases.Request.NotFound", $"Solicitud {request.Id} no encontrada."));

        req.Approve();
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<PurchaseRequestDto>.Success(MapRequestToDto(req));
    }

    public async Task<Result<PurchaseRequestDto>> Handle(RejectPurchaseRequestCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var req = await _dbContext.Set<PurchaseRequest>()
            .Include(r => r.Items)
            .Include(r => r.Quotations)
            .FirstOrDefaultAsync(r => r.Id == request.Id && r.TenantId == tenantId, cancellationToken);

        if (req == null)
            return Result<PurchaseRequestDto>.Failure(Error.NotFound("Purchases.Request.NotFound", $"Solicitud {request.Id} no encontrada."));

        req.Reject(request.Reason);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<PurchaseRequestDto>.Success(MapRequestToDto(req));
    }

    public async Task<Result<PurchaseRequestDto>> Handle(AddPurchaseQuotationCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var req = await _dbContext.Set<PurchaseRequest>()
            .FirstOrDefaultAsync(r => r.Id == request.PurchaseRequestId && r.TenantId == tenantId, cancellationToken);

        if (req == null)
            return Result<PurchaseRequestDto>.Failure(Error.NotFound("Purchases.Request.NotFound", $"Solicitud {request.PurchaseRequestId} no encontrada."));

        if (req.Status != "Approved")
            return Result<PurchaseRequestDto>.Failure(Error.Validation("Purchases.Request.NotApproved", "La solicitud debe estar aprobada antes de cargar cotizaciones."));

        var utcIssue = request.IssueDate.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(request.IssueDate, DateTimeKind.Utc)
            : request.IssueDate.ToUniversalTime();

        var q = new PurchaseQuotation(
            Guid.NewGuid(),
            tenantId,
            req.Id,
            request.SupplierId,
            request.SupplierName,
            request.SupplierQuoteRef,
            utcIssue,
            request.Currency,
            request.ExchangeRate,
            request.NetAmount,
            request.TaxPercent,
            request.TaxAmount,
            request.TotalAmount,
            request.DeliveryTime,
            request.PaymentTerms,
            request.Notes,
            request.AttachmentBase64,
            request.AttachmentFileName,
            false,
            DateTime.UtcNow);

        _dbContext.Set<PurchaseQuotation>().Add(q);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return await Handle(new GetPurchaseRequestQuery(req.Id), cancellationToken);
    }

    public async Task<Result<PurchaseRequestDto>> Handle(SelectPurchaseQuotationCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var quotes = await _dbContext.Set<PurchaseQuotation>()
            .Where(q => q.PurchaseRequestId == request.PurchaseRequestId && q.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        foreach (var q in quotes)
        {
            q.MarkSelected(q.Id == request.QuotationId);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return await Handle(new GetPurchaseRequestQuery(request.PurchaseRequestId), cancellationToken);
    }

    public async Task<Result<PurchaseRequestDto>> Handle(DeletePurchaseQuotationCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var q = await _dbContext.Set<PurchaseQuotation>()
            .FirstOrDefaultAsync(qt => qt.Id == request.QuotationId && qt.PurchaseRequestId == request.PurchaseRequestId && qt.TenantId == tenantId, cancellationToken);

        if (q != null)
        {
            _dbContext.Set<PurchaseQuotation>().Remove(q);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var req = await _dbContext.Set<PurchaseRequest>()
            .Include(r => r.Items)
            .Include(r => r.Quotations)
            .FirstOrDefaultAsync(r => r.Id == request.PurchaseRequestId && r.TenantId == tenantId, cancellationToken);

        if (req == null)
            return Result<PurchaseRequestDto>.Failure(Error.NotFound("Purchases.Request.NotFound", "Solicitud no encontrada."));

        return Result<PurchaseRequestDto>.Success(MapRequestToDto(req));
    }

    private static PurchaseRequestDto MapRequestToDto(PurchaseRequest r) =>
        new(
            r.Id,
            r.RequestNumber,
            r.RequestedBy,
            r.Department,
            r.Priority,
            r.RequiredDate,
            r.Reason,
            r.Status,
            r.RejectionReason,
            r.PurchaseOrderId,
            r.CreatedAtUtc,
            r.UpdatedAtUtc,
            r.Items.Select(i => new PurchaseRequestItemDto(
                i.Id,
                i.ProductId,
                i.Code,
                i.Description,
                i.Quantity,
                i.UnitMeasure,
                i.EstimatedUnitPrice,
                i.Notes)).ToList(),
            r.Quotations.Select(q => new PurchaseQuotationDto(
                q.Id,
                q.PurchaseRequestId,
                q.SupplierId,
                q.SupplierName,
                q.SupplierQuoteRef,
                q.IssueDate,
                q.Currency,
                q.ExchangeRate,
                q.NetAmount,
                q.TaxPercent,
                q.TaxAmount,
                q.TotalAmount,
                q.DeliveryTime,
                q.PaymentTerms,
                q.Notes,
                q.AttachmentBase64,
                q.AttachmentFileName,
                q.IsSelected,
                q.CreatedAtUtc)).ToList());

    private static PurchaseArcaVoucherDto MapVoucherToDto(PurchaseArcaVoucher v) =>
        new(
            v.Id,
            v.IssueDate,
            v.VoucherType,
            v.VoucherTypeCode,
            v.InvoiceLetter,
            v.PointOfSale,
            v.VoucherNumber,
            v.FormattedNumber,
            v.Cae,
            v.IssuerDocType,
            v.IssuerCuit,
            v.IssuerName,
            v.CurrencyCode,
            v.ExchangeRate,
            v.NetAmount,
            v.ExemptAmount,
            v.VatAmount,
            v.OtherTaxes,
            v.TotalAmount,
            v.SupplierId,
            v.PurchaseInvoiceId,
            v.ImportBatch,
            v.Status,
            v.CreatedAtUtc,
            ArcaVatLines.For(v));
}
