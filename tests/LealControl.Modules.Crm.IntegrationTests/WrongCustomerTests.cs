using System.Net.Http.Json;
using System.Text.Json;
using LealControl.Api.Ai;
using LealControl.Modules.Communications.Infrastructure.Domain;
using LealControl.Modules.Communications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>
/// Pedido de un cliente nuevo cuyo mail nombra el CUIT de otra empresa (quien instaló la balanza): la IA no lo vincula a
/// esa empresa. Y si una oportunidad quedó con el cliente equivocado, se corrige y sus mails pasan al cliente nuevo.
/// </summary>
public sealed class WrongCustomerTests : IAsyncLifetime
{
    private readonly CrmWebApplicationFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private sealed class FakeAi : IAiClient
    {
        public Task<AiCompletion> CompleteJsonAsync(string apiKey, string model, string system, string user,
            IReadOnlyDictionary<string, JsonElement> schema, int maxTokens, CancellationToken ct, bool deeper = false, bool webSearch = false) =>
            Task.FromResult(new AiCompletion(JsonSerializer.Serialize(new
            {
                category = "pedido_cotizacion", urgency = 2, summary = "Transportes Alfa pide automatizar su balanza.", is_new_business = true,
                opportunity_title = "Automatización de balanza", company = "Transportes Alfa", contact_name = "Camila Prueba", position = "",
                cuit = "30712345671", phone = "", email = "", location = "", product = "Automatización"
            }), 1000, 200, "end_turn"));
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return string.IsNullOrWhiteSpace(body) ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    [Fact]
    public async Task Cuit_of_another_company_does_not_link_and_a_wrong_customer_can_be_corrected()
    {
        var tenantId = CrmWebApplicationFactory.DemoTenantId;
        var cs = _factory.DatabaseConnectionString;
        var now = _factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        using var admin = _factory.CreateAuthenticatedClient();
        async Task<Guid> Customer(string name, string cuit) => (await Json(await admin.PostAsJsonAsync("/api/v1/crm/customers", new
        {
            legalName = name, documentType = "Cuit", documentNumber = cuit, taxCondition = "ResponsableInscripto", isCustomer = true
        }))).GetProperty("id").GetGuid();
        var installer = await Customer("Básculas Norteñas SRL", "30712345671");

        await using (var aiDb = await AiEndpoints.OpenAsync(cs, default))
        {
            var settings = AiSettings.For(tenantId);
            settings.SetApiKey(_factory.Services.GetRequiredService<AiKeyProtector>().Protect("sk-ant-prueba"), "ueba", now.AddHours(-1));
            settings.Update(10m, mailReading: true, autoOpportunities: true, supervisor: false, "Básculas", now.AddHours(-1), webCuitLookup: false);
            aiDb.Settings.Add(settings);
            await aiDb.SaveChangesAsync();
        }
        var mail = Conversation.Create(tenantId, "email", Guid.NewGuid().ToString("N"), "camila@transporte-prueba.com", "camila@transporte-prueba.com",
            "camila@transporte-prueba.com", null, "La balanza la instaló Básculas Norteñas (CUIT 30-71234567-1)", now.AddMinutes(-10), EmailDirection.Incoming);
        await using (var comms = new CommunicationsDbContext(new DbContextOptionsBuilder<CommunicationsDbContext>().UseNpgsql(cs).Options))
        {
            await comms.EnsureTablesCreatedAsync();
            comms.Conversations.Add(mail);
            var message = EmailMessage.Create(tenantId, Guid.NewGuid(), Guid.NewGuid().ToString("N"), null, mail.ThreadKey, EmailDirection.Incoming,
                "Automatización", mail.ParticipantEmail!, "ventas@empresa.com", mail.LastMessagePreview ?? "", mail.LastMessageAtUtc);
            message.SetConversationId(mail.Id);
            comms.EmailMessages.Add(message);
            await comms.SaveChangesAsync();
        }

        var reader = new AiMailReader(new FakeAi(), _factory.Services.GetRequiredService<AiKeyProtector>(), NullLogger<AiMailReader>.Instance);
        await reader.ReadPendingAsync(cs, tenantId, now, default);

        Guid opportunityId;
        await using (var comms = new CommunicationsDbContext(new DbContextOptionsBuilder<CommunicationsDbContext>().UseNpgsql(cs).Options))
        {
            var read = await comms.Conversations.AsNoTracking().SingleAsync(c => c.Id == mail.Id);
            Assert.NotEqual(installer, read.RelatedCustomerId); // el CUIT era del instalador, no de quien pide
            opportunityId = read.RelatedOpportunityId!.Value;
        }

        // Si igual hubiera quedado con el equivocado: se corrige el cliente y los mails pasan al nuevo.
        await using (var db = new NpgsqlConnection(cs))
        {
            await db.OpenAsync();
            await using var cmd = new NpgsqlCommand("""
                UPDATE crm.opportunities SET "CustomerId" = @c WHERE "Id" = @o;
                UPDATE communications.conversations SET "RelatedCustomerId" = @c WHERE "Id" = @m;
                """, db);
            cmd.Parameters.AddWithValue("c", installer);
            cmd.Parameters.AddWithValue("o", opportunityId);
            cmd.Parameters.AddWithValue("m", mail.Id);
            await cmd.ExecuteNonQueryAsync();
        }
        var rightOne = await Customer("Transportes Alfa SA", "20123456786");
        await Json(await admin.PostAsJsonAsync($"/api/v1/crm/opportunities/{opportunityId}/attach-customer", new { customerId = rightOne }));

        var opp = (await Json(await admin.GetAsync("/api/v1/crm/opportunities"))).EnumerateArray().First(o => o.GetProperty("id").GetGuid() == opportunityId);
        Assert.Equal(rightOne, opp.GetProperty("customerId").GetGuid());
        await using (var comms = new CommunicationsDbContext(new DbContextOptionsBuilder<CommunicationsDbContext>().UseNpgsql(cs).Options))
            Assert.Equal(rightOne, (await comms.Conversations.AsNoTracking().SingleAsync(c => c.Id == mail.Id)).RelatedCustomerId);
    }
}
