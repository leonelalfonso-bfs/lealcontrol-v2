using LealControl.Modules.Sales.Contracts.Balances;
using static LealControl.Modules.Finance.Infrastructure.WithholdingCalculator;

namespace LealControl.Modules.Finance.Infrastructure;

/// <summary>Lo que un recibo u orden de pago aplica a una factura: el importe va en la moneda del documento.</summary>
/// <param name="ExchangeRate">Cotización del cobro o pago, si la factura está en dólares y el documento en pesos.</param>
internal sealed record InvoiceApplicationItem(Guid InvoiceId, decimal Amount, decimal? AmountUsd = null, decimal? ExchangeRate = null);

/// <summary>Reglas comunes para aplicar un cobro o un pago a facturas, contra el saldo que hay en ese momento.</summary>
internal static class InvoiceApplication
{
    /// <summary>Lo que cancela de la factura, en la moneda de la factura; null si falta la cotización.</summary>
    public static decimal? Settled(InvoiceBalance invoice, InvoiceApplicationItem item, string documentCurrency) =>
        invoice.Currency == documentCurrency ? item.Amount
        : item.AmountUsd is > 0m ? item.AmountUsd
        : item.ExchangeRate is > 1m ? decimal.Round(item.Amount / item.ExchangeRate.Value, 2)
        : null;

    /// <summary>
    /// Imputación de un pago. Factura en dólares pagada en pesos: guarda los USD que cancela y la diferencia entre la
    /// cotización del pago y la de la factura, que se documenta con la ND o NC del proveedor.
    /// </summary>
    public static PaymentOrderImputation ToImputation(Guid orderId, Guid tenantId, Guid invoiceId, string number, decimal total,
        InvoiceApplicationItem item, InvoiceBalance? invoice, string documentCurrency)
    {
        var foreign = invoice is { Currency: not "ARS" };
        var usd = foreign && documentCurrency == "ARS" ? Settled(invoice!, item, documentCurrency) : null;
        return new PaymentOrderImputation
        {
            Id = Guid.NewGuid(), TenantId = tenantId, PaymentOrderId = orderId, PurchaseInvoiceId = invoiceId,
            InvoiceNumber = number, InvoiceTotal = total, AmountImputed = item.Amount, AmountUsd = usd,
            InvoiceExchangeRate = foreign ? invoice!.ExchangeRate : null,
            ExchangeDifferenceArs = usd is null || invoice!.ExchangeRate <= 1m ? null
                : decimal.Round(item.Amount - usd.Value * invoice.ExchangeRate, 2),
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    /// <param name="purchases">Facturas de compra (se pagan) o de venta (se cobran).</param>
    /// <returns>El motivo por el que no se puede, o null si está bien.</returns>
    public static string? Problem(IReadOnlyDictionary<Guid, InvoiceBalance> invoices, IEnumerable<InvoiceApplicationItem> items,
        Guid? partyId, string documentCurrency, bool purchases)
    {
        var (verb, party) = purchases ? ("pagar", "proveedor") : ("cobrar", "cliente");
        foreach (var group in items.GroupBy(i => i.InvoiceId))
        {
            if (!invoices.TryGetValue(group.Key, out var invoice))
                return "Una de las facturas ya no existe. Actualizá la pantalla y volvé a intentar.";
            var name = $"La factura {invoice.Number}";
            if (invoice.IsVoid) return $"{name} está anulada: no se puede {verb}.";
            if (invoice.AwaitsAuthorization)
                return $"{name} todavía es un borrador: autorizala en ARCA antes de cobrarla. Si el cliente ya pagó, cargá el cobro a cuenta y aplicalo después.";
            if (invoice.IsCreditNote) return $"{invoice.Number} es una nota de crédito: no se puede {verb}.";
            if (partyId is { } id && id != invoice.PartyId) return $"{name} es de otro {party}.";
            if (invoice.Currency == "ARS" && documentCurrency != "ARS")
                return $"{name} está en pesos: no se puede {verb} en dólares.";
            var settled = 0m;
            foreach (var item in group)
            {
                if (item.Amount <= 0) return $"{name}: el importe a aplicar tiene que ser mayor a cero.";
                if (Settled(invoice, item, documentCurrency) is not { } amount)
                    return $"{name} está en dólares: indicá la cotización del {(purchases ? "pago" : "cobro")}.";
                settled += amount;
            }
            // Con cotización, el redondeo a pesos puede correr el saldo unos centavos.
            var tolerance = invoice.Currency == documentCurrency ? 0.01m : 0.05m;
            if (settled <= invoice.Pending + tolerance) continue;
            var symbol = invoice.Currency == "USD" ? "US$" : "$";
            return invoice.Pending <= 0.01m
                ? $"{name} ya está {(purchases ? "pagada" : "cobrada")}. Actualizá la pantalla."
                : $"{name} tiene un saldo de {symbol} {M(invoice.Pending)} y se quieren aplicar {symbol} {M(settled)}.";
        }
        return null;
    }
}
