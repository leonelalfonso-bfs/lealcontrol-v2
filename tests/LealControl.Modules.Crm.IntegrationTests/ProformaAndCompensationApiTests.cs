using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LealControl.Modules.Accounting.Infrastructure;
using LealControl.Modules.Finance.Infrastructure;
using LealControl.Modules.Sales.Infrastructure.Accounting;
using LealControl.Modules.Sales.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

public sealed class ProformaAndCompensationApiTests : IAsyncLifetime
{
    private readonly CrmWebApplicationFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.Clone();
    }

    [Fact]
    public async Task Proforma_appears_in_current_account_and_collections_but_stays_excluded_from_accounting()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var customer = await Json(await client.PostAsJsonAsync("/api/v1/crm/customers", new
        {
            legalName = "Metalúrgica Proforma SA",
            documentType = "Cuit",
            documentNumber = "30712345671",
            taxCondition = "ResponsableInscripto",
            iibbRegime = "Local",
            isCustomer = true,
            isSupplier = false
        }));
        var customerId = customer.GetProperty("id").GetGuid();

        var cash = await Json(await client.PostAsJsonAsync("/api/v1/finance/accounts", new
        {
            name = "Caja Proforma",
            currency = "ARS",
            type = "Cash",
            openingBalance = 0m,
            bookingMode = "Manual"
        }));
        var cashId = cash.GetProperty("id").GetGuid();

        // 1. Emitir Factura Proforma (X) por $ 100.000 (IVA 0%)
        var proformaRes = await client.PostAsJsonAsync("/api/v1/sales/invoices", new
        {
            invoiceType = "Proforma",
            pointOfSale = 1,
            customerId,
            customerName = "Metalúrgica Proforma SA",
            customerDocument = "30712345671",
            customerTaxCondition = "ResponsableInscripto",
            issueDate = "2026-10-01",
            dueDate = "2026-10-15",
            fiscalConcept = 1,
            currency = "ARS",
            exchangeRate = 1m,
            restockItems = false,
            items = new[] { new { code = "SRV-1", description = "Servicio calibración", quantity = 1m, unitPrice = 100_000m, vatRate = 0m } }
        });
        Assert.Equal(HttpStatusCode.Created, proformaRes.StatusCode);
        var proforma = await Json(proformaRes);
        var proformaId = proforma.GetProperty("id").GetGuid();

        // 2. Aparece en Cuenta Corriente con saldo deudor $ 100.000
        var accountBefore = await Json(await client.GetAsync($"/api/v1/sales/current-accounts/{customerId}"));
        Assert.Equal(100_000m, accountBefore.GetProperty("summary").GetProperty("receivableBalance").GetDecimal());
        var firstMov = accountBefore.GetProperty("movements").EnumerateArray().Single();
        Assert.Equal("Factura Proforma", firstMov.GetProperty("type").GetString());

        // 3. Registrar cobro parcial de $ 60.000 en efectivo imputado a la Proforma
        var receiptRes = await client.PostAsJsonAsync("/api/v1/finance/collections", new
        {
            customerId,
            accountId = cashId,
            currency = "ARS",
            amount = 60_000m,
            description = "Cobro parcial proforma",
            receiptDateUtc = "2026-10-02T12:00:00Z",
            lines = new[]
            {
                new { method = "Cash", amount = 60_000m, currency = "ARS", accountId = cashId }
            },
            imputations = new[]
            {
                new { invoiceId = proformaId, invoiceNumber = "0001-00000001", invoiceTotal = 100_000m, amountImputed = 60_000m }
            }
        });
        var receiptJson = await Json(receiptRes);
        var receiptId = receiptJson.GetProperty("id").GetGuid();

        // 4. Cuenta Corriente refleja saldo $ 40.000 y la factura muestra pending = $ 40.000
        var accountAfter = await Json(await client.GetAsync($"/api/v1/sales/current-accounts/{customerId}"));
        Assert.Equal(40_000m, accountAfter.GetProperty("summary").GetProperty("receivableBalance").GetDecimal());

        var invoicesList = await Json(await client.GetAsync("/api/v1/sales/invoices"));
        var proformaRow = invoicesList.EnumerateArray().Single(i => i.GetProperty("id").GetGuid() == proformaId);
        Assert.Equal(60_000m, proformaRow.GetProperty("collected").GetDecimal());
        Assert.Equal(40_000m, proformaRow.GetProperty("pending").GetDecimal());

        // 5. Ni la Proforma ni su Recibo de Cobro se publican en la cola de Contabilidad
        await using var accDb = new AccountingDbContext(
            new DbContextOptionsBuilder<AccountingDbContext>().UseNpgsql(_factory.DatabaseConnectionString).Options);
        await accDb.Database.EnsureCreatedAsync();
        var queuedIds = await accDb.PendingDocuments.AsNoTracking()
            .Select(d => d.SourceDocumentId)
            .ToListAsync();
        Assert.DoesNotContain(proformaId.ToString(), queuedIds);
        Assert.DoesNotContain(receiptId.ToString(), queuedIds);

        // 6. Mezclar una factura fiscal y una Proforma en el mismo recibo se rechaza para no ensuciar Contabilidad
        var fiscal = await Json(await client.PostAsJsonAsync("/api/v1/sales/invoices", new
        {
            invoiceType = "A",
            pointOfSale = 1,
            customerId,
            customerName = "Metalúrgica Proforma SA",
            customerDocument = "30712345671",
            customerTaxCondition = "ResponsableInscripto",
            issueDate = "2026-10-02",
            dueDate = "2026-10-16",
            fiscalConcept = 1,
            currency = "ARS",
            exchangeRate = 1m,
            restockItems = false,
            items = new[] { new { code = "SRV-2", description = "Servicio fiscal", quantity = 1m, unitPrice = 10_000m, vatRate = 21m } }
        }));
        var fiscalId = fiscal.GetProperty("id").GetGuid();

        var mixedRes = await client.PostAsJsonAsync("/api/v1/finance/collections", new
        {
            customerId,
            accountId = cashId,
            currency = "ARS",
            amount = 52_100m,
            description = "Intento mezclado",
            receiptDateUtc = "2026-10-03T12:00:00Z",
            lines = new[] { new { method = "Cash", amount = 52_100m, currency = "ARS", accountId = cashId } },
            imputations = new[]
            {
                new { invoiceId = proformaId, invoiceNumber = "0001-00000001", invoiceTotal = 100_000m, amountImputed = 40_000m },
                new { invoiceId = fiscalId, invoiceNumber = "0001-00000002", invoiceTotal = 12_100m, amountImputed = 12_100m }
            }
        });
        Assert.False(mixedRes.IsSuccessStatusCode);
    }

    [Fact]
    public async Task Compensation_between_customer_and_supplier_creates_mirror_payment_order_without_bank_movements_and_voids_together()
    {
        using var client = _factory.CreateAuthenticatedClient();

        // Entidad dual: cliente y proveedor
        var dual = await Json(await client.PostAsJsonAsync("/api/v1/crm/customers", new
        {
            legalName = "Agroservicios Dual SRL",
            documentType = "Cuit",
            documentNumber = "30709876542",
            taxCondition = "ResponsableInscripto",
            iibbRegime = "Local",
            isCustomer = true,
            isSupplier = true
        }));
        var entityId = dual.GetProperty("id").GetGuid();

        var cash = await Json(await client.PostAsJsonAsync("/api/v1/finance/accounts", new
        {
            name = "Caja Compensación",
            currency = "ARS",
            type = "Cash",
            openingBalance = 0m,
            bookingMode = "Manual"
        }));
        var cashId = cash.GetProperty("id").GetGuid();

        // Factura de venta Proforma por $ 100.000
        var sale = await Json(await client.PostAsJsonAsync("/api/v1/sales/invoices", new
        {
            invoiceType = "Proforma",
            pointOfSale = 1,
            customerId = entityId,
            customerName = "Agroservicios Dual SRL",
            customerDocument = "30709876542",
            customerTaxCondition = "ResponsableInscripto",
            issueDate = "2026-10-01",
            dueDate = "2026-10-15",
            fiscalConcept = 1,
            currency = "ARS",
            exchangeRate = 1m,
            restockItems = false,
            items = new[] { new { code = "S1", description = "Báscula", quantity = 1m, unitPrice = 100_000m, vatRate = 0m } }
        }));
        var saleId = sale.GetProperty("id").GetGuid();

        // Factura de compra X por $ 65.000
        var purchase = await Json(await client.PostAsJsonAsync("/api/v1/purchases/invoices", new
        {
            supplierId = entityId,
            supplierName = "Agroservicios Dual SRL",
            supplierDocument = "30709876542",
            supplierTaxCondition = "ResponsableInscripto",
            invoiceType = "X",
            pointOfSale = 1,
            invoiceNumber = 55L,
            issueDate = "2026-10-01",
            dueDate = "2026-10-15",
            currency = "ARS",
            exchangeRate = 1m,
            iibbPerception = 0m,
            ivaPerception = 0m,
            otherTaxes = 0m,
            items = new[] { new { code = "FL-1", description = "Flete", quantity = 1m, unitPrice = 65_000m, vatRate = 0m } }
        }));
        var purchaseId = purchase.GetProperty("id").GetGuid();

        // Cobro combinado: $ 65.000 por Compensación + $ 35.000 en Efectivo = $ 100.000
        var receipt = await Json(await client.PostAsJsonAsync("/api/v1/finance/collections", new
        {
            customerId = entityId,
            accountId = cashId,
            currency = "ARS",
            amount = 100_000m,
            description = "Cobro combinado con compensación",
            receiptDateUtc = "2026-10-02T12:00:00Z",
            lines = new object[]
            {
                new
                {
                    method = "Compensation",
                    amount = 65_000m,
                    currency = "ARS",
                    purchaseInvoiceId = purchaseId,
                    purchaseInvoiceNumber = "0001-00000055",
                    purchaseInvoiceTotal = 65_000m
                },
                new
                {
                    method = "Cash",
                    amount = 35_000m,
                    currency = "ARS",
                    accountId = cashId
                }
            },
            imputations = new[]
            {
                new { invoiceId = saleId, invoiceNumber = "0001-00000002", invoiceTotal = 100_000m, amountImputed = 100_000m }
            }
        }));
        var receiptId = receipt.GetProperty("id").GetGuid();

        // La caja solo recibió los $ 35.000 en efectivo (la compensación no tocó cajas ni bancos)
        var accounts = await Json(await client.GetAsync("/api/v1/finance/accounts"));
        var cashBalance = accounts.EnumerateArray().Single(a => a.GetProperty("id").GetGuid() == cashId).GetProperty("balance").GetDecimal();
        Assert.Equal(35_000m, cashBalance);

        // Cuenta corriente dual queda en $ 0 a cobrar y $ 0 a pagar (netBalance = 0)
        var dualAccount = await Json(await client.GetAsync($"/api/v1/sales/current-accounts/{entityId}"));
        var summary = dualAccount.GetProperty("summary");
        Assert.Equal(0m, summary.GetProperty("receivableBalance").GetDecimal());
        Assert.Equal(0m, summary.GetProperty("payableBalance").GetDecimal());
        Assert.Equal(0m, summary.GetProperty("netBalance").GetDecimal());

        // Al anular el recibo, también se anula la Orden de Pago espejo y vuelven ambos saldos
        var voidRes = await client.PostAsJsonAsync($"/api/v1/finance/collections/{receiptId}/void", new { reason = "Reversión de prueba" });
        Assert.True(voidRes.IsSuccessStatusCode, await voidRes.Content.ReadAsStringAsync());

        var dualAfterVoid = await Json(await client.GetAsync($"/api/v1/sales/current-accounts/{entityId}"));
        var summaryAfterVoid = dualAfterVoid.GetProperty("summary");
        Assert.Equal(100_000m, summaryAfterVoid.GetProperty("receivableBalance").GetDecimal());
        Assert.Equal(65_000m, summaryAfterVoid.GetProperty("payableBalance").GetDecimal());
        Assert.Equal(35_000m, summaryAfterVoid.GetProperty("netBalance").GetDecimal());
    }
}
