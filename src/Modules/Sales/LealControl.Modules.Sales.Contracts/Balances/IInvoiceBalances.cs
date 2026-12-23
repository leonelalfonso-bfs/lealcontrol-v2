namespace LealControl.Modules.Sales.Contracts.Balances;

/// <summary>Lo que queda por cobrar o pagar de una factura, en la moneda de la factura.</summary>
/// <param name="PartyId">Cliente (ventas) o proveedor (compras).</param>
/// <param name="AwaitsAuthorization">Borrador de venta que espera el CAE: todavía no se cobra.</param>
public sealed record InvoiceBalance(Guid Id, Guid PartyId, string InvoiceType, string Number, string Status, string Currency,
    decimal ExchangeRate, decimal Total, decimal Pending, bool AwaitsAuthorization = false)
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
    /// <summary>Facturas del cliente o proveedor que todavía tienen saldo, de la más vieja a la más nueva.</summary>
    Task<IReadOnlyList<InvoiceBalance>> OpenAsync(Guid tenantId, Guid partyId, bool purchases, CancellationToken ct);
    /// <summary>Si ya se emitió la ND o NC al cliente por la diferencia de cambio de esa imputación.</summary>
    Task<bool> HasDifferenceNoteAsync(Guid tenantId, Guid imputationId, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, InvoiceBalance>?> PayablesAsync(Guid tenantId, IReadOnlyCollection<Guid> purchaseInvoiceIds, CancellationToken ct);
}
