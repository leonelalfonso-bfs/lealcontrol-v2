using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>Compras que llegan en partes: orden, recepciones y factura cuentan lo mismo, renglón por renglón.</summary>
public sealed class PurchasePartialReceptionTests : IAsyncLifetime
{
    private readonly CrmWebApplicationFactory _factory = new();
    private readonly Guid _supplier = Guid.NewGuid();
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await _factory.InitializeAsync();
        _client = _factory.CreateAuthenticatedClient();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static async Task<string> Rejected(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.False(response.IsSuccessStatusCode, body);
        return JsonDocument.Parse(body).RootElement.GetProperty("detail").GetString()!;
    }

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    private async Task<JsonElement> Get(string url) => await Json(await _client.GetAsync(url));
    private Task<HttpResponseMessage> Post(string url, object body) => _client.PostAsJsonAsync(url, body);

    private async Task<Guid> Product(string code, bool service = false) => Id(await Json(await Post("/api/v1/sales/products", new
    {
        code, name = code, type = service ? "Service" : "Product", saleCurrency = "ARS", basePrice = 100m, purchaseCurrency = "ARS",
        costPrice = 50m, taxRate = 21m, trackStock = !service, minStock = 0m, baseUnit = "UN", hasSerialNumber = false, trackLot = false
    })));

    private async Task<JsonElement> Order(string currency, decimal rate, params (Guid Id, string Code, decimal Qty, decimal Price)[] lines) =>
        await Json(await Post("/api/v1/purchases/orders", new
        {
            supplierId = _supplier, supplierName = "Proveedor Ficticio", supplierDocument = "30111222333", currency, exchangeRate = rate,
            items = lines.Select(l => new { productId = l.Id, code = l.Code, description = l.Code, quantity = l.Qty, unitPrice = l.Price, discountPercent = 0m, taxRate = 21m })
        }));

    private Task<HttpResponseMessage> Receive(Guid? order, Guid? invoice, bool allowExcess, params (Guid Id, string Code, decimal Qty)[] lines) =>
        Post("/api/v1/purchases/receptions", new
        {
            purchaseOrderId = order, purchaseInvoiceId = invoice, supplierId = _supplier, supplierName = "Proveedor Ficticio",
            receptionDate = "2026-12-01T00:00:00Z", warehouseLocation = "", allowExcess,
            items = lines.Select(l => new { productId = l.Id, code = l.Code, description = l.Code, quantity = l.Qty })
        });

    private int _number;
    private Task<HttpResponseMessage> Bill(Guid? order, Guid[]? receptions, params (Guid Id, string Code, decimal Qty)[] lines) =>
        Post("/api/v1/purchases/invoices", new
        {
            invoiceType = "A", pointOfSale = 1, invoiceNumber = ++_number, purchaseOrderId = order, purchaseReceptionIds = receptions,
            supplierId = _supplier, supplierName = "Proveedor Ficticio", supplierDocument = "30111222333", supplierTaxCondition = "ResponsableInscripto",
            issueDate = "2026-12-01T00:00:00Z", dueDate = "2026-12-01T00:00:00Z", currency = "ARS", exchangeRate = 1m,
            iibbPerception = 0m, ivaPerception = 0m, otherTaxes = 0m,
            items = lines.Select(l => new { productId = l.Id, code = l.Code, description = l.Code, quantity = l.Qty, unitPrice = 50m, vatRate = 21m })
        });

    private async Task<string> OrderStatus(Guid id) => (await Get($"/api/v1/purchases/orders/{id}")).GetProperty("status").GetString()!;
    private async Task<string> InvoiceStatus(Guid id) => (await Get($"/api/v1/purchases/invoices/{id}")).GetProperty("receptionStatus").GetString()!;

    [Fact]
    public async Task An_order_is_complete_line_by_line_and_extra_goods_need_confirmation()
    {
        var cell = await Product("CELDA");
        var cable = await Product("CABLE");
        var labor = await Product("FLETE", service: true);
        var order = Id(await Json(await Order_(("CELDA", cell, 2m), ("CABLE", cable, 10m), ("FLETE", labor, 1m))));

        // 12,5 metros de cable sobre 10 pedidos: avisa y no entra nada hasta confirmar.
        var warning = await Rejected(await Receive(order, null, false, (cable, "CABLE", 12.5m)));
        Assert.Contains("2,5 de más", warning);
        Assert.Equal("Draft", await OrderStatus(order));
        await Json(await Receive(order, null, true, (cable, "CABLE", 12.5m)));

        // Entraron 12,5 unidades de 13 pedidas, pero de las celdas no llegó ninguna.
        await Json(await Receive(order, null, false, (cell, "CELDA", 1m)));
        Assert.Equal("PartiallyReceived", await OrderStatus(order));
        Assert.Contains("no se puede anular", await Rejected(await _client.PutAsJsonAsync($"/api/v1/purchases/orders/{order}/status", new { status = "Cancelled" })));

        // El flete no lleva stock: no se espera.
        var last = Id(await Json(await Receive(order, null, false, (cell, "CELDA", 1m))));
        Assert.Equal("Received", await OrderStatus(order));

        await Json(await Post($"/api/v1/purchases/receptions/{last}/cancel", new { reason = "cargada dos veces" }));
        Assert.Equal("PartiallyReceived", await OrderStatus(order));
        Assert.Contains("no está en la orden", await Rejected(await Receive(order, null, false, (await Product("OTRO"), "OTRO", 1m))));

        Task<HttpResponseMessage> Order_(params (string Code, Guid Id, decimal Qty)[] lines) => Post("/api/v1/purchases/orders", new
        {
            supplierId = _supplier, supplierName = "Proveedor Ficticio", supplierDocument = "30111222333", currency = "ARS", exchangeRate = 1m,
            items = lines.Select(l => new { productId = l.Id, code = l.Code, description = l.Code, quantity = l.Qty, unitPrice = 50m, discountPercent = 0m, taxRate = 21m })
        });
    }

