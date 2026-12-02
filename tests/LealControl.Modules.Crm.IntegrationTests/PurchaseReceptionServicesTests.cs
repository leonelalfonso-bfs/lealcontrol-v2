using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>
/// Facturas de compra: solo esperan recepción (remito) si tienen renglones de productos que llevan stock. Los servicios y
/// gastos no quedan "Recepción pendiente", no suman existencias al recibir y se listan para revisar si se cargaron como
/// mercadería.
/// </summary>
public sealed class PurchaseReceptionServicesTests : IAsyncLifetime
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

    [Fact]
    public async Task Only_stock_products_wait_for_a_reception()
    {
        using var client = _factory.CreateAuthenticatedClient();
        async Task<Guid> Product(string code, string type, bool trackStock) => (await Json(await client.PostAsJsonAsync("/api/v1/sales/products", new
        {
            code, name = code, type, saleCurrency = "ARS", basePrice = 100m, purchaseCurrency = "ARS",
            costPrice = 50m, taxRate = 21m, trackStock, minStock = 0m, baseUnit = "UN", hasSerialNumber = false, trackLot = false
        }))).GetProperty("id").GetGuid();
        var cell = await Product("CELDA-1", "Product", true);
        var labor = await Product("MANO-OBRA", "Service", false);
        var energyAsStock = await Product("ENERGIA", "Product", true); // gasto cargado como mercadería

        var supplierId = Guid.NewGuid();
        async Task<JsonElement> Invoice(int number, params (Guid Id, string Code)[] lines) => await Json(await client.PostAsJsonAsync("/api/v1/purchases/invoices", new
        {
            invoiceType = "A", pointOfSale = 1, invoiceNumber = number, supplierId, supplierName = "Proveedor Ficticio",
            supplierDocument = "30111222333", supplierTaxCondition = "ResponsableInscripto",
            issueDate = "2026-11-02T00:00:00Z", dueDate = "2026-11-02T00:00:00Z", currency = "ARS", exchangeRate = 1m,
            iibbPerception = 0m, ivaPerception = 0m, otherTaxes = 0m,
            items = lines.Select(l => new { productId = l.Id, code = l.Code, description = l.Code, quantity = 2m, unitPrice = 50m, vatRate = 21m }).ToArray()
        }));

        var serviceOnly = await Invoice(20, (labor, "MANO-OBRA"));
        Assert.False(serviceOnly.GetProperty("requiresReception").GetBoolean());
        var mixed = await Invoice(21, (cell, "CELDA-1"), (labor, "MANO-OBRA"));
        Assert.True(mixed.GetProperty("requiresReception").GetBoolean());
        Assert.Contains(mixed.GetProperty("items").EnumerateArray(), i => i.GetProperty("code").GetString() == "MANO-OBRA" && !i.GetProperty("tracksStock").GetBoolean());
        await Invoice(22, (energyAsStock, "ENERGIA"));

        // Recibir la factura mixta (aunque el remito traiga también la mano de obra): solo la celda suma existencias.
        await Json(await client.PostAsJsonAsync("/api/v1/purchases/receptions", new
        {
            supplierId, supplierName = "Proveedor Ficticio", receptionDate = "2026-11-03T00:00:00Z", warehouseLocation = "Depósito Central",
            purchaseInvoiceId = mixed.GetProperty("id").GetGuid(),
            items = new[]
            {
                new { productId = cell, code = "CELDA-1", description = "CELDA-1", quantity = 2m },
                new { productId = labor, code = "MANO-OBRA", description = "MANO-OBRA", quantity = 2m }
            }
        }));
        await using (var db = new NpgsqlConnection(_factory.DatabaseConnectionString))
        {
            await db.OpenAsync();
            await using var cmd = new NpgsqlCommand("""SELECT count(*) FROM sales."StockMovements" WHERE "ProductId" = @p""", db);
            cmd.Parameters.AddWithValue("p", labor);
            Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        // Para revisar: el gasto cargado como mercadería, nunca recibido; la celda ya se recibió.
        var review = (await Json(await client.GetAsync("/api/v1/purchases/products-to-review"))).EnumerateArray().ToList();
        Assert.Contains(review, p => p.GetProperty("id").GetGuid() == energyAsStock);
        Assert.DoesNotContain(review, p => p.GetProperty("id").GetGuid() == cell);
        Assert.DoesNotContain(review, p => p.GetProperty("id").GetGuid() == labor);
    }
}
