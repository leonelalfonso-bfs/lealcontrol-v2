using LealControl.Modules.Accounting.Contracts.Posting;
using LealControl.Modules.Sales.Contracts.Purchases;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LealControl.Modules.Finance.Infrastructure;

/// <summary>Órdenes de pago de una factura de compra, para que Compras no anule una factura pagada.</summary>
public sealed class FinancePurchaseInvoicePayments(FinanceDbContext db, IAccountingPostingGateway accounting, ILogger<FinancePurchaseInvoicePayments> logger, IHttpContextAccessor? http = null)
    : IPurchaseInvoicePayments
{
    public async Task<IReadOnlyList<PurchasePaymentOrderRef>> ActiveOrdersAsync(Guid tenantId, Guid purchaseInvoiceId, CancellationToken ct)
    {
        // Una orden anulada conserva sus imputaciones como registro: se filtra por estado.
        var orderIds = await db.PaymentOrderImputations.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.PurchaseInvoiceId == purchaseInvoiceId)
            .Select(x => x.PaymentOrderId).Distinct().ToListAsync(ct);
        if (orderIds.Count == 0) return [];
        var orders = await db.PaymentOrders.AsNoTracking()
            .Where(x => x.TenantId == tenantId && orderIds.Contains(x.Id) && x.Status != "Voided")
            .OrderBy(x => x.PaymentDateUtc).ToListAsync(ct);
        var others = await db.PaymentOrderImputations.AsNoTracking()
            .Where(x => x.TenantId == tenantId && orderIds.Contains(x.PaymentOrderId) && x.PurchaseInvoiceId != purchaseInvoiceId)
            .GroupBy(x => x.PaymentOrderId)
            .Select(g => new { g.Key, Count = g.Select(x => x.PurchaseInvoiceId).Distinct().Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return orders.Select(o => new PurchasePaymentOrderRef(o.Id, o.OrderNumber, o.Amount, others.GetValueOrDefault(o.Id))).ToList();
    }

    public async Task<string?> VoidOrdersAsync(Guid tenantId, IReadOnlyList<Guid> orderIds, string reason, CancellationToken ct)
    {
        foreach (var id in orderIds)
        {
            var result = await FinanceVoid.VoidPaymentOrderAsync(id, new VoidFinanceDocumentRequest(reason), db, tenantId, ct, voidedBy: FinanceUser.Name(http?.HttpContext));
            var voided = await db.PaymentOrders.AsNoTracking().AnyAsync(x => x.Id == id && x.TenantId == tenantId && x.Status == "Voided", ct);
            if (!voided)
            {
                var number = await db.PaymentOrders.AsNoTracking().Where(x => x.Id == id).Select(x => x.OrderNumber).SingleOrDefaultAsync(ct);
                var why = result is IValueHttpResult { Value: string text } ? text : "no se pudo anular";
                return $"No se pudo anular la orden de pago {number}: {why}";
            }
            await FinanceAccountingPublisher.TryReverseAsync(accounting, id.ToString(), reason, logger, ct);
        }
        return null;
    }
}
