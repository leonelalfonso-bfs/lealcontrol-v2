using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>Un solo número de stock: depósito, producto y kardex dicen lo mismo, aun cuando falta mercadería.</summary>
public sealed class StockLedgerApiTests : IAsyncLifetime
{
    private readonly CrmWebApplicationFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    private static async Task<Guid> ProductAsync(HttpClient client, string code, string type = "Product") =>
        (await Json(await client.PostAsJsonAsync("/api/v1/sales/products", new
        {
            code, name = "Artículo " + code, type, saleCurrency = "ARS", basePrice = 1000m, purchaseCurrency = "ARS", costPrice = 500m,
            taxRate = 21m, trackStock = type == "Product", minStock = 0m, baseUnit = "UN", hasSerialNumber = false, trackLot = false
        }))).GetProperty("id").GetGuid();

    private static Task<HttpResponseMessage> Count(HttpClient client, Guid product, decimal quantity, Guid? warehouse = null) =>
        client.PostAsJsonAsync("/api/v1/sales/inventory/adjust", new { productId = product, newPhysicalStock = quantity, minimumStock = 0m, warehouseId = warehouse, reason = "Count" });

    private static Task<HttpResponseMessage> Remito(HttpClient client, Guid product, decimal quantity) => client.PostAsJsonAsync("/api/v1/sales/remitos", new
    {
        customerId = Guid.NewGuid(), customerName = "Cliente de prueba", customerDocument = "20123456786", deliveryDate = "2026-10-02",
        items = new[] { new { productId = product, code = "X", description = "Artículo", quantity, unitMeasure = "UN" } }
    });

    private static Task<HttpResponseMessage> Invoice(HttpClient client, Guid product, decimal quantity) => client.PostAsJsonAsync("/api/v1/sales/invoices", new
    {
        invoiceType = "X", pointOfSale = 1, customerId = Guid.NewGuid(), customerName = "Cliente de prueba", customerDocument = "20123456786",
        customerTaxCondition = "ResponsableInscripto", issueDate = "2026-10-02", dueDate = "2026-10-30", currency = "ARS", exchangeRate = 1m, fiscalConcept = 1,
        items = new[] { new { productId = product, code = "X", description = "Artículo", quantity, unitPrice = 100m, discountPercent = 0m, vatRate = 0m } }
    });

    private static async Task<List<JsonElement>> Rows(HttpClient client, Guid product) =>
        (await Json(await client.GetAsync("/api/v1/sales/inventory"))).EnumerateArray().Where(s => s.GetProperty("productId").GetGuid() == product).ToList();

    /// <summary>Depósitos, ficha del producto y suma del kardex: los tres tienen que dar esto.</summary>
    private static async Task AssertStock(HttpClient client, Guid product, decimal expected)
    {
        Assert.Equal(expected, (await Rows(client, product)).Sum(r => r.GetProperty("physicalStock").GetDecimal()));
        Assert.Equal(expected, (await Json(await client.GetAsync($"/api/v1/sales/products/{product}"))).GetProperty("stock").GetDecimal());
        var kardex = await Json(await client.GetAsync($"/api/v1/sales/inventory/kardex?productId={product}&limit=100"));
        Assert.Equal(expected, kardex.EnumerateArray().Sum(m => m.GetProperty("quantity").GetDecimal()));
    }

    [Fact]
    public async Task Selling_more_than_there_is_shows_the_same_shortage_everywhere()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var product = await ProductAsync(client, "FALTA");
        await Json(await Count(client, product, 10m));

        var check = (await Json(await client.PostAsJsonAsync("/api/v1/sales/stock-check",
            new { items = new[] { new { productId = product, quantity = 30m }, new { productId = product, quantity = 20m } } }))).EnumerateArray().Single();
        Assert.Equal(50m, check.GetProperty("requested").GetDecimal());
        Assert.Equal(10m, check.GetProperty("available").GetDecimal());
        Assert.Empty((await Json(await client.PostAsJsonAsync("/api/v1/sales/stock-check", new { items = new[] { new { productId = product, quantity = 10m } } }))).EnumerateArray());

