using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Sales.Contracts.Balances;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Sales.Infrastructure.Persistence;

internal sealed class InvoiceBalances(SalesDbContext db) : IInvoiceBalances
{
    private sealed record PaidRow(Guid InvoiceId, decimal Paid);

    public async Task<IReadOnlyDictionary<Guid, InvoiceBalance>?> ReceivablesAsync(Guid tenantId, IReadOnlyCollection<Guid> invoiceIds, CancellationToken ct)
    {
        if (!await ExistsAsync("sales.invoices", ct)) return null;
        var tenant = new TenantId(tenantId);
        var invoices = await db.Invoices.AsNoTracking()
            .Where(i => i.TenantId == tenant && invoiceIds.Contains(i.Id))
            .Select(i => new { i.Id, i.CustomerId, i.InvoiceType, i.FormattedNumber, i.Status, i.Currency, i.ExchangeRate, i.Total })
            .ToListAsync(ct);
        var balances = await ReceivableBalances.ComputeAsync(db, tenant, ct);
        var awaitsArca = DraftDebt.AwaitsArca(db);
        return invoices.ToDictionary(i => i.Id, i => new InvoiceBalance(i.Id, i.CustomerId, i.InvoiceType, i.FormattedNumber, i.Status,
            i.Currency, i.ExchangeRate, i.Total, balances.TryGetValue(i.Id, out var b) ? b.Pending : 0m,
            awaitsArca && DraftDebt.IsAwaiting(i.InvoiceType, i.Status)));
    }

    public async Task<IReadOnlyDictionary<Guid, InvoiceBalance>?> PayablesAsync(Guid tenantId, IReadOnlyCollection<Guid> purchaseInvoiceIds, CancellationToken ct)
    {
        if (!await ExistsAsync("purchases.purchase_invoices", ct)) return null;
        var tenant = new TenantId(tenantId);
        var ids = purchaseInvoiceIds.ToArray();
        var invoices = await db.PurchaseInvoices.AsNoTracking()
            .Where(i => i.TenantId == tenant && ids.Contains(i.Id))
            .Select(i => new { i.Id, i.SupplierId, i.InvoiceType, i.FormattedNumber, i.Status, i.Currency, i.ExchangeRate, i.Total })
            .ToListAsync(ct);
        var paid = new Dictionary<Guid, decimal>();
        var differenceNotes = new HashSet<Guid>();
        if (await ExistsAsync("finance.\"PaymentOrderImputations\"", ct))
        {
            // Una factura en dólares pagada en pesos cuenta por los dólares que canceló.
            paid = (await db.Database.SqlQuery<PaidRow>($"""
                SELECT i."PurchaseInvoiceId" AS "InvoiceId", SUM(COALESCE(i."AmountUsd", i."AmountImputed")) AS "Paid"
                FROM finance."PaymentOrderImputations" i
                JOIN finance."PaymentOrders" o ON o."Id" = i."PaymentOrderId" AND o."TenantId" = i."TenantId"
                WHERE i."TenantId" = {tenantId} AND o."Status" <> 'Voided' AND i."PurchaseInvoiceId" = ANY({ids})
                GROUP BY i."PurchaseInvoiceId"
                """).ToListAsync(ct)).ToDictionary(x => x.InvoiceId, x => x.Paid);
            // La nota por diferencia de cambio ya quedó cancelada con el pago que la originó.
            differenceNotes = (await db.Database.SqlQuery<Guid>($"""
                SELECT i."DifferenceNoteId" AS "Value"
                FROM finance."PaymentOrderImputations" i
                JOIN finance."PaymentOrders" o ON o."Id" = i."PaymentOrderId" AND o."TenantId" = i."TenantId"
                WHERE i."TenantId" = {tenantId} AND o."Status" <> 'Voided' AND i."DifferenceNoteId" = ANY({ids})
                """).ToListAsync(ct)).ToHashSet();
        }
        return invoices.ToDictionary(i => i.Id, i => new InvoiceBalance(i.Id, i.SupplierId, i.InvoiceType, i.FormattedNumber, i.Status,
            i.Currency, i.ExchangeRate, i.Total, differenceNotes.Contains(i.Id) ? 0m : Math.Max(0m, decimal.Round(i.Total - paid.GetValueOrDefault(i.Id), 2))));
    }

    public async Task<IReadOnlyList<InvoiceBalance>> OpenAsync(Guid tenantId, Guid partyId, bool purchases, CancellationToken ct)
    {
        if (!await ExistsAsync(purchases ? "purchases.purchase_invoices" : "sales.invoices", ct)) return [];
        var tenant = new TenantId(tenantId);
        var ids = purchases
            ? await db.PurchaseInvoices.AsNoTracking().Where(i => i.TenantId == tenant && i.SupplierId == partyId && i.Status != "Cancelled")
                .OrderBy(i => i.IssueDate).ThenBy(i => i.CreatedAtUtc).Select(i => i.Id).ToListAsync(ct)
            : await db.Invoices.AsNoTracking().Where(i => i.TenantId == tenant && i.CustomerId == partyId && i.Status != "Cancelled" && i.Status != "Rejected")
                .OrderBy(i => i.IssueDate).ThenBy(i => i.CreatedAtUtc).Select(i => i.Id).ToListAsync(ct);
        if (ids.Count == 0) return [];
        var balances = purchases ? await PayablesAsync(tenantId, ids, ct) : await ReceivablesAsync(tenantId, ids, ct);
        return ids.Select(id => balances!.GetValueOrDefault(id)).OfType<InvoiceBalance>()
            .Where(i => !i.IsCreditNote && !i.IsVoid && i.Pending > 0.01m).ToList();
    }

    public async Task<bool> HasDifferenceNoteAsync(Guid tenantId, Guid imputationId, CancellationToken ct)
    {
        if (!await ExistsAsync("sales.invoices", ct)) return false;
        var tenant = new TenantId(tenantId);
        return await db.Invoices.AsNoTracking().AnyAsync(i => i.TenantId == tenant && i.ExchangeDifferenceImputationId == imputationId
            && i.Status != "Cancelled" && i.Status != "Rejected", ct);
    }

    private Task<bool> ExistsAsync(string table, CancellationToken ct) =>
        db.Database.SqlQuery<bool>($"""SELECT to_regclass({table}) IS NOT NULL AS "Value" """).SingleAsync(ct);
}
