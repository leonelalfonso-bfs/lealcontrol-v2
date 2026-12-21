namespace LealControl.Modules.Sales.Contracts.Purchases;

/// <summary>Orden de pago vigente que paga (toda o en parte) una factura de compra.</summary>
/// <param name="OtherInvoices">Cuántas facturas más paga la misma orden: si se anula, también quedan impagas.</param>
public sealed record PurchasePaymentOrderRef(Guid Id, string Number, decimal Amount, int OtherInvoices);

/// <summary>
/// Lo que Compras necesita saber de Finanzas para anular una factura: la orden de pago manda, así que una factura pagada
/// no se anula sin anular antes su orden. Lo implementa Finanzas.
/// </summary>
public interface IPurchaseInvoicePayments
{
    Task<IReadOnlyList<PurchasePaymentOrderRef>> ActiveOrdersAsync(Guid tenantId, Guid purchaseInvoiceId, CancellationToken ct);

    /// <summary>Anula las órdenes (con su contra-asiento). Devuelve el motivo si alguna no se pudo anular.</summary>
    Task<string?> VoidOrdersAsync(Guid tenantId, IReadOnlyList<Guid> orderIds, string reason, CancellationToken ct);
}
