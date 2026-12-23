using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Sales.Domain.Purchases;
using LealControl.Modules.Sales.Infrastructure.Persistence.Purchases;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>
/// Mis Comprobantes ARCA: una factura con 21% y 10,5% se carga con un renglón por alícuota. Al anularla, si ya está en
/// una orden de pago hay que anular la orden (o pedir anularlas juntas), y el comprobante vuelve a quedar pendiente.
/// </summary>
public sealed class ArcaVatBreakdownAndCancelTests : IAsyncLifetime
{
    private readonly CrmWebApplicationFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    // Encabezado real del CSV de "Mis Comprobantes Recibidos" (una columna por alícuota).
    private const string Header =
        "\"Fecha de Emisión\";\"Tipo de Comprobante\";\"Punto de Venta\";\"Número Desde\";\"Número Hasta\";\"Cód. Autorización\";\"Tipo Doc. Emisor\";\"Nro. Doc. Emisor\";\"Denominación Emisor\";\"Tipo Doc. Receptor\";\"Nro. Doc. Receptor\";\"Tipo Cambio\";\"Moneda\";\"Imp. Neto Gravado IVA 0%\";\"IVA 2,5%\";\"Imp. Neto Gravado IVA 2,5%\";\"IVA 5%\";\"Imp. Neto Gravado IVA 5%\";\"IVA 10,5%\";\"Imp. Neto Gravado IVA 10,5%\";\"IVA 21%\";\"Imp. Neto Gravado IVA 21%\";\"IVA 27%\";\"Imp. Neto Gravado IVA 27%\";\"Imp. Neto Gravado Total\";\"Imp. Neto No Gravado\";\"Imp. Op. Exentas\";\"Otros Tributos\";\"Total IVA\";\"Imp. Total\"\n";

    // Neto 1000 al 21% (IVA 210) + neto 2000 al 10,5% (IVA 210) + 50 no gravado.
    private const string Row =
        "\"2026-11-30\";\"1 - Factura A\";\"15\";\"270\";\"270\";\"86485412345678\";\"CUIT\";\"30712345671\";\"PROVEEDOR DE PRUEBA SA\";\"CUIT\";\"30700000008\";\"1,00\";\"$\";\"0,00\";\"0,00\";\"0,00\";\"0,00\";\"0,00\";\"210,00\";\"2000,00\";\"210,00\";\"1000,00\";\"0,00\";\"0,00\";\"3000,00\";\"50,00\";\"0,00\";\"0,00\";\"420,00\";\"3470,00\"\n";

    private static Dictionary<decimal, (decimal Net, decimal Vat)> Lines(JsonElement voucher) =>
        voucher.GetProperty("vatLines").EnumerateArray()
            .ToDictionary(l => l.GetProperty("rate").GetDecimal(), l => (l.GetProperty("net").GetDecimal(), l.GetProperty("vat").GetDecimal()));

