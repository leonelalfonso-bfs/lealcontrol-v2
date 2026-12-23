using LealControl.Modules.Sales.Domain.Orders;

namespace LealControl.Modules.Sales.Application.Orders;

/// <summary>Lo remitido y lo facturado de un producto (o concepto) del pedido.</summary>
/// <param name="Remitted">En remitos vigentes, menos lo devuelto. Incluye los que están en servicio.</param>
/// <param name="Completed">De lo remitido, lo que ya está entregado (sin contar lo que está en servicio).</param>
/// <param name="Invoiced">En facturas vigentes, borradores incluidos.</param>
/// <param name="FreeOfCharge">Entregado sin cargo: no se factura.</param>
/// <param name="InvoicedAhead">Facturado directo desde el pedido y todavía sin remito: el stock ya salió con la factura.</param>
public sealed record OrderKeyProgress(decimal Remitted, decimal Completed, decimal Invoiced, decimal FreeOfCharge, decimal InvoicedAhead)
{
    public static readonly OrderKeyProgress None = new(0m, 0m, 0m, 0m, 0m);
    public decimal Settled => Invoiced + FreeOfCharge;
}

/// <summary>Qué se entregó y qué se facturó de los pedidos, según sus remitos y facturas.</summary>
public interface IOrderProgress
{
    /// <summary>Por pedido y por clave de renglón (ver <see cref="OrderLineKey"/>).</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<string, OrderKeyProgress>>> ForAsync(
        IReadOnlyCollection<Order> orders, CancellationToken cancellationToken);
}