        var invoice = await Json(await Invoice(client, product, 50m));
        await AssertStock(client, product, -40m);
        // Al descartarla vuelve justo a lo que había.
        await Json(await client.PostAsJsonAsync($"/api/v1/sales/invoices/{invoice.GetProperty("id").GetGuid()}/discard", new { reason = "Prueba" }));
        await AssertStock(client, product, 10m);
    }

    [Fact]
    public async Task Dispatches_at_the_same_time_all_count()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var product = await ProductAsync(client, "JUNTOS");
        await Json(await Count(client, product, 100m));
        var calls = Enumerable.Range(0, 8).Select(i => i % 2 == 0 ? Remito(client, product, 1m) : Invoice(client, product, 1m)).ToList();
        foreach (var response in await Task.WhenAll(calls)) await Json(response);
        await AssertStock(client, product, 92m);
    }

    [Fact]
    public async Task Opening_the_screen_the_first_time_creates_each_warehouse_once()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var product = await ProductAsync(client, "UNA");
        await Json(await Remito(client, product, 2m)); // Se vendió antes de abrir Inventario.
        await Task.WhenAll(Enumerable.Range(0, 6).Select(async i => await Json(await client.GetAsync(i % 2 == 0 ? "/api/v1/sales/inventory" : "/api/v1/sales/inventory/warehouses"))));
        Assert.Equal(3, (await Json(await client.GetAsync("/api/v1/sales/inventory/warehouses"))).GetArrayLength());
        var row = Assert.Single(await Rows(client, product));
        Assert.NotEqual(JsonValueKind.Null, row.GetProperty("warehouseId").ValueKind);
        await AssertStock(client, product, -2m);
    }

    [Fact]
    public async Task A_service_has_no_stock_record()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var service = await ProductAsync(client, "SERV", "Service");
        await Json(await Remito(client, service, 1m));
        await Json(await Invoice(client, service, 1m));
        Assert.Empty(await Rows(client, service));
        Assert.Empty((await Json(await client.GetAsync($"/api/v1/sales/inventory/kardex?productId={service}&limit=100"))).EnumerateArray());
        Assert.Empty((await Json(await client.PostAsJsonAsync("/api/v1/sales/stock-check", new { items = new[] { new { productId = service, quantity = 1m } } }))).EnumerateArray());
        Assert.Equal(HttpStatusCode.BadRequest, (await Count(client, service, 5m)).StatusCode);
    }

    [Fact]
    public async Task Each_warehouse_is_counted_apart_and_only_transfers_what_it_has()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var product = await ProductAsync(client, "DEPO");
        var warehouses = (await Json(await client.GetAsync("/api/v1/sales/inventory/warehouses"))).EnumerateArray().ToList();
        var main = warehouses.Single(w => w.GetProperty("type").GetString() == "MainWarehouse").GetProperty("id").GetGuid();
        var other = warehouses.First(w => w.GetProperty("type").GetString() == "Workshop").GetProperty("id").GetGuid();
        await Json(await Count(client, product, 10m, main));
        await Json(await Count(client, product, 3m, other));
        await AssertStock(client, product, 13m);
        Assert.Equal(10m, (await Rows(client, product)).Single(r => r.GetProperty("warehouseId").GetGuid() == main).GetProperty("physicalStock").GetDecimal());

        Task<HttpResponseMessage> Transfer(decimal quantity) => client.PostAsJsonAsync("/api/v1/sales/inventory/transfers", new
        {
            originWarehouseId = main, destinationWarehouseId = other,
            items = new[] { new { productId = product, productCode = "DEPO", productName = "Artículo", quantity } }
        });
        Assert.Equal(HttpStatusCode.BadRequest, (await Transfer(11m)).StatusCode);
        var transfer = await Json(await Transfer(4m));
        await AssertStock(client, product, 9m); // Lo que viaja no está en ningún depósito.
        await Json(await client.PostAsJsonAsync($"/api/v1/sales/inventory/transfers/{transfer.GetProperty("id").GetGuid()}/receive", new { operatorName = "Prueba" }));
        await AssertStock(client, product, 13m);

        var check = (await Json(await client.PostAsJsonAsync("/api/v1/sales/stock-check", new { items = new[] { new { productId = product, quantity = 8m } } }))).EnumerateArray().Single();
        Assert.Equal(6m, check.GetProperty("available").GetDecimal());
        Assert.Equal(7m, check.GetProperty("elsewhere").GetDecimal());
    }

    [Fact]
    public async Task Cancelling_a_reception_already_sold_leaves_the_shortage_in_sight()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var product = await ProductAsync(client, "RECEP");
        var reception = await Json(await client.PostAsJsonAsync("/api/v1/purchases/receptions", new
        {
            supplierId = Guid.NewGuid(), supplierName = "Proveedor de prueba", supplierRemitoNumber = "0001-00000009", receptionDate = "2026-10-02", receivedBy = "Prueba",
            warehouseLocation = "Depósito", items = new[] { new { productId = product, code = "RECEP", description = "Artículo", quantity = 5m, unitMeasure = "UN" } }
        }));
        await Json(await Remito(client, product, 4m));
        await AssertStock(client, product, 1m);
        await Json(await client.PostAsJsonAsync($"/api/v1/purchases/receptions/{reception.GetProperty("id").GetGuid()}/cancel", new { reason = "Cargada por error" }));
        await AssertStock(client, product, -4m);
    }
}
