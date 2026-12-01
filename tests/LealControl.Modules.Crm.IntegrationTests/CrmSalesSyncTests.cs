using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LealControl.Modules.Crm.Contracts.Opportunities;
using LealControl.Modules.Sales.Domain.Orders;
using LealControl.Modules.Sales.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>
/// Sincronización bidireccional CRM ↔ Ventas:
/// - Enviar presupuesto avanza la oportunidad a Propuesta y actualiza el monto.
/// - Aceptar presupuesto avanza a Negociación.
/// - Confirmar pedido (incluso creado directo) gana la oportunidad; bloquear Perdida mientras haya pedido activo.
/// - Anular el único pedido reabre la oportunidad a Negociación.
/// - sales-chain devuelve presupuestos y pedidos; sync-with-sales corrige oportunidades desfasadas.
/// </summary>
public sealed class CrmSalesSyncTests : IAsyncLifetime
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

    private async Task<JsonElement> GetOpportunityAsync(HttpClient client, Guid oppId)
    {
        var list = await Json(await client.GetAsync("/api/v1/crm/opportunities"));
        return list.EnumerateArray().First(o => o.GetProperty("id").GetGuid() == oppId);
    }

    [Fact]
    public async Task Quote_made_from_a_prospect_opportunity_stays_linked_and_gives_it_the_customer()
    {
        using var client = _factory.CreateAuthenticatedClient();
        // Oportunidad abierta por la IA para un prospecto, sin empresa.
        var lead = await Json(await client.PostAsJsonAsync("/api/v1/crm/leads", new
        {
            name = "Astilleros del Río", contactName = "Ana Prueba", email = "ana@astilleros-prueba.com", source = "Email"
        }));
        var opp = await Json(await client.PostAsJsonAsync("/api/v1/crm/opportunities", new
        {
            title = "Reparación de 2 balanzas", leadId = lead.GetProperty("id").GetGuid()
        }));
        var oppId = opp.GetProperty("id").GetGuid();

        // "Cotizar →": se elige el cliente en el presupuesto, que lleva la oportunidad.
        var customerId = (await Json(await client.PostAsJsonAsync("/api/v1/crm/customers", new
        {
            legalName = "Astilleros del Río SA", documentType = "Cuit", documentNumber = "20304050609",
            taxCondition = "ResponsableInscripto", isCustomer = true
        }))).GetProperty("id").GetGuid();
        var quote = await Json(await client.PostAsJsonAsync("/api/v1/sales/quotes", new
        {
            customerId, locationId = (Guid?)null, contactId = (Guid?)null, opportunityId = oppId, currency = "ARS",
            exchangeRateUsdBillete = 1500m, exchangeRateUsdDivisa = 1480m, discountPercent = 0m, validDays = 15, paymentTerms = "Contado",
            paymentMethod = (string?)null, deliveryTimeDays = (int?)null, transportation = (string?)null, warranty = (string?)null, notes = (string?)null,
            ownerName = "Vendedor", lines = new[] { new { description = "Reparación", quantity = 1m, unitPrice = 100000m, discountPercent = 0m, taxRate = 21m, isOptional = false, currencyCode = "ARS" } }
        }));

        Assert.Equal(oppId, quote.GetProperty("opportunityId").GetGuid());
        Assert.Equal(customerId, (await GetOpportunityAsync(client, oppId)).GetProperty("customerId").GetGuid());
        // No se abrió otra oportunidad aparte para el cliente.
        Assert.Single((await Json(await client.GetAsync($"/api/v1/crm/customers/{customerId}/opportunities"))).EnumerateArray());
    }

    [Fact]
    public async Task Syncs_quote_and_order_lifecycle_bidirectionally_and_repairs_desynced_opportunities()
    {
        using var client = _factory.CreateAuthenticatedClient();

        // 1) Cliente + Oportunidad abierta en Lead (Por cotizar).
        var customer = await Json(await client.PostAsJsonAsync("/api/v1/crm/customers", new
        {
            legalName = "Industrias Bidireccionales SA",
            documentType = "Cuit",
            documentNumber = "30712345671",
            taxCondition = "ResponsableInscripto",
            isCustomer = true
        }));
        var customerId = customer.GetProperty("id").GetGuid();

        var opp = await Json(await client.PostAsJsonAsync("/api/v1/crm/opportunities", new
        {
            title = "Balanza tolva 30t",
            customerId,
            currency = "ARS"
        }));
        var oppId = opp.GetProperty("id").GetGuid();
        Assert.Equal("Lead", opp.GetProperty("stage").GetString());

        // 2) Crear presupuesto desde la oportunidad, cargar ítem y enviarlo → avanza a Proposal y actualiza monto.
        var quote = await Json(await client.PostAsJsonAsync($"/api/v1/sales/quotes/from-opportunity/{oppId}", new { }));
        var quoteId = quote.GetProperty("id").GetGuid();

        var updatedQuote = await Json(await client.PutAsJsonAsync($"/api/v1/sales/quotes/{quoteId}", new
        {
            customerId,
            currency = "ARS",
            validDays = 15,
            lines = new[]
            {
                new { description = "Balanza tolva 30t", quantity = 1m, unitPrice = 500000m, discountPercent = 0m, taxRate = 21m, isOptional = false }
            }
        }));
        var expectedTotal = updatedQuote.GetProperty("total").GetDecimal();
        Assert.True(expectedTotal > 0m);

        await Json(await client.PostAsync($"/api/v1/sales/quotes/{quoteId}/send", null));
        var oppAfterSend = await GetOpportunityAsync(client, oppId);
        Assert.Equal("Proposal", oppAfterSend.GetProperty("stage").GetString());
        Assert.Equal(expectedTotal, oppAfterSend.GetProperty("amount").GetDecimal());

        // 3) Aceptar presupuesto → avanza a Negotiation.
        await Json(await client.PostAsync($"/api/v1/sales/quotes/{quoteId}/accept", null));
        var oppAfterAccept = await GetOpportunityAsync(client, oppId);
        Assert.Equal("Negotiation", oppAfterAccept.GetProperty("stage").GetString());

        // 4) Crear pedido directo en borrador vinculado a la oportunidad y confirmarlo → oportunidad pasa a Won.
        var order = await Json(await client.PostAsJsonAsync("/api/v1/sales/orders", new
        {
            customerId,
            opportunityId = oppId,
            currency = "ARS",
            exchangeRateUsdBillete = 1500m,
            exchangeRateUsdDivisa = 1480m,
            discountPercent = 0m,
            lines = new[]
            {
                new { description = "Balanza tolva 30t", quantity = 1m, unitPrice = 480000m, currencyCode = "ARS", discountPercent = 0m, taxRate = 21m, isOptional = false }
            }
        }));
        var orderId = order.GetProperty("id").GetGuid();
        var orderTotal = order.GetProperty("total").GetDecimal();

        await Json(await client.PutAsJsonAsync($"/api/v1/sales/orders/{orderId}/status", new { status = "Confirmed" }));
        var oppAfterConfirm = await GetOpportunityAsync(client, oppId);
        Assert.Equal("Won", oppAfterConfirm.GetProperty("stage").GetString());
        Assert.Equal(orderTotal, oppAfterConfirm.GetProperty("amount").GetDecimal());

        // 5) Mientras el pedido esté activo, NO se puede marcar manualmente la oportunidad como Perdida.
        var lostAttempt = await client.PostAsJsonAsync($"/api/v1/crm/opportunities/{oppId}/move", new
        {
            stage = "Lost",
            lostReason = "Intento indebido"
        });
        Assert.Equal(HttpStatusCode.BadRequest, lostAttempt.StatusCode);

        // 6) sales-chain expone tanto el presupuesto como el pedido.
        var chain = await Json(await client.GetAsync($"/api/v1/crm/opportunities/{oppId}/sales-chain"));
        Assert.Single(chain.GetProperty("quotes").EnumerateArray());
        Assert.Single(chain.GetProperty("orders").EnumerateArray());

        // 7) Anular el único pedido → reabre la oportunidad a Negotiation.
        await Json(await client.PutAsJsonAsync($"/api/v1/sales/orders/{orderId}/status", new { status = "Cancelled" }));
        var oppAfterCancel = await GetOpportunityAsync(client, oppId);
        Assert.Equal("Negotiation", oppAfterCancel.GetProperty("stage").GetString());

        // 8) Reparador idempotente sync-with-sales: si existe una oportunidad abierta con pedido confirmado en DB, la pasa a Won.
        var desyncedOpp = await Json(await client.PostAsJsonAsync("/api/v1/crm/opportunities", new
        {
            title = "Oportunidad histórica desfasada",
            customerId,
            currency = "ARS"
        }));
        var desyncedOppId = desyncedOpp.GetProperty("id").GetGuid();

        await using (var sales = new SalesDbContext(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(_factory.DatabaseConnectionString).Options))
        {
            var legacyOrder = Order.Create(
                new LealControl.BuildingBlocks.Tenancy.TenantId(CrmWebApplicationFactory.DemoTenantId),
                "PED-9991", customerId, DateTime.UtcNow,
                opportunityId: desyncedOppId, currency: "ARS", initialStatus: OrderStatus.Confirmed);
            legacyOrder.AddLine(null, "Servicio histórico", 1m, 100000m, "ARS", 0m, 21m);
            sales.Orders.Add(legacyOrder);
            await sales.SaveChangesAsync();
        }

        var syncRes = await Json(await client.PostAsync("/api/v1/crm/opportunities/sync-with-sales", null));
        Assert.Equal(1, syncRes.GetProperty("ordersSynced").GetInt32());

        var repairedOpp = await GetOpportunityAsync(client, desyncedOppId);
        Assert.Equal("Won", repairedOpp.GetProperty("stage").GetString());
    }

    [Fact]
    public async Task Direct_order_without_explicit_opportunity_does_not_touch_clients_open_opportunity()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var customer = await Json(await client.PostAsJsonAsync("/api/v1/crm/customers", new
        {
            legalName = "Acopio Independiente SA",
            documentType = "Cuit",
            documentNumber = "20304050609",
            taxCondition = "ResponsableInscripto",
            isCustomer = true
        }));
        var customerId = customer.GetProperty("id").GetGuid();

        // Cliente tiene UNA única oportunidad abierta por $5.000.000.
        var opp = await Json(await client.PostAsJsonAsync("/api/v1/crm/opportunities", new
        {
            title = "Báscula nueva 80t",
            customerId,
            amount = 5_000_000m,
            currency = "ARS"
        }));
        var oppId = opp.GetProperty("id").GetGuid();

        // Pedido directo por un repuesto menor SIN OpportunityId explícito.
        var directOrder = await Json(await client.PostAsJsonAsync("/api/v1/sales/orders", new
        {
            customerId,
            currency = "ARS",
            exchangeRateUsdBillete = 1500m,
            exchangeRateUsdDivisa = 1480m,
            discountPercent = 0m,
            lines = new[]
            {
                new { description = "Cable de celda", quantity = 1m, unitPrice = 25_000m, currencyCode = "ARS", discountPercent = 0m, taxRate = 21m, isOptional = false }
            }
        }));
        Assert.Equal(JsonValueKind.Null, directOrder.GetProperty("opportunityId").ValueKind);

        var orderId = directOrder.GetProperty("id").GetGuid();
        await Json(await client.PutAsJsonAsync($"/api/v1/sales/orders/{orderId}/status", new { status = "Confirmed" }));

        // La oportunidad abierta sigue intacta (Lead y $5.000.000).
        var oppAfter = await GetOpportunityAsync(client, oppId);
        Assert.Equal("Lead", oppAfter.GetProperty("stage").GetString());
        Assert.Equal(5_000_000m, oppAfter.GetProperty("amount").GetDecimal());
    }

    private sealed class ThrowingOpportunityQuoteSync : IOpportunityQuoteSync
    {
        public Task<Guid?> OpenForQuoteAsync(Guid customerId, string title, decimal amount, string currency, string? ownerName, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Falla simulada de CRM");
        public Task AttachCustomerIfMissingAsync(Guid opportunityId, Guid customerId, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Falla simulada de CRM");
        public Task SyncQuoteProgressAsync(Guid opportunityId, decimal amount, string currency, bool isSent, bool isAccepted, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Falla simulada de CRM");
        public Task MarkWonAsync(Guid opportunityId, decimal? finalAmount = null, string? currency = null, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Falla simulada de CRM");
        public Task MarkLostAsync(Guid opportunityId, string reason, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Falla simulada de CRM");
        public Task ReopenFromCancelledOrderAsync(Guid opportunityId, string reason, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Falla simulada de CRM");
        public Task LogPartialConfirmationNoteAsync(Guid opportunityId, string note, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Falla simulada de CRM");
    }

    [Fact]
    public async Task Order_creation_succeeds_even_when_crm_sync_throws()
    {
        using var admin = _factory.CreateAuthenticatedClient();
        var customer = await Json(await admin.PostAsJsonAsync("/api/v1/crm/customers", new
        {
            legalName = "Resiliencia Ventas SA",
            documentType = "Cuit",
            documentNumber = "30709876542",
            taxCondition = "ResponsableInscripto",
            isCustomer = true
        }));
        var customerId = customer.GetProperty("id").GetGuid();

        var opp = await Json(await admin.PostAsJsonAsync("/api/v1/crm/opportunities", new
        {
            title = "Oportunidad con CRM caído",
            customerId,
            currency = "ARS"
        }));
        var oppId = opp.GetProperty("id").GetGuid();

        // Cliente HTTP contra una instancia donde IOpportunityQuoteSync lanza excepción siempre.
        using var resilientFactory = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IOpportunityQuoteSync>();
            s.AddScoped<IOpportunityQuoteSync, ThrowingOpportunityQuoteSync>();
        }));
        using var resilientClient = resilientFactory.CreateClient();
        resilientClient.DefaultRequestHeaders.Authorization = admin.DefaultRequestHeaders.Authorization;

        var orderRes = await resilientClient.PostAsJsonAsync("/api/v1/sales/orders", new
        {
            customerId,
            opportunityId = oppId,
            currency = "ARS",
            exchangeRateUsdBillete = 1500m,
            exchangeRateUsdDivisa = 1480m,
            discountPercent = 0m,
            lines = new[]
            {
                new { description = "Servicio calibración", quantity = 1m, unitPrice = 90_000m, currencyCode = "ARS", discountPercent = 0m, taxRate = 21m, isOptional = false }
            }
        });
        var order = await Json(orderRes);
        var orderId = order.GetProperty("id").GetGuid();

        // Confirmar también responde OK aunque el CRM tire excepción.
        var confirmRes = await resilientClient.PutAsJsonAsync($"/api/v1/sales/orders/{orderId}/status", new { status = "Confirmed" });
        var confirmed = await Json(confirmRes);
        Assert.Equal("Confirmed", confirmed.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Partial_quote_conversion_logs_note_on_opportunity_with_unconfirmed_lines()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var customer = await Json(await client.PostAsJsonAsync("/api/v1/crm/customers", new
        {
            legalName = "Bodega Parcial SA",
            documentType = "Cuit",
            documentNumber = "20123456786",
            taxCondition = "ResponsableInscripto",
            isCustomer = true
        }));
        var customerId = customer.GetProperty("id").GetGuid();

        var opp = await Json(await client.PostAsJsonAsync("/api/v1/crm/opportunities", new
        {
            title = "Mantenimiento y repuestos",
            customerId,
            currency = "USD"
        }));
        var oppId = opp.GetProperty("id").GetGuid();

        var quote = await Json(await client.PostAsJsonAsync($"/api/v1/sales/quotes/from-opportunity/{oppId}", new { }));
        var quoteId = quote.GetProperty("id").GetGuid();

        var updatedQuote = await Json(await client.PutAsJsonAsync($"/api/v1/sales/quotes/{quoteId}", new
        {
            customerId,
            currency = "USD_BILLETE",
            validDays = 15,
            lines = new[]
            {
                new { description = "Indicador digital", quantity = 1m, unitPrice = 800m, currencyCode = "USD_BILLETE", discountPercent = 0m, taxRate = 21m, isOptional = false },
                new { description = "celdas de carga", quantity = 2m, unitPrice = 600m, currencyCode = "USD_BILLETE", discountPercent = 0m, taxRate = 21m, isOptional = false },
                new { description = "Calibración anual", quantity = 1m, unitPrice = 350m, currencyCode = "USD_BILLETE", discountPercent = 0m, taxRate = 21m, isOptional = false }
            }
        }));

        var lines = updatedQuote.GetProperty("lines").EnumerateArray().ToList();
        var indicatorLineId = lines.First(l => l.GetProperty("description").GetString() == "Indicador digital").GetProperty("id").GetGuid();

        // Convertir SOLO el primer renglón a pedido.
        await Json(await client.PostAsJsonAsync($"/api/v1/sales/orders/from-quote/{quoteId}", new
        {
            selectedLineIds = new[] { indicatorLineId },
            customerPurchaseOrder = "OC-7701"
        }));

        // La oportunidad queda Ganada y registra una nota en el timeline con los 2 renglones no confirmados y su importe.
        var oppAfter = await GetOpportunityAsync(client, oppId);
        Assert.Equal("Won", oppAfter.GetProperty("stage").GetString());

        var timeline = await Json(await client.GetAsync($"/api/v1/crm/opportunities/{oppId}/timeline"));
        var notes = timeline.EnumerateArray()
            .Select(a => a.GetProperty("description").GetString() ?? "")
            .ToList();
        var partialNote = Assert.Single(notes, n => n.Contains("No confirmado:", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("2 celdas de carga", partialNote);
        Assert.Contains("1.200", partialNote);
        Assert.Contains("1 Calibración anual", partialNote);
        Assert.Contains("350", partialNote);
    }
}
