using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>¿Dónde se usó?: cada unidad que salió, con su cliente, su comprobante y el día en que pasó de verdad.</summary>
public sealed class StockTraceApiTests : IAsyncLifetime
{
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

    private const string Orders = "/api/v1/sales/service-orders";

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    private async Task<JsonElement> Post(string url, object body) => await Json(await _client.PostAsJsonAsync(url, body));
    private static Guid Id(JsonElement e, string name = "id") => e.GetProperty(name).GetGuid();
    private static string? Text(JsonElement e, string name) => e.GetProperty(name).ValueKind == JsonValueKind.Null ? null : e.GetProperty(name).ToString();

    private async Task<Guid> Product(string code) => Id(await Post("/api/v1/sales/products", new
    {
        code, name = "Artículo " + code, type = "Product", saleCurrency = "ARS", basePrice = 1000m, purchaseCurrency = "ARS", costPrice = 500m,
        taxRate = 21m, trackStock = true, minStock = 0m, baseUnit = "UN", hasSerialNumber = false, trackLot = false
    }));

    private Task<JsonElement> Remito(Guid customer, Guid product, decimal quantity, string date) => Post("/api/v1/sales/remitos", new
    {
        customerId = customer, customerName = "Cliente Uno", customerDocument = "20123456786", deliveryDate = date,
        items = new[] { new { productId = product, code = "X", description = "Artículo", quantity, unitMeasure = "UN" } }
    });

    private async Task<Guid> Service(object order, bool remito, params object[] parts)
    {
        var id = Id(await Post(Orders, order));
        if (remito) await Post($"{Orders}/{id}/remito", new { lines = Array.Empty<object>() });
        await Post($"{Orders}/{id}/complete", new { workPerformed = "Listo", items = parts });
        return id;
    }

    private async Task<(List<JsonElement> Rows, Dictionary<string, decimal> Totals)> Trace(string query)
    {
        var result = await Json(await _client.GetAsync($"/api/v1/sales/inventory/trace?{query}"));
        return (result.GetProperty("rows").EnumerateArray().ToList(),
            result.GetProperty("totals").EnumerateArray().ToDictionary(t => t.GetProperty("kind").GetString()!, t => t.GetProperty("quantity").GetDecimal()));
    }

    [Fact]
    public async Task Every_unit_says_where_it_went()
    {
        var cell = await Product("CELDA");
        var customer = Id(await Post("/api/v1/crm/customers", new
        {
            legalName = "Molinos del Sur SA", documentType = "Cuit", documentNumber = "20123456786",
            taxCondition = "ResponsableInscripto", iibbRegime = "Local", isCustomer = true, isSupplier = false
        }));
        await Post("/api/v1/sales/inventory/adjust", new { productId = cell, newPhysicalStock = 10m, minimumStock = 0m });
        var supplier = Guid.NewGuid();
        await Post("/api/v1/purchases/receptions", new
        {
            supplierId = supplier, supplierName = "Proveedor Ficticio", receptionDate = "2026-09-20T00:00:00Z", warehouseLocation = "",
            items = new[] { new { productId = cell, code = "CELDA", description = "Celda", quantity = 5m, serialNumber = "SN-777" } }
        });

        var buyer = Guid.NewGuid();
        await Remito(buyer, cell, 2m, "2026-09-21");
        var visit = await Service(new { customerId = customer, noOrderReason = "Visit", description = "Cambio de celda", start = "2026-09-24T22:30:00-03:00", end = "2026-09-24T23:30:00-03:00" },
            true, new { productId = cell, quantity = 3m, billable = false, serialNumbers = "AB-123" });
        await Service(new { customerId = customer, noOrderReason = "Courtesy", description = "Atención", start = "2026-09-25T08:00:00-03:00", end = "2026-09-25T10:00:00-03:00" },
            true, new { productId = cell, quantity = 1m, billable = false });
        await Service(new { noOrderReason = "Internal", description = "Banco de prueba", start = "2026-09-26T08:00:00-03:00", end = "2026-09-26T10:00:00-03:00" },
            false, new { productId = cell, quantity = 1m });

        var (rows, totals) = await Trace($"productId={cell}");
        Assert.Equal(new Dictionary<string, decimal> { ["Count"] = 10m, ["Purchase"] = 5m, ["Sale"] = -2m, ["Service"] = -3m, ["Courtesy"] = -1m, ["Internal"] = -1m }, totals);
        Assert.Equal(8m, totals.Values.Sum());
        Assert.Equal(6, rows.Count);

        // El servicio terminó 23:30 del 24 en Argentina, que en UTC ya es 25: vale el día de acá.
        var service = Assert.Single(rows, r => Text(r, "kind") == "Service");
        Assert.Equal("2026-09-24", Text(service, "day"));
        Assert.Equal("Molinos del Sur SA", Text(service, "partyName"));
        Assert.Equal(visit, Id(service, "serviceOrderId"));
        Assert.NotNull(Text(service, "remitoNumber"));
        Assert.Equal(("Supplier", "Proveedor Ficticio"), (Text(rows.Single(r => Text(r, "kind") == "Purchase"), "partyKind"), Text(rows.Single(r => Text(r, "kind") == "Purchase"), "partyName")));
        Assert.True(rows.Single(r => Text(r, "kind") == "Count").GetProperty("isFirst").GetBoolean());
        // Lo que quedó después de cada uno cierra con el stock de hoy.
        Assert.Equal(8m, rows[0].GetProperty("balance").GetDecimal());

        Assert.Equal(visit, Id(Assert.Single((await Trace("serial=ab-123")).Rows), "serviceOrderId"));
        Assert.Equal(2, (await Trace($"customerId={customer}")).Rows.Count);
        Assert.Equal("Sale", Text(Assert.Single((await Trace($"customerId={buyer}")).Rows), "kind"));
        Assert.Empty((await Trace($"customerId={supplier}")).Rows);
        Assert.Equal(["Service", "Sale"], (await Trace($"productId={cell}&from=2026-09-21&to=2026-09-24")).Rows.Select(r => Text(r, "kind")!));
    }

    [Fact]
    public async Task What_is_undone_nets_to_zero_on_the_day_of_its_document()
    {
        var cell = await Product("CELDA");
        await Post("/api/v1/sales/inventory/adjust", new { productId = cell, newPhysicalStock = 5m, minimumStock = 0m });
        var remito = Id(await Remito(Guid.NewGuid(), cell, 2m, "2026-10-30"));
        // Prevista para el año que viene, pero ya salió: cuenta el día en que se cargó.
        await Remito(Guid.NewGuid(), cell, 1m, "2099-01-10");
        await Post($"/api/v1/sales/remitos/{remito}/cancel", new { reason = "mal hecho" });

        var october = await Trace($"productId={cell}&from=2026-10-30&to=2026-10-30");
        Assert.Equal(2, october.Rows.Count);
        Assert.Equal(0m, october.Totals["Sale"]);
        var all = await Trace($"productId={cell}");
        Assert.Equal(-1m, all.Totals["Sale"]);
        Assert.DoesNotContain(all.Rows, r => Text(r, "day")!.StartsWith("2099"));
        Assert.Single((await Trace($"productId={cell}&kind=Count")).Rows);
    }
}
