using LealControl.BuildingBlocks.Results;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Accounting.Contracts.Posting;
using LealControl.Modules.Finance.Application;
using LealControl.Modules.Finance.Application.Collections;
using LealControl.Modules.Sales.Contracts.Balances;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LealControl.Modules.Finance.Infrastructure;

internal sealed class CreateCollectionReceiptCommandHandler
    : IRequestHandler<CreateCollectionReceiptCommand, Result<CreatedCollectionReceiptDto>>
{
    private readonly FinanceDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IAccountingPostingGateway _accounting;
    private readonly ILoggerFactory _loggerFactory;
    private readonly IInvoiceBalances _balances;

    public CreateCollectionReceiptCommandHandler(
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

    public async Task<Result<CreatedCollectionReceiptDto>> Handle(
        CreateCollectionReceiptCommand body,
        CancellationToken ct)
    {
        var validated = CreateCollectionReceiptValidator.Validate(body);
        if (validated.IsFailure)
        {
            return Result.Failure<CreatedCollectionReceiptDto>(validated.Error);
        }

        var snapshot = validated.Value;
        var tenantId = _tenant.TenantId.Value;
        await using var turn = await FinanceLock.AcquireAsync(_db, tenantId, ct);
        await FinanceConcepts.EnsureBaseConceptsAsync(_db, tenantId, ct);

        var lines = snapshot.Lines;
        var imputations = snapshot.Imputations;
        var totalLinesAmount = snapshot.TotalLinesAmount;
        var totalImputedAmount = snapshot.TotalImputedAmount;
        var advanceAmount = snapshot.AdvanceAmount;
        var currency = snapshot.Currency;
        var description = snapshot.Description;

        var compensationLines = lines
            .Where(l => string.Equals(l.Method?.Trim(), "Compensation", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (compensationLines.Count > 0)
        {
            if (!body.CustomerId.HasValue)
            {
                return Result.Failure<CreatedCollectionReceiptDto>(
                    FinanceErrors.Validation("Finance.Receipt.CompensationCustomerRequired", "Indicá el cliente/proveedor para registrar una compensación."));
            }
            if (compensationLines.Any(l => !l.PurchaseInvoiceId.HasValue || l.Amount <= 0))
            {
                return Result.Failure<CreatedCollectionReceiptDto>(
                    FinanceErrors.Validation("Finance.Receipt.CompensationInvoiceRequired", "Elegí la factura de compra a compensar y un importe mayor a cero."));
            }
        }

        if (await BalanceProblemAsync(body, snapshot, compensationLines, tenantId, ct) is { } balanceProblem)
            return Result.Failure<CreatedCollectionReceiptDto>(FinanceErrors.Validation("Finance.Receipt.InvoiceBalance", balanceProblem));

        // Un cheque entra en un solo recibo, por su importe.
        var chequeUses = lines.Where(l => l.ChequeId.HasValue).Select(l => (Id: l.ChequeId!.Value, l.Amount, Currency: string.IsNullOrWhiteSpace(l.Currency) ? currency : l.Currency.Trim().ToUpperInvariant())).ToList();
        if (lines.Count == 0 && body.ChequeId is { } singleCheque) chequeUses.Add((singleCheque, totalLinesAmount, currency));
        if (chequeUses.GroupBy(c => c.Id).Any(g => g.Count() > 1))
            return Result.Failure<CreatedCollectionReceiptDto>(FinanceErrors.Validation("Finance.Receipt.Cheque", "El mismo cheque está cargado dos veces en el recibo."));
        foreach (var use in chequeUses)
        {
            var cheque = await _db.ReceivedCheques.AsNoTracking().SingleOrDefaultAsync(x => x.Id == use.Id && x.TenantId == tenantId, ct);
            if (ChequeWorkflow.CannotCollect(cheque, use.Amount, use.Currency) is { } chequeProblem)
                return Result.Failure<CreatedCollectionReceiptDto>(FinanceErrors.Validation("Finance.Receipt.Cheque", chequeProblem));
        }

        // Facturas Proforma (X): se cobran y entran en cuenta corriente, pero se mantienen excluidas de Contabilidad.
        var excludeFromAccounting = false;
        var targetInvoiceIds = imputations.Count > 0
            ? imputations.Select(i => i.InvoiceId).Distinct().ToList()
            : (body.InvoiceId.HasValue ? [body.InvoiceId.Value] : []);
        if (targetInvoiceIds.Count > 0 && _db.Database.IsRelational())
        {
            var salesExists = await _db.Database
                .SqlQuery<bool>($"""SELECT to_regclass('sales.invoices') IS NOT NULL AS "Value" """)
                .SingleAsync(ct);
            if (salesExists)
            {
                var invoiceTypes = await _db.Database
                    .SqlQuery<string>($"""
                        SELECT "InvoiceType" AS "Value"
                        FROM sales.invoices
                        WHERE "TenantId" = {tenantId} AND "Id" = ANY({targetInvoiceIds.ToArray()})
                        """)
                    .ToListAsync(ct);
                var hasProforma = invoiceTypes.Any(t => string.Equals(t, "Proforma", StringComparison.OrdinalIgnoreCase));
                var hasFiscal = invoiceTypes.Any(t => !string.Equals(t, "Proforma", StringComparison.OrdinalIgnoreCase));
                if (hasProforma && hasFiscal)
                {
                    return Result.Failure<CreatedCollectionReceiptDto>(
                        FinanceErrors.Validation("Finance.Receipt.MixedProformaAndFiscal",
                            "Las facturas Proforma (X) deben cobrarse en un recibo separado de las facturas fiscales para mantenerlas excluidas de Contabilidad."));
                }
                if (hasProforma && !hasFiscal && advanceAmount <= 0.01m)
                {
                    excludeFromAccounting = true;
                }
            }
        }
        if (!excludeFromAccounting && compensationLines.Count > 0 && _db.Database.IsRelational())
        {
            var purchasesExists = await _db.Database
                .SqlQuery<bool>($"""SELECT to_regclass('purchases.purchase_invoices') IS NOT NULL AS "Value" """)
                .SingleAsync(ct);
            if (purchasesExists)
            {
                var purchaseIds = compensationLines.Select(l => l.PurchaseInvoiceId!.Value).Distinct().ToArray();
                var purchaseTypes = await _db.Database
                    .SqlQuery<string>($"""
                        SELECT "InvoiceType" AS "Value"
                        FROM purchases.purchase_invoices
                        WHERE "TenantId" = {tenantId} AND "Id" = ANY({purchaseIds})
                        """)
                    .ToListAsync(ct);
                if (purchaseTypes.Any(t => string.Equals(t, "X", StringComparison.OrdinalIgnoreCase)))
                {
                    excludeFromAccounting = true;
                }
            }
        }

        var receiptId = Guid.NewGuid();
        var number = await FinanceDocumentSequences.NextNumberAsync(_db, tenantId, "RC", "RC-0001", ct);
        var mainAccountId = body.AccountId ?? lines.FirstOrDefault(l => l.AccountId.HasValue)?.AccountId ?? Guid.Empty;

        var receipt = new CollectionReceipt
        {
            Id = receiptId,
            TenantId = tenantId,
            AccountId = mainAccountId,
            CustomerId = body.CustomerId,
            InvoiceId = body.InvoiceId ?? imputations.FirstOrDefault()?.InvoiceId,
            ReceiptNumber = number,
            Amount = totalLinesAmount,
            AdvanceAmount = advanceAmount,
            Currency = currency,
            InvoiceAmount = totalImputedAmount > 0 ? totalImputedAmount : body.InvoiceAmount,
            InvoiceCurrency = body.InvoiceCurrency?.Trim().ToUpperInvariant(),
            InvoiceExchangeRate = body.InvoiceExchangeRate,
            PaymentExchangeRate = body.PaymentExchangeRate,
            SuggestedAdjustmentArs = body.SuggestedAdjustmentArs,
            SuggestedAdjustmentType = body.SuggestedAdjustmentType?.Trim(),
            ReceiptDateUtc = body.ReceiptDateUtc,
            Description = description,
            Status = "Confirmed",
            CreatedAtUtc = DateTime.UtcNow
        };

        _db.CollectionReceipts.Add(receipt);

        if (lines.Count > 0)
        {
            var conceptId = await _db.FinancialConcepts
                .Where(x => x.TenantId == tenantId && (x.Code == "COBRO_CLIENTE" || x.Code == "COBRO_CLIENTES"))
                .Select(x => (Guid?)x.Id)
                .SingleOrDefaultAsync(ct);

            foreach (var line in lines)
            {
                var lineId = Guid.NewGuid();
                var lineCurrency = string.IsNullOrWhiteSpace(line.Currency) ? currency : line.Currency.Trim().ToUpperInvariant();
                var lineMethod = line.Method.Trim();

                _db.CollectionReceiptLines.Add(new CollectionReceiptLine
                {
                    Id = lineId,
                    TenantId = tenantId,
                    ReceiptId = receiptId,
                    Method = lineMethod,
                    Amount = line.Amount,
                    Currency = lineCurrency,
                    AccountId = line.AccountId,
                    BankMovementId = line.MovementId,
                    ChequeId = line.ChequeId,
                    ConceptId = line.ConceptId,
                    RetentionType = line.RetentionType?.Trim(),
                    // Convenio Multilateral: jurisdicción de la retención de IIBB (901 a 924).
                    Jurisdiction = SufferedTaxes.Jurisdictions.ContainsKey(line.Jurisdiction?.Trim() ?? "") ? line.Jurisdiction!.Trim() : null,
                    RetentionCertificate = line.RetentionCertificate?.Trim(),
                    Notes = line.Notes?.Trim(),
                    CreatedAtUtc = DateTime.UtcNow
                });

                if (line.MovementId.HasValue)
                {
                    var (ok, linkError, movement) = await FinanceMovementLinkValidator.ValidateForCollectionAsync(
                        _db, tenantId, line.MovementId.Value, line.ConceptId, ct);
                    if (!ok)
                    {
                        return Result.Failure<CreatedCollectionReceiptDto>(
                            FinanceErrors.Validation("Finance.Receipt.InvalidMovement", linkError!));
                    }
                    if (line.Amount > movement!.Amount + 0.01m)
                        return Result.Failure<CreatedCollectionReceiptDto>(FinanceErrors.Validation("Finance.Receipt.InvalidMovement",
                            $"El movimiento del banco es de {WithholdingCalculator.M(movement.Amount)}: no alcanza para cobrar {WithholdingCalculator.M(line.Amount)}."));

                    movement!.ReconciliationStatus = FinancialReconciliationStatus.Reconciled;
                    movement.LinkedEntityType = "CollectionReceipt";
                    movement.LinkedEntityId = receiptId;
                    if (line.ConceptId.HasValue && line.ConceptId != Guid.Empty)
                        movement.ConceptId = line.ConceptId;
                }
                else if ((lineMethod.Equals("BankTransfer", StringComparison.OrdinalIgnoreCase) ||
                         lineMethod.Equals("Cash", StringComparison.OrdinalIgnoreCase) ||
                         lineMethod.Equals("Transferencia", StringComparison.OrdinalIgnoreCase) ||
                         lineMethod.Equals("Efectivo", StringComparison.OrdinalIgnoreCase)) && line.AccountId.HasValue)
                {
                    var account = await _db.Accounts.SingleOrDefaultAsync(
                        x => x.Id == line.AccountId.Value && x.TenantId == tenantId && x.IsActive, ct);
                    if (account is null)
                    {
                        return Result.Failure<CreatedCollectionReceiptDto>(
                            FinanceErrors.Validation("Finance.Receipt.AccountNotFound", "Cuenta financiera inexistente o inactiva."));
                    }

                    var movement = new FinancialMovement
                    {
                        Id = Guid.NewGuid(),
                        TenantId = tenantId,
                        AccountId = line.AccountId.Value,
                        Kind = FinancialMovementKind.Credit,
                        Amount = line.Amount,
                        Currency = lineCurrency,
                        OperationDateUtc = body.ReceiptDateUtc,
                        Description = $"Cobro a cliente ({number}) - {description}",
                        ExternalReference = number,
                        ConceptId = line.ConceptId ?? conceptId,
                        LinkedEntityType = "CollectionReceipt",
                        LinkedEntityId = receiptId,
                        CreatedAtUtc = DateTime.UtcNow
                    };
                    FinanceSystemMovementHelper.ApplySystemDefaults(movement, account);
                    _db.Movements.Add(movement);
                }

                if (line.ChequeId.HasValue)
                {
                    var cheque = await _db.ReceivedCheques.SingleOrDefaultAsync(
                        x => x.Id == line.ChequeId.Value && x.TenantId == tenantId, ct);
                    if (cheque != null)
                    {
                        cheque.CollectionReceiptId = receiptId;
                        cheque.CustomerId = body.CustomerId;
                        cheque.Notes = string.IsNullOrWhiteSpace(cheque.Notes)
                            ? $"Aplicado en Recibo {number}"
                            : $"{cheque.Notes} | Recibo {number}";
                    }
                }
            }
        }
        else
        {
            var cheque = body.ChequeId is null
                ? null
                : await _db.ReceivedCheques.SingleOrDefaultAsync(x => x.Id == body.ChequeId && x.TenantId == tenantId, ct);
            if (cheque is not null) cheque.CollectionReceiptId = receiptId;

            var movement = body.MovementId is null
                ? null
                : await _db.Movements.SingleOrDefaultAsync(x => x.Id == body.MovementId && x.TenantId == tenantId, ct);
            if (movement is not null)
            {
                movement.ReconciliationStatus = FinancialReconciliationStatus.Reconciled;
                movement.LinkedEntityType = "CollectionReceipt";
                movement.LinkedEntityId = receiptId;
            }
            else if (body.AccountId.HasValue && cheque is null)
            {
                var conceptId = await _db.FinancialConcepts
                    .Where(x => x.TenantId == tenantId && x.Code == "COBRO_CLIENTE")
                    .Select(x => (Guid?)x.Id)
                    .SingleOrDefaultAsync(ct);
                _db.Movements.Add(new FinancialMovement
                {
                    Id = Guid.NewGuid(),
                    TenantId = tenantId,
                    AccountId = body.AccountId.Value,
                    Kind = FinancialMovementKind.Credit,
                    Amount = totalLinesAmount,
                    Currency = currency,
                    OperationDateUtc = body.ReceiptDateUtc,
                    Description = description,
                    ExternalReference = number,
                    ConceptId = conceptId,
                    ClassificationStatus = FinancialClassificationStatus.Confirmed,
                    ClassifiedAtUtc = DateTime.UtcNow,
                    LinkedEntityType = "CollectionReceipt",
                    LinkedEntityId = receiptId,
                    ReconciliationStatus = FinancialReconciliationStatus.Reconciled,
                    CreatedAtUtc = DateTime.UtcNow
                });
            }
        }

        foreach (var imp in imputations)
        {
            decimal? usd = imp.AmountUsd is > 0m && imp.InvoiceExchangeRate is > 0m && imp.PaymentExchangeRate is > 0m
                ? Math.Round(imp.AmountUsd.Value, 2) : null;
            // Cobro en dólares de una factura en dólares: no hay nota que documentar, pero la cotización de la
            // factura queda guardada para contabilizar la diferencia de cambio realizada.
            var sameForeignCurrency = usd is null && currency != "ARS" && imp.InvoiceExchangeRate is > 1m;
            _db.CollectionReceiptImputations.Add(new CollectionReceiptImputation
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                ReceiptId = receiptId,
                InvoiceId = imp.InvoiceId,
                InvoiceNumber = imp.InvoiceNumber.Trim(),
                InvoiceTotal = imp.InvoiceTotal,
                AmountImputed = imp.AmountImputed,
                AmountUsd = usd,
                InvoiceExchangeRate = usd is not null || sameForeignCurrency ? imp.InvoiceExchangeRate : null,
                PaymentExchangeRate = usd is not null ? imp.PaymentExchangeRate : sameForeignCurrency ? body.PaymentExchangeRate : null,
                // Diferencia de cambio realizada sobre los USD cancelados; se recalcula acá, no se confía en el cliente.
                ExchangeDifferenceArs = usd is null ? null
                    : Math.Round(usd.Value * (imp.PaymentExchangeRate!.Value - imp.InvoiceExchangeRate!.Value), 2),
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        if (advanceAmount > 0.01m && body.CustomerId.HasValue)
        {
            _db.CustomerAdvances.Add(new CustomerAdvance
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                CustomerId = body.CustomerId.Value,
                CollectionReceiptId = receiptId,
                Amount = advanceAmount,
                RemainingAmount = advanceAmount,
                Currency = currency,
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        // Compensación Cliente / Proveedor: genera en la misma transacción la Orden de Pago espejo sin mover bancos ni cajas.
        if (compensationLines.Count > 0 && body.CustomerId.HasValue)
        {
            var opId = Guid.NewGuid();
            var opNumber = await FinanceDocumentSequences.NextNumberAsync(_db, tenantId, "OP", "OP-0001", ct);
            var compTotal = compensationLines.Sum(l => l.Amount);
            _db.PaymentOrders.Add(new PaymentOrder
            {
                Id = opId,
                TenantId = tenantId,
                SupplierId = body.CustomerId.Value,
                SupplierName = description,
                OrderNumber = opNumber,
                Amount = compTotal,
                AdvanceAmount = 0m,
                Currency = currency,
                PaymentDateUtc = body.ReceiptDateUtc,
                Notes = $"COMPENSACION:{receiptId} | Compensación con Recibo {number}",
                Status = "Confirmed",
                CreatedAtUtc = DateTime.UtcNow
            });
            foreach (var comp in compensationLines)
            {
                var compCurrency = string.IsNullOrWhiteSpace(comp.Currency) ? currency : comp.Currency.Trim().ToUpperInvariant();
                var invNumber = string.IsNullOrWhiteSpace(comp.PurchaseInvoiceNumber) ? "FC-COMP" : comp.PurchaseInvoiceNumber.Trim();
                _db.PaymentOrderLines.Add(new PaymentOrderLine
                {
                    Id = Guid.NewGuid(),
                    TenantId = tenantId,
                    PaymentOrderId = opId,
                    Method = "Compensation",
                    Amount = comp.Amount,
                    Currency = compCurrency,
                    Notes = $"Compensación Recibo {number} · {invNumber}",
                    CreatedAtUtc = DateTime.UtcNow
                });
                _db.PaymentOrderImputations.Add(new PaymentOrderImputation
                {
                    Id = Guid.NewGuid(),
                    TenantId = tenantId,
                    PaymentOrderId = opId,
                    PurchaseInvoiceId = comp.PurchaseInvoiceId!.Value,
                    InvoiceNumber = invNumber,
                    InvoiceTotal = comp.PurchaseInvoiceTotal ?? comp.Amount,
                    AmountImputed = comp.Amount,
                    CreatedAtUtc = DateTime.UtcNow
                });
            }
        }

        var pendingAccounts = _db.ChangeTracker.Entries<FinancialMovement>()
            .Where(e => e.State == EntityState.Added && e.Entity.Origin == FinancialMovementOrigin.System
                && e.Entity.ReconciliationStatus == FinancialReconciliationStatus.PendingBank)
            .Select(e => e.Entity.AccountId).ToList();
        await _db.SaveChangesAsync(ct);
        // Si el extracto con este movimiento ya estaba importado, se une ahora (queda un solo movimiento conciliado).
        await FinanceAutoMatch.TryMatchAccountsAsync(_db, tenantId, pendingAccounts, ct);

        if (!excludeFromAccounting)
        {
            var savedLines = await _db.CollectionReceiptLines.AsNoTracking()
                .Where(x => x.ReceiptId == receiptId && x.TenantId == tenantId)
                .ToListAsync(ct);
            await FinanceAccountingPublisher.TryPostCollectionReceiptAsync(
                _accounting, _db, receipt, savedLines, _loggerFactory.CreateLogger("FinanceAccounting"), ct);
        }

        return Result.Success(new CreatedCollectionReceiptDto(receiptId, number, "Confirmed", advanceAmount));
    }

    /// <summary>Saldo, cliente y estado de cada factura que se cobra (y de las de compra que se compensan), al momento de guardar.</summary>
    private async Task<string?> BalanceProblemAsync(CreateCollectionReceiptCommand body, ValidatedCollectionReceipt snapshot,
        IReadOnlyList<CollectionReceiptLineInput> compensationLines, Guid tenantId, CancellationToken ct)
    {
        var items = snapshot.Imputations
            .Select(i => new InvoiceApplicationItem(i.InvoiceId, i.AmountImputed, i.AmountUsd, i.PaymentExchangeRate ?? body.PaymentExchangeRate)).ToList();
        if (items.Count == 0 && body.InvoiceId is { } single)
            items.Add(new InvoiceApplicationItem(single, snapshot.TotalLinesAmount,
                string.Equals(body.InvoiceCurrency?.Trim(), "USD", StringComparison.OrdinalIgnoreCase) ? body.InvoiceAmount : null, body.PaymentExchangeRate));
        if (items.Count > 0 && await _balances.ReceivablesAsync(tenantId, items.Select(i => i.InvoiceId).Distinct().ToList(), ct) is { } receivables
            && InvoiceApplication.Problem(receivables, items, body.CustomerId, snapshot.Currency, purchases: false) is { } problem)
            return problem;

        if (compensationLines.Count == 0) return null;
        var compensated = compensationLines.Select(l => new InvoiceApplicationItem(l.PurchaseInvoiceId!.Value, l.Amount)).ToList();
        return await _balances.PayablesAsync(tenantId, compensated.Select(i => i.InvoiceId).Distinct().ToList(), ct) is { } payables
            ? InvoiceApplication.Problem(payables, compensated, body.CustomerId, snapshot.Currency, purchases: true)
            : null;
    }
}
