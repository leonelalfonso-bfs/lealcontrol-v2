using LealControl.BuildingBlocks.Results;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Accounting.Contracts.Posting;
using LealControl.Modules.Finance.Application;
using LealControl.Modules.Finance.Application.Payments;
using LealControl.Modules.Sales.Contracts.Balances;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LealControl.Modules.Finance.Infrastructure;

internal sealed class CreatePaymentOrderCommandHandler
    : IRequestHandler<CreatePaymentOrderCommand, Result<CreatedPaymentOrderDto>>
{
    private readonly FinanceDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IAccountingPostingGateway _accounting;
    private readonly ILoggerFactory _loggerFactory;
    private readonly IInvoiceBalances _balances;

    public CreatePaymentOrderCommandHandler(
        FinanceDbContext db,
        ITenantContext tenant,
        IAccountingPostingGateway accounting,
        ILoggerFactory loggerFactory,
        IInvoiceBalances balances)
    {
        _db = db;
        _tenant = tenant;
        _accounting = accounting;
        _loggerFactory = loggerFactory;
        _balances = balances;
    }

    public async Task<Result<CreatedPaymentOrderDto>> Handle(
        CreatePaymentOrderCommand body,
        CancellationToken ct)
    {
        var validated = CreatePaymentOrderValidator.Validate(body);
        if (validated.IsFailure)
        {
            return Result.Failure<CreatedPaymentOrderDto>(validated.Error);
        }

        var snapshot = validated.Value;
        var tenantId = _tenant.TenantId.Value;
        await using var turn = await FinanceLock.AcquireAsync(_db, tenantId, ct);
        var currency = snapshot.Currency;
        var lines = snapshot.Lines;
        var imputations = snapshot.Imputations;
        var totalLinesAmount = snapshot.TotalLinesAmount;
        var advanceAmount = snapshot.AdvanceAmount;
        var supplierName = snapshot.SupplierName;

        // Saldo, proveedor y estado de cada factura al momento de guardar: no se paga una anulada, de otro proveedor ni dos veces.
        var invoiceIds = imputations.Select(i => i.PurchaseInvoiceId).Distinct().ToList();
        var payables = invoiceIds.Count > 0 ? await _balances.PayablesAsync(tenantId, invoiceIds, ct) : null;
        if (payables is not null && InvoiceApplication.Problem(payables,
                imputations.Select(i => new InvoiceApplicationItem(i.PurchaseInvoiceId, i.AmountImputed, i.AmountUsd, body.PaymentExchangeRate)),
                body.SupplierId, currency, purchases: true) is { } problem)
            return Result.Failure<CreatedPaymentOrderDto>(Error.Validation("PaymentOrder.InvoiceBalance", problem));

        var orderId = Guid.NewGuid();

        // Las retenciones se calculan y se guardan en pesos, aunque el pago sea en dólares.
        var fx = currency == "ARS" ? 1m : body.PaymentExchangeRate ?? 1m;
        // Retención de Ganancias (RG 830): el servidor la vuelve a calcular y el renglón de retención tiene que coincidir.
        var ganLines = lines.Where(l => string.Equals(l.RetentionType?.Trim(), FinanceWithholdings.RetentionType, StringComparison.OrdinalIgnoreCase)).ToList();
        var withholding = body.SupplierId is { } supplierForTax
            ? await FinanceWithholdings.ComputeAsync(_db, tenantId, supplierForTax, body.PaymentDateUtc, totalLinesAmount * fx,
                imputations.Select(i => new WithholdingImputation(i.PurchaseInvoiceId, i.AmountImputed * fx)).ToList(), null, ct)
            : null;
        var expected = withholding?.Result.Amount ?? 0m;
        if (Math.Abs(ganLines.Sum(l => l.Amount) - expected / fx) > 0.01m)
            return Result.Failure<CreatedPaymentOrderDto>(Error.Validation("PaymentOrder.Withholding",
                expected > 0
                    ? $"Corresponde retener Ganancias por $ {WithholdingCalculator.M(expected)} ({withholding!.Value.Result.Detail}). Recalculá la retención."
                    : "A este pago no le corresponde retención de Ganancias: sacá el renglón de retención."));

        // Un cheque propio se entrega en una sola orden de pago.
        var chequeIds = (body.Lines ?? []).Where(l => l.ChequeId.HasValue).Select(l => l.ChequeId!.Value).ToList();
        if (chequeIds.Count > 0 && await _db.ReceivedCheques.AnyAsync(x => x.TenantId == tenantId && chequeIds.Contains(x.Id) && x.PaymentOrderId != null, ct))
            return Result.Failure<CreatedPaymentOrderDto>(Error.Validation("PaymentOrder.Cheque", "Uno de los cheques ya está en otra orden de pago."));
        // Endosar: el cheque de terceros tiene que haber entrado por un recibo de cobranza.
        var loose = chequeIds.Count == 0 ? null : await _db.ReceivedCheques.AsNoTracking()
            .FirstOrDefaultAsync(x => x.TenantId == tenantId && chequeIds.Contains(x.Id) && x.Direction == ChequeDirection.Received && x.CollectionReceiptId == null, ct);
        if (loose is not null)
            return Result.Failure<CreatedPaymentOrderDto>(Error.Validation("PaymentOrder.Cheque", ChequeWorkflow.MissingDocument(loose)!));

        foreach (var use in lines.Where(l => l.ChequeId.HasValue))
        {
            var cheque = await _db.ReceivedCheques.AsNoTracking().SingleOrDefaultAsync(x => x.Id == use.ChequeId!.Value && x.TenantId == tenantId, ct);
            if (ChequeWorkflow.CannotPayWith(cheque, use.Amount) is { } chequeProblem)
                return Result.Failure<CreatedPaymentOrderDto>(Error.Validation("PaymentOrder.Cheque", chequeProblem));
        }
        if (chequeIds.Count != chequeIds.Distinct().Count())
            return Result.Failure<CreatedPaymentOrderDto>(Error.Validation("PaymentOrder.Cheque", "El mismo cheque está cargado dos veces en la orden."));

        var number = await FinanceDocumentSequences.NextNumberAsync(_db, tenantId, "OP", "OP-0001", ct);
        string? certificate = null;
        if (withholding is { } w)
        {
            if (w.Result.Amount > 0)
                certificate = await FinanceDocumentSequences.NextNumberAsync(_db, tenantId, "RETGAN", "RG-0001", ct);
            _db.Withholdings.Add(new Withholding
            {
                Id = Guid.NewGuid(), TenantId = tenantId, PaymentOrderId = orderId, PaymentOrderNumber = number, SupplierId = body.SupplierId!.Value,
                SupplierName = supplierName, SupplierTaxId = body.SupplierTaxId?.Trim() ?? "", Condition = w.Profile.Condition,
                RegimeCode = w.Regime.Code, RegimeName = w.Regime.Name, Date = body.PaymentDateUtc, PaymentAmount = decimal.Round(totalLinesAmount * fx, 2),
                Base = w.Result.Base, PriorBase = w.Result.PriorBase, PriorWithheld = w.Result.PriorWithheld, NonTaxableAmount = w.Result.NonTaxable,
                Rate = w.Result.Rate, Amount = w.Result.Amount, CertificateNumber = certificate, Status = "Active", CreatedAtUtc = DateTime.UtcNow
            });
        }

        var order = new PaymentOrder
        {
            Id = orderId,
            TenantId = tenantId,
            SupplierId = body.SupplierId,
            SupplierName = supplierName,
            SupplierTaxId = body.SupplierTaxId?.Trim(),
            OrderNumber = number,
            Amount = totalLinesAmount,
            AdvanceAmount = advanceAmount,
            Currency = currency,
            PaymentExchangeRate = body.PaymentExchangeRate is > 1m ? body.PaymentExchangeRate : null,
            PaymentDateUtc = body.PaymentDateUtc,
            Notes = body.Notes?.Trim(),
            Status = "Confirmed",
            CreatedAtUtc = DateTime.UtcNow
        };

        _db.PaymentOrders.Add(order);

        foreach (var line in lines)
        {
            var lineId = Guid.NewGuid();
            var lineCurrency = string.IsNullOrWhiteSpace(line.Currency) ? currency : line.Currency.Trim().ToUpperInvariant();

            _db.PaymentOrderLines.Add(new PaymentOrderLine
            {
                Id = lineId,
                TenantId = tenantId,
                PaymentOrderId = orderId,
                Method = line.Method.Trim(),
                Amount = line.Amount,
                Currency = lineCurrency,
                AccountId = line.AccountId,
                BankMovementId = line.BankMovementId,
                ChequeId = line.ChequeId,
                ConceptId = line.ConceptId,
                RetentionType = line.RetentionType?.Trim(),
                RetentionCertificate = string.Equals(line.RetentionType?.Trim(), FinanceWithholdings.RetentionType, StringComparison.OrdinalIgnoreCase)
                    ? certificate : line.RetentionCertificate?.Trim(),
                Notes = line.Notes?.Trim(),
                CreatedAtUtc = DateTime.UtcNow
            });

            if (line.BankMovementId.HasValue)
            {
                var (ok, linkError, movement) = await FinanceMovementLinkValidator.ValidateForPaymentAsync(
                    _db, tenantId, line.BankMovementId.Value, line.ConceptId, ct);
                if (!ok)
                {
                    return Result.Failure<CreatedPaymentOrderDto>(
                        FinanceErrors.Validation("Finance.Payment.InvalidMovement", linkError!));
                }
                if (line.Amount > movement!.Amount + 0.01m)
                    return Result.Failure<CreatedPaymentOrderDto>(FinanceErrors.Validation("Finance.Payment.InvalidMovement",
                        $"El movimiento del banco es de {WithholdingCalculator.M(movement.Amount)}: no alcanza para pagar {WithholdingCalculator.M(line.Amount)}."));

                movement!.ReconciliationStatus = FinancialReconciliationStatus.Reconciled;
                movement.LinkedEntityType = "PaymentOrder";
                movement.LinkedEntityId = orderId;
                if (line.ConceptId.HasValue && line.ConceptId != Guid.Empty)
                    movement.ConceptId = line.ConceptId;
            }
            else if ((line.Method == "BankTransfer" || line.Method == "Cash") && line.AccountId.HasValue)
            {
                var account = await _db.Accounts.SingleOrDefaultAsync(
                    x => x.Id == line.AccountId.Value && x.TenantId == tenantId && x.IsActive, ct);
                if (account != null)
                {
                    var conceptId = await _db.FinancialConcepts
                        .Where(x => x.TenantId == tenantId && (x.Code == "PAGO_PROVEEDOR" || x.Code == "PAGO_PROVEEDORES"))
                        .Select(x => (Guid?)x.Id)
                        .SingleOrDefaultAsync(ct);

                    var paymentMovement = new FinancialMovement
                    {
                        Id = Guid.NewGuid(),
                        TenantId = tenantId,
                        AccountId = line.AccountId.Value,
                        Kind = FinancialMovementKind.Debit,
                        Amount = line.Amount,
                        Currency = lineCurrency,
                        OperationDateUtc = body.PaymentDateUtc,
                        Description = $"Pago a proveedor {supplierName} ({number})",
                        ExternalReference = number,
                        ConceptId = line.ConceptId ?? conceptId,
                        LinkedEntityType = "PaymentOrder",
                        LinkedEntityId = orderId,
                        CreatedAtUtc = DateTime.UtcNow
                    };
                    FinanceSystemMovementHelper.ApplySystemDefaults(paymentMovement, account);
                    _db.Movements.Add(paymentMovement);
                }
            }

            if ((line.Method == "ChequeOwn" || line.Method == "ChequeThirdParty" || line.Method == "Cheque") && line.ChequeId.HasValue)
            {
                var cheque = await _db.ReceivedCheques.SingleOrDefaultAsync(
                    x => x.Id == line.ChequeId.Value && x.TenantId == tenantId, ct);
                if (cheque != null)
                {
                    if (line.Method == "ChequeOwn" || cheque.Direction == ChequeDirection.Issued)
                    {
                        cheque.Direction = ChequeDirection.Issued;
                        cheque.Status = ReceivedChequeStatus.Issued;
                        cheque.SupplierId = body.SupplierId;
                        cheque.PaymentOrderId = orderId;
                        cheque.BankAccountId = line.AccountId ?? cheque.BankAccountId;
                    }
                    else
                    {
                        // Endoso de un cheque de cartera: queda registrado a qué proveedor y en qué orden.
                        cheque.Status = ReceivedChequeStatus.UsedForPayment;
                        cheque.SupplierId = body.SupplierId;
                        cheque.PaymentOrderId = orderId;
                    }
                    cheque.Notes = string.IsNullOrWhiteSpace(cheque.Notes)
                        ? $"Entregado en OP {number} a {supplierName}"
                        : $"{cheque.Notes} | Entregado en OP {number}";
                }
            }
            else if (line.Method == "ChequeOwn" && !line.ChequeId.HasValue && line.AccountId.HasValue)
            {
                var issued = new ReceivedCheque
                {
                    Id = Guid.NewGuid(),
                    TenantId = tenantId,
                    CheckNumber = $"OP-{number}",
                    Amount = line.Amount,
                    Currency = lineCurrency,
                    Direction = ChequeDirection.Issued,
                    Status = ReceivedChequeStatus.Issued,
                    SupplierId = body.SupplierId,
                    PaymentOrderId = orderId,
                    BankAccountId = line.AccountId,
                    DueDateUtc = body.PaymentDateUtc,
                    Notes = $"Emitido en OP {number} · {supplierName}",
                    CreatedAtUtc = DateTime.UtcNow
                };
                _db.ReceivedCheques.Add(issued);
            }
        }

        foreach (var imp in imputations)
            _db.PaymentOrderImputations.Add(InvoiceApplication.ToImputation(orderId, tenantId, imp.PurchaseInvoiceId, imp.InvoiceNumber.Trim(), imp.InvoiceTotal,
                new InvoiceApplicationItem(imp.PurchaseInvoiceId, imp.AmountImputed, imp.AmountUsd, body.PaymentExchangeRate),
                payables?.GetValueOrDefault(imp.PurchaseInvoiceId), currency));

        var pendingAccounts = _db.ChangeTracker.Entries<FinancialMovement>()
            .Where(e => e.State == EntityState.Added && e.Entity.Origin == FinancialMovementOrigin.System
                && e.Entity.ReconciliationStatus == FinancialReconciliationStatus.PendingBank)
            .Select(e => e.Entity.AccountId).ToList();
        await _db.SaveChangesAsync(ct);
        // Si el extracto con este movimiento ya estaba importado, se une ahora (queda un solo movimiento conciliado).
        await FinanceAutoMatch.TryMatchAccountsAsync(_db, tenantId, pendingAccounts, ct);

        var savedLines = await _db.PaymentOrderLines.AsNoTracking()
            .Where(x => x.PaymentOrderId == orderId && x.TenantId == tenantId)
            .ToListAsync(ct);
        await FinanceAccountingPublisher.TryPostPaymentOrderAsync(
            _accounting, _db, order, savedLines, _loggerFactory.CreateLogger("FinanceAccounting"), ct);

        return Result.Success(new CreatedPaymentOrderDto(orderId, number, "Confirmed", advanceAmount));
    }
}
