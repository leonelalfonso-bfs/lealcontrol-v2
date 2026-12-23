using System.Text.RegularExpressions;

namespace LealControl.Modules.Sales.Domain.Orders;

/// <summary>Une los renglones de pedido, remito y factura: por producto o, si no tiene, por su descripción.</summary>
public static class OrderLineKey
{
    public static string For(Guid? productId, string? description)
    {
        if (productId is Guid id && id != Guid.Empty) return "P:" + id.ToString("N");
        // Los números de serie del remito y el descuento de la factura se agregan al final de la descripción.
        var clean = Regex.Replace(description ?? "", @"\s*\((S/N:.*|Desc\. [\d.,]+%)\)\s*$", "", RegexOptions.IgnoreCase).Trim();
        return "D:" + clean.ToUpperInvariant();
    }

    public static string For(OrderLine line) => For(line.ProductId, line.Description);
}
