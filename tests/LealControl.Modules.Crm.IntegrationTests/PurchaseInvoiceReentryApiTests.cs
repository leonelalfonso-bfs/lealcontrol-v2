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
}