    [Fact]
    public async Task One_invoice_can_arrive_in_several_deliveries()
    {
        var cell = await Product("CELDA");
        var invoice = Id(await Json(await Bill(null, null, (cell, "CELDA", 5m))));
        Assert.Equal("Pending", await InvoiceStatus(invoice));

        var first = Id(await Json(await Receive(null, invoice, false, (cell, "CELDA", 2m))));
        var partial = await Get($"/api/v1/purchases/invoices/{invoice}");
        Assert.Equal("Partial", partial.GetProperty("receptionStatus").GetString());
        Assert.Equal(2m, partial.GetProperty("items")[0].GetProperty("receivedQuantity").GetDecimal());

        Assert.Contains("1 de más", await Rejected(await Receive(null, invoice, false, (cell, "CELDA", 4m))));
        await Json(await Receive(null, invoice, false, (cell, "CELDA", 3m)));
        Assert.Equal("Complete", await InvoiceStatus(invoice));

        // Facturada no se anula; desvinculada, sí, y la factura vuelve a esperar.
        Assert.Contains("A 0001-", await Rejected(await Post($"/api/v1/purchases/receptions/{first}/cancel", new { reason = "x" })));
        await Json(await Post($"/api/v1/purchases/receptions/{first}/unlink-invoice", new { }));
        await Json(await Post($"/api/v1/purchases/receptions/{first}/cancel", new { reason = "x" }));
        Assert.Equal("Partial", await InvoiceStatus(invoice));

        // Lo que falta no va a llegar: se cierra con motivo.
        await Rejected(await Post($"/api/v1/purchases/invoices/{invoice}/close-reception", new { closed = true, reason = "" }));
        await Json(await Post($"/api/v1/purchases/invoices/{invoice}/close-reception", new { closed = true, reason = "El proveedor hace nota de crédito" }));
        Assert.Equal("Complete", await InvoiceStatus(invoice));
        await Json(await Post($"/api/v1/purchases/invoices/{invoice}/close-reception", new { closed = false }));
        Assert.Equal("Partial", await InvoiceStatus(invoice));
    }

    [Fact]
    public async Task Deliveries_of_an_order_are_billed_together_or_apart_without_repeating()
    {
        var cell = await Product("CELDA");
        var order = Id(await Order("USD", 1000m, (cell, "CELDA", 6m, 20m)));
        var a = Id(await Json(await Receive(order, null, false, (cell, "CELDA", 1m))));
        var b = Id(await Json(await Receive(order, null, false, (cell, "CELDA", 2m))));

        // Una factura por las dos entregas.
        var first = Id(await Json(await Bill(order, [a, b], (cell, "CELDA", 3m))));
        Assert.Equal("Complete", await InvoiceStatus(first));
        Assert.Contains("ya está vinculada", await Rejected(await Bill(order, [a], (cell, "CELDA", 1m))));

        // La entrega siguiente no se cuelga de la factura que ya está completa.
        var c = Id(await Json(await Receive(order, null, false, (cell, "CELDA", 1m))));
        Assert.Equal(0, (await Get($"/api/v1/purchases/receptions/{c}")).GetProperty("invoices").GetArrayLength());

        // Factura adelantada por el resto: toma la entrega sin facturar y espera lo que falta.
        var second = Id(await Json(await Bill(order, null, (cell, "CELDA", 3m))));
        Assert.Equal("Partial", await InvoiceStatus(second));
        var d = await Json(await Receive(order, null, false, (cell, "CELDA", 2m)));
        Assert.Equal(second, Id(d.GetProperty("invoices")[0]));
        Assert.Equal("Complete", await InvoiceStatus(second));
        Assert.Equal("Received", await OrderStatus(order));

        // Anulada la factura, sus entregas se pueden facturar otra vez.
        await Json(await Post($"/api/v1/purchases/invoices/{first}/cancel", new { reason = "mal cargada" }));
        await Json(await Bill(order, [a, b], (cell, "CELDA", 3m)));

        await using var db = new NpgsqlConnection(_factory.DatabaseConnectionString);
        await db.OpenAsync();
        // Sin factura, el costo sale de la orden en dólares.
        await using var cost = new NpgsqlCommand("""SELECT "UnitCostArs", "UnitCostUsd" FROM sales."StockMovements" WHERE "ReferenceId" = @r""", db);
        cost.Parameters.AddWithValue("r", a);
        await using (var reader = await cost.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.Equal((20000m, 20m), (reader.GetDecimal(0), reader.GetDecimal(1)));
        }
        await using var stock = new NpgsqlCommand("""SELECT sum("PhysicalStock") FROM sales."StockItems" WHERE "ProductId" = @p""", db);
        stock.Parameters.AddWithValue("p", cell);
        Assert.Equal(6m, (decimal)(await stock.ExecuteScalarAsync())!);
    }
}
