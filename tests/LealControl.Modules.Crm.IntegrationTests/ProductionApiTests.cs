using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>El circuito de Producción completo: lista de materiales, ruta, orden, movimientos, costo y rastro del stock.</summary>
public sealed class ProductionApiTests : IAsyncLifetime
{
    private const string Base = "/api/v1/sales/production";
    private readonly CrmWebApplicationFactory _factory = new();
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

    private async Task<JsonElement> Post(string url, object body) => await Json(await _client.PostAsJsonAsync(url, body));
    private async Task<JsonElement> Get(string url) => await Json(await _client.GetAsync(url));
    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    private static decimal Number(JsonElement e, string name) => e.GetProperty(name).GetDecimal();

    private static async Task Rejected(HttpResponseMessage response, HttpStatusCode status, string says)
    {
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(status, response.StatusCode);
        Assert.Contains(says, body.GetProperty("detail").GetString());
    }

    private async Task<Guid> Product(string code, decimal cost = 500m, string currency = "ARS") => Id(await Post("/api/v1/sales/products", new
    {
        code, name = "Artículo " + code, type = "Product", saleCurrency = "ARS", basePrice = 1000m, purchaseCurrency = currency, costPrice = cost,
        taxRate = 21m, trackStock = true, minStock = 0m, baseUnit = "UN", hasSerialNumber = false, trackLot = false
    }));

    private static object Bom(Guid product, string version, params (Guid Id, decimal Quantity, decimal Scrap)[] lines) => new
    {
        productId = product, version, name = "Base", outputQuantity = 1, outputUnit = "UN", isActive = true,
        lines = lines.Select((l, i) => new { componentProductId = l.Id, quantity = l.Quantity, unit = "UN", scrapPercent = l.Scrap, isOptional = false, sortOrder = i })
    };

    private async Task<Guid> Order(Guid product, decimal quantity, bool planned = true)
    {
        var id = Id(await Post($"{Base}/orders", new { productId = product, plannedQuantity = quantity, unit = "UN" }));
        if (planned) await Json(await Status(id, 1));
        return id;
    }

    private Task<HttpResponseMessage> Status(Guid order, int status) => _client.PatchAsJsonAsync($"{Base}/orders/{order}/status", new { status });
    private Task<HttpResponseMessage> Move(Guid order, Guid product, int type, decimal quantity) =>
        _client.PostAsJsonAsync($"{Base}/orders/{order}/executions", new { productId = product, quantity, unit = "UN", type });
    private async Task<JsonElement> ReadOrder(Guid id) => (await Get($"{Base}/orders")).EnumerateArray().Single(o => Id(o) == id);
    private async Task<decimal> Stock(Guid product) => Number(await Get($"/api/v1/sales/products/{product}"), "stock");

    [Fact]
    public async Task Bill_of_materials_is_created_edited_and_never_repeated()
    {
        var (table, wood, glue) = (await Product("MESA"), await Product("MADERA"), await Product("COLA"));
        var bom = Id(await Post($"{Base}/boms", Bom(table, "1.0", (wood, 2m, 0m))));

        await Json(await _client.PutAsJsonAsync($"{Base}/boms/{bom}", Bom(table, "1.0", (wood, 3m, 0m), (glue, 1m, 0m))));
        await Json(await _client.PutAsJsonAsync($"{Base}/boms/{bom}", Bom(table, "1.0", (glue, 1m, 0m), (wood, 4m, 0m))));
        var saved = Assert.Single((await Get($"{Base}/boms?productId={table}")).EnumerateArray());
        Assert.Equal([glue, wood], saved.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("componentProductId").GetGuid()));
        Assert.Equal([1m, 4m], saved.GetProperty("lines").EnumerateArray().Select(l => Number(l, "quantity")));

