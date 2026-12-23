using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>Numeración: dos personas a la vez no repiten número, borrar no lo reusa y se puede seguir la del sistema anterior.</summary>
public sealed class DocumentNumbersApiTests : IAsyncLifetime
{
    private readonly CrmWebApplicationFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static Task<HttpResponseMessage> Order(HttpClient client, Guid customer) => client.PostAsJsonAsync("/api/v1/sales/orders", new
    {
        customerId = customer, currency = "ARS", exchangeRateUsdBillete = 1m, exchangeRateUsdDivisa = 1m,
        lines = new[] { new { description = "Balanza", quantity = 1m, unitPrice = 100m, currencyCode = "ARS", taxRate = 21m } }
    });

    private static Task<HttpResponseMessage> Remito(HttpClient client, Guid customer) => client.PostAsJsonAsync("/api/v1/sales/remitos", new
    {
        customerId = customer, customerName = "Cliente de prueba", customerDocument = "20123456786", deliveryDate = "2026-10-02",
        items = new[] { new { code = "X", description = "Balanza", quantity = 1m, unitMeasure = "UN" } }
    });

    private static Task<HttpResponseMessage> PurchaseOrder(HttpClient client, Guid supplier) => client.PostAsJsonAsync("/api/v1/purchases/orders", new
    {
        supplierId = supplier, supplierName = "Proveedor de prueba", supplierDocument = "20123456786", currency = "ARS", exchangeRate = 1m,
        items = new[] { new { code = "X", description = "Celda", quantity = 1m, unitPrice = 100m, discountPercent = 0m, taxRate = 21m } }
    });

    private static Task<HttpResponseMessage> Invoice(HttpClient client, Guid customer) => client.PostAsJsonAsync("/api/v1/sales/invoices", new
    {
        invoiceType = "X", pointOfSale = 1, customerId = customer, customerName = "Cliente de prueba", customerDocument = "20123456786",
        customerTaxCondition = "ResponsableInscripto", issueDate = "2026-10-02", dueDate = "2026-10-30", currency = "ARS", exchangeRate = 1m, fiscalConcept = 1,
        items = new[] { new { code = "X", description = "Balanza", quantity = 1m, unitPrice = 100m, discountPercent = 0m, vatRate = 0m } }
    });

    private static Task<HttpResponseMessage> Put(HttpClient client, string kind, long next, string? pointOfSale = null) =>
        client.PutAsJsonAsync("/api/v1/document-numbers/" + kind, new { pointOfSale, nextNumber = next });

    private static async Task<JsonElement> Row(HttpClient client, string kind) =>
        (await Json(await client.GetAsync("/api/v1/document-numbers"))).EnumerateArray().Single(x => x.GetProperty("kind").GetString() == kind);

    [Theory]
    [InlineData("orderNumber")]
    [InlineData("remitoNumber")]
    [InlineData("purchaseOrderNumber")]
    [InlineData("invoiceNumber")]
    public async Task Saved_at_the_same_time_each_gets_its_own_number(string what)
    {
        using var client = _factory.CreateAuthenticatedClient();
        var customer = Guid.NewGuid();
        Func<Task<HttpResponseMessage>> save = what switch
        {
            "orderNumber" => () => Order(client, customer),
            "remitoNumber" => () => Remito(client, customer),
            "invoiceNumber" => () => Invoice(client, customer),
            _ => () => PurchaseOrder(client, customer)
        };
        await Json(await save());
        var property = what == "purchaseOrderNumber" ? "orderNumber" : what;
        var numbers = new List<string>();
        foreach (var response in await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => save())))
            numbers.Add((await Json(response)).GetProperty(property).ToString());
        Assert.Equal(8, numbers.Distinct().Count());
    }

    [Fact]
    public async Task Numbering_continues_from_the_previous_system_and_never_repeats()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var customer = Guid.NewGuid();
        Assert.Equal("0001-00000001", (await Json(await Remito(client, customer))).GetProperty("remitoNumber").GetString());

        Assert.Equal("0003-00001235", (await Json(await Put(client, "Remito", 1235, "3"))).GetProperty("example").GetString());
        Assert.Equal("0003-00001235", (await Json(await Remito(client, customer))).GetProperty("remitoNumber").GetString());
        Assert.Equal("0003-00001236", (await Json(await Remito(client, customer))).GetProperty("remitoNumber").GetString());
        var row = await Row(client, "Remito");
        Assert.Equal(1237, row.GetProperty("nextNumber").GetInt64());
        Assert.False(string.IsNullOrWhiteSpace(row.GetProperty("changedBy").GetString()));

        // Uno ya usado no, un punto de venta inválido tampoco.
        var repeated = await Put(client, "Remito", 1236, "3");
        Assert.Equal(HttpStatusCode.BadRequest, repeated.StatusCode);
        Assert.Contains("0003-00001236", await repeated.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await Put(client, "Remito", 5000, "0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Put(client, "Order", 0)).StatusCode);
        // Si se cargó un número de más, se corrige mientras no exista.
        await Json(await Put(client, "Remito", 90000, "3"));
        Assert.Equal(1300, (await Json(await Put(client, "Remito", 1300, "3"))).GetProperty("nextNumber").GetInt64());

        await Json(await Put(client, "Order", 870));
        Assert.Equal("PED-0870", (await Json(await Order(client, customer))).GetProperty("orderNumber").GetString());
        Assert.Equal("RC-0001-00004001", (await Json(await Put(client, "RC", 4001))).GetProperty("example").GetString());

        var history = (await Json(await client.GetAsync("/api/v1/change-history?entity=sales.document_number_changes"))).GetProperty("items");
        Assert.Contains(history.EnumerateArray(), h => h.GetProperty("label").GetString() == "Pedido de venta: de PED-0001 a PED-0870");
    }

    [Fact]
    public async Task Deleting_the_last_one_does_not_give_its_number_to_another()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var customer = Guid.NewGuid();
        await Json(await PurchaseOrder(client, customer));
        Assert.Equal("OC-0002", (await Json(await PurchaseOrder(client, customer))).GetProperty("orderNumber").GetString());
        await using (var db = new NpgsqlConnection(_factory.DatabaseConnectionString))
        {
            await db.OpenAsync();
            await using var delete = new NpgsqlCommand("DELETE FROM purchases.purchase_orders WHERE \"OrderNumber\" = 'OC-0002'", db);
            Assert.Equal(1, await delete.ExecuteNonQueryAsync());
        }
        Assert.Equal("OC-0003", (await Json(await PurchaseOrder(client, customer))).GetProperty("orderNumber").GetString());
    }

    [Fact]
    public async Task Only_the_administrator_changes_the_numbering()
    {
        using var client = _factory.CreateAuthenticatedClient(role: "Comercial");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/document-numbers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Put(client, "Order", 10)).StatusCode);
    }
}
