using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>Una factura de proveedor anulada por un error de carga no impide cargarla de nuevo.</summary>
public sealed class PurchaseInvoiceReentryApiTests : IAsyncLifetime
{
    private readonly CrmWebApplicationFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private static object Invoice(Guid supplier, string issueDate) => new
    {
        invoiceType = "A", pointOfSale = 5, invoiceNumber = 1234L, supplierId = supplier, supplierName = "Proveedor",
        supplierDocument = "30111222333", supplierTaxCondition = "ResponsableInscripto",
        issueDate, dueDate = issueDate, currency = "ARS", exchangeRate = 1m,
        iibbPerception = 0m, ivaPerception = 0m, otherTaxes = 0m,
        items = new[] { new { code = "X", description = "Insumo", quantity = 1.5m, unitPrice = 1234567.89m, vatRate = 21m } }
    };

    [Fact]
    public async Task Cancelled_invoice_can_be_entered_again_but_an_active_one_cannot()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var supplier = Guid.NewGuid();

        using var first = await client.PostAsJsonAsync("/api/v1/purchases/invoices", Invoice(supplier, "2026-09-01"));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        using var doc = JsonDocument.Parse(await first.Content.ReadAsStringAsync());
        var id = doc.RootElement.GetProperty("id").GetGuid();

        // Mientras está vigente, el mismo número es un duplicado.
        using (var duplicate = await client.PostAsJsonAsync("/api/v1/purchases/invoices", Invoice(supplier, "2026-10-01")))
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        using (var cancel = await client.PostAsJsonAsync($"/api/v1/purchases/invoices/{id}/cancel", new { reason = "Fecha mal cargada" }))
            Assert.True(cancel.IsSuccessStatusCode, await cancel.Content.ReadAsStringAsync());

        // Anulada: se vuelve a cargar con la fecha correcta (cantidad con decimales e importe grande).
        using var again = await client.PostAsJsonAsync("/api/v1/purchases/invoices", Invoice(supplier, "2026-10-01"));
        Assert.True(again.StatusCode == HttpStatusCode.Created, await again.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Cancelled_invoice_leaves_every_list_but_keeps_its_trail_and_cannot_be_paid()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var created = await client.PostAsJsonAsync("/api/v1/purchases/invoices", Invoice(Guid.NewGuid(), "2026-09-01"));
        var invoice = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = invoice.GetProperty("id").GetGuid();
        var total = invoice.GetProperty("total").GetDecimal();

        // Sin motivo no se anula.
        using (var noReason = await client.PostAsJsonAsync($"/api/v1/purchases/invoices/{id}/cancel", new { reason = " " }))
            Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        using (var cancel = await client.PostAsJsonAsync($"/api/v1/purchases/invoices/{id}/cancel", new { reason = "Duplicada" }))
            Assert.True(cancel.IsSuccessStatusCode, await cancel.Content.ReadAsStringAsync());

        Assert.Empty((await client.GetFromJsonAsync<JsonElement>("/api/v1/purchases/invoices")).EnumerateArray());
        var trail = Assert.Single((await client.GetFromJsonAsync<JsonElement>("/api/v1/purchases/invoices?status=Cancelled")).EnumerateArray());
        Assert.Equal(id, trail.GetProperty("id").GetGuid());
        Assert.Equal("Duplicada", trail.GetProperty("cancellationReason").GetString());
        Assert.False(string.IsNullOrWhiteSpace(trail.GetProperty("cancelledBy").GetString()));
        Assert.NotEqual(JsonValueKind.Null, trail.GetProperty("cancelledAtUtc").ValueKind);

        var cash = (await (await client.PostAsJsonAsync("/api/v1/finance/accounts", new
        {
            name = "Caja", currency = "ARS", type = "Cash", openingBalance = 10000000m, bookingMode = "Manual"
        })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var payment = await client.PostAsJsonAsync("/api/v1/finance/payments", new
        {
            supplierName = "Proveedor", supplierTaxId = "30111222333", paymentDateUtc = DateTime.UtcNow, currency = "ARS", amount = total,
            lines = new[] { new { method = "Cash", amount = total, currency = "ARS", accountId = cash } },
            imputations = new[] { new { purchaseInvoiceId = id, invoiceNumber = "0005-00001234", invoiceTotal = total, amountImputed = total } }
        });
        Assert.Equal(HttpStatusCode.BadRequest, payment.StatusCode);
        Assert.Contains("anulada", await payment.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task What_is_paid_above_a_dollar_invoice_stays_on_account_and_pays_a_later_debit_note()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var supplier = Guid.NewGuid();
        async Task<JsonElement> Post(string url, object body)
        {
            using var response = await client.PostAsJsonAsync(url, body);
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, text);
            return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
        }
        Task<JsonElement> Load(string type, long number, string currency, decimal rate, decimal price) => Post("/api/v1/purchases/invoices", new
        {
            invoiceType = type, pointOfSale = 5, invoiceNumber = number, supplierId = supplier, supplierName = "Proveedor", supplierDocument = "30111222333",
            supplierTaxCondition = "ResponsableInscripto", issueDate = "2026-10-01", dueDate = "2026-10-01", currency, exchangeRate = rate,
            iibbPerception = 0m, ivaPerception = 0m, otherTaxes = 0m, items = new[] { new { code = "X", description = "Insumo", quantity = 1m, unitPrice = price, vatRate = 0m } }
        });
        var bank = (await Post("/api/v1/finance/accounts", new { name = "Banco", currency = "ARS", type = "Bank", openingBalance = 1000000m, bookingMode = "Manual" })).GetProperty("id").GetGuid();

        // US$ 100 a $ 1.000 del día: $ 100.000. La transferencia fue de $ 130.000.
        var invoice = await Load("A", 10, "USD", 1000m, 100m);
        await Post("/api/v1/finance/payments", new
        {
            supplierId = supplier, supplierName = "Proveedor", supplierTaxId = "30111222333", paymentDateUtc = "2026-10-02T00:00:00Z", currency = "ARS",
            paymentExchangeRate = 1000m, amount = 130000m, lines = new[] { new { method = "BankTransfer", amount = 130000m, currency = "ARS", accountId = bank } },
            imputations = new[] { new { purchaseInvoiceId = invoice.GetProperty("id").GetGuid(), invoiceNumber = "0005-00000010", invoiceTotal = 100m, amountImputed = 100000m, amountUsd = 100m } }
        });
        async Task<JsonElement> Advances() => await client.GetFromJsonAsync<JsonElement>($"/api/v1/finance/advances/{supplier}");
        var advance = Assert.Single((await Advances()).GetProperty("documents").EnumerateArray());
        Assert.Equal(30000m, advance.GetProperty("available").GetDecimal());

        // Llega la nota de débito: se cancela con lo que quedó a cuenta, sin otra orden de pago.
        var note = await Load("ND_A", 11, "ARS", 1m, 20000m);
        var open = Assert.Single((await Advances()).GetProperty("payables").EnumerateArray());
        Assert.Equal(note.GetProperty("id").GetGuid(), open.GetProperty("id").GetGuid());
        await Post($"/api/v1/finance/advances/payments/{advance.GetProperty("id").GetGuid()}/apply", new { items = new[] { new { invoiceId = note.GetProperty("id").GetGuid(), amount = 20000m } } });
        var after = await Advances();
        Assert.Equal(10000m, Assert.Single(after.GetProperty("documents").EnumerateArray()).GetProperty("available").GetDecimal());
        Assert.Empty(after.GetProperty("payables").EnumerateArray());
    }
}
