using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LealControl.Api.Ai;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>
/// Revisión del CRM: arregla solo (con Deshacer) el prospecto que ya es cliente, los prospectos repetidos y la oportunidad
/// vacía repetida; propone (para aprobar) las oportunidades que la IA cree iguales y las que no se mueven hace 30 días.
/// </summary>
public sealed class CrmReviewTests : IAsyncLifetime
{
    private readonly CrmWebApplicationFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private sealed class FakeAi : IAiClient
    {
        public int Calls;
        public Task<AiCompletion> CompleteJsonAsync(string apiKey, string model, string system, string user,
            IReadOnlyDictionary<string, JsonElement> schema, int maxTokens, CancellationToken ct, bool deeper = false, bool webSearch = false)
        {
            Calls++;
            // Solo "Repuestos varios" y "Cambio de celdas de carga" son la misma venta; el resto de los pares, no.
            var pairs = user.Split('\n').Where(l => l.Contains(". «") && l.Contains(" vs «")).TakeWhile(l => !l.StartsWith("## ")).ToList();
            var verdicts = pairs.Select((line, i) => new
            {
                pair = int.Parse(line[..line.IndexOf('.')]),
                same = line.Contains("Repuestos varios") && line.Contains("Cambio de celdas de carga"),
                reason = "Comparación de prueba."
            }).ToArray();
            var json = JsonSerializer.Serialize(new { opportunities = verdicts, customers = Array.Empty<object>() });
            return Task.FromResult(new AiCompletion(json, 2000, 300, "end_turn"));
        }
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return string.IsNullOrWhiteSpace(body) ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    private async Task Sql(string sql, params (string, object)[] args)
    {
        await using var db = new NpgsqlConnection(_factory.DatabaseConnectionString);
        await db.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, db);
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task Fixes_safe_cases_proposes_the_rest_and_everything_can_be_undone()
    {
        var tenantId = CrmWebApplicationFactory.DemoTenantId;
        var cs = _factory.DatabaseConnectionString;
        var now = _factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        using var admin = _factory.CreateAuthenticatedClient();

        await using (var aiDb = await AiEndpoints.OpenAsync(cs, default))
        {
            var settings = AiSettings.For(tenantId);
            settings.SetApiKey(_factory.Services.GetRequiredService<AiKeyProtector>().Protect("sk-ant-prueba"), "ueba", now);
            aiDb.Settings.Add(settings);
            await aiDb.SaveChangesAsync();
        }

        async Task<Guid> Customer(string name, string cuit, string? email = null) => (await Json(await admin.PostAsJsonAsync("/api/v1/crm/customers", new
        {
            legalName = name, documentType = "Cuit", documentNumber = cuit, taxCondition = "ResponsableInscripto", isCustomer = true, email
        }))).GetProperty("id").GetGuid();
        async Task<Guid> Lead(string name, string email) => (await Json(await admin.PostAsJsonAsync("/api/v1/crm/leads", new
        {
            name, email, source = "Email"
        }))).GetProperty("id").GetGuid();
        async Task<Guid> Opportunity(string title, Guid? customerId = null, Guid? leadId = null) => (await Json(await admin.PostAsJsonAsync("/api/v1/crm/opportunities", new
        {
            title, customerId, leadId, currency = "ARS"
        }))).GetProperty("id").GetGuid();

        var clientA = await Customer("Cliente Uno SA", "30712345671", "compras@clienteuno.com");
        var clientB = await Customer("Cliente Dos SA", "20123456786");

        // A1: prospecto con el mail de un cliente.
        var leadIsCustomer = await Lead("Compras Cliente Uno", "compras@clienteuno.com");
        // A2: prospectos repetidos.
        var leadOld = await Lead("Prospecto Viejo", "pedidos@prospecto.com");
        var leadNew = await Lead("Prospecto Nuevo", "pedidos@prospecto.com");
        var oppOfNewLead = await Opportunity("Balanza de mostrador", leadId: leadNew);
        // A3: oportunidad vacía repetida.
        var oppKeep = await Opportunity("Báscula 21 m planta", clientB);
        var oppEmpty = await Opportunity("Bascula 21m para planta", clientB);
        // B4: dudosas (títulos distintos) → IA.
        var oppParts = await Opportunity("Repuestos varios", clientB);
        var oppCells = await Opportunity("Cambio de celdas de carga", clientB);
        await Json(await admin.PostAsJsonAsync("/api/v1/sales/quotes", new
        {
            customerId = clientB, locationId = (Guid?)null, contactId = (Guid?)null, opportunityId = oppCells, currency = "ARS",
            exchangeRateUsdBillete = 1500m, exchangeRateUsdDivisa = 1480m, discountPercent = 0m, validDays = 15, paymentTerms = "Contado",
            paymentMethod = (string?)null, deliveryTimeDays = (int?)null, transportation = (string?)null, warranty = (string?)null, notes = (string?)null,
            ownerName = "Vendedor", lines = new[] { new { description = "Celda", quantity = 4m, unitPrice = 100000m, discountPercent = 0m, taxRate = 21m, isOptional = false, currencyCode = "ARS" } }
        }));
        // B6: sin movimiento hace 40 días.
        var oppDead = await Opportunity("Ampliación de depósito", clientA);
        await Sql("""UPDATE crm.opportunities SET "CreatedAtUtc" = @d, "UpdatedAtUtc" = @d WHERE "Id" = @id""", ("d", now.AddDays(-40)), ("id", oppDead));

        var ai = new FakeAi();
        var review = new CrmReview(ai, _factory.Services.GetRequiredService<AiKeyProtector>(), NullLogger<CrmReview>.Instance);
        Assert.True(await review.RunAsync(cs, tenantId, now, force: true, default) >= 5);
        Assert.Equal(0, await review.RunAsync(cs, tenantId, now, force: true, default)); // no repite
        Assert.Equal(1, ai.Calls);

        var state = await Json(await admin.GetAsync("/api/v1/crm/review"));
        var items = state.GetProperty("items").EnumerateArray().ToList();
        JsonElement One(string kind, string status) => Assert.Single(items, i => i.GetProperty("kind").GetString() == kind && i.GetProperty("status").GetString() == status);

        One("lead-is-customer", "Applied");
        One("lead-duplicate", "Applied");
        One("opportunity-duplicate", "Applied");
        var aiProposal = One("opportunity-duplicate", "Proposed");
        var deadProposal = One("opportunity-dead", "Proposed");

        async Task<JsonElement> Opp(Guid id) => (await Json(await admin.GetAsync("/api/v1/crm/opportunities"))).EnumerateArray().First(o => o.GetProperty("id").GetGuid() == id);
        Assert.Equal("Lost", (await Opp(oppEmpty)).GetProperty("stage").GetString());
        Assert.NotEqual("Lost", (await Opp(oppKeep)).GetProperty("stage").GetString());
        Assert.Equal(leadOld, (await Opp(oppOfNewLead)).GetProperty("leadId").GetGuid());

        // Aprobar: la que no tiene presupuesto se une en la que sí.
        await Json(await admin.PostAsync($"/api/v1/crm/review/{aiProposal.GetProperty("id").GetGuid()}/approve", null));
        Assert.Equal("Lost", (await Opp(oppParts)).GetProperty("stage").GetString());
        await Json(await admin.PostAsync($"/api/v1/crm/review/{deadProposal.GetProperty("id").GetGuid()}/approve", null));
        Assert.Equal("Lost", (await Opp(oppDead)).GetProperty("stage").GetString());

        // Aprobar dos veces (doble clic) no es un error.
        var again = await admin.PostAsync($"/api/v1/crm/review/{deadProposal.GetProperty("id").GetGuid()}/approve", null);
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);

        // Una propuesta que quedó vieja (la oportunidad ya se cerró) se descarta sola en vez de dar error.
        Guid stale;
        await using (var aiDb = await AiEndpoints.OpenAsync(cs, default))
        {
            var item = CrmReviewItem.Create(tenantId, "opportunity-dead", $"opportunity-dead:{oppDead}:vieja", "Proposed", "Vieja", "", null,
                new { closeId = oppDead }, now);
            aiDb.ReviewItems.Add(item);
            await aiDb.SaveChangesAsync();
            stale = item.Id;
        }
        var outdated = await admin.PostAsync($"/api/v1/crm/review/{stale}/approve", null);
        Assert.Equal(HttpStatusCode.NoContent, outdated.StatusCode);
        var staleItem = (await Json(await admin.GetAsync("/api/v1/crm/review"))).GetProperty("items").EnumerateArray()
            .FirstOrDefault(i => i.GetProperty("id").GetGuid() == stale);
        Assert.True(staleItem.ValueKind == JsonValueKind.Undefined || staleItem.GetProperty("status").GetString() == "Dismissed");

        // Deshacer: vuelve todo como estaba.
        var dupItem = One("opportunity-duplicate", "Applied");
        await Json(await admin.PostAsync($"/api/v1/crm/review/{dupItem.GetProperty("id").GetGuid()}/undo", null));
        Assert.NotEqual("Lost", (await Opp(oppEmpty)).GetProperty("stage").GetString());
        var convertItem = One("lead-is-customer", "Applied");
        await Json(await admin.PostAsync($"/api/v1/crm/review/{convertItem.GetProperty("id").GetGuid()}/undo", null));
        var lead = (await Json(await admin.GetAsync("/api/v1/crm/leads?includeClosed=true"))).EnumerateArray().First(l => l.GetProperty("id").GetGuid() == leadIsCustomer);
        Assert.Equal("Open", lead.GetProperty("status").GetString());
        await Json(await admin.PostAsync($"/api/v1/crm/review/{One("lead-duplicate", "Applied").GetProperty("id").GetGuid()}/undo", null));
        Assert.Equal(leadNew, (await Opp(oppOfNewLead)).GetProperty("leadId").GetGuid());
    }
}
