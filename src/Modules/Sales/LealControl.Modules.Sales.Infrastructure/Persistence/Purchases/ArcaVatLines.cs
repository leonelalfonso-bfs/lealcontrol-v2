using System.Text.Json;
using LealControl.Modules.Sales.Application.Purchases;
using LealControl.Modules.Sales.Domain.Purchases;

namespace LealControl.Modules.Sales.Infrastructure.Persistence.Purchases;

/// <summary>
/// Neto e IVA por alícuota de un comprobante de Mis Comprobantes ARCA. El archivo trae una columna por alícuota
/// ("Imp. Neto Gravado IVA 10,5%" / "IVA 10,5%"); con eso la factura se carga con un renglón por alícuota.
/// </summary>
public static class ArcaVatLines
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Alícuotas de ARCA y cómo las escribe en el encabezado.</summary>
    private static readonly (decimal Rate, string Label)[] Rates =
        [(2.5m, "2,5%"), (5m, "5%"), (10.5m, "10,5%"), (21m, "21%"), (27m, "27%")];

    /// <summary>Lee el desglose de una fila del archivo. Null si el archivo no trae las columnas por alícuota (formato viejo).</summary>
    public static string? FromCsv(IReadOnlyList<string> headers, Func<int, decimal> amountAt, decimal exempt)
    {
        int Col(string name) => headers.ToList().FindIndex(h => string.Equals(h, name, StringComparison.OrdinalIgnoreCase));
        var lines = new List<ArcaVatLine>();
        var found = false;
        foreach (var (rate, label) in Rates)
        {
            int netCol = Col($"imp. neto gravado iva {label}"), vatCol = Col($"iva {label}");
            if (netCol < 0 && vatCol < 0) continue;
            found = true;
            decimal net = amountAt(netCol), vat = amountAt(vatCol);
            if (net != 0 || vat != 0) lines.Add(new ArcaVatLine(rate, net, vat));
        }
        if (!found) return null;
        var untaxed = amountAt(Col("imp. neto gravado iva 0%")) + amountAt(Col("imp. neto no gravado")) + exempt;
        if (untaxed != 0) lines.Add(new ArcaVatLine(0m, untaxed, 0m));
        return JsonSerializer.Serialize(lines, Json);
    }

    /// <summary>
    /// Los renglones a cargar. Si el comprobante se importó antes de guardar el desglose, se deduce de los totales:
    /// una sola alícuota si el IVA cierra con ella, o 21% + 10,5% (la combinación habitual) si cierra con las dos.
    /// </summary>
    public static IReadOnlyList<ArcaVatLine> For(PurchaseArcaVoucher v)
    {
        if (!string.IsNullOrWhiteSpace(v.VatBreakdown))
            return JsonSerializer.Deserialize<List<ArcaVatLine>>(v.VatBreakdown, Json) ?? [];

        var lines = new List<ArcaVatLine>();
        decimal net = v.NetAmount, vat = v.VatAmount;
        if (net > 0)
        {
            var tolerance = Math.Max(0.05m, net * 0.0005m);
            var single = Rates.Select(r => r.Rate).Cast<decimal?>()
                .FirstOrDefault(r => Math.Abs(Math.Round(net * r!.Value / 100m, 2) - vat) <= tolerance);
            if (vat == 0) lines.Add(new ArcaVatLine(0m, net, 0m));
            else if (single is { } rate) lines.Add(new ArcaVatLine(rate, net, vat));
            else
            {
                // n21 + n105 = neto; 0,21·n21 + 0,105·n105 = IVA.
                var net21 = Math.Round((vat - 0.105m * net) / 0.105m, 2);
                if (net21 > 0 && net21 < net)
                {
                    lines.Add(new ArcaVatLine(21m, net21, Math.Round(net21 * 0.21m, 2)));
                    lines.Add(new ArcaVatLine(10.5m, net - net21, vat - Math.Round(net21 * 0.21m, 2)));
                }
                else lines.Add(new ArcaVatLine(21m, net, vat));
            }
        }
        var untaxed = v.TotalAmount - net - vat - v.OtherTaxes;
        if (untaxed > 0.01m) lines.Add(new ArcaVatLine(0m, Math.Round(untaxed, 2), 0m));
        return lines;
    }
}
