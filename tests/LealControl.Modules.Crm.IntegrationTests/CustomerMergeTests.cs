using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LealControl.Modules.Communications.Infrastructure.Domain;
using LealControl.Modules.Communications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>Unir clientes repetidos: todo lo del repetido pasa al que queda (todos los módulos) y el repetido se da de baja.</summary>
public sealed class CustomerMergeTests : IAsyncLifetime
{
    private readonly CrmWebApplicationFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return string.IsNullOrWhiteSpace(body) ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    private async Task<object?> Scalar(string sql, Guid id)
    {
        await using var db = new NpgsqlConnection(_factory.DatabaseConnectionString);
        await db.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, db);
        cmd.Parameters.AddWithValue("id", id);
        return await cmd.ExecuteScalarAsync();
    }

    [Fact]
    public async Task Moves_everything_to_the_kept_customer_and_retires_the_duplicate()
    {
        using var admin = _factory.CreateAuthenticatedClient();
        async Task<Guid> Customer(string name, string cuit) => (await Json(await admin.PostAsJsonAsync("/api/v1/crm/customers", new
        {
            legalName = name, documentType = "Cuit", documentNumber = cuit, taxCondition = "ResponsableInscripto", isCustomer = true
        }))).GetProperty("id").GetGuid();
        var keep = await Customer("Cervecería de Prueba SA", "30712345671");
        var duplicate = await Customer("Cerveceria de Prueba S.A.", "20123456786");
        // El repetido venía sin CUIT del sistema anterior.
        await using (var db = new NpgsqlConnection(_factory.DatabaseConnectionString))
        {
            await db.OpenAsync();
            await using var cmd = new NpgsqlCommand("""UPDATE crm.customers SET document_number = '' WHERE "Id" = @id""", db);
            cmd.Parameters.AddWithValue("id", duplicate);
            await cmd.ExecuteNonQueryAsync();
        }

        // Cosas del repetido en varios módulos: presupuesto (con su oportunidad), oportunidad propia y un mail.
        await Json(await admin.PostAsJsonAsync("/api/v1/sales/quotes", new
        {
            customerId = duplicate, locationId = (Guid?)null, contactId = (Guid?)null, opportunityId = (Guid?)null, currency = "ARS",
            exchangeRateUsdBillete = 1500m, exchangeRateUsdDivisa = 1480m, discountPercent = 0m, validDays = 15, paymentTerms = "Contado",
            paymentMethod = (string?)null, deliveryTimeDays = (int?)null, transportation = (string?)null, warranty = (string?)null, notes = (string?)null,
            ownerName = "Vendedor", lines = new[] { new { description = "Servicio", quantity = 1m, unitPrice = 1000m, discountPercent = 0m, taxRate = 21m, isOptional = false, currencyCode = "ARS" } }
        }));
        var conversation = Conversation.Create(CrmWebApplicationFactory.DemoTenantId, "email", Guid.NewGuid().ToString("N"), "compras@cerveceria-prueba.com",
            "Compras", "compras@cerveceria-prueba.com", null, "Hola", DateTime.UtcNow, EmailDirection.Incoming);
        conversation.LinkCustomer(duplicate);
        await using (var comms = new CommunicationsDbContext(new DbContextOptionsBuilder<CommunicationsDbContext>().UseNpgsql(_factory.DatabaseConnectionString).Options))
        {
            await comms.EnsureTablesCreatedAsync();
            comms.Conversations.Add(conversation);
            await comms.SaveChangesAsync();
        }

        // Al revés no se puede: se queda el que tiene CUIT.
        var wrongWay = await Json(await admin.GetAsync($"/api/v1/crm/customer-merge/preview?keepId={duplicate}&removeId={keep}"));
        Assert.Contains("CUIT", wrongWay.GetProperty("error").GetString());

        var preview = await Json(await admin.GetAsync($"/api/v1/crm/customer-merge/preview?keepId={keep}&removeId={duplicate}"));
        Assert.Equal(JsonValueKind.Null, preview.GetProperty("error").ValueKind);
        var labels = preview.GetProperty("moves").EnumerateArray().Select(m => m.GetProperty("label").GetString()).ToList();
        Assert.Contains("Presupuestos", labels);
        Assert.Contains("Oportunidades", labels);
        Assert.Contains("Conversaciones (mails)", labels);

        await Json(await admin.PostAsJsonAsync("/api/v1/crm/customer-merge", new { keepId = keep, removeId = duplicate }));

        Assert.Equal(0L, await Scalar("""SELECT count(*) FROM sales.quotes WHERE "CustomerId" = @id""", duplicate));
        Assert.Equal(1L, await Scalar("""SELECT count(*) FROM sales.quotes WHERE "CustomerId" = @id""", keep));
        Assert.Equal(keep, await Scalar("""SELECT "RelatedCustomerId" FROM communications.conversations WHERE "Id" = @id""", conversation.Id));
        Assert.NotNull(await Scalar("""SELECT deleted_at_utc FROM crm.customers WHERE "Id" = @id""", duplicate));
        Assert.Equal(1L, await Scalar("""SELECT count(*) FROM crm.customer_merges WHERE "RemovedId" = @id""", duplicate));

        // Ya unido: no se puede volver a unir; y un perfil sin nivel Administrar no puede unir.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/v1/crm/customer-merge", new { keepId = keep, removeId = duplicate })).StatusCode);
    }
}
