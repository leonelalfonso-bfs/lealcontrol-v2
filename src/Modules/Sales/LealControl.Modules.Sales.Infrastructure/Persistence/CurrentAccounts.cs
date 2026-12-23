using System.Globalization;
using LealControl.BuildingBlocks.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Sales.Infrastructure.Persistence;

public sealed record CurrentAccountSummary(
    Guid EntityId,
    int SalesDocuments, decimal BilledSalesArs, decimal BilledSalesUsd, decimal CollectedSalesArs,
    decimal CollectedSalesUsd, decimal ReceivableBalance, decimal ReceivableBalanceUsd,
    decimal PendingDifferencesArs,
    int PurchaseDocuments, decimal BilledPurchasesArs, decimal BilledPurchasesUsd, decimal PaidPurchasesArs,
    decimal PaidPurchasesUsd, decimal PayableBalance, decimal PayableBalanceUsd, decimal NetBalance,
    decimal PendingSupplierDifferencesArs);

/// <summary>
/// Diferencia de cambio de una imputación todavía sin su ND/NC. En ventas la nota se emite; en compras la manda el proveedor.
/// ClosedReason: se decidió no pedir ni emitir la nota.
/// </summary>
public sealed record PendingDifferenceDto(
    Guid ImputationId, Guid InvoiceId, string ReceiptNumber, DateTime Date,
    decimal AmountUsd, decimal InvoiceRate, decimal PaymentRate, decimal DifferenceArs,
    bool IsPurchase = false, string? ClosedReason = null, string? ClosedBy = null);

public sealed record CurrentAccountMovement(
    DateTime Date, string Type, string Number, string Description, string? OriginalAmount,
    decimal Debit, decimal Credit, decimal Balance, string? DocumentBalance, string Source, bool Muted,
    PendingDifferenceDto? Pending);

/// <summary>
/// Cuenta corriente de clientes y proveedores en pesos, calculada en el servidor.
/// Facturas en dólares se valúan a su cotización de emisión; los recibos, a su cotización
/// de cobro; las diferencias de cambio sin documentar suman al saldo hasta emitir su nota.
/// Con los proveedores es igual: el pago en pesos de una factura en dólares va a la cotización del día del pago y la
/// diferencia queda a documentar hasta cargar la ND/NC del proveedor, o hasta cerrarla sin nota con un motivo.
/// </summary>
internal static class CurrentAccounts
{
    internal sealed record SaleRow(Guid Id, Guid CustomerId, string InvoiceType, string Status, int PointOfSale,
        int InvoiceNumber, string FormattedNumber, DateTime IssueDate, DateTime CreatedAtUtc, string Currency,
        decimal ExchangeRate, decimal Total, string? Notes, Guid? ExchangeDifferenceImputationId);

    internal sealed record PurchaseRow(Guid Id, Guid SupplierId, string InvoiceType, string Status, int PointOfSale,
        long InvoiceNumber, DateTime IssueDate, DateTime CreatedAtUtc, string Currency, decimal ExchangeRate,
        decimal Total, string? Notes);

    internal sealed record ReceiptRow(Guid Id, Guid? CustomerId, string ReceiptNumber, decimal Amount, string Currency,
        decimal? InvoiceAmount, string? InvoiceCurrency, decimal? InvoiceExchangeRate, decimal? PaymentExchangeRate,
        decimal? SuggestedAdjustmentArs, DateTime ReceiptDateUtc, string Description, string Status,
        string? VoidReason, DateTime? VoidedAtUtc, DateTime CreatedAtUtc);

    internal sealed record ImputationRow(Guid Id, Guid ReceiptId, Guid InvoiceId, decimal AmountImputed, decimal? AmountUsd,
        decimal? InvoiceExchangeRate, decimal? PaymentExchangeRate, decimal? ExchangeDifferenceArs,
        string? DifferenceClosedReason, string? DifferenceClosedBy);