    [Fact]
    public async Task A_row_with_an_unreadable_date_is_reported_instead_of_taking_today()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var rows = Row.Replace("\"270\"", "\"901\"").Replace("2026-11-30", "nov-30") + Row.Replace("\"270\"", "\"902\"");
        var result = await Json(await client.PostAsJsonAsync("/api/v1/purchases/arca/import", new { csvContent = Header + rows }));
        Assert.Contains("1 no se cargaron porque no se entiende su fecha", result.GetProperty("message").GetString());
        var vouchers = (await Json(await client.GetAsync("/api/v1/purchases/arca/vouchers?status=All"))).EnumerateArray().ToList();
        Assert.DoesNotContain(vouchers, v => v.GetProperty("voucherNumber").GetInt64() == 901);
        Assert.StartsWith("2026-11-30", vouchers.Single(v => v.GetProperty("voucherNumber").GetInt64() == 902).GetProperty("issueDate").GetString());
    }

    [Fact]
    public async Task Voucher_with_two_rates_keeps_one_line_per_rate_and_cancelling_a_paid_invoice_asks_to_void_the_order()
    {
        using var client = _factory.CreateAuthenticatedClient();
        await Json(await client.PostAsJsonAsync("/api/v1/purchases/arca/import", new { csvContent = Header + Row }));
        var voucher = (await Json(await client.GetAsync("/api/v1/purchases/arca/vouchers?status=Pending"))).EnumerateArray().Single();
        var lines = Lines(voucher);
        Assert.Equal((1000m, 210m), lines[21m]);
        Assert.Equal((2000m, 210m), lines[10.5m]);
        Assert.Equal((50m, 0m), lines[0m]);

        // Se carga la factura desde el comprobante, con un renglón por alícuota.
        var voucherId = voucher.GetProperty("id").GetGuid();
        var invoice = await Json(await client.PostAsJsonAsync("/api/v1/purchases/invoices", new
        {
            invoiceType = "A", pointOfSale = 15, invoiceNumber = 270L, supplierId = Guid.NewGuid(), supplierName = "PROVEEDOR DE PRUEBA SA",
            supplierDocument = "30712345671", supplierTaxCondition = "ResponsableInscripto", issueDate = "2026-11-30", dueDate = "2026-12-30",
            currency = "ARS", exchangeRate = 1m, iibbPerception = 0m, ivaPerception = 0m, otherTaxes = 0m, arcaVoucherId = voucherId,
            items = lines.Select(l => new { code = "ARCA", description = "Comprobante", quantity = 1m, unitPrice = l.Value.Net, vatRate = l.Key }).ToArray()
        }));
        var invoiceId = invoice.GetProperty("id").GetGuid();
        Assert.Equal(3470m, invoice.GetProperty("total").GetDecimal());
        Assert.Empty((await Json(await client.GetAsync("/api/v1/purchases/arca/vouchers?status=Pending"))).EnumerateArray());

        // Se paga con una orden de pago.
        var cash = (await Json(await client.PostAsJsonAsync("/api/v1/finance/accounts", new
        {
            name = "Caja", currency = "ARS", type = "Cash", openingBalance = 100000m, bookingMode = "Manual"
        }))).GetProperty("id").GetGuid();
        var order = await Json(await client.PostAsJsonAsync("/api/v1/finance/payments", new
        {
            supplierName = "PROVEEDOR DE PRUEBA SA", supplierTaxId = "30712345671", paymentDateUtc = DateTime.UtcNow, currency = "ARS", amount = 3470m,
            lines = new[] { new { method = "Cash", amount = 3470m, currency = "ARS", accountId = cash } },
            imputations = new[] { new { purchaseInvoiceId = invoiceId, invoiceNumber = "0015-00000270", invoiceTotal = 3470m, amountImputed = 3470m } }
        }));
        var orderId = order.GetProperty("id").GetGuid();

        // La orden de pago manda: sin confirmar, la factura no se anula.
        var orders = (await Json(await client.GetAsync($"/api/v1/purchases/invoices/{invoiceId}/payment-orders"))).EnumerateArray().ToList();
        Assert.Equal(orderId, Assert.Single(orders).GetProperty("id").GetGuid());
        using (var blocked = await client.PostAsJsonAsync($"/api/v1/purchases/invoices/{invoiceId}/cancel", new { reason = "Mal cargada" }))
        {
            Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
            Assert.Contains("orden de pago", await blocked.Content.ReadAsStringAsync());
        }

        // Confirmado: se anulan la orden y la factura, y el comprobante vuelve a Mis Comprobantes como pendiente.
        var cancelled = await Json(await client.PostAsJsonAsync($"/api/v1/purchases/invoices/{invoiceId}/cancel", new { reason = "Mal cargada", voidPaymentOrders = true }));
        Assert.Equal("Cancelled", cancelled.GetProperty("status").GetString());
        var payments = await Json(await client.GetAsync("/api/v1/finance/payments"));
        Assert.Equal("Voided", payments.EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == orderId).GetProperty("status").GetString());
        var pending = (await Json(await client.GetAsync("/api/v1/purchases/arca/vouchers?status=Pending"))).EnumerateArray().Single();
        Assert.Equal(voucherId, pending.GetProperty("id").GetGuid());

        // Reimportar el archivo no lo vuelve a unir con la factura anulada.
        await Json(await client.PostAsJsonAsync("/api/v1/purchases/arca/import", new { csvContent = Header + Row }));
        Assert.Single((await Json(await client.GetAsync("/api/v1/purchases/arca/vouchers?status=Pending"))).EnumerateArray());
    }

    [Theory]
    [InlineData(1000, 210, 1210, 21, 1000, 0)]         // una sola alícuota
    [InlineData(3000, 420, 3420, 21, 1000, 2000)]      // 21% sobre 1000 + 10,5% sobre 2000
    [InlineData(1000, 105, 1105, 10.5, 1000, 0)]
    public void Old_vouchers_without_breakdown_are_split_from_the_totals(decimal net, decimal vat, decimal total, decimal firstRate, decimal firstNet, decimal net105)
    {
        var voucher = PurchaseArcaVoucher.Create(new TenantId(Guid.NewGuid()), DateTime.UtcNow, "Factura A", 1, "A", 1, 1, null, "80",
            "30712345671", "Proveedor", "ARS", 1m, net, 0m, vat, 0m, total, null, "test");
        var lines = ArcaVatLines.For(voucher);
        Assert.Equal(firstRate, lines[0].Rate);
        Assert.Equal(firstNet, lines[0].Net);
        if (net105 > 0) Assert.Equal(net105, Assert.Single(lines, l => l.Rate == 10.5m).Net);
        else Assert.Single(lines);
    }
}
