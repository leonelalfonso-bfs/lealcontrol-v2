namespace LealControl.Modules.Sales.Contracts.Balances;

/// <summary>Lo que queda por cobrar o pagar de una factura, en la moneda de la factura.</summary>
/// <param name="PartyId">Cliente (ventas) o proveedor (compras).</param>
public sealed record InvoiceBalance(Guid Id, Guid PartyId, string InvoiceType, string Number, string Status, string Currency,
    decimal ExchangeRate, decimal Total, decimal Pending)
{
    public bool IsVoid => Status is "Cancelled" or "Rejected";
    public bool IsCreditNote => InvoiceType.StartsWith("NC", StringComparison.Ordinal);
}

/// <summary>
/// Saldos vigentes de las facturas, para que Finanzas no cobre ni pague de más. Lo implementa Ventas.
/// Devuelve null si la base no tiene ese módulo.
/// </summary>
public interface IInvoiceBalances
{
    Task<IReadOnlyDictionary<Guid, InvoiceBalance>?> ReceivablesAsync(Guid tenantId, IReadOnlyCollection<Guid> invoiceIds, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, InvoiceBalance>?> PayablesAsync(Guid tenantId, IReadOnlyCollection<Guid> purchaseInvoiceIds, CancellationToken ct);
}