    internal sealed record PaymentImputationRow(Guid Id, Guid PaymentOrderId, Guid PurchaseInvoiceId, string InvoiceNumber,
        decimal AmountImputed, decimal? AmountUsd, decimal? InvoiceExchangeRate, decimal? ExchangeDifferenceArs,
        Guid? DifferenceNoteId, string? DifferenceClosedReason, string? DifferenceClosedBy);

    internal sealed record PaymentRow(Guid Id, Guid? SupplierId, string OrderNumber, decimal Amount, string Currency,
        decimal? PaymentExchangeRate, DateTime PaymentDateUtc, string? Notes, string Status, string? VoidReason, DateTime? VoidedAtUtc,
        DateTime CreatedAtUtc);

    internal sealed class Snapshot
    {
        public List<SaleRow> Sales { get; init; } = [];
        public List<PurchaseRow> Purchases { get; init; } = [];
        public List<ReceiptRow> Receipts { get; init; } = [];
        public List<ImputationRow> Imputations { get; init; } = [];
        public List<PaymentRow> Payments { get; init; } = [];
        public List<PaymentImputationRow> PaymentImputations { get; init; } = [];
        /// <summary>Los borradores que esperan el CAE no son deuda: no van en la cuenta.</summary>
        public bool DraftsAwaitArca { get; init; }
        public IEnumerable<SaleRow> AccountSales => Sales.Where(i => !DraftsAwaitArca || !DraftDebt.IsAwaiting(i.InvoiceType, i.Status));
        public IReadOnlyDictionary<Guid, ReceivableBalance> Balances { get; init; } = new Dictionary<Guid, ReceivableBalance>();
    }

