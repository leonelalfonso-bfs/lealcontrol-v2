using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using LealControl.Modules.Finance.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace LealControl.Modules.Finance.Tests;

/// <summary>Lo que quedó a cuenta de un cobro o un pago se aplica después a facturas, sin mover plata.</summary>
public sealed class AdvancesTests(FinanceWebApplicationFactory factory) : IClassFixture<FinanceWebApplicationFactory>
{
    private static int _number = 9000;
    private static readonly string Today = DateTime.UtcNow.ToString("yyyy-MM-dd");
    private readonly HttpClient _client = factory.CreateAuthenticatedClient();

    private static async Task<JsonElement> Ok(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(text);
        return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
    }

    private static async Task Rejected(HttpResponseMessage response, string because)
    {
        var text = await response.Content.ReadAsStringAsync();
        ((int)response.StatusCode).Should().BeInRange(400, 409, text);
        JsonDocument.Parse(text.StartsWith('{') || text.StartsWith('"') ? text : JsonSerializer.Serialize(text)).RootElement.ToString().Should().Contain(because);
    }

    private async Task<Guid> Account(string currency = "ARS", FinancialAccountType type = FinancialAccountType.Cash)
    {
        var id = Guid.NewGuid();
        await factory.WithDbAsync(async db =>
        {
            db.Accounts.Add(new FinancialAccount
            {
                Id = id, TenantId = FinanceWebApplicationFactory.DemoTenantId, Name = $"Cuenta {id:N}", Currency = currency,
                Type = type, IsActive = true, CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        });
        return id;
    }

    private async Task<Guid> Sale(Guid customer, decimal net, string type = "B") => (await Ok(await _client.PostAsJsonAsync("/api/v1/sales/invoices", new
    {
        invoiceType = type, pointOfSale = 3, customerId = customer, customerName = "Cliente de prueba", customerDocument = "20123456786",
        customerTaxCondition = "ResponsableInscripto", issueDate = Today, dueDate = Today, fiscalConcept = 1, currency = "ARS", exchangeRate = 1m,
        items = new[] { new { code = "EQ", description = "Equipo", quantity = 1m, unitPrice = net, vatRate = 0m } }
    }))).GetProperty("id").GetGuid();

    private async Task<Guid> Purchase(Guid supplier, decimal net, string currency = "ARS", decimal rate = 1m, string type = "A") =>
        (await Ok(await _client.PostAsJsonAsync("/api/v1/purchases/invoices", new
        {
            supplierId = supplier, supplierName = "Proveedor de prueba", supplierDocument = "30709876542", supplierTaxCondition = "ResponsableInscripto",
            invoiceType = type, pointOfSale = 1, invoiceNumber = (long)Interlocked.Increment(ref _number), issueDate = Today, dueDate = Today,
            currency, exchangeRate = rate, iibbPerception = 0m, ivaPerception = 0m, otherTaxes = 0m,
            items = new[] { new { code = "MAT", description = "Material", quantity = 1m, unitPrice = net, vatRate = 21m } }
        }))).GetProperty("id").GetGuid();

    private Task<HttpResponseMessage> Collect(Guid account, Guid customer, Guid invoice, decimal amount, DateTime? date = null, Guid? cheque = null) =>
        _client.PostAsJsonAsync("/api/v1/finance/collections", new
        {
            accountId = account, customerId = customer, amount, currency = "ARS", receiptDateUtc = date ?? DateTime.UtcNow, description = "Cobro",
            lines = new[] { new { method = cheque is null ? "Cash" : "Cheque", amount, currency = "ARS", accountId = cheque is null ? account : (Guid?)null, chequeId = cheque } },
            imputations = new[] { new { invoiceId = invoice, invoiceNumber = "0003-1", invoiceTotal = amount, amountImputed = amount } }
        });

    private Task<HttpResponseMessage> Pay(Guid account, Guid supplier, Guid invoice, decimal amount, string currency = "ARS", decimal? rate = null, decimal? usd = null) =>
        _client.PostAsJsonAsync("/api/v1/finance/payments", new
        {
            supplierId = supplier, supplierName = "Proveedor de prueba", paymentDateUtc = DateTime.UtcNow, currency, amount, paymentExchangeRate = rate,
            lines = new[] { new { method = "Cash", amount, currency, accountId = account } },
            imputations = new[] { new { purchaseInvoiceId = invoice, invoiceNumber = "0001-1", invoiceTotal = amount, amountImputed = amount, amountUsd = usd } }
        });

    private async Task<(JsonElement Summary, List<JsonElement> Movements)> Ledger(Guid entity)
    {
        var root = await Ok(await _client.GetAsync($"/api/v1/sales/current-accounts/{entity}"));
        return (root.GetProperty("summary"), root.GetProperty("movements").EnumerateArray().ToList());
    }

    private async Task<Guid> Receipt(Guid account, Guid customer, decimal amount) =>
        (await Ok(await _client.PostAsJsonAsync("/api/v1/finance/collections", new
        {
            accountId = account, customerId = customer, amount, currency = "ARS", receiptDateUtc = DateTime.UtcNow, description = "Seña",
            lines = new[] { new { method = "Cash", amount, currency = "ARS", accountId = account } }
        }))).GetProperty("id").GetGuid();

    private async Task<Guid> Order(Guid account, Guid supplier, decimal amount) =>
        (await Ok(await _client.PostAsJsonAsync("/api/v1/finance/payments", new
        {
            supplierId = supplier, supplierName = "Proveedor de prueba", paymentDateUtc = DateTime.UtcNow, currency = "ARS", amount,
            lines = new[] { new { method = "Cash", amount, currency = "ARS", accountId = account } }
        }))).GetProperty("id").GetGuid();

    private Task<HttpResponseMessage> Apply(string side, Guid id, Guid invoice, decimal amount, decimal? rate = null) =>
        _client.PostAsJsonAsync($"/api/v1/finance/advances/{side}/{id}/apply", new { items = new[] { new { invoiceId = invoice, amount } }, exchangeRate = rate });

    private async Task<JsonElement> Advances(Guid party) => await Ok(await _client.GetAsync($"/api/v1/finance/advances/{party}"));

    [Fact]
    public async Task A_customer_advance_is_applied_up_to_what_is_left_and_the_account_balance_does_not_move()
    {
        var (account, customer) = (await Account(), Guid.NewGuid());
        var receipt = await Receipt(account, customer, 1000m);
        var (invoice, other) = (await Sale(customer, 600m), await Sale(customer, 900m));
        var before = (await Ledger(customer)).Summary.GetProperty("receivableBalance").GetDecimal();

        await Rejected(await Apply("collections", receipt, await Sale(Guid.NewGuid(), 100m), 100m), "otro cliente");
        await Rejected(await Apply("collections", receipt, invoice, 700m), "saldo");
        await Rejected(await Apply("collections", receipt, await Sale(customer, 50m, "Proforma"), 50m), "Proforma");
        await Ok(await Apply("collections", receipt, invoice, 600m));
        await Rejected(await Apply("collections", receipt, other, 500m), "a cuenta");
        await Ok(await Apply("collections", receipt, other, 400m));
        await Rejected(await Apply("collections", receipt, other, 1m), "nada a cuenta");

        (await Ledger(customer)).Summary.GetProperty("receivableBalance").GetDecimal().Should().Be(before + 50m);
        var state = await Advances(customer);
        state.GetProperty("documents")[0].GetProperty("available").GetDecimal().Should().Be(0m);
        state.GetProperty("receivables").EnumerateArray().Single(i => i.GetProperty("id").GetGuid() == other).GetProperty("pending").GetDecimal().Should().Be(500m);
    }

    [Fact]
    public async Task Removing_an_application_needs_a_reason_frees_both_sides_and_is_logged()
    {
        var (account, supplier) = (await Account(), Guid.NewGuid());
        var order = await Order(account, supplier, 1000m);
        var invoice = await Purchase(supplier, 1000m);
        await Ok(await Apply("payments", order, invoice, 1000m));
        var applied = (await Advances(supplier)).GetProperty("documents")[0].GetProperty("applied")[0];
        applied.GetProperty("appliedBy").GetString().Should().Be("Finance IT");

        var url = $"/api/v1/finance/advances/payments/applied/{applied.GetProperty("imputationId").GetGuid()}/remove";
        await Rejected(await _client.PostAsJsonAsync(url, new { reason = "" }), "motivo");
        await Ok(await _client.PostAsJsonAsync(url, new { reason = "Era otra factura" }));

        var state = await Advances(supplier);
        state.GetProperty("documents")[0].GetProperty("available").GetDecimal().Should().Be(1000m);
        state.GetProperty("payables")[0].GetProperty("pending").GetDecimal().Should().Be(1210m);
        await factory.WithDbAsync(async db => (await db.AdvanceApplications.Where(a => a.DocumentId == order).OrderBy(a => a.AtUtc)
            .Select(a => a.Action + ":" + a.Reason).ToListAsync()).Should().Equal("Applied:", "Removed:Era otra factura"));
    }

    [Fact]
    public async Task An_advance_in_pesos_on_a_dollar_invoice_uses_the_payment_rate_and_leaves_the_difference_to_document()
    {
        var (account, supplier) = (await Account(), Guid.NewGuid());
        var order = await Order(account, supplier, 133100m);
        var invoice = await Purchase(supplier, 100m, "USD", 1000m);
        await Rejected(await Apply("payments", order, invoice, 133100m), "cotización");
        await Ok(await Apply("payments", order, invoice, 133100m, 1100m));

        var (summary, _) = await Ledger(supplier);
        summary.GetProperty("pendingSupplierDifferencesArs").GetDecimal().Should().Be(12100m);
        summary.GetProperty("payableBalance").GetDecimal().Should().Be(0m);
    }

    [Fact]
    public async Task Two_people_applying_the_same_advance_at_once_do_not_exceed_it()
    {
        var (account, customer) = (await Account(), Guid.NewGuid());
        var receipt = await Receipt(account, customer, 100m);
        var invoice = await Sale(customer, 1000m);
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Apply("collections", receipt, invoice, 100m)));
        results.Count(r => r.IsSuccessStatusCode).Should().Be(1);
    }
}