        await Rejected(await _client.PostAsJsonAsync($"{Base}/boms", Bom(table, "1.0", (wood, 1m, 0m))), HttpStatusCode.Conflict, "esa versión");
        await Rejected(await _client.PostAsJsonAsync($"{Base}/boms", Bom(table, "2.0", (Guid.Empty, 1m, 0m))), HttpStatusCode.BadRequest, "componente sin elegir");
        await Rejected(await _client.PostAsJsonAsync($"{Base}/boms", Bom(wood, "1.0", (table, 1m, 0m))), HttpStatusCode.BadRequest, "ciclo");
    }

    [Fact]
    public async Task Routes_work_centers_and_variants_are_saved()
    {
        var table = await Product("MESA");
        var center = Id(await Post($"{Base}/work-centers", new { code = "CORTE", name = "Corte", description = "Sierra", capacityHoursPerDay = 8 }));
        Assert.Equal("Sierra", (await Get($"{Base}/work-centers"))[0].GetProperty("description").GetString());
        object Route(params string[] steps) => new
        {
            productId = table, version = "1", name = "Estándar", isActive = true,
            operations = steps.Select((s, i) => new { workCenterId = center, sequence = i + 1, code = $"{i}", name = s, setupMinutes = 5, runMinutesPerUnit = 2, isQualityCheckpoint = false })
        };
        var route = Id(await Post($"{Base}/routes", Route("Cortar")));
        await Json(await _client.PutAsJsonAsync($"{Base}/routes/{route}", Route("Medir", "Cortar")));
        var saved = Assert.Single((await Get($"{Base}/routes")).EnumerateArray());
        Assert.Equal(["Medir", "Cortar"], saved.GetProperty("operations").EnumerateArray().Select(o => o.GetProperty("name").GetString()!));
        await Post($"{Base}/variants", new { productId = table, code = "ROJA", name = "Roja" });

        await Rejected(await _client.PostAsJsonAsync($"{Base}/work-centers", new { code = "CORTE", name = "Otro", capacityHoursPerDay = 8 }), HttpStatusCode.Conflict, "ese código");
        await Rejected(await _client.PostAsJsonAsync($"{Base}/routes", Route("Cortar")), HttpStatusCode.Conflict, "esa versión");
        await Rejected(await _client.PostAsJsonAsync($"{Base}/variants", new { productId = table, code = "ROJA", name = "Roja" }), HttpStatusCode.Conflict, "ese código");
    }

    [Fact]
    public async Task Order_gets_its_number_and_keeps_dates_and_notes()
    {
        var table = await Product("MESA");
        var first = await Post($"{Base}/orders", new
        {
            productId = table, plannedQuantity = 2, unit = "UN", plannedStartUtc = "2026-10-05T00:00:00Z", plannedEndUtc = "2026-10-09T00:00:00Z", notes = "Urgente"
        });
        Assert.Equal("PROD-0001", first.GetProperty("number").GetString());
        Assert.StartsWith("2026-10-05", first.GetProperty("plannedStartUtc").GetString());
        Assert.StartsWith("2026-10-09", first.GetProperty("plannedEndUtc").GetString());
        Assert.Equal("Urgente", first.GetProperty("notes").GetString());
        Assert.Equal("PROD-0002", (await ReadOrder(await Order(table, 1m))).GetProperty("number").GetString());
    }

    [Fact]
    public async Task Movements_change_stock_and_the_order_progress()
    {
        var (table, wood) = (await Product("MESA"), await Product("MADERA"));
        var order = await Order(table, 5m, planned: false);
        await Rejected(await Move(order, wood, 0, 1m), HttpStatusCode.BadRequest, "borrador");
        await Json(await Status(order, 1));

        // Sin stock inicial cargado también se puede fabricar: el faltante queda a la vista.
        await Json(await Move(order, wood, 0, 10m));
        await Json(await Move(order, wood, 1, 2m));
        await Json(await Move(order, table, 3, 4m));
        await Json(await Move(order, table, 2, 1m));
        Assert.Equal(-8m, await Stock(wood));
        Assert.Equal(3m, await Stock(table));
        var saved = await ReadOrder(order);
        Assert.Equal(("InProgress", 4m, 1m), (saved.GetProperty("status").GetString(), Number(saved, "producedQuantity"), Number(saved, "scrappedQuantity")));

        await Rejected(await Move(order, wood, 1, 9m), HttpStatusCode.BadRequest, "más de lo que se consumió");
        await Rejected(await Move(order, wood, 3, 1m), HttpStatusCode.BadRequest, "solo entra el producto de la orden");
        await Rejected(await Move(order, table, 0, 1m), HttpStatusCode.BadRequest, "no es un material");
        await Rejected(await Move(order, table, 2, 4m), HttpStatusCode.BadRequest, "no puede superar lo producido");
        await Rejected(await Status(order, 6), HttpStatusCode.BadRequest, "ya movió stock");
        await Rejected(await Status(order, 0), HttpStatusCode.BadRequest, "borrador");

        // "¿Dónde se usó?" muestra la orden.
        var trace = (await Get($"/api/v1/sales/inventory/trace?productId={wood}")).GetProperty("rows").EnumerateArray().ToList();
        Assert.All(trace, r => Assert.Equal(("Production", "ProductionOrder", order), (r.GetProperty("kind").GetString(), r.GetProperty("documentType").GetString(), r.GetProperty("documentId").GetGuid())));
        Assert.Equal([2m, -10m], trace.Select(r => Number(r, "quantity")));

        await Json(await Status(order, 5));
        await Rejected(await Move(order, wood, 0, 1m), HttpStatusCode.BadRequest, "cerrada");
        await Rejected(await Status(order, 3), HttpStatusCode.BadRequest, "cerrada");
        Assert.Equal(-8m, await Stock(wood));
    }

    [Fact]
    public async Task Order_can_be_cancelled_once_everything_is_returned()
    {
        var (table, wood) = (await Product("MESA"), await Product("MADERA"));
        var order = await Order(table, 1m);
        await Json(await Move(order, wood, 0, 2m));
        await Json(await Move(order, wood, 1, 2m));
        await Json(await Status(order, 6));
        Assert.Equal(0m, await Stock(wood));
    }

    [Fact]
    public async Task Cost_is_in_pesos_even_when_a_material_is_bought_in_dollars()
    {
        var (table, wood, bolt, glue) = (await Product("MESA"), await Product("MADERA", 100m), await Product("BULON", 2m, "USD_DIVISA"), await Product("COLA", 0m));
        await Rejected(await _client.GetAsync($"{Base}/costs/{table}"), HttpStatusCode.NotFound, "todavía no tiene lista");
        await Post($"{Base}/boms", Bom(table, "1.0", (wood, 3m, 10m), (bolt, 4m, 0m), (glue, 1m, 0m)));

        var cost = await Get($"{Base}/costs/{table}?usdRate=1500");
        Assert.Equal(330m + 12000m, Number(cost, "materialCost"));
        Assert.Equal(["ProductCost", "ProductCost", "Missing"], cost.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("costSource").GetString()!));
        // Sin cotización no se suman dólares como si fueran pesos: se avisa.
        var blind = await Get($"{Base}/costs/{table}");
        Assert.Equal(330m, Number(blind, "materialCost"));
        Assert.Equal("Missing", blind.GetProperty("lines")[1].GetProperty("costSource").GetString());
    }
}
