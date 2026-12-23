using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LealControl.Api.History;
using LealControl.BuildingBlocks.Persistence;
using Npgsql;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>Historial de cambios: queda quién, cuándo, por qué y qué decía antes, y nadie lo puede tocar. Datos inventados.</summary>
public sealed class ChangeHistoryApiTests : IClassFixture<CrmWebApplicationFactory>
{
    private readonly CrmWebApplicationFactory _factory;

    public ChangeHistoryApiTests(CrmWebApplicationFactory factory) => _factory = factory;

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
        return doc.RootElement.Clone();
    }

    private static object Product(string code, decimal price) => new
    {
        code, name = "Celda de prueba", type = "Product", saleCurrency = "ARS", basePrice = price, purchaseCurrency = "ARS", costPrice = 50m,
        taxRate = 21m, trackStock = true, minStock = 0m, baseUnit = "UN", hasSerialNumber = false, trackLot = false
    };

    private static async Task<List<JsonElement>> History(HttpClient client, string query) =>
        (await Json(await client.GetAsync($"/api/v1/change-history?{query}"))).GetProperty("items").EnumerateArray().ToList();

    private async Task<T?> Sql<T>(string sql)
    {
        await using var db = new NpgsqlConnection(_factory.DatabaseConnectionString);
        await db.OpenAsync();
        await using var command = new NpgsqlCommand(sql, db);
        return await command.ExecuteScalarAsync() is T value ? value : default;
    }

    [Fact]
    public async Task Changes_keep_who_when_and_the_previous_value_and_cannot_be_altered()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var created = await Json(await client.PostAsJsonAsync("/api/v1/sales/products", Product("HIST-1", 100m)));
        var id = created.ValueKind == JsonValueKind.String ? created.GetGuid() : created.GetProperty("id").GetGuid();
        await Json(await client.PutAsJsonAsync($"/api/v1/sales/products/{id}", Product("HIST-1", 150m)));

        var history = await History(client, $"entityId={id}");
        Assert.Contains(history, h => h.GetProperty("action").GetString() == "I");
        var update = history.First(h => h.GetProperty("action").GetString() == "U"
            && h.GetProperty("changes").EnumerateArray().Any(c => c.GetProperty("before").ToString().StartsWith("100") && c.GetProperty("after").ToString().StartsWith("150")));
        Assert.StartsWith("PUT /api/v1/sales/products/", update.GetProperty("origin").GetString());
        Assert.False(string.IsNullOrEmpty(await Sql<string>($"SELECT user_id FROM public.change_log WHERE entity_id = '{id}' AND action = 'U' LIMIT 1")));

        // Lo que se toca a mano en la base también queda.
        await Sql<object>($"UPDATE sales.products SET \"Name\" = 'Tocado a mano' WHERE \"Id\" = '{id}'");
        Assert.Contains(await History(client, $"entityId={id}"), h => h.GetProperty("changes").ToString().Contains("Tocado a mano"));

        foreach (var sql in new[] { "DELETE FROM public.change_log", "UPDATE public.change_log SET user_name = 'otro'", "TRUNCATE public.change_log" })
            Assert.Contains("no se modifica", (await Assert.ThrowsAsync<PostgresException>(() => Sql<object>(sql))).MessageText);
    }

    [Fact]
    public async Task Deleting_asks_for_a_reason_and_leaves_the_whole_record()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var vehicle = await Json(await client.PostAsJsonAsync("/api/v1/fleet/vehicles", new { type = "Pickup", plate = "HS123TR", brand = "Marca", model = "Modelo", year = 2020, meterType = "Kilometers", initialKilometers = 1000 }));
        var vehicleId = vehicle.GetProperty("id").GetGuid();
        var log = await Json(await client.PostAsJsonAsync("/api/v1/fleet/fuel-logs", new { vehicleId, date = "2026-10-01", km = 1200, liters = 40m, pricePerLiter = 1500m }));
        var logId = log.GetProperty("id").GetGuid();

        using (var refused = await client.DeleteAsync($"/api/v1/fleet/fuel-logs/{logId}"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains("por qué", await refused.Content.ReadAsStringAsync());
        }
        Assert.True((await client.DeleteWithReasonAsync($"/api/v1/fleet/fuel-logs/{logId}", "Se cargó dos veces, ñandú")).IsSuccessStatusCode);

        var deleted = (await History(client, $"entityId={logId}")).Single(h => h.GetProperty("action").GetString() == "D");
        Assert.Equal("Se cargó dos veces, ñandú", deleted.GetProperty("reason").GetString());
        Assert.Contains(deleted.GetProperty("changes").EnumerateArray(), c => c.GetProperty("before").ToString().StartsWith("40"));
        // Desde el vehículo se ve lo que se borró de él.
        Assert.Contains(await History(client, $"entityId={vehicleId}"), h => h.GetProperty("entityId").GetString() == logId.ToString() && h.GetProperty("action").GetString() == "D");
    }

    [Fact]
    public async Task Passwords_never_reach_the_history_and_each_one_sees_only_their_modules()
    {
        using var admin = _factory.CreateAuthenticatedClient();
        var profiles = await Json(await admin.GetAsync("/api/v1/company/permission-profiles"));
        var profileId = profiles.EnumerateArray().Single(p => p.TryGetProperty("systemKey", out var k) && k.GetString() == "sales").GetProperty("id").GetGuid();
        var user = await Json(await admin.PostAsJsonAsync("/api/v1/company/users", new
        {
            fullName = "Vendedora Inventada", email = "historial@example.com", role = "Comercial", password = "Clave-1234", profileId
        }));
        var userId = user.GetProperty("id").GetGuid();
        await Sql<object>($"UPDATE public.tenant_users SET \"PasswordHash\" = 'hash-inventado' WHERE \"Id\" = '{userId}'");
        Assert.Equal(0L, await Sql<long>("SELECT count(*) FROM public.change_log WHERE before::text LIKE '%hash-inventado%' OR after::text LIKE '%hash-inventado%'"));
        Assert.Contains(await History(admin, $"entityId={userId}"), h => h.GetProperty("changes").ToString().Contains("(oculto)"));

        using var seller = _factory.CreateClientForUser(userId, "historial@example.com");
        Assert.Equal(HttpStatusCode.Forbidden, (await seller.GetAsync("/api/v1/change-history")).StatusCode);
        Assert.Empty(await History(seller, $"entityId={userId}"));
    }

    [Fact]
    public async Task Preparing_the_database_again_covers_new_tables_and_keeps_the_history()
    {
        using var client = _factory.CreateAuthenticatedClient();
        await client.GetAsync("/api/v1/sales/products");
        var before = await Sql<long>("SELECT count(*) FROM public.change_log");
        await Sql<object>("CREATE TABLE IF NOT EXISTS fleet.historial_prueba (\"Id\" uuid PRIMARY KEY, \"Name\" text)");
        await ChangeLog.EnsureAsync(_factory.DatabaseConnectionString);
        await ChangeLog.EnsureAsync(_factory.DatabaseConnectionString);
        await Sql<object>("INSERT INTO fleet.historial_prueba VALUES (gen_random_uuid(), 'x')");
        Assert.Equal(1L, await Sql<long>("SELECT count(*) FROM public.change_log WHERE entity = 'fleet.historial_prueba'"));
        Assert.True(await Sql<long>("SELECT count(*) FROM public.change_log") > before);
        await Sql<object>("DROP TABLE fleet.historial_prueba");
    }

    [Theory]
    [InlineData("DELETE", "/api/v1/sales/quotes/0f8fad5b-d9cb-469f-a165-70867728950e", true)]
    [InlineData("DELETE", "/api/v1/hr/documents/0f8fad5b-d9cb-469f-a165-70867728950e/file", true)]
    [InlineData("DELETE", "/api/v1/communications/conversations/0f8fad5b-d9cb-469f-a165-70867728950e", true)]
    [InlineData("DELETE", "/api/v1/communications/conversations/0f8fad5b-d9cb-469f-a165-70867728950e/tags/0f8fad5b-d9cb-469f-a165-70867728950e", false)]
    [InlineData("GET", "/api/v1/sales/quotes/0f8fad5b-d9cb-469f-a165-70867728950e", false)]
    public void What_asks_for_a_reason(string method, string path, bool expected) => Assert.Equal(expected, DeletionReasonMiddleware.Applies(method, path));
}
