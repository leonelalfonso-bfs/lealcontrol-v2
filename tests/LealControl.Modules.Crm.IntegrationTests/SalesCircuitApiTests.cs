using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>Pedido, remito y factura: se edita de verdad, no se factura dos veces y lo que se anula vuelve atrás con su motivo.</summary>
public sealed class SalesCircuitApiTests : IAsyncLifetime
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

    private static async Task<string> Rejected(Task<HttpResponseMessage> call)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{response.StatusCode}: {body}");
        return System.Text.RegularExpressions.Regex.Unescape(body);
    }

    private static async Task<Guid> ProductAsync(HttpClient client, string code, decimal stock)
    {
        var id = (await Json(await client.PostAsJsonAsync("/api/v1/sales/products", new
        {
            code, name = "Producto " + code, type = "Product", saleCurrency = "ARS", basePrice = 1000m, purchaseCurrency = "ARS", costPrice = 500m,
            taxRate = 21m, trackStock = true, minStock = 0m, baseUnit = "UN", hasSerialNumber = false, trackLot = false
        }))).GetProperty("id").GetGuid();
        await Json(await client.PostAsJsonAsync("/api/v1/sales/inventory/adjust", new { productId = id, newPhysicalStock = stock, minimumStock = 0m, reason = "Count" }));
        return id;
    }

    private static async Task<decimal> StockAsync(HttpClient client, Guid product) =>
        (await Json(await client.GetAsync("/api/v1/sales/inventory"))).EnumerateArray()
            .Where(s => s.GetProperty("productId").GetGuid() == product).Sum(s => s.GetProperty("physicalStock").GetDecimal());

    private static object Line(Guid product, decimal quantity, decimal price = 100m, Guid? id = null) => new
    {
        id, productId = product, description = "Renglón " + product.ToString("N")[..6], quantity, unitPrice = price, currencyCode = "ARS",
        discountPercent = 0m, taxRate = 21m, isOptional = false
    };

    private static object OrderBody(Guid customer, object[] lines, decimal discount = 0m) =>
        new { customerId = customer, currency = "ARS", exchangeRateUsdBillete = 1m, exchangeRateUsdDivisa = 1m, discountPercent = discount, lines };

    private static async Task<JsonElement> OrderAsync(HttpClient client, Guid customer, params object[] lines) =>
        await Json(await client.PostAsJsonAsync("/api/v1/sales/orders", OrderBody(customer, lines)));

    private static async Task<JsonElement> GetOrder(HttpClient client, Guid id) => await Json(await client.GetAsync($"/api/v1/sales/orders/{id}"));

    private static Task<HttpResponseMessage> Remito(HttpClient client, Guid order, Guid customer, Guid product, decimal quantity) =>
        client.PostAsJsonAsync("/api/v1/sales/remitos", new
        {
            orderId = order, customerId = customer, customerName = "Cliente de prueba", customerDocument = "20123456786", deliveryDate = "2026-10-02",
            items = new[] { new { productId = product, code = "X", description = "Renglón " + product.ToString("N")[..6], quantity, unitMeasure = "UN" } }
        });

    private static Task<HttpResponseMessage> Invoice(HttpClient client, Guid customer, Guid product, decimal quantity, Guid? order = null,
        JsonElement? remito = null, decimal vat = 21m, string issue = "2026-10-02", string due = "2026-10-30", string type = "A", Guid? replaces = null) =>
        client.PostAsJsonAsync("/api/v1/sales/invoices", new
        {
            invoiceType = type, pointOfSale = 1, orderId = order, remitoIds = remito is { } r ? new[] { r.GetProperty("id").GetGuid() } : null,
            customerId = customer, customerName = "Cliente de prueba", customerDocument = "20123456786", customerTaxCondition = "ResponsableInscripto",
            issueDate = issue, dueDate = due, currency = "ARS", exchangeRate = 1m, fiscalConcept = 1, replacesInvoiceId = replaces,
            items = new[]
            {
                new
                {
                    productId = product, code = "X", description = "Renglón " + product.ToString("N")[..6], quantity, unitPrice = 100m, vatRate = vat,
                    remitoItemId = remito?.GetProperty("items")[0].GetProperty("id").GetGuid()
                }
            }
        });

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    private static string Status(JsonElement e) => e.GetProperty("status").GetString()!;

    [Fact]
    public async Task Editing_an_order_saves_its_lines_and_protects_what_was_delivered_or_invoiced()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var customer = Guid.NewGuid();
        var (a, b) = (await ProductAsync(client, "ED-A", 20m), await ProductAsync(client, "ED-B", 20m));
        var order = await OrderAsync(client, customer, Line(a, 1m));
        var lineA = Id(order.GetProperty("lines")[0]);
        var url = $"/api/v1/sales/orders/{Id(order)}";

        var edited = await Json(await client.PutAsJsonAsync(url, OrderBody(customer, [Line(a, 5m, 100m, lineA), Line(b, 2m, 50m)])));
        Assert.Equal(726m, edited.GetProperty("total").GetDecimal());
        var saved = await GetOrder(client, Id(order));
        Assert.Equal([5m, 2m], saved.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("quantity").GetDecimal()).OrderDescending());
        var lineB = Id(saved.GetProperty("lines").EnumerateArray().First(l => l.GetProperty("productId").GetGuid() == b));

        await Rejected(client.PutAsJsonAsync(url, OrderBody(customer, [Line(a, -1m, 100m, lineA)])));
        await Rejected(client.PutAsJsonAsync(url, OrderBody(customer, [])));

        var remito = await Json(await Remito(client, Id(order), customer, a, 3m));
        Assert.Contains("ya hay 3", await Rejected(client.PutAsJsonAsync(url, OrderBody(customer, [Line(a, 2m, 100m, lineA), Line(b, 2m, 50m, lineB)]))));
        Assert.Contains("ya hay 3", await Rejected(client.PutAsJsonAsync(url, OrderBody(customer, [Line(b, 2m, 50m, lineB)]))));
        Assert.Contains("cliente", await Rejected(client.PutAsJsonAsync(url, OrderBody(Guid.NewGuid(), [Line(a, 5m, 100m, lineA), Line(b, 2m, 50m, lineB)]))));

        await Json(await Invoice(client, customer, a, 3m, remito: remito));
        Assert.Contains("ya está facturado", await Rejected(client.PutAsJsonAsync(url, OrderBody(customer, [Line(a, 5m, 90m, lineA), Line(b, 2m, 50m, lineB)]))));
        // Sacar lo que faltaba deja el pedido terminado; volver a agregar algo lo reabre.
        Assert.Equal("Invoiced", Status(await Json(await client.PutAsJsonAsync(url, OrderBody(customer, [Line(a, 3m, 100m, lineA)])))));
        Assert.Equal("Dispatched", Status(await Json(await client.PutAsJsonAsync(url, OrderBody(customer, [Line(a, 3m, 100m, lineA), Line(b, 1m)])))));
    }

    [Fact]
    public async Task An_order_is_invoiced_once_and_never_when_cancelled()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var customer = Guid.NewGuid();
        var (a, other) = (await ProductAsync(client, "FA-A", 20m), await ProductAsync(client, "FA-B", 20m));
        var order = await OrderAsync(client, customer, Line(a, 4m));

        Assert.Contains("no está en el pedido", await Rejected(Invoice(client, customer, other, 1m, Id(order))));
        // Dos personas a la vez por el total: entra una sola.
        var both = await Task.WhenAll(Invoice(client, customer, a, 4m, Id(order)), Invoice(client, customer, a, 4m, Id(order)));
        Assert.Single(both, r => r.IsSuccessStatusCode);
        Assert.Contains("ya está facturado", await Rejected(Invoice(client, customer, a, 1m, Id(order))));
        var invoiced = await GetOrder(client, Id(order));
        Assert.Equal("Invoiced", Status(invoiced));
        Assert.Equal(4m, invoiced.GetProperty("lines")[0].GetProperty("invoicedQuantity").GetDecimal());
        Assert.Contains("remitos o facturas", await Rejected(client.PutAsJsonAsync($"/api/v1/sales/orders/{Id(order)}/status", new { status = "Cancelled" })));
        Assert.Equal(16m, await StockAsync(client, a));

        // Entregar después lo que ya se facturó no descuenta otra vez ni queda para facturar.
        var remito = await Json(await Remito(client, Id(order), customer, a, 4m));
        Assert.Equal(16m, await StockAsync(client, a));
        Assert.False(remito.GetProperty("items")[0].GetProperty("billable").GetBoolean());
        var invoice = await Json(both.Single(r => r.IsSuccessStatusCode));
        Assert.Contains("anulá primero ese remito", await Rejected(client.PostAsJsonAsync($"/api/v1/sales/invoices/{Id(invoice)}/discard", new { reason = "Prueba" })));

        var cancelled = await OrderAsync(client, customer, Line(a, 1m));
        await Json(await client.PutAsJsonAsync($"/api/v1/sales/orders/{Id(cancelled)}/status", new { status = "Cancelled" }));
        Assert.Contains("cancelado", await Rejected(Invoice(client, customer, a, 1m, Id(cancelled))));
        Assert.Contains("cancelado", await Rejected(client.PutAsJsonAsync($"/api/v1/sales/orders/{Id(cancelled)}", OrderBody(customer, [Line(a, 2m)]))));
    }

    [Fact]
    public async Task Discarding_a_draft_returns_everything_and_keeps_the_reason()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var customer = Guid.NewGuid();
        var a = await ProductAsync(client, "DE-A", 10m);
        var order = await OrderAsync(client, customer, Line(a, 4m));
        var direct = await Json(await Invoice(client, customer, a, 4m, Id(order)));
        Assert.Equal(6m, await StockAsync(client, a));

        var discard = $"/api/v1/sales/invoices/{Id(direct)}/discard";
        await Rejected(client.PostAsJsonAsync(discard, new { reason = " " }));
        var discarded = await Json(await client.PostAsJsonAsync(discard, new { reason = "Era otro cliente" }));
        Assert.Equal(("Cancelled", "Era otro cliente"), (Status(discarded), discarded.GetProperty("cancelReason").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(discarded.GetProperty("cancelledBy").GetString()));
        Assert.Equal(10m, await StockAsync(client, a));
        Assert.Equal("Confirmed", Status(await GetOrder(client, Id(order))));
        await Rejected(client.PostAsJsonAsync(discard, new { reason = "Otra vez" }));

        // Corregido y descartado: el stock que movió el primer borrador vuelve una sola vez.
        var first = await Json(await Invoice(client, customer, a, 2m));
        var second = await Json(await Invoice(client, customer, a, 2m, replaces: Id(first)));
        Assert.Equal(8m, await StockAsync(client, a));
        await Json(await client.PostAsJsonAsync($"/api/v1/sales/invoices/{Id(second)}/discard", new { reason = "No va" }));
        Assert.Equal(10m, await StockAsync(client, a));

        // Desde un remito: queda otra vez por facturar.
        var remito = await Json(await Remito(client, Id(order), customer, a, 4m));
        Assert.Equal("Delivered", Status(await GetOrder(client, Id(order))));
        var fromRemito = await Json(await Invoice(client, customer, a, 4m, remito: remito));
        Assert.Equal("Invoiced", Status(await GetOrder(client, Id(order))));
        Assert.Contains("factura", await Rejected(client.PostAsJsonAsync($"/api/v1/sales/remitos/{Id(remito)}/cancel", new { reason = "Prueba" })));
        await Json(await client.PostAsJsonAsync($"/api/v1/sales/invoices/{Id(fromRemito)}/discard", new { reason = "Precio mal" }));
        Assert.Equal("Delivered", Status(await GetOrder(client, Id(order))));
        await Json(await Invoice(client, customer, a, 4m, remito: remito));
    }

    [Fact]
    public async Task Editing_a_draft_replaces_it_and_adjusts_the_stock()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var customer = Guid.NewGuid();
        var (a, b) = (await ProductAsync(client, "BO-A", 10m), await ProductAsync(client, "BO-B", 10m));

        // Venta sin remito: otra cantidad y después otro producto. El stock refleja solo lo último.
        var first = await Json(await Invoice(client, customer, a, 2m));
        var second = await Json(await Invoice(client, customer, a, 5m, replaces: Id(first)));
        Assert.Equal(5m, await StockAsync(client, a));
        Assert.Equal("Cancelled", Status(await Json(await client.GetAsync($"/api/v1/sales/invoices/{Id(first)}"))));
        await Rejected(Invoice(client, customer, a, 1m, replaces: Id(first)));
        var third = await Json(await Invoice(client, customer, b, 3m, replaces: Id(second)));
        Assert.Equal((10m, 7m), (await StockAsync(client, a), await StockAsync(client, b)));
        await Json(await client.PostAsJsonAsync($"/api/v1/sales/invoices/{Id(third)}/discard", new { reason = "No va" }));
        Assert.Equal((10m, 10m), (await StockAsync(client, a), await StockAsync(client, b)));

        // Facturado y después entregado: el precio se corrige, las cantidades no.
        var order = await OrderAsync(client, customer, Line(a, 4m));
        var direct = await Json(await Invoice(client, customer, a, 4m, Id(order)));
        await Json(await Remito(client, Id(order), customer, a, 4m));
        Assert.Contains("anulá primero ese remito", await Rejected(Invoice(client, customer, a, 3m, Id(order), replaces: Id(direct))));
        await Json(await Invoice(client, customer, a, 4m, Id(order), vat: 10.5m, replaces: Id(direct)));
        Assert.Equal(6m, await StockAsync(client, a));

        // Desde un remito: sigue vinculado y el stock no se mueve.
        var other = await OrderAsync(client, customer, Line(b, 2m));
        var remito = await Json(await Remito(client, Id(other), customer, b, 2m));
        var draft = await Json(await Invoice(client, customer, b, 2m, remito: remito));
        await Json(await Invoice(client, customer, b, 2m, remito: remito, vat: 10.5m, replaces: Id(draft)));
        Assert.Equal(("Invoiced", 8m), (Status(await GetOrder(client, Id(other))), await StockAsync(client, b)));
    }

    [Fact]
    public async Task A_wrong_delivery_is_cancelled_and_a_returned_one_stops_waiting()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var customer = Guid.NewGuid();
        var a = await ProductAsync(client, "RE-A", 10m);
        var order = await OrderAsync(client, customer, Line(a, 4m));
        var wrong = await Json(await Remito(client, Id(order), customer, a, 4m));
        await Rejected(client.PostAsJsonAsync($"/api/v1/sales/remitos/{Id(wrong)}/cancel", new { reason = "" }));
        var cancelled = await Json(await client.PostAsJsonAsync($"/api/v1/sales/remitos/{Id(wrong)}/cancel", new { reason = "Dirección equivocada" }));
        Assert.Equal(("Cancelled", "Dirección equivocada"), (Status(cancelled), cancelled.GetProperty("cancelReason").GetString()));
        Assert.Equal(10m, await StockAsync(client, a));
        Assert.Equal("Confirmed", Status(await GetOrder(client, Id(order))));

        var partial = await Json(await Remito(client, Id(order), customer, a, 1m));
        Assert.Equal("Dispatched", Status(await GetOrder(client, Id(order))));
        await Json(await client.PostAsJsonAsync($"/api/v1/sales/remitos/{Id(partial)}/returns", new
        {
            reason = "Falló", items = new[] { new { remitoItemId = Id(partial.GetProperty("items")[0]), quantity = 1m } }
        }));
        Assert.Equal("Returned", Status(await Json(await client.GetAsync($"/api/v1/sales/remitos/{Id(partial)}"))));
        Assert.Equal(10m, await StockAsync(client, a));
        // Lo devuelto vuelve a estar por entregar.
        await Json(await Remito(client, Id(order), customer, a, 4m));
    }

    [Fact]
    public async Task Invoices_reject_impossible_values()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var customer = Guid.NewGuid();
        var a = await ProductAsync(client, "VA-A", 10m);
        Assert.Contains("cantidad", await Rejected(Invoice(client, customer, a, -2m)));
        Assert.Contains("alícuotas", await Rejected(Invoice(client, customer, a, 1m, vat: 5m)));
        Assert.Contains("vencimiento", await Rejected(Invoice(client, customer, a, 1m, due: "2026-10-01")));
        Assert.Equal(10m, await StockAsync(client, a));
    }

    [Fact]
    public async Task With_arca_on_a_draft_is_not_a_debt_and_cannot_be_collected()
    {
        using var app = _factory.WithWebHostBuilder(b => b.UseSetting("Arca:EnableInvoiceAuthorization", "true"));
        using var client = app.CreateClient();
        using var identity = _factory.CreateAuthenticatedClient();
        client.DefaultRequestHeaders.Authorization = identity.DefaultRequestHeaders.Authorization;
        var customer = Guid.NewGuid();
        var a = await ProductAsync(client, "BO-A", 10m);
        var draft = await Json(await Invoice(client, customer, a, 1m));
        var proforma = await Json(await Invoice(client, customer, a, 1m, type: "Proforma"));

        var listed = (await Json(await client.GetAsync("/api/v1/sales/invoices"))).EnumerateArray().ToDictionary(Id);
        Assert.Equal((0m, true), (listed[Id(draft)].GetProperty("pending").GetDecimal(), listed[Id(draft)].GetProperty("awaitsAuthorization").GetBoolean()));
        Assert.Equal(121m, listed[Id(proforma)].GetProperty("pending").GetDecimal());
        var account = (await Json(await client.GetAsync("/api/v1/sales/current-accounts"))).EnumerateArray().Single(e => e.GetProperty("entityId").GetGuid() == customer);
        Assert.Equal(121m, account.GetProperty("receivableBalance").GetDecimal());

        var bank = Id(await Json(await client.PostAsJsonAsync("/api/v1/finance/accounts", new
        {
            name = "Caja", type = "Cash", initialBalance = 0m, currency = "ARS"
        })));
        Assert.Contains("borrador", await Rejected(client.PostAsJsonAsync("/api/v1/finance/collections", new
        {
            accountId = bank, customerId = customer, invoiceId = Id(draft), amount = 121m, currency = "ARS", receiptDateUtc = DateTime.UtcNow, description = "Cobro",
            lines = new[] { new { method = "Cash", amount = 121m, currency = "ARS", accountId = bank } },
            imputations = new[] { new { invoiceId = Id(draft), amount = 121m } }
        })));
    }
}
