using LealControl.Modules.Sales.Application.Orders;
using LealControl.Modules.Sales.Domain.Orders;
using LealControl.BuildingBlocks.Persistence;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LealControl.BuildingBlocks.Results;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Sales.Application.Invoices;
using LealControl.Modules.Sales.Domain.Invoices;
using LealControl.Modules.Sales.Domain.Inventory;
using LealControl.Modules.Sales.Domain.Products;
using MediatR;
using LealControl.Modules.Sales.Infrastructure.Fiscal;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LealControl.Modules.Sales.Infrastructure.Persistence;

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable("invoices", "sales");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.TenantId).HasConversion(id => id.Value, value => new TenantId(value));
        builder.Property(i => i.InvoiceType).HasMaxLength(20).IsRequired();
        builder.Property(i => i.FormattedNumber).HasMaxLength(32).IsRequired();
        builder.Property(i => i.CustomerName).HasMaxLength(256).IsRequired();
        builder.Property(i => i.CustomerDocument).HasMaxLength(32).IsRequired();
        builder.Property(i => i.CustomerTaxCondition).HasMaxLength(64).IsRequired();
        builder.Property(i => i.CustomerAddress).HasMaxLength(512);
        builder.Property(i => i.Currency).HasMaxLength(10).IsRequired();
        builder.Property(i => i.Cae).HasMaxLength(32);
        builder.Property(i => i.Status).HasMaxLength(32).IsRequired();
        builder.Property(i => i.FiscalConcept).HasDefaultValue(0);
        builder.Property(i => i.ExchangeRateType).HasMaxLength(16);
        builder.Property(i => i.FceCbu).HasMaxLength(22);
        builder.Property(i => i.FceAlias).HasMaxLength(20);
        builder.Property(i => i.FceTransferMode).HasMaxLength(3);
        builder.Property(i => i.CancelReason).HasMaxLength(400);
        builder.Property(i => i.CancelledBy).HasMaxLength(200);
        builder.HasIndex(i => new { i.TenantId, i.PointOfSale, i.InvoiceType, i.InvoiceNumber })
            .HasDatabaseName("UX_invoice_authorized_number").IsUnique()
            .HasFilter("\"Status\" = 'Authorized'");

        builder.HasMany(i => i.Items)
            .WithOne()
            .HasForeignKey(item => item.InvoiceId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class InvoiceItemConfiguration : IEntityTypeConfiguration<InvoiceItem>
{
    public void Configure(EntityTypeBuilder<InvoiceItem> builder)
    {
        builder.ToTable("invoice_items", "sales");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Code).HasMaxLength(80).IsRequired();
        builder.Property(i => i.Description).HasMaxLength(512).IsRequired();
        builder.HasIndex(i => i.RemitoItemId);
    }
}

