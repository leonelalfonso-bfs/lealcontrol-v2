using System.Net.Http.Json;
using System.Text.Json;
using LealControl.Api.Ai;
using LealControl.Api.Automation;
using LealControl.BuildingBlocks.Results;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Crm.Application.Customers;
using LealControl.Modules.Crm.Domain.Suppliers;
using LealControl.Modules.Crm.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>
/// Directorio: Capital Federal se guarda (antes solo aceptaba Buenos Aires); "Completar todo con ARCA" actualiza clientes y
/// proveedores como el botón de cada ficha; y reimportar ARCA repara el CAE de una factura cargada a mano.
/// </summary>
public sealed class DirectoryArcaTests : IAsyncLifetime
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

    private sealed class FakeArca : IAiArcaCuitLookup
    {
        public Task<Result<ArcaCuitLookupResult>> LookupCuitAsync(string connectionString, Guid tenantId, string cuit, CancellationToken ct) =>
            Task.FromResult(cuit == "20304050609"
                ? Result<ArcaCuitLookupResult>.Failure(Error.NotFound("Arca.NotFound", "No existe"))
                : Result<ArcaCuitLookupResult>.Success(new ArcaCuitLookupResult(cuit, $"RAZON OFICIAL {cuit}", null, "ResponsableInscripto",
                    "Av. de Mayo 500", "Ciudad Autonoma de Buenos Aires", "CapitalFederal", "1084", true)));
    }

    [Fact]
    public async Task Capital_federal_saves_and_bulk_arca_completes_customers_and_suppliers()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var customer = (await Json(await client.PostAsJsonAsync("/api/v1/crm/customers", new
        {
            legalName = "Cliente Porteño SA", documentType = "Cuit", documentNumber = "30712345671", taxCondition = "ResponsableInscripto",
            isCustomer = true, fiscalStreet = "Florida 100", fiscalCity = "CABA", fiscalProvince = "CapitalFederal", fiscalPostalCode = "1005"
        }))).GetProperty("id").GetGuid();
        await Json(await client.PostAsJsonAsync("/api/v1/crm/customers", new
        {
            legalName = "Cliente Sin Padron SA", documentType = "Cuit", documentNumber = "20304050609", taxCondition = "ResponsableInscripto", isCustomer = true
        }));
        var cs = _factory.DatabaseConnectionString;
        Guid supplierId;
        await using (var crm = new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(cs).Options))
        {
            var supplier = Supplier.Create(new TenantId(CrmWebApplicationFactory.DemoTenantId), "Proveedor Viejo", "Fantasía", "Cuit", "20-12345678-6",
                "ResponsableInscripto", null, null, null, null, null, null, null, null, null);
            crm.Suppliers.Add(supplier);
            await crm.SaveChangesAsync();
            supplierId = supplier.Id;
        }

        var services = new ServiceCollection().AddLogging().AddSingleton<IAiArcaCuitLookup, FakeArca>().BuildServiceProvider();
        var progress = new DirectoryArcaProgress { Running = true };
        await DirectoryArcaRefresh.RunAsync(services.GetRequiredService<IServiceScopeFactory>(), CrmWebApplicationFactory.DemoTenantId, cs, progress, default);

        Assert.False(progress.Running);
        Assert.Equal(3, progress.Total);
        Assert.Equal(1, progress.NotFound);
        Assert.Equal(2, progress.Updated);

        var detail = await Json(await client.GetAsync($"/api/v1/crm/customers/{customer}"));
        Assert.Equal("RAZON OFICIAL 30712345671", detail.GetProperty("legalName").GetString());
        await using (var crm = new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(cs).Options))
        {
            var supplier = await crm.Suppliers.AsNoTracking().SingleAsync(s => s.Id == supplierId);
            Assert.Equal("RAZON OFICIAL 20123456786", supplier.LegalName);
            Assert.Equal("Fantasía", supplier.TradeName); // el nombre de fantasía cargado se respeta
            Assert.Equal("Av. de Mayo 500", supplier.FiscalStreet);
        }
    }

    [Fact]
    public async Task Reimporting_arca_repairs_the_cae_of_a_manually_loaded_invoice()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var invoice = (await Json(await client.PostAsJsonAsync("/api/v1/purchases/invoices", new
        {
            invoiceType = "A", pointOfSale = 15, invoiceNumber = 269, supplierId = Guid.NewGuid(), supplierName = "Proveedor de Prueba SA",
            supplierDocument = "30-71234567-1", supplierTaxCondition = "ResponsableInscripto",
            issueDate = "2026-11-30T00:00:00Z", dueDate = "2026-12-31T00:00:00Z", currency = "ARS", exchangeRate = 1m,
            iibbPerception = 0m, ivaPerception = 0m, otherTaxes = 0m,
            items = new[] { new { code = "X", description = "Insumos", quantity = 1m, unitPrice = 1000m, vatRate = 21m } }
        }))).GetProperty("id").GetGuid();
        await using (var db = new NpgsqlConnection(_factory.DatabaseConnectionString))
        {
            await db.OpenAsync();
            await using var cmd = new NpgsqlCommand("""UPDATE purchases.purchase_invoices SET "Cae" = '8,64854E+13' WHERE "Id" = @id""", db);
            cmd.Parameters.AddWithValue("id", invoice);
            await cmd.ExecuteNonQueryAsync();
        }

        var csv = "Fecha de Emisión;Tipo de Comprobante;Punto de Venta;Número Desde;Cód. Autorización;Nro. Doc. Emisor;Denominación Emisor;Imp. Neto Gravado Total;Total IVA;Imp. Total;Moneda\n"
            + "2026-12-01;1;15;269;86485436435654;30712345671;PROVEEDOR DE PRUEBA SA;1000,00;210,00;1210,00;$\n";
        var result = await Json(await client.PostAsJsonAsync("/api/v1/purchases/arca/import", new { csvContent = csv }));
        Assert.Contains("repararon 1 CAE", result.GetProperty("message").GetString());
        Assert.Equal("86485436435654", (await Json(await client.GetAsync($"/api/v1/purchases/invoices/{invoice}"))).GetProperty("cae").GetString());
    }
}