    public static async Task<Snapshot> LoadAsync(SalesDbContext db, TenantId tenantId, CancellationToken ct)
    {
        var sales = await db.Invoices.AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.Status != "Cancelled" && i.Status != "Rejected")
            .Select(i => new SaleRow(i.Id, i.CustomerId, i.InvoiceType, i.Status, i.PointOfSale, i.InvoiceNumber,
                i.FormattedNumber, i.IssueDate, i.CreatedAtUtc, i.Currency, i.ExchangeRate, i.Total, i.Notes,
                i.ExchangeDifferenceImputationId))
            .ToListAsync(ct);
        var purchases = await db.PurchaseInvoices.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.Status != "Cancelled")
            .Select(p => new PurchaseRow(p.Id, p.SupplierId, p.InvoiceType, p.Status, p.PointOfSale, p.InvoiceNumber,
                p.IssueDate, p.CreatedAtUtc, p.Currency, p.ExchangeRate, p.Total, p.Notes))
            .ToListAsync(ct);

        var receipts = new List<ReceiptRow>();
        var imputations = new List<ImputationRow>();
        var payments = new List<PaymentRow>();
        var paymentImputations = new List<PaymentImputationRow>();
        var financeReady = await db.Database
            .SqlQuery<bool>($"""SELECT to_regclass('finance."CollectionReceiptImputations"') IS NOT NULL AS "Value" """)
            .SingleAsync(ct);
        if (financeReady)
        {
            receipts = await db.Database.SqlQuery<ReceiptRow>($"""
                SELECT "Id", "CustomerId", "ReceiptNumber", "Amount", "Currency", "InvoiceAmount", "InvoiceCurrency",
                       "InvoiceExchangeRate", "PaymentExchangeRate", "SuggestedAdjustmentArs", "ReceiptDateUtc",
                       "Description", "Status", "VoidReason", "VoidedAtUtc", "CreatedAtUtc"
                FROM finance."CollectionReceipts" WHERE "TenantId" = {tenantId.Value}
                """).ToListAsync(ct);
            imputations = await db.Database.SqlQuery<ImputationRow>($"""
                SELECT "Id", "ReceiptId", "InvoiceId", "AmountImputed", "AmountUsd", "InvoiceExchangeRate", "PaymentExchangeRate",
                       "ExchangeDifferenceArs", "DifferenceClosedReason", "DifferenceClosedBy"
                FROM finance."CollectionReceiptImputations" WHERE "TenantId" = {tenantId.Value} AND "Status" = 'Active'
                """).ToListAsync(ct);
            payments = await db.Database.SqlQuery<PaymentRow>($"""
                SELECT "Id", "SupplierId", "OrderNumber", "Amount", "Currency", "PaymentExchangeRate", "PaymentDateUtc", "Notes", "Status",
                       "VoidReason", "VoidedAtUtc", "CreatedAtUtc"
                FROM finance."PaymentOrders" WHERE "TenantId" = {tenantId.Value}
                """).ToListAsync(ct);
            paymentImputations = await db.Database.SqlQuery<PaymentImputationRow>($"""
                SELECT "Id", "PaymentOrderId", "PurchaseInvoiceId", "InvoiceNumber", "AmountImputed", "AmountUsd",
                       "InvoiceExchangeRate", "ExchangeDifferenceArs", "DifferenceNoteId", "DifferenceClosedReason", "DifferenceClosedBy"
                FROM finance."PaymentOrderImputations" WHERE "TenantId" = {tenantId.Value}
                """).ToListAsync(ct);
        }

        return new Snapshot
        {
            Sales = sales, Purchases = purchases, Receipts = receipts, Imputations = imputations, Payments = payments,
            PaymentImputations = paymentImputations,
            DraftsAwaitArca = DraftDebt.AwaitsArca(db),
            Balances = await ReceivableBalances.ComputeAsync(db, tenantId, ct)
        };
    }

    private static bool Voided(string status) => string.Equals(status, "Voided", StringComparison.OrdinalIgnoreCase);
    private static bool IsCredit(string type) => type.StartsWith("NC", StringComparison.Ordinal);
    private static bool IsDebit(string type) => type.StartsWith("ND", StringComparison.Ordinal);
    private static decimal Signed(string type, decimal total) => IsCredit(type) ? -Math.Abs(total) : Math.Abs(total);
    private static decimal Rate(decimal rate) => rate > 0m ? rate : 1m;

    /// <summary>Un cobro en dólares cancela cada factura a la cotización de la factura; lo que quedó a cuenta, a la del cobro.</summary>
    private static decimal ReceiptArs(Snapshot s, ReceiptRow r)
    {
        if (r.Currency != "USD") return r.Amount;
        var known = s.Imputations.Where(i => i.ReceiptId == r.Id && i.InvoiceExchangeRate is > 0m).ToList();
        if (known.Count == 0) return r.Amount * (r.InvoiceExchangeRate ?? r.PaymentExchangeRate ?? 1m);
        return known.Sum(i => i.AmountImputed * i.InvoiceExchangeRate!.Value)
            + (r.Amount - known.Sum(i => i.AmountImputed)) * (r.PaymentExchangeRate ?? r.InvoiceExchangeRate ?? 1m);
    }

    /// <summary>Un pago en dólares cancela cada factura a la cotización de la factura; el anticipo, a la del pago.</summary>
    private static decimal PaymentArs(Snapshot s, PaymentRow p)
    {
        if (p.Currency == "ARS") return p.Amount;
        var rate = p.PaymentExchangeRate ?? 0m;
        var (applied, ars) = (0m, 0m);
        foreach (var i in s.PaymentImputations.Where(i => i.PaymentOrderId == p.Id))
        {
            var invoiceRate = i.InvoiceExchangeRate ?? s.Purchases.FirstOrDefault(x => x.Id == i.PurchaseInvoiceId)?.ExchangeRate ?? rate;
            applied += i.AmountImputed;
            ars += i.AmountImputed * Rate(invoiceRate);
        }
        return ars + (p.Amount - applied) * Rate(rate);
    }

    private static IEnumerable<PendingDifferenceDto> SupplierDifferences(Snapshot s, Guid supplierId)
    {
        var orders = s.Payments.Where(p => p.SupplierId == supplierId && !Voided(p.Status)).ToDictionary(p => p.Id);
        // Si la nota vinculada se anuló, la diferencia vuelve a quedar pendiente.
        var notes = s.Purchases.Where(p => p.SupplierId == supplierId).Select(p => p.Id).ToHashSet();
        foreach (var i in s.PaymentImputations)
        {
            if (!orders.TryGetValue(i.PaymentOrderId, out var po)) continue;
            var diff = i.ExchangeDifferenceArs ?? 0m;
            if (Math.Abs(diff) < 0.01m || (i.DifferenceNoteId is { } note && notes.Contains(note))) continue;
            yield return new PendingDifferenceDto(i.Id, i.PurchaseInvoiceId, po.OrderNumber, po.PaymentDateUtc, i.AmountUsd ?? 0m,
                i.InvoiceExchangeRate ?? 0m, i.AmountUsd is > 0m ? decimal.Round(i.AmountImputed / i.AmountUsd.Value, 4) : 0m, diff,
                true, i.DifferenceClosedReason, i.DifferenceClosedBy);
        }
    }

    // Incluye las cerradas sin nota: siguen ajustando el saldo, pero ya no están pendientes.
    private static IEnumerable<PendingDifferenceDto> CustomerDifferences(Snapshot s, Guid customerId)
    {
        var documented = s.Sales.Where(i => i.ExchangeDifferenceImputationId.HasValue)
            .Select(i => i.ExchangeDifferenceImputationId!.Value).ToHashSet();
        var receipts = s.Receipts.Where(r => r.CustomerId == customerId && !Voided(r.Status)).ToDictionary(r => r.Id);
        foreach (var imp in s.Imputations)
        {
            if (!receipts.TryGetValue(imp.ReceiptId, out var r)) continue;
            var diff = imp.ExchangeDifferenceArs ?? 0m;
            if (Math.Abs(diff) < 0.01m || documented.Contains(imp.Id)) continue;
            yield return new PendingDifferenceDto(imp.Id, imp.InvoiceId, r.ReceiptNumber, r.ReceiptDateUtc,
                imp.AmountUsd ?? 0m, imp.InvoiceExchangeRate ?? 0m, imp.PaymentExchangeRate ?? 0m, diff,
                false, imp.DifferenceClosedReason, imp.DifferenceClosedBy);
        }
    }

    // Recibos viejos (sin diferencia por imputación) conservan su ajuste sugerido a nivel recibo.
    private static decimal LegacyAdjustment(Snapshot s, ReceiptRow r) =>
        s.Imputations.Any(i => i.ReceiptId == r.Id && i.AmountUsd.HasValue) ? 0m : r.SuggestedAdjustmentArs ?? 0m;

    public static CurrentAccountSummary Summary(Snapshot s, Guid entityId)
    {
        var sales = s.AccountSales.Where(i => i.CustomerId == entityId).ToList();
        var receipts = s.Receipts.Where(r => r.CustomerId == entityId && !Voided(r.Status)).ToList();
        var billedSalesArs = sales.Sum(i => Signed(i.InvoiceType, i.Total) * (i.Currency == "USD" ? Rate(i.ExchangeRate) : 1m));
        var billedSalesUsd = sales.Where(i => i.Currency == "USD").Sum(i => Signed(i.InvoiceType, i.Total));
        var collectedSalesArs = receipts.Sum(r => ReceiptArs(s, r));
        var collectedSalesUsd = receipts.Sum(r =>
        {
            var usd = s.Imputations.Where(i => i.ReceiptId == r.Id).Sum(i => i.AmountUsd ?? 0m);
            if (usd > 0m) return usd;
            if (r.InvoiceAmount is > 0m && r.InvoiceCurrency == "USD") return r.InvoiceAmount.Value;
            if (r.Currency == "USD") return r.Amount;
            return r.PaymentExchangeRate is > 0m ? r.Amount / r.PaymentExchangeRate.Value : 0m;
        });
        var differences = CustomerDifferences(s, entityId).ToList();
        var pendingDiff = differences.Where(d => d.ClosedReason is null).Sum(d => d.DifferenceArs);
        var receivableArs = billedSalesArs - collectedSalesArs + differences.Sum(d => d.DifferenceArs) + receipts.Sum(r => LegacyAdjustment(s, r));

        var purchases = s.Purchases.Where(p => p.SupplierId == entityId).ToList();
        var payments = s.Payments.Where(p => p.SupplierId == entityId && !Voided(p.Status)).ToList();
        var billedPurchasesArs = purchases.Sum(p => Signed(p.InvoiceType, p.Total) * (p.Currency == "USD" ? Rate(p.ExchangeRate) : 1m));
        var billedPurchasesUsd = purchases.Where(p => p.Currency == "USD").Sum(p => Signed(p.InvoiceType, p.Total));
        var paidPurchasesArs = payments.Sum(p => PaymentArs(s, p));
        var paidPurchasesUsd = payments.Sum(p => p.Currency == "USD" ? p.Amount
            : s.PaymentImputations.Where(i => i.PaymentOrderId == p.Id).Sum(i => i.AmountUsd ?? 0m));
        var supplierDifferences = SupplierDifferences(s, entityId).ToList();
        var payableArs = billedPurchasesArs - paidPurchasesArs + supplierDifferences.Sum(d => d.DifferenceArs);

        static decimal R(decimal v) => decimal.Round(v, 2);
        return new CurrentAccountSummary(entityId,
            sales.Count, R(billedSalesArs), R(billedSalesUsd), R(collectedSalesArs), R(collectedSalesUsd),
            R(receivableArs), R(Math.Max(0m, billedSalesUsd - collectedSalesUsd)), R(pendingDiff),
            purchases.Count, R(billedPurchasesArs), R(billedPurchasesUsd), R(paidPurchasesArs), R(paidPurchasesUsd),
            R(payableArs), R(Math.Max(0m, billedPurchasesUsd - paidPurchasesUsd)), R(receivableArs - payableArs),
            R(supplierDifferences.Where(d => d.ClosedReason is null).Sum(d => d.DifferenceArs)));
    }

    public static IEnumerable<Guid> Entities(Snapshot s) =>
        s.Sales.Select(i => i.CustomerId)
            .Concat(s.Purchases.Select(p => p.SupplierId))
            .Concat(s.Receipts.Where(r => r.CustomerId.HasValue).Select(r => r.CustomerId!.Value))
            .Concat(s.Payments.Where(p => p.SupplierId.HasValue).Select(p => p.SupplierId!.Value))
            .Distinct();

    private static string Money(decimal value, string currency) =>
        (currency == "USD" ? "US$ " : "$ ") + value.ToString("#,0.00", AR);

    private static readonly CultureInfo AR = CreateArgentine();
    private static CultureInfo CreateArgentine()
    {
        var c = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        c.NumberFormat.NumberDecimalSeparator = ",";
        c.NumberFormat.NumberGroupSeparator = ".";
        return c;
    }

    private static string Label(string type, bool usd, bool purchase)
    {
        if (!purchase && string.Equals(type, "Proforma", StringComparison.OrdinalIgnoreCase))
            return usd ? "Factura Proforma (USD)" : "Factura Proforma";
        var letter = type.Length > 0 ? type[^1..] : "";
        var fce = type.Contains("FCE_", StringComparison.Ordinal);
        var kind = IsCredit(type) ? "Nota de Crédito" : IsDebit(type) ? "Nota de Débito" : "Factura";
        var name = purchase ? $"{kind} de compra {letter}"
            : fce ? (kind == "Factura" ? $"Factura de Crédito Electrónica {letter}" : $"{kind} FCE {letter}")
            : $"{kind} {letter}";
        return usd ? $"{name} (USD)" : name;
    }

    public static IReadOnlyList<CurrentAccountMovement> Ledger(Snapshot s, Guid entityId)
    {
        var rows = new List<(string SortKey, CurrentAccountMovement Item)>();
        string Key(DateTime date, DateTime? created, string suffix = "") =>
            $"{date:yyyy-MM-dd}|{(created ?? date):yyyy-MM-ddTHH:mm:ss.fffffff}{suffix}";
        void Push(string key, DateTime date, string type, string number, string description, string? original,
            decimal debit, decimal credit, string source, bool muted = false, string? documentBalance = null,
            PendingDifferenceDto? pending = null) =>
            rows.Add((key, new CurrentAccountMovement(date, type, number, description, original,
                decimal.Round(debit, 2), decimal.Round(credit, 2), 0m, documentBalance, source, muted, pending)));

        foreach (var i in s.AccountSales.Where(i => i.CustomerId == entityId))
        {
            var usd = i.Currency == "USD";
            var ars = i.Total * (usd ? Rate(i.ExchangeRate) : 1m);
            var nc = IsCredit(i.InvoiceType);
            s.Balances.TryGetValue(i.Id, out var balance);
            var documentBalance = nc || balance is null ? null
                : balance.Pending <= 0.01m ? "Cancelado" : Money(balance.Pending, usd ? "USD" : "ARS");
            Push(Key(i.IssueDate, i.CreatedAtUtc), i.IssueDate, Label(i.InvoiceType, usd, false),
                $"{i.PointOfSale:D4}-{i.InvoiceNumber:D8}",
                usd ? $"{(nc ? "NC" : "Factura")} en USD @ TC $ {Rate(i.ExchangeRate).ToString("#,0.######", AR)}"
                    : i.Notes ?? (nc ? "Nota de crédito de venta" : "Facturación de venta"),
                usd ? Money(i.Total, "USD") : null, nc ? 0m : ars, nc ? ars : 0m, "sale", false, documentBalance);
        }

        foreach (var r in s.Receipts.Where(r => r.CustomerId == entityId))
        {
            var usd = r.Currency == "USD";
            var ars = ReceiptArs(s, r);
            var voided = Voided(r.Status);
            Push(Key(r.ReceiptDateUtc, r.CreatedAtUtc), r.ReceiptDateUtc,
                voided ? $"Recibo de Cobro ANULADO ({r.Currency})" : $"Recibo de Cobro ({r.Currency})", r.ReceiptNumber,
                voided ? $"Anulado{(r.VoidReason is null ? "" : $": {r.VoidReason}")}" : string.IsNullOrWhiteSpace(r.Description) ? "Cobranza recibida" : r.Description,
                usd ? Money(r.Amount, "USD") : null, 0m, ars, "collection", voided);
            if (voided)
            {
                var at = r.VoidedAtUtc ?? r.ReceiptDateUtc;
                Push(Key(at, r.VoidedAtUtc), at, "Anulación de cobro", r.ReceiptNumber,
                    r.VoidReason ?? "Reversa por anulación del recibo", usd ? Money(r.Amount, "USD") : null,
                    ars, 0m, "void", true);
            }
            else if (LegacyAdjustment(s, r) > 0.01m)
            {
                Push(Key(r.ReceiptDateUtc, r.CreatedAtUtc, "~"), r.ReceiptDateUtc, "Diferencia de Cambio (ND)",
                    $"Ajuste TC {r.ReceiptNumber}",
                    $"Diferencia de cambio al cobro: TC $ {r.PaymentExchangeRate} vs TC $ {r.InvoiceExchangeRate}",
                    null, LegacyAdjustment(s, r), 0m, "adjustment");
            }
        }

        foreach (var p in s.Purchases.Where(p => p.SupplierId == entityId))
        {
            var usd = p.Currency == "USD";
            var ars = p.Total * (usd ? Rate(p.ExchangeRate) : 1m);
            var nc = IsCredit(p.InvoiceType);
            Push(Key(p.IssueDate, p.CreatedAtUtc), p.IssueDate, Label(p.InvoiceType, usd, true),
                $"{p.PointOfSale:D4}-{p.InvoiceNumber:D8}",
                usd ? $"{(nc ? "NC" : "Factura")} Proveedor USD @ TC $ {Rate(p.ExchangeRate).ToString("#,0.######", AR)}"
                    : p.Notes ?? (nc ? "Nota de crédito de proveedor" : "Factura de proveedor"),
                usd ? Money(p.Total, "USD") : null, nc ? ars : 0m, nc ? 0m : ars, "purchase");
        }

        foreach (var po in s.Payments.Where(p => p.SupplierId == entityId))
        {
            var voided = Voided(po.Status);
            var ars = PaymentArs(s, po);
            Push(Key(po.PaymentDateUtc, po.CreatedAtUtc), po.PaymentDateUtc,
                voided ? $"Orden de Pago ANULADA ({po.Currency})" : $"Orden de Pago ({po.Currency})", po.OrderNumber,
                voided ? $"Anulada{(po.VoidReason is null ? "" : $": {po.VoidReason}")}" : po.Notes ?? "Pago emitido a proveedor",
                po.Currency == "USD" ? Money(po.Amount, "USD") : null, ars, 0m, "payment", voided);
            if (voided)
            {
                var at = po.VoidedAtUtc ?? po.PaymentDateUtc;
                Push(Key(at, po.VoidedAtUtc), at, "Anulación de pago", po.OrderNumber,
                    po.VoidReason ?? "Reversa por anulación de la OP", null, 0m, ars, "void", true);
            }
        }

        foreach (var d in CustomerDifferences(s, entityId).Concat(SupplierDifferences(s, entityId)))
        {
            var invoice = d.IsPurchase
                ? s.PaymentImputations.FirstOrDefault(i => i.Id == d.ImputationId)?.InvoiceNumber
                : s.Sales.FirstOrDefault(i => i.Id == d.InvoiceId)?.FormattedNumber;
            var note = d.DifferenceArs > 0 ? "ND" : "NC";
            // Al cliente, más pesos es más deuda (debe). Con el proveedor es al revés.
            var debit = d.IsPurchase ? -d.DifferenceArs : d.DifferenceArs;
            Push(Key(d.Date, null, "~"), d.Date,
                d.ClosedReason is not null ? "Diferencia de cambio cerrada sin nota"
                    : $"Diferencia de cambio a documentar ({note}{(d.IsPurchase ? " del proveedor" : "")})",
                $"{d.ReceiptNumber} → {invoice ?? "factura"}",
                $"USD {d.AmountUsd.ToString("#,0.00", AR)} {(d.IsPurchase ? "pagados" : "cobrados")} a TC $ {d.PaymentRate.ToString("#,0.######", AR)} vs TC $ {d.InvoiceRate.ToString("#,0.######", AR)} de la factura"
                    + (d.ClosedReason is null ? "" : $" · {d.ClosedReason}{(d.ClosedBy is null ? "" : $" ({d.ClosedBy})")}"),
                null, Math.Max(0m, debit), Math.Max(0m, -debit), "adjustment", false, null, d);
        }

        // Saldo de la cuenta: clientes suman lo que deben; proveedores restan lo que les debemos.
        var running = 0m;
        return rows.OrderBy(r => r.SortKey, StringComparer.Ordinal).Select(r =>
        {
            var item = r.Item;
            running += item.Source switch
            {
                "sale" or "adjustment" => item.Debit - item.Credit,
                "collection" => -item.Credit,
                "purchase" => item.Debit - item.Credit,
                "payment" => item.Debit,
                "void" => item.Debit - item.Credit,
                _ => 0m
            };
            return item with { Balance = decimal.Round(running, 2) };
        }).ToList();
    }
}