internal sealed class InvoiceQueryHandlers
    : IRequestHandler<ListInvoicesQuery, Result<IReadOnlyList<InvoiceDto>>>,
      IRequestHandler<GetInvoiceByIdQuery, Result<InvoiceDto>>,
      IRequestHandler<CreateInvoiceCommand, Result<InvoiceDto>>,
      IRequestHandler<DiscardInvoiceCommand, Result<InvoiceDto>>,
      IRequestHandler<AuthorizeInvoiceArcaCommand, Result<InvoiceDto>>
{
    private readonly SalesDbContext _dbContext;
    private readonly ITenantContext _tenantContext;

    private readonly FiscalAuthorizationService _fiscalAuthorization;
    private readonly IConfiguration _configuration;
    private readonly OrderProgress _progress;

    public InvoiceQueryHandlers(SalesDbContext dbContext, ITenantContext tenantContext,
        FiscalAuthorizationService fiscalAuthorization, IConfiguration configuration, OrderProgress progress)
    {
        _progress = progress;
        _dbContext = dbContext;
        _tenantContext = tenantContext;
        _fiscalAuthorization = fiscalAuthorization;
        _configuration = configuration;
    }

    public async Task<Result<IReadOnlyList<InvoiceDto>>> Handle(ListInvoicesQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var query = _dbContext.Invoices
            .Include(i => i.Items)
            .AsNoTracking()
            .Where(i => i.TenantId == tenantId);

        foreach (var token in SearchText.Parse(request.Search))
        {
            var text = token.Text;
            var digits = token.HasDigits ? token.Digits : null;
            query = query.Where(i => SearchText.Fold(i.FormattedNumber).Contains(text)
                                  || SearchText.Fold(i.CustomerName).Contains(text)
                                  || (digits != null && (i.CustomerDocument.Replace("-", "").Replace(" ", "").Contains(digits)
                                                         || i.FormattedNumber.Replace("-", "").Replace(" ", "").Contains(digits))));
        }

        if (!string.IsNullOrWhiteSpace(request.Status) && request.Status != "All")
        {
            query = query.Where(i => i.Status == request.Status);
        }

        if (!string.IsNullOrWhiteSpace(request.Type) && request.Type != "All")
        {
            query = query.Where(i => i.InvoiceType == request.Type);
        }

        // Mismo día: lo último cargado primero.
        var list = await query.OrderByDescending(i => i.IssueDate).ThenByDescending(i => i.CreatedAtUtc)
            .ToListAsync(cancellationToken);
        var balances = await ReceivableBalances.ComputeAsync(_dbContext, tenantId, cancellationToken);
        var awaitsArca = DraftDebt.AwaitsArca(_dbContext);
        IReadOnlyList<InvoiceDto> dtos = list.Select(i => WithBalance(MapToDto(i), balances) with { AwaitsAuthorization = awaitsArca && DraftDebt.IsAwaiting(i.InvoiceType, i.Status) }).ToList();
        return Result<IReadOnlyList<InvoiceDto>>.Success(dtos);
    }

    public async Task<Result<InvoiceDto>> Handle(GetInvoiceByIdQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var invoice = await _dbContext.Invoices
            .Include(i => i.Items)
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == request.Id && i.TenantId == tenantId, cancellationToken);

        if (invoice == null)
        {
            return Result<InvoiceDto>.Failure(Error.NotFound("Sales.Invoice.NotFound", $"Factura {request.Id} no encontrada."));
        }

        var balances = await ReceivableBalances.ComputeAsync(_dbContext, tenantId, cancellationToken);
        var remitoIds = await _dbContext.Remitos.AsNoTracking().Where(r => r.TenantId == tenantId && r.InvoiceId == invoice.Id).Select(r => r.Id).ToListAsync(cancellationToken);
        return Result<InvoiceDto>.Success(WithBalance(MapToDto(invoice), balances) with
        {
            RemitoIds = remitoIds,
            AwaitsAuthorization = DraftDebt.AwaitsArca(_dbContext) && DraftDebt.IsAwaiting(invoice.InvoiceType, invoice.Status)
        });
    }

    private static InvoiceDto WithBalance(InvoiceDto dto, IReadOnlyDictionary<Guid, ReceivableBalance> balances) =>
        balances.TryGetValue(dto.Id, out var b)
            ? dto with { Collected = b.Collected, Credited = b.Credited, Pending = b.Pending }
            : dto;

    /// <summary>Las órdenes de servicio están en Flota, en la misma base. Pendiente, programada o en curso: 0, 1 y 2.</summary>
    private async Task<bool> HasOpenServiceOrdersAsync(Guid orderId, CancellationToken ct) =>
        await _dbContext.Database.SqlQuery<bool>($"""SELECT to_regclass('fleet."ServiceOrders"') IS NOT NULL AS "Value" """).SingleAsync(ct)
        && await _dbContext.Database.SqlQuery<bool>(
            $"""SELECT EXISTS (SELECT 1 FROM fleet."ServiceOrders" WHERE "SalesOrderId" = {orderId} AND "Status" IN (0, 1, 2)) AS "Value" """).SingleAsync(ct);

    public async Task<Result<InvoiceDto>> Handle(CreateInvoiceCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        if (request.Items is null || request.Items.Count == 0)
            return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.Empty", "La factura debe tener al menos un ítem."));
        if (request.Items.Any(i => i.Quantity <= 0))
            return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.Quantity", "Cada ítem necesita una cantidad mayor a cero. Para restar, usá el descuento o una nota de crédito."));
        if (request.Items.Any(i => i.VatRate is not (0m or 10.5m or 21m or 27m)))
            return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.VatRate", "Las alícuotas de IVA admitidas son 21 %, 10,5 %, 27 % o exento."));
        if (request.DueDate.Date < (request.IssueDate ?? DateTime.UtcNow.AddHours(-3)).Date)
            return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.DueDate", "El vencimiento no puede ser anterior a la fecha de emisión."));
        if (request.FiscalConcept is < 0 or > 3 ||
            (request.FiscalConcept is 2 or 3 &&
                (!request.ServiceFrom.HasValue || !request.ServiceTo.HasValue ||
                 request.ServiceTo.Value.Date < request.ServiceFrom.Value.Date ||
                 request.DueDate.Date < (request.IssueDate ?? DateTime.UtcNow).Date)) ||
            (request.FiscalConcept is 0 or 1 &&
                (request.ServiceFrom.HasValue || request.ServiceTo.HasValue)))
            return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.FiscalConcept",
                "Revisá el concepto, el período del servicio y el vencimiento de pago."));

        var remitoIds = (request.RemitoIds ?? []).Concat(request.RemitoId is { } only ? [only] : []).Distinct().Order().ToList();
        var isNote = request.InvoiceType is "NC_A" or "NC_B" or "ND_A" or "ND_B"
            or "NC_FCE_A" or "NC_FCE_B" or "ND_FCE_A" or "ND_FCE_B";
        var isCreditNoteType = request.InvoiceType.StartsWith("NC_", StringComparison.Ordinal);
        if (!isNote && request.AssociatedInvoiceId.HasValue)
            return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.UnexpectedAssociation",
                "Solo las notas de crédito o débito se asocian a una factura."));
        if (isNote && (request.AssociatedInvoiceId is null || remitoIds.Count > 0 || request.OrderId.HasValue))
            return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.AssociationRequired",
                "Una nota de crédito o débito se genera desde la factura original autorizada."));

        var exchangeDifference = request.ExchangeDifferenceImputationId.HasValue;
        if (exchangeDifference && !isNote)
            return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.ExchangeDifference",
                "La diferencia de cambio se documenta con una nota de crédito o débito."));

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        Invoice? replaced = null;
        if (request.ReplacesInvoiceId is Guid replacedId)
        {
            // Solo se reemplaza un borrador que nunca se envió o cuyo envío ARCA rechazó. El mismo bloqueo que usa
            // el envío a ARCA: no se corrige algo que se está autorizando.
            await _dbContext.Database.ExecuteSqlInterpolatedAsync(
                $@"SELECT 1 FROM sales.invoices WHERE ""Id"" = {replacedId} AND ""TenantId"" = {tenantId.Value} FOR UPDATE", cancellationToken);
            replaced = await _dbContext.Invoices.Include(i => i.Items)
                .FirstOrDefaultAsync(i => i.Id == replacedId && i.TenantId == tenantId, cancellationToken);
            var replacedAttempt = await _dbContext.FiscalAuthorizationAttempts.AsNoTracking()
                .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.InvoiceId == replacedId, cancellationToken);
            if (replaced is null || replaced.Status != "Draft" || replaced.Cae is not null ||
                (replacedAttempt is not null && replacedAttempt.Status != "Rejected"))
                return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.NotReplaceable",
                    "Solo se puede corregir un borrador sin CAE que no se haya enviado a ARCA, o que ARCA haya rechazado."));
            if (await InUseAsync(replaced, "corregirla", cancellationToken) is { } inUse) return Result<InvoiceDto>.Failure(inUse);
            replaced.Cancel("Corregido: reemplazado por otro comprobante", "Sistema");
            // Se guarda antes: libera el saldo a acreditar, la diferencia de cambio y el remito.
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        Invoice? original = null;
        if (isNote)
        {
            var originalId = request.AssociatedInvoiceId!.Value;
            // Serializa las notas de una misma factura para no acreditar dos veces el mismo saldo.
            await _dbContext.Database.ExecuteSqlInterpolatedAsync(
                $@"SELECT 1 FROM sales.invoices WHERE ""Id"" = {originalId} AND ""TenantId"" = {tenantId.Value} FOR UPDATE",
                cancellationToken);
            original = await _dbContext.Invoices.AsNoTracking()
                .FirstOrDefaultAsync(i => i.Id == originalId && i.TenantId == tenantId, cancellationToken);
            // La nota corresponde a su factura: NC_A/ND_A → A o ND_A; NC_FCE_A → FCE_A o ND_FCE_A.
            var letter = FiscalVoucherCodes.BaseType(request.InvoiceType);
            // La diferencia de cambio de una factura en dólares se documenta con una nota en pesos.
            var currencyOk = original?.Currency == request.Currency ||
                (exchangeDifference && original?.Currency == "USD" && request.Currency == "ARS");
            // Sin emisión ARCA las facturas quedan en borrador: la nota se asocia igual, pero solo
            // puede autorizarse en ARCA si la original tiene CAE (ver FiscalAssociation).
            if (original is null || original.Status is not ("Authorized" or "Draft") ||
                original.CustomerId != request.CustomerId || !currencyOk ||
                (original.InvoiceType != letter && original.InvoiceType != "ND_" + letter))
                return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.InvalidAssociation",
                    "La nota debe asociarse a una factura vigente del mismo cliente, moneda y letra."));
        }
        var orderLines = new Dictionary<InvoiceItemWriteDto, Guid>(ReferenceEqualityComparer.Instance);
        var linkedRemitos = new List<LealControl.Modules.Sales.Domain.Remitos.Remito>();
        if (remitoIds.Count > 0)
        {
            // Siempre en el mismo orden (por id): dos facturas a la vez no se bloquean entre sí.
            foreach (var remitoId in remitoIds)
            {
                await _dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $@"SELECT 1 FROM sales.remitos WHERE ""Id"" = {remitoId} AND ""TenantId"" = {tenantId.Value} FOR UPDATE",
                    cancellationToken);
                var remito = await _dbContext.Remitos.Include(r => r.Items)
                    .FirstOrDefaultAsync(r => r.Id == remitoId && r.TenantId == tenantId, cancellationToken);
                if (remito?.Status == LealControl.Modules.Sales.Domain.Remitos.Remito.InService)
                    return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.ServiceOpen",
                        $"El remito {remito.RemitoNumber} está en servicio: cerrá la orden de servicio con los repuestos usados antes de facturar."));
                if (remito is null || remito.Status != "Delivered" ||
                    (remito.InvoiceId.HasValue && remito.InvoiceId != replaced?.Id) ||
                    remito.CustomerId != request.CustomerId ||
                    (request.OrderId.HasValue && request.OrderId != remito.OrderId) ||
                    await _dbContext.Invoices.AnyAsync(i => i.TenantId == tenantId && i.RemitoId == remitoId &&
                        i.Status != "Cancelled", cancellationToken))
                    return Result<InvoiceDto>.Failure(
                        Error.Validation("Sales.Invoice.InvalidRemito", "El remito no existe, ya fue facturado o no corresponde al cliente y pedido."));
                linkedRemitos.Add(remito);
            }

            var returned = (await _dbContext.RemitoReturns.Include(r => r.Items)
                    .Where(r => r.TenantId == tenantId && remitoIds.Contains(r.RemitoId))
                    .ToListAsync(cancellationToken))
                .SelectMany(r => r.Items).GroupBy(i => i.RemitoItemId)
                .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
            if (request.Items.Any(i => i.RemitoItemId is null || i.Quantity <= 0))
                return Result<InvoiceDto>.Failure(
                    Error.Validation("Sales.Invoice.RemitoItems", "Cada ítem a facturar debe provenir del remito y tener cantidad positiva."));
            var invoiced = request.Items.GroupBy(i => i.RemitoItemId!.Value)
                .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
            var billable = linkedRemitos.SelectMany(r => r.Items).Where(i => i.Billable).ToList();
            if (billable.Any(line => line.Quantity - returned.GetValueOrDefault(line.Id) != invoiced.GetValueOrDefault(line.Id)) ||
                invoiced.Keys.Any(id => billable.All(line => line.Id != id)))
                return Result<InvoiceDto>.Failure(
                    Error.Validation("Sales.Invoice.RemitoBalance", "La factura debe contener exactamente lo que se cobra de cada remito: lo enviado menos lo devuelto, sin lo entregado sin cargo."));
        }
        else if (!isNote && request.OrderId is Guid servicedOrderId && await HasOpenServiceOrdersAsync(servicedOrderId, cancellationToken))
        {
            return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.ServiceOpen",
                "El pedido tiene una orden de servicio sin cerrar: cerrala con los repuestos usados antes de facturar."));
        }
        else if (request.OrderId is Guid directOrderId &&
            await _dbContext.Remitos.AnyAsync(r => r.TenantId == tenantId && r.OrderId == directOrderId && r.InvoiceId == null &&
                (r.Status == "Delivered" || r.Status == "InService") && r.Items.Any(i => i.Billable), cancellationToken))
        {
            return Result<InvoiceDto>.Failure(
                Error.Validation("Sales.Invoice.UseRemito", "El pedido tiene remitos entregados o en servicio. Facturá desde el remito."));
        }
        else if (!isNote && request.OrderId is Guid toInvoiceId)
        {
            // Bloquea el pedido: dos personas no facturan a la vez lo mismo.
            await _progress.LockAsync(toInvoiceId, cancellationToken);
            var order = await _dbContext.Orders.Include(o => o.Lines).AsNoTracking()
                .FirstOrDefaultAsync(o => o.Id == new OrderId(toInvoiceId) && o.TenantId == tenantId, cancellationToken);
            if (order is null || order.CustomerId != request.CustomerId)
                return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.InvalidOrder", "El pedido no existe o es de otro cliente."));
            if (order.Status == OrderStatus.Cancelled)
                return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.OrderCancelled", $"El pedido {order.OrderNumber} está cancelado: no se puede facturar."));
            var progress = (await _progress.ForAsync([order], cancellationToken))[toInvoiceId];
            var pending = order.Lines.Where(l => !l.IsOptional).GroupBy(OrderLineKey.For)
                .ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity) - (progress.GetValueOrDefault(g.Key) ?? OrderKeyProgress.None).Settled);
            foreach (var item in request.Items)
            {
                var key = OrderLineKey.For(item.ProductId, item.Description);
                var line = order.Lines.FirstOrDefault(l => !l.IsOptional && l.Id.Value == item.OrderLineId)
                    ?? order.Lines.FirstOrDefault(l => !l.IsOptional && OrderLineKey.For(l) == key);
                if (line is null)
                    return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.ItemNotInOrder",
                        $"\"{item.Description}\" no está en el pedido {order.OrderNumber}: agregalo primero al pedido, o facturalo aparte."));
                orderLines[item] = line.Id.Value;
                key = OrderLineKey.For(line);
                if (item.Quantity > pending[key])
                    return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.ExceedsOrder", pending[key] <= 0
                        ? $"\"{line.Description}\" del pedido {order.OrderNumber} ya está facturado."
                        : $"\"{line.Description}\": quedan {pending[key]:0.##} por facturar del pedido {order.OrderNumber}."));
                pending[key] -= item.Quantity;
            }
        }

        // Correlativo por punto de venta y tipo; el de una factura fiscal lo asigna ARCA al autorizarla.
        await _dbContext.LockNumberingAsync(tenantId, $"invoice:{request.PointOfSale}:{request.InvoiceType}", cancellationToken);
        var lastInvoice = await _dbContext.Invoices
            .Where(i => i.TenantId == tenantId && i.PointOfSale == request.PointOfSale && i.InvoiceType == request.InvoiceType)
            .OrderByDescending(i => i.InvoiceNumber)
            .FirstOrDefaultAsync(cancellationToken);

        int nextNum = (lastInvoice?.InvoiceNumber ?? 0) + 1;

        var invoice = Invoice.Create(
            tenantId,
            request.InvoiceType,
            request.PointOfSale,
            nextNum,
            request.OrderId,
            remitoIds.Count == 1 ? remitoIds[0] : null,
            request.CustomerId,
            // Una nota repite el receptor de la factura original tal como se informó a ARCA.
            original?.CustomerName ?? request.CustomerName,
            original?.CustomerDocument ?? request.CustomerDocument,
            original?.CustomerTaxCondition ?? request.CustomerTaxCondition,
            original?.CustomerAddress ?? request.CustomerAddress,
            request.DueDate,
            request.Currency,
            request.ExchangeRate,
            request.Notes,
            request.IssueDate,
            request.FiscalConcept,
            request.ServiceFrom,
            request.ServiceTo,
            original?.Id,
            request.PaidInForeignCurrency,
            request.ExchangeRateType,
            request.ExchangeDifferenceImputationId,
            request.FceCbu,
            request.FceAlias,
            request.FceTransferMode,
            request.FceCancellation);

        foreach (var item in request.Items)
        {
            invoice.AddItem(
                item.ProductId,
                item.Code,
                item.Description,
                item.Quantity,
                item.UnitPrice,
                item.VatRate,
                item.RemitoItemId,
                orderLines.TryGetValue(item, out var orderLineId) ? orderLineId : null);
        }
        if (invoice.Total < 0)
            return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.Total", "El total no puede ser negativo."));
        if (replaced is not null) invoice.Replaces(replaced.Id);

        if (exchangeDifference)
        {
            var imputationId = request.ExchangeDifferenceImputationId!.Value;
            var imputation = await _dbContext.Database.SqlQuery<ExchangeDifferenceRow>($"""
                SELECT i."InvoiceId", i."ExchangeDifferenceArs"
                FROM finance."CollectionReceiptImputations" i
                JOIN finance."CollectionReceipts" r ON r."Id" = i."ReceiptId" AND r."TenantId" = i."TenantId"
                WHERE i."Id" = {imputationId} AND i."TenantId" = {tenantId.Value}
                  AND i."Status" = 'Active' AND r."Status" <> 'Voided'
                """).ToListAsync(cancellationToken);
            var difference = imputation.Count == 1 ? imputation[0].ExchangeDifferenceArs ?? 0m : 0m;
            var expectedType = difference > 0m ? "ND_" : "NC_";
            if (imputation.Count != 1 || imputation[0].InvoiceId != original?.Id || difference == 0m ||
                !request.InvoiceType.StartsWith(expectedType, StringComparison.Ordinal) ||
                invoice.Total != Math.Abs(difference))
                return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.ExchangeDifference",
                    "La nota no coincide con la diferencia de cambio del cobro (tipo, factura o importe)."));
            if (await _dbContext.Invoices.AnyAsync(i => i.TenantId == tenantId &&
                    i.ExchangeDifferenceImputationId == imputationId &&
                    i.Status != "Cancelled" && i.Status != "Rejected", cancellationToken))
                return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.ExchangeDifferenceDocumented",
                    "Esa diferencia de cambio ya tiene su nota emitida."));
        }
        else if (original is not null && isCreditNoteType)
        {
            var notes = await _dbContext.Invoices.AsNoTracking()
                .Where(i => i.TenantId == tenantId && i.AssociatedInvoiceId == original.Id &&
                            i.Status != "Cancelled" && i.Status != "Rejected")
                .Select(i => new { i.InvoiceType, i.Status, i.Total })
                .ToListAsync(cancellationToken);
            var credited = notes.Where(n => n.InvoiceType.StartsWith("NC")).Sum(n => n.Total);
            var debited = notes.Where(n => n.InvoiceType.StartsWith("ND") && n.Status == "Authorized").Sum(n => n.Total);
            var available = original.Total + debited - credited;
            if (invoice.Total > available)
                return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.CreditExceeded",
                    $"La nota de crédito supera lo disponible para acreditar en la factura original ($ {ArsAmount(available)})."));
        }

        _dbContext.Invoices.Add(invoice);

        // 1. Si la factura proviene de un Remito existente (uno o varios):
        // Vincula cada remito y lo marca como facturado. NO descuenta stock (el remito ya lo egresó).
        if (linkedRemitos.Count > 0)
        {
            foreach (var remito in linkedRemitos) remito.MarkAsInvoiced(invoice.Id, invoice.FormattedNumber);
            // Si el borrador corregido tenía otros remitos, vuelven a quedar pendientes de facturar.
            if (replaced is not null)
                foreach (var left in await _dbContext.Remitos.Where(r => r.TenantId == tenantId && r.InvoiceId == replaced.Id && !remitoIds.Contains(r.Id)).ToListAsync(cancellationToken))
                    left.ClearInvoice();
        }
        var movedChange = false;
        if (linkedRemitos.Count == 0 && replaced is not null && !SameItems(replaced, request.Items))
        {
            // Cambiaron productos o cantidades: vuelve lo que movió el borrador corregido y sale lo nuevo.
            if (await AlreadyDeliveredAsync(replaced, cancellationToken))
                return Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice.Delivered",
                    "Lo que factura ya se entregó con un remito: para cambiar productos o cantidades, anulá primero ese remito."));
            var chain = await ChainAsync(replaced, cancellationToken);
            movedChange = !isCreditNoteType || await _dbContext.StockMovements.AnyAsync(m => m.TenantId == tenantId
                && m.ReferenceId != null && chain.Contains(m.ReferenceId.Value) && m.ReferenceType == "CreditNote", cancellationToken);
            await RemitoStock.RevertAsync(_dbContext, tenantId, chain, ["Invoice", "CreditNote"],
                (replaced.Id, isCreditNoteType ? "CreditNote" : "Invoice", replaced.FormattedNumber),
                "Sistema", $"Borrador {replaced.FormattedNumber} corregido", cancellationToken);
        }
        // Las notas de débito no mueven mercadería; una nota de crédito solo reingresa stock si es devolución.
        // Un borrador corregido con los mismos productos no vuelve a mover stock: ya lo movió el original.
        if (linkedRemitos.Count == 0 && (replaced is null || movedChange) && !request.InvoiceType.StartsWith("ND", StringComparison.OrdinalIgnoreCase) &&
                 !exchangeDifference && (!isCreditNoteType || movedChange || request.RestockItems))
        {
            // 2. Si es una Factura Directa / Venta de Mostrador (sin remito previo):
            // Descuenta stock físico de los productos inventariables para que no quede la mercadería sin descontar.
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

                if (prodId.HasValue && prodId.Value != Guid.Empty)
                {
                    var isCreditNote = request.InvoiceType.StartsWith("NC", StringComparison.OrdinalIgnoreCase);
                    await StockLedger.MoveAsync(_dbContext, tenantId, new StockChange(prodId.Value, isCreditNote ? "CreditNoteReturn" : "SaleInvoiceDirect",
                        isCreditNote ? item.Quantity : -item.Quantity, null, null, invoice.Id, isCreditNote ? "CreditNote" : "Invoice", invoice.FormattedNumber,
                        isCreditNote ? "Devolución Nota de Crédito" : "Venta Directa",
                        isCreditNote
                            ? $"Ingreso por nota de crédito {invoice.FormattedNumber} de {invoice.CustomerName}"
                            : $"Salida por factura directa {invoice.FormattedNumber} a {invoice.CustomerName}"), cancellationToken);
                }
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        if (!isNote)
            foreach (var orderId in linkedRemitos.Select(r => r.OrderId).Append(invoice.OrderId).OfType<Guid>().Distinct().ToList())
                await _progress.RefreshAsync(orderId, undone: replaced is not null, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result<InvoiceDto>.Success(MapToDto(invoice));
    }

    /// <summary>Un borrador con notas o cobros aplicados no se toca hasta soltarlos.</summary>
    private async Task<Error?> InUseAsync(Invoice invoice, string action, CancellationToken ct)
    {
        if (await _dbContext.Invoices.AnyAsync(i => i.TenantId == invoice.TenantId && i.AssociatedInvoiceId == invoice.Id && i.Status != "Cancelled" && i.Status != "Rejected", ct))
            return Error.Validation("Sales.Invoice.HasNotes", "Tiene notas de crédito o débito: descartalas primero.");
        var balances = await ReceivableBalances.ComputeAsync(_dbContext, invoice.TenantId, ct);
        return balances.TryGetValue(invoice.Id, out var balance) && balance.Collected > 0
            ? Error.Validation("Sales.Invoice.Collected", $"Tiene cobros aplicados: anulá el recibo o quitale esta factura antes de {action}.") : null;
    }

    private async Task<bool> AlreadyDeliveredAsync(Invoice invoice, CancellationToken ct) =>
        invoice.OrderId is Guid orderId && invoice.Items.Any(i => i.OrderLineId != null)
        && await _dbContext.Remitos.AnyAsync(r => r.TenantId == invoice.TenantId && r.OrderId == orderId
            && r.Status != "Cancelled" && r.Items.Any(i => i.AlreadyInvoiced), ct);

    /// <summary>El comprobante y los borradores que fue corrigiendo: el stock pudo moverlo cualquiera de ellos.</summary>
    private async Task<List<Guid>> ChainAsync(Invoice invoice, CancellationToken ct)
    {
        var chain = new List<Guid> { invoice.Id };
        for (var previous = invoice.ReplacesInvoiceId; previous is Guid id && !chain.Contains(id);)
        {
            chain.Add(id);
            previous = await _dbContext.Invoices.Where(i => i.Id == id && i.TenantId == invoice.TenantId).Select(i => i.ReplacesInvoiceId).FirstOrDefaultAsync(ct);
        }
        return chain;
    }

    private static bool SameItems(Invoice draft, IEnumerable<InvoiceItemWriteDto> items)
    {
        static string Key(Guid? product, string? code) => product is { } id && id != Guid.Empty ? id.ToString() : (code ?? "").Trim().ToLowerInvariant();
        static Dictionary<string, decimal> Sum(IEnumerable<(string Key, decimal Quantity)> lines) =>
            lines.GroupBy(l => l.Key).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        var before = Sum(draft.Items.Select(i => (Key(i.ProductId, i.Code), i.Quantity)));
        var after = Sum(items.Select(i => (Key(i.ProductId, i.Code), i.Quantity)));
        return before.Count == after.Count && before.All(b => after.TryGetValue(b.Key, out var quantity) && quantity == b.Value);
    }

    public async Task<Result<InvoiceDto>> Handle(DiscardInvoiceCommand request, CancellationToken cancellationToken)
    {
        static Result<InvoiceDto> Fail(string code, string message) => Result<InvoiceDto>.Failure(Error.Validation("Sales.Invoice." + code, message));
        var reason = (request.Reason ?? "").Trim();
        if (reason.Length is 0 or > 400) return Fail("Reason", "Contá por qué se descarta, en hasta 400 letras.");
        var tenantId = _tenantContext.TenantId;
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        // El mismo bloqueo que usa el envío a ARCA: no se descarta algo que se está autorizando.
        await _dbContext.Database.ExecuteSqlInterpolatedAsync(
            $@"SELECT 1 FROM sales.invoices WHERE ""Id"" = {request.Id} AND ""TenantId"" = {tenantId.Value} FOR UPDATE", cancellationToken);
        var invoice = await _dbContext.Invoices.Include(i => i.Items)
            .FirstOrDefaultAsync(i => i.Id == request.Id && i.TenantId == tenantId, cancellationToken);
        if (invoice is null) return Result<InvoiceDto>.Failure(Error.NotFound("Sales.Invoice.NotFound", "Comprobante no encontrado."));
        if (invoice.Status == "Authorized" || invoice.Cae is not null)
            return Fail("Authorized", "Ya está autorizada en ARCA: se anula con una nota de crédito.");
        if (invoice.Status != "Draft") return Fail("NotDraft", "Solo se descarta un borrador.");
        if (await _dbContext.FiscalAuthorizationAttempts.AnyAsync(a => a.TenantId == tenantId && a.InvoiceId == invoice.Id && a.Status != "Rejected", cancellationToken))
            return Fail("Sent", "Este borrador tiene un envío a ARCA sin confirmar: consultá ARCA antes de descartarlo.");
        if (await InUseAsync(invoice, "descartarla", cancellationToken) is { } inUse) return Result<InvoiceDto>.Failure(inUse);
        if (await AlreadyDeliveredAsync(invoice, cancellationToken))
            return Fail("Delivered", "Lo que factura ya se entregó con un remito: anulá primero ese remito.");

        // Lo que movió este comprobante, o el borrador que corrigió, vuelve atrás.
        var chain = await ChainAsync(invoice, cancellationToken);
        await RemitoStock.RevertAsync(_dbContext, tenantId, chain, ["Invoice", "CreditNote"],
            (invoice.Id, invoice.InvoiceType.StartsWith("NC", StringComparison.Ordinal) ? "CreditNote" : "Invoice", invoice.FormattedNumber),
            request.By, $"Borrador {invoice.FormattedNumber} descartado: {reason}", cancellationToken);
        var remitos = await _dbContext.Remitos.Where(r => r.TenantId == tenantId && r.InvoiceId == invoice.Id).ToListAsync(cancellationToken);
        foreach (var remito in remitos) remito.ClearInvoice();
        invoice.Cancel(reason, request.By);
        await _dbContext.SaveChangesAsync(cancellationToken);
        foreach (var id in remitos.Select(r => r.OrderId).Append(invoice.OrderId).OfType<Guid>().Distinct().ToList())
            await _progress.RefreshAsync(id, undone: true, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result<InvoiceDto>.Success(MapToDto(invoice));
    }

    public async Task<Result<InvoiceDto>> Handle(AuthorizeInvoiceArcaCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var exists = await _dbContext.Invoices.AsNoTracking()
            .AnyAsync(i => i.Id == request.Id && i.TenantId == tenantId, cancellationToken);
        if (!exists)
        {
            return Result<InvoiceDto>.Failure(
                Error.NotFound("Sales.Invoice.NotFound", $"Factura {request.Id} no encontrada."));
        }

        if (!_configuration.GetValue<bool>("Arca:EnableInvoiceAuthorization"))
        {
            return Result<InvoiceDto>.Failure(
                Error.Validation("Sales.Invoice.ArcaUnavailable",
                    "La autorización de ARCA está deshabilitada. No se generó CAE ni se modificó la factura."));
        }

        var result = await _fiscalAuthorization.AuthorizeAsync(request.Id, cancellationToken);
        if (!result.Confirmed)
        {
            return Result<InvoiceDto>.Failure(
                Error.Validation("Sales.Invoice.ArcaNotConfirmed", result.Detail));
        }
        var authorized = await _dbContext.Invoices.Include(i => i.Items).AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == request.Id && i.TenantId == tenantId, cancellationToken);
        if (authorized is null || authorized.Status != "Authorized" || string.IsNullOrEmpty(authorized.Cae))
            return Result<InvoiceDto>.Failure(
                Error.Validation("Sales.Invoice.ArcaNotConfirmed", "No se pudo verificar la factura autorizada."));
        return Result<InvoiceDto>.Success(MapToDto(authorized));
    }

    // 1234.5 → "1.234,50", sin depender de la cultura instalada en el servidor.
    private static string ArsAmount(decimal value) =>
        value.ToString("#,0.00", System.Globalization.CultureInfo.InvariantCulture)
            .Replace(",", "\u0001").Replace(".", ",").Replace("\u0001", ".");

    internal static InvoiceDto ToDto(Invoice i) => MapToDto(i);

    private static InvoiceDto MapToDto(Invoice i)
    {
        return new InvoiceDto(
            i.Id,
            i.InvoiceType,
            i.PointOfSale,
            i.InvoiceNumber,
            i.FormattedNumber,
            i.OrderId,
            i.RemitoId,
            i.CustomerId,
            i.CustomerName,
            i.CustomerDocument,
            i.CustomerTaxCondition,
            i.CustomerAddress,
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
            i.Total,
            i.Cae,
            i.CaeDueDate,
            i.QrUrl,
            i.Status,
            i.AfipRawResponse,
            i.Notes,
            i.Items.Select(item => new InvoiceItemDto(
                item.Id,
                item.ProductId,
                item.Code,
                item.Description,
                item.Quantity,
                item.UnitPrice,
                item.VatRate,
                item.NetSubtotal,
                item.VatAmount,
                item.Total,
                item.RemitoItemId,
                item.OrderLineId)).ToList(),
            i.CreatedAtUtc,
            i.FiscalConcept,
            i.ServiceFrom,
            i.ServiceTo,
            i.AssociatedInvoiceId,
            i.PaidInForeignCurrency,
            i.ExchangeRateType,
            i.ExchangeDifferenceImputationId,
            i.FceCbu,
            i.FceAlias,
            i.FceTransferMode,
            i.FceCancellation,
            CancelReason: i.CancelReason,
            CancelledBy: i.CancelledBy,
            CancelledAtUtc: i.CancelledAtUtc);
    }

}

internal sealed record ExchangeDifferenceRow(Guid InvoiceId, decimal? ExchangeDifferenceArs);
