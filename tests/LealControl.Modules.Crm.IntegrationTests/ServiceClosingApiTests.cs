using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>
/// Del presupuesto a la factura de un servicio: los repuestos posibles viajan sin cantidad, el remito sale antes del
/// trabajo y quien cierra la orden carga lo usado. El stock sale una sola vez y sin cerrar no se factura.
/// </summary>
public sealed class ServiceClosingApiTests : IAsyncLifetime
{
    private readonly CrmWebApplicationFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.Clone();
    }

    private static async Task<Guid> ProductAsync(HttpClient client, string code, string name, string type, bool trackStock, decimal stock)
    {
        var id = (await Json(await client.PostAsJsonAsync("/api/v1/sales/products", new
        {
            code, name, type, saleCurrency = "ARS", basePrice = 1000m, purchaseCurrency = "ARS", costPrice = 500m, taxRate = 21m,
            trackStock, minStock = 0m, baseUnit = "UN", hasSerialNumber = false, trackLot = false
        }))).GetProperty("id").GetGuid();
        if (trackStock)
            await Json(await client.PostAsJsonAsync("/api/v1/sales/inventory/adjust", new { productId = id, newPhysicalStock = stock, minimumStock = 0m, reason = "Count" }));
        return id;
    }

    private static async Task<decimal> StockAsync(HttpClient client, Guid productId) =>
        (await Json(await client.GetAsync("/api/v1/sales/inventory"))).EnumerateArray()
            .Where(s => s.GetProperty("productId").GetGuid() == productId).Sum(s => s.GetProperty("physicalStock").GetDecimal());

    private static async Task<Guid> CustomerAsync(HttpClient client) =>
        (await Json(await client.PostAsJsonAsync("/api/v1/crm/customers", new
        {
            legalName = "Molinos del Sur SA", documentType = "Cuit", documentNumber = "20123456786",
            taxCondition = "ResponsableInscripto", iibbRegime = "Local", isCustomer = true, isSupplier = false
        }))).GetProperty("id").GetGuid();

    private static async Task<Guid> ServiceOrderAsync(HttpClient client, object body) =>
        (await Json(await client.PostAsJsonAsync("/api/v1/sales/service-orders", body))).GetProperty("id").GetGuid();

    private const string Orders = "/api/v1/sales/service-orders";

    private static async Task<string> RejectedAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{response.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement.TryGetProperty("detail", out var d) ? d.GetString()! : body;
    }

    private static object Line(Guid product, string description, decimal quantity, decimal price, bool optional = false, decimal discount = 0m) =>
        new { productId = product, description, quantity, unitPrice = price, currencyCode = "ARS", discountPercent = discount, taxRate = 21m, isOptional = optional };

    private static async Task<JsonElement> SaleAsync(HttpClient client, Guid customer, decimal discount, params object[] lines) =>
        await Json(await client.PostAsJsonAsync("/api/v1/sales/orders", new
        {
            customerId = customer, currency = "ARS", exchangeRateUsdBillete = 1m, exchangeRateUsdDivisa = 1m, discountPercent = discount, lines
        }));

    private static Guid LineOf(JsonElement sale, Guid product) =>
        sale.GetProperty("lines").EnumerateArray().First(l => l.GetProperty("productId").GetGuid() == product && !l.GetProperty("isOptional").GetBoolean()).GetProperty("id").GetGuid();

    private static Task<Guid> VisitAsync(HttpClient client, Guid sale) =>
        ServiceOrderAsync(client, new { salesOrderId = sale, description = "Calibración en planta", start = "2026-10-05T08:00:00-03:00", end = "2026-10-05T18:00:00-03:00" });

    private static async Task<Guid> RemitoAsync(HttpClient client, Guid os, Guid line, decimal quantity = 1m) =>
        (await Json(await client.PostAsJsonAsync($"{Orders}/{os}/remito", new { lines = new[] { new { orderLineId = line, quantity } } }))).GetProperty("remitoId").GetGuid();

    private static Task<HttpResponseMessage> CloseAsync(HttpClient client, Guid os, params object[] items) =>
        client.PostAsJsonAsync($"{Orders}/{os}/complete", new { workPerformed = "Calibrada", items });

    private static async Task<HttpResponseMessage> InvoiceAsync(HttpClient client, Guid customer, Guid[] remitos, Func<JsonElement, bool>? only = null, Guid? order = null, Guid? replaces = null)
    {
        var items = new List<object>();
        foreach (var id in remitos)
            foreach (var i in (await Json(await client.GetAsync($"/api/v1/sales/remitos/{id}"))).GetProperty("items").EnumerateArray().Where(only ?? (i => i.GetProperty("billable").GetBoolean())))
                items.Add(new
                {
                    productId = i.GetProperty("productId").ValueKind == JsonValueKind.Null ? (Guid?)null : i.GetProperty("productId").GetGuid(), remitoItemId = i.GetProperty("id").GetGuid(),
                    code = i.GetProperty("code").GetString(), description = i.GetProperty("description").GetString(), quantity = i.GetProperty("quantity").GetDecimal(),
                    unitPrice = i.GetProperty("unitPrice").ValueKind == JsonValueKind.Null ? 1000m : i.GetProperty("unitPrice").GetDecimal(), vatRate = 21m
                });
        if (items.Count == 0) items.Add(new { code = "X", description = "Servicio", quantity = 1m, unitPrice = 1000m, vatRate = 21m });
        return await client.PostAsJsonAsync("/api/v1/sales/invoices", new
        {
            invoiceType = "A", pointOfSale = 1, orderId = order, remitoIds = remitos, replacesInvoiceId = replaces, customerId = customer, customerName = "Molinos del Sur SA", customerDocument = "20123456786",
            customerTaxCondition = "ResponsableInscripto", customerAddress = "", issueDate = "2026-10-02", dueDate = "2026-10-12", fiscalConcept = 3,
            serviceFrom = "2026-10-01", serviceTo = "2026-10-02", currency = "ARS", exchangeRate = 1m, items
        });
    }

    [Fact]
    public async Task Parts_travel_unfilled_and_are_charged_and_leave_stock_once_when_the_order_is_closed()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var customer = await CustomerAsync(client);
        var calibration = await ProductAsync(client, "CAL", "Calibración de balanza", "Service", false, 0);
        var cell = await ProductAsync(client, "CEL", "Celda de carga", "Product", true, 5);
        var filter = await ProductAsync(client, "FIL", "Filtro", "Product", true, 10);

        // Pedido: el servicio firme; la celda y el cable son repuestos posibles, que no suman al total.
        var sale = await SaleAsync(client, customer, 10m, Line(calibration, "Calibración de balanza", 1, 1000m), Line(cell, "Celda de carga", 1, 500m, true, 20m));
        var saleId = sale.GetProperty("id").GetGuid();
        Assert.Equal(1000m, sale.GetProperty("subtotal").GetDecimal());

        // La orden trae la celda sin cantidad. Quien no ve Ventas la ve sin precio.
        var os = await VisitAsync(client, saleId);
        var possible = Assert.Single((await Json(await client.GetAsync($"{Orders}/{os}/items"))).EnumerateArray().ToArray());
        Assert.Equal(0m, possible.GetProperty("quantity").GetDecimal());
        Assert.False(possible.TryGetProperty("unitPrice", out _));
        var closing = await Json(await client.GetAsync($"{Orders}/{os}/closing"));
        Assert.Equal(900m, closing.GetProperty("orderNet").GetDecimal());
        Assert.Equal(360m, closing.GetProperty("items")[0].GetProperty("agreedPrice").GetDecimal());

        // El remito previo ofrece solo el servicio, no mueve stock y no se factura.
        var preview = await Json(await client.GetAsync($"{Orders}/{os}/remito-preview"));
        Assert.Equal("Calibración de balanza", Assert.Single(preview.GetProperty("orderLines").EnumerateArray().ToArray()).GetProperty("description").GetString());
        await RejectedAsync(await client.PostAsJsonAsync($"{Orders}/{os}/remito", new { lines = new[] { new { orderLineId = LineOf(sale, calibration), quantity = 2m } } }));
        Assert.Contains("generá primero el remito", await RejectedAsync(await CloseAsync(client, os, new { productId = cell, quantity = 1m, unitPrice = 500m, discountPercent = 28m, taxRate = 21m })));
        Assert.Contains("orden de servicio sin cerrar", await (await InvoiceAsync(client, customer, [], order: saleId)).Content.ReadAsStringAsync());
        var remito = await RemitoAsync(client, os, LineOf(sale, calibration));
        var issued = await Json(await client.GetAsync($"/api/v1/sales/remitos/{remito}"));
        Assert.Equal("InService", issued.GetProperty("status").GetString());
        Assert.Equal(new DateTime(2026, 10, 5, 12, 0, 0, DateTimeKind.Utc), issued.GetProperty("deliveryDate").GetDateTime().ToUniversalTime());
        Assert.Equal(5m, await StockAsync(client, cell));
        Assert.Contains("está en servicio", await (await InvoiceAsync(client, customer, [remito])).Content.ReadAsStringAsync());

        // Cierre: dos celdas al precio pactado, un filtro sin cotizar (necesita precio) y una cinta sin cargo.
        object[] Used(decimal? filterPrice) =>
        [
            new { productId = cell, quantity = 2m, serialNumbers = "SN-1, SN-2", unitPrice = 500m, discountPercent = 28m, taxRate = 21m, quoted = true },
            new { productId = filter, quantity = 1m, unitPrice = filterPrice, taxRate = 21m },
            new { description = "Cinta aisladora", quantity = 1m, billable = false }
        ];
        Assert.Contains("no tiene precio", await RejectedAsync(await CloseAsync(client, os, Used(null))));
        Assert.Equal(5m, await StockAsync(client, cell));
        var done = await Json(await CloseAsync(client, os, Used(80m)));
        Assert.Equal("Completed", done.GetProperty("status").GetString());
        Assert.False(string.IsNullOrEmpty(done.GetProperty("closedBy").GetString()));
        Assert.Equal(3m, await StockAsync(client, cell));
        Assert.Equal(9m, await StockAsync(client, filter));
        await RejectedAsync(await CloseAsync(client, os, Used(80m)));
        Assert.Equal(3m, await StockAsync(client, cell));

        var saved = await Json(await client.GetAsync($"/api/v1/sales/remitos/{remito}"));
        Assert.Equal("Delivered", saved.GetProperty("status").GetString());
        var items = saved.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(4, items.Length);
        var cells = items.Single(i => i.GetProperty("description").GetString() == "Celda de carga (S/N: SN-1, SN-2)");
        Assert.Equal(500m, cells.GetProperty("unitPrice").GetDecimal());
        Assert.False(items.Single(i => i.GetProperty("description").GetString() == "Cinta aisladora").GetProperty("billable").GetBoolean());
        var log = (await Json(await client.GetAsync($"{Orders}/{os}/events"))).EnumerateArray().Select(e => e.GetProperty("text").GetString()!).ToArray();
        Assert.Contains("Filtro a 80.00 (no estaba cotizado)", log[^1].Replace(',', '.'));

        // Reabrir devuelve el stock y permite corregir; se cierra con una sola celda.
        Assert.Contains("por qué", await RejectedAsync(await client.PostAsJsonAsync($"{Orders}/{os}/reopen", new { reason = "" })));
        await Json(await client.PostAsJsonAsync($"{Orders}/{os}/reopen", new { reason = "Se usó una sola celda" }));
        Assert.Equal(5m, await StockAsync(client, cell));
        Assert.Equal(1, (await Json(await client.GetAsync($"/api/v1/sales/remitos/{remito}"))).GetProperty("items").GetArrayLength());
        await Json(await CloseAsync(client, os, new { productId = cell, quantity = 1m, unitPrice = 500m, discountPercent = 28m, taxRate = 21m, quoted = true },
            new { description = "Cinta aisladora", quantity = 1m, billable = false }));
        Assert.Equal(4m, await StockAsync(client, cell));
        Assert.Equal(10m, await StockAsync(client, filter));

        // Factura: exactamente lo que se cobra; con lo sin cargo se rechaza. Después ya no se reabre ni vuelve a mover stock.
        Assert.Equal(HttpStatusCode.BadRequest, (await InvoiceAsync(client, customer, [remito], _ => true)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await InvoiceAsync(client, customer, [remito], i => !i.GetProperty("usedInService").GetBoolean())).StatusCode);
        await Json(await InvoiceAsync(client, customer, [remito]));
        Assert.Equal(4m, await StockAsync(client, cell));
        Assert.Contains("ya está en la factura", await RejectedAsync(await client.PostAsJsonAsync($"{Orders}/{os}/reopen", new { reason = "Tarde" })));
    }

    [Fact]
    public async Task A_product_sold_in_the_order_and_also_used_as_a_part_is_not_counted_twice()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var customer = await CustomerAsync(client);
        var calibration = await ProductAsync(client, "CAL", "Calibración", "Service", false, 0);
        var cell = await ProductAsync(client, "CEL", "Celda de carga", "Product", true, 5);
        var sale = await SaleAsync(client, customer, 0m, Line(calibration, "Calibración", 2, 1000m), Line(cell, "Celda de carga", 1, 500m));

        // La celda vendida todavía no se entregó: usarla como repuesto no la da por entregada.
        var os = await VisitAsync(client, sale.GetProperty("id").GetGuid());
        await RemitoAsync(client, os, LineOf(sale, calibration));
        await Json(await CloseAsync(client, os, new { productId = cell, quantity = 1m, billable = false }));
        Assert.Equal(4m, await StockAsync(client, cell));
        var second = await VisitAsync(client, sale.GetProperty("id").GetGuid());
        var preview = await Json(await client.GetAsync($"{Orders}/{second}/remito-preview"));
        Assert.All(preview.GetProperty("orderLines").EnumerateArray().ToArray(), l => Assert.Equal(1m, l.GetProperty("pending").GetDecimal()));

        // Se entrega con el segundo remito; si el trabajo se cancela, el remito se anula y vuelve al stock.
        var remito = await RemitoAsync(client, second, LineOf(sale, cell));
        Assert.Equal(3m, await StockAsync(client, cell));
        Assert.Contains("por qué", await RejectedAsync(await client.PostAsJsonAsync($"{Orders}/{second}/cancel", new { reason = "" })));
        await Json(await client.PostAsJsonAsync($"{Orders}/{second}/cancel", new { reason = "El cliente lo suspendió" }));
        Assert.Equal(4m, await StockAsync(client, cell));
        Assert.Equal("Cancelled", (await Json(await client.GetAsync($"/api/v1/sales/remitos/{remito}"))).GetProperty("status").GetString());
        Assert.Contains("El cliente lo suspendió", (await Json(await client.GetAsync($"{Orders}/{second}/events"))).EnumerateArray().Last().GetProperty("text").GetString());
    }

    [Fact]
    public async Task Several_remitos_of_the_same_customer_go_in_one_invoice()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var customer = await CustomerAsync(client);
        var other = (await Json(await client.PostAsJsonAsync("/api/v1/crm/customers", new
        {
            legalName = "Otra Planta SA", documentType = "Cuit", documentNumber = "20301112344", taxCondition = "ResponsableInscripto", iibbRegime = "Local", isCustomer = true, isSupplier = false
        }))).GetProperty("id").GetGuid();
        var calibration = await ProductAsync(client, "CAL", "Calibración", "Service", false, 0);
        async Task<Guid> ClosedAsync(Guid of)
        {
            var sale = await SaleAsync(client, of, 0m, Line(calibration, "Calibración", 1, 1000m));
            var os = await VisitAsync(client, sale.GetProperty("id").GetGuid());
            var remito = await RemitoAsync(client, os, LineOf(sale, calibration));
            await Json(await CloseAsync(client, os));
            return remito;
        }
        var first = await ClosedAsync(customer);
        var second = await ClosedAsync(customer);
        var third = await ClosedAsync(customer);
        var foreign = await ClosedAsync(other);

        Assert.Equal(HttpStatusCode.BadRequest, (await InvoiceAsync(client, customer, [first, foreign])).StatusCode);
        var invoice = await Json(await InvoiceAsync(client, customer, [first, second]));
        Assert.Equal(2000m, invoice.GetProperty("subtotal").GetDecimal());
        var full = await Json(await client.GetAsync($"/api/v1/sales/invoices/{invoice.GetProperty("id").GetGuid()}"));
        Assert.Equal(new[] { first, second }.Order(), full.GetProperty("remitoIds").EnumerateArray().Select(r => r.GetGuid()).Order());
        foreach (var id in new[] { first, second })
            Assert.Equal(invoice.GetProperty("id").GetGuid(), (await Json(await client.GetAsync($"/api/v1/sales/remitos/{id}"))).GetProperty("invoiceId").GetGuid());

        // Uno ya facturado no entra en otra factura; el tercero se factura aparte.
        Assert.Equal(HttpStatusCode.BadRequest, (await InvoiceAsync(client, customer, [second, third])).StatusCode);
        await Json(await InvoiceAsync(client, customer, [third]));

        // Corregir el borrador dejando uno afuera: ese remito vuelve a quedar pendiente.
        await Json(await InvoiceAsync(client, customer, [first], replaces: invoice.GetProperty("id").GetGuid()));
        Assert.Equal(JsonValueKind.Null, (await Json(await client.GetAsync($"/api/v1/sales/remitos/{second}"))).GetProperty("invoiceId").ValueKind);
    }

    [Fact]
    public async Task Without_a_sales_order_the_service_goes_in_the_remito_and_the_parts_when_closing()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var customer = await CustomerAsync(client);
        var filter = await ProductAsync(client, "FIL", "Filtro", "Product", true, 10);

        // Sin cliente de la base no hay remito.
        var loose = await ServiceOrderAsync(client, new { customerName = "Cliente suelto", noOrderReason = "Visit", description = "Visita", start = "2026-10-05T08:00:00-03:00", end = "2026-10-05T10:00:00-03:00" });
        Assert.False((await Json(await client.GetAsync($"{Orders}/{loose}/remito-preview"))).GetProperty("ready").GetBoolean());

        // Cortesía: el trabajo y los repuestos van en el remito sin cargo.
        var os = await ServiceOrderAsync(client, new { customerId = customer, noOrderReason = "Courtesy", description = "Cambio de filtros", start = "2026-10-05T08:00:00-03:00", end = "2026-10-05T10:00:00-03:00" });
        var remito = (await Json(await client.PostAsJsonAsync($"{Orders}/{os}/remito", new { lines = Array.Empty<object>() }))).GetProperty("remitoId").GetGuid();
        await Json(await CloseAsync(client, os, new { productId = filter, quantity = 3m, billable = false }));
        var saved = await Json(await client.GetAsync($"/api/v1/sales/remitos/{remito}"));
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("orderId").ValueKind);
        Assert.Equal("20123456786", saved.GetProperty("customerDocument").GetString());
        // El orden de los ítems no está garantizado: se busca la línea del servicio entre todas.
        Assert.Contains(saved.GetProperty("items").EnumerateArray(), i => i.GetProperty("description").GetString()!.StartsWith("Servicio OS-"));
        Assert.All(saved.GetProperty("items").EnumerateArray().ToArray(), i => Assert.False(i.GetProperty("billable").GetBoolean()));
        Assert.Equal(7m, await StockAsync(client, filter));

        // Trabajo interno: sin remito, el repuesto sale como consumo.
        var inside = await ServiceOrderAsync(client, new { noOrderReason = "Internal", description = "Revisar el taller", start = "2026-10-05T08:00:00-03:00", end = "2026-10-05T10:00:00-03:00" });
        await Json(await CloseAsync(client, inside, new { productId = filter, quantity = 1m }));
        Assert.Equal(6m, await StockAsync(client, filter));
    }

    [Fact]
    public async Task Quoted_optional_parts_reach_the_order_as_possible_parts()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var customer = await CustomerAsync(client);
        var calibration = await ProductAsync(client, "CAL", "Calibración", "Service", false, 0);
        var cell = await ProductAsync(client, "CEL", "Celda de carga", "Product", true, 5);
        var quote = await Json(await client.PostAsJsonAsync("/api/v1/sales/quotes", new
        {
            customerId = customer, currency = "ARS", exchangeRateUsdBillete = 1m, exchangeRateUsdDivisa = 1m, discountPercent = 0m, validityDays = 15,
            lines = new[] { Line(calibration, "Calibración", 1, 1000m), Line(cell, "Celda de carga", 1, 500m, true) }
        }));
        var firm = quote.GetProperty("lines").EnumerateArray().Where(l => !l.GetProperty("isOptional").GetBoolean()).Select(l => l.GetProperty("id").GetGuid()).ToArray();
        await client.PutAsJsonAsync($"/api/v1/sales/quotes/{quote.GetProperty("id").GetGuid()}/status", new { status = "Accepted" });
        var sale = await Json(await client.PostAsJsonAsync($"/api/v1/sales/orders/from-quote/{quote.GetProperty("id").GetGuid()}", new { selectedLineIds = firm, keepOptionalLines = true }));
        Assert.Equal(1000m, sale.GetProperty("subtotal").GetDecimal());
        Assert.True(sale.GetProperty("lines").EnumerateArray().Single(l => l.GetProperty("productId").GetGuid() == cell).GetProperty("isOptional").GetBoolean());
        var os = await VisitAsync(client, sale.GetProperty("id").GetGuid());
        Assert.Equal("Celda de carga", (await Json(await client.GetAsync($"{Orders}/{os}/items")))[0].GetProperty("description").GetString());
    }
}
