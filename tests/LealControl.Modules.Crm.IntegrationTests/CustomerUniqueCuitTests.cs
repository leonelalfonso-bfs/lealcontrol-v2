using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>Un CUIT, un cliente: ni la pantalla ni una carga directa a la base pueden dejar dos clientes activos con el mismo CUIT.</summary>
public sealed class CustomerUniqueCuitTests : IAsyncLifetime
{
    private readonly CrmWebApplicationFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Two_active_customers_cannot_share_a_cuit()
    {
        using var client = _factory.CreateAuthenticatedClient();
        object Body(string name, string cuit) => new
        {
            legalName = name, documentType = "Cuit", documentNumber = cuit, taxCondition = "ResponsableInscripto", isCustomer = true
        };
        var first = await client.PostAsJsonAsync("/api/v1/crm/customers", Body("Empresa Unica SA", "30712345671"));
        Assert.True(first.IsSuccessStatusCode, await first.Content.ReadAsStringAsync());
        var id = (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // Por la pantalla, aunque venga con guiones: lo rechaza con un mensaje claro.
        var again = await client.PostAsJsonAsync("/api/v1/crm/customers", Body("Empresa Unica S.A.", "30-71234567-1"));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        // Directo en la base (una importación): la base no lo deja.
        await using var db = new NpgsqlConnection(_factory.DatabaseConnectionString);
        await db.OpenAsync();
        async Task Insert()
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO crm.customers ("Id", "TenantId", "LegalName", document_type, document_number, "TaxCondition", "IibbRegime", "Status",
                    "IsCustomer", "IsSupplier", "IsLargeCompany", "CreatedAtUtc", "UpdatedAtUtc")
                SELECT gen_random_uuid(), "TenantId", 'Copia', document_type, document_number, "TaxCondition", "IibbRegime", "Status",
                    true, false, false, now(), now()
                FROM crm.customers WHERE "Id" = @id
                """, db);
            cmd.Parameters.AddWithValue("id", id);
            await cmd.ExecuteNonQueryAsync();
        }
        var ex = await Assert.ThrowsAsync<PostgresException>(Insert);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, ex.SqlState);

        // Dado de baja (por ejemplo, unido a otro), el CUIT queda libre.
        await using (var cmd = new NpgsqlCommand("""UPDATE crm.customers SET deleted_at_utc = now() WHERE "Id" = @id""", db))
        {
            cmd.Parameters.AddWithValue("id", id);
            await cmd.ExecuteNonQueryAsync();
        }
        var afterMerge = await client.PostAsJsonAsync("/api/v1/crm/customers", Body("Empresa Unica SA", "30712345671"));
        Assert.True(afterMerge.IsSuccessStatusCode, await afterMerge.Content.ReadAsStringAsync());
    }
}
