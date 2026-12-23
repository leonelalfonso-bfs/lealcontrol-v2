using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using LealControl.Modules.Finance.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace LealControl.Modules.Finance.Tests;

/// <summary>Cobros, pagos y cheques contra el saldo real: nada se cobra, paga ni usa dos veces, y lo anulado deja rastro.</summary>
public sealed class TreasuryBalanceTests(FinanceWebApplicationFactory factory) : IClassFixture<FinanceWebApplicationFactory>
{
    private static int _number = 7000;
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

    private async Task<Guid> Sale(Guid customer, decimal net) => (await Ok(await _client.PostAsJsonAsync("/api/v1/sales/invoices", new
    {
        invoiceType = "Proforma", pointOfSale = 3, customerId = customer, customerName = "Cliente de prueba", customerDocument = "20123456786",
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

    [Fact]
    public async Task An_invoice_is_collected_once_by_its_customer_and_a_voided_receipt_keeps_its_trace()
    {
        var (account, customer) = (await Account(), Guid.NewGuid());
        var invoice = await Sale(customer, 1000m);

        await Rejected(await Collect(account, Guid.NewGuid(), invoice, 1000m), "otro cliente");
        await Rejected(await Collect(account, customer, invoice, 1500m), "saldo");
        await Rejected(await Collect(account, customer, invoice, 1000m, DateTime.UtcNow.AddDays(400)), "futura");
        var receipt = (await Ok(await Collect(account, customer, invoice, 1000m))).GetProperty("id").GetGuid();
        await Rejected(await Collect(account, customer, invoice, 1000m), "ya está cobrada");

        await Ok(await _client.PostAsJsonAsync($"/api/v1/finance/collections/{receipt}/void", new { reason = "Error de carga" }));
        var voided = await Ok(await _client.GetAsync($"/api/v1/finance/collections/{receipt}"));
        voided.GetProperty("voidedBy").GetString().Should().Be("Finance IT");
        voided.GetProperty("imputations").EnumerateArray().Should().ContainSingle(i => i.GetProperty("status").GetString() == "Voided");
        await Ok(await Collect(account, customer, invoice, 1000m));
    }

    [Fact]
    public async Task Two_people_collecting_the_same_invoice_at_once_get_a_single_receipt()
    {
        var (account, customer) = (await Account(), Guid.NewGuid());
        var invoice = await Sale(customer, 500m);
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Collect(account, customer, invoice, 500m)));
        results.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
    }

    [Fact]
    public async Task A_cheque_enters_one_receipt_is_deposited_once_and_blocks_the_void_until_the_deposit_is_undone()
    {
        var (cash, bank, customer) = (await Account(), await Account(type: FinancialAccountType.Bank), Guid.NewGuid());
        var (first, second) = (await Sale(customer, 500m), await Sale(customer, 500m));
        var cheque = (await Ok(await _client.PostAsJsonAsync("/api/v1/finance/echeqs", new
        {
            checkNumber = $"{Interlocked.Increment(ref _number)}", amount = 500m, currency = "ARS", issuerName = "Cliente de prueba",
            issueDateUtc = DateTime.UtcNow.Date, dueDateUtc = DateTime.UtcNow.Date.AddDays(5), direction = "Received"
        }))).GetProperty("id").GetGuid();

        await Rejected(await Collect(cash, customer, first, 400m, cheque: cheque), "cargalo por ese importe");
        var receipt = (await Ok(await Collect(cash, customer, first, 500m, cheque: cheque))).GetProperty("id").GetGuid();
        await Rejected(await Collect(cash, customer, second, 500m, cheque: cheque), "otro recibo");

        Task<HttpResponseMessage> Deposit() => _client.PostAsJsonAsync($"/api/v1/finance/echeqs/{cheque}/deposit", new { bankAccountId = bank, depositDateUtc = DateTime.UtcNow });
        Task<HttpResponseMessage> VoidReceipt() => _client.PostAsJsonAsync($"/api/v1/finance/collections/{receipt}/void", new { reason = "Prueba" });
        await Ok(await Deposit());
        await Rejected(await Deposit(), "ya está depositado");
        await Rejected(await VoidReceipt(), "deshacé el depósito");
        await Ok(await _client.PostAsync($"/api/v1/finance/echeqs/{cheque}/undo-deposit", null));
        await factory.WithDbAsync(async db => (await db.Movements.CountAsync(m => m.AccountId == bank)).Should().Be(0));
        await Ok(await VoidReceipt());
        await factory.WithDbAsync(async db =>
        {
            var row = await db.ReceivedCheques.SingleAsync(c => c.Id == cheque);
            row.Status.Should().Be(ReceivedChequeStatus.Available);
            row.CollectionReceiptId.Should().BeNull();
        });
    }

    [Fact]
    public async Task Dollar_purchase_paid_in_pesos_at_the_payment_rate_waits_for_the_supplier_note()
    {
        var (account, supplier) = (await Account(), Guid.NewGuid());
        // USD 121 a 1.000, pagados en pesos a 1.100: 12.100 de diferencia.
        var invoice = await Purchase(supplier, 100m, "USD", 1000m);
        await Rejected(await Pay(account, supplier, invoice, 133100m), "cotización");
        await Rejected(await Pay(account, Guid.NewGuid(), invoice, 133100m, rate: 1100m), "otro proveedor");
        await Ok(await Pay(account, supplier, invoice, 133100m, rate: 1100m, usd: 121m));
        await Rejected(await Pay(account, supplier, invoice, 1100m, rate: 1100m), "ya está pagada");

        var (summary, movements) = await Ledger(supplier);
        summary.GetProperty("payableBalance").GetDecimal().Should().Be(0m);
        summary.GetProperty("payableBalanceUsd").GetDecimal().Should().Be(0m);
        summary.GetProperty("pendingSupplierDifferencesArs").GetDecimal().Should().Be(12100m);
        var difference = movements.Single(m => m.GetProperty("pending").ValueKind == JsonValueKind.Object).GetProperty("pending").GetProperty("imputationId").GetGuid();
        Task<HttpResponseMessage> Link(Guid note) => _client.PostAsJsonAsync($"/api/v1/finance/exchange-differences/payments/{difference}/note", new { noteId = note });

        await Rejected(await Link(await Purchase(Guid.NewGuid(), 10000m, type: "ND_A")), "otro proveedor");
        await Rejected(await Link(invoice), "nota de débito");
        var note = await Purchase(supplier, 10000m, type: "ND_A");
        await Ok(await Link(note));
        (summary, movements) = await Ledger(supplier);
        summary.GetProperty("payableBalance").GetDecimal().Should().Be(0m);
        summary.GetProperty("pendingSupplierDifferencesArs").GetDecimal().Should().Be(0m);
        movements[^1].GetProperty("balance").GetDecimal().Should().Be(0m);
        await Rejected(await Pay(account, supplier, note, 12100m), "ya está pagada");
    }

    [Fact]
    public async Task A_difference_can_be_closed_without_a_note_with_reason_and_user()
    {
        var (account, supplier) = (await Account(), Guid.NewGuid());
        var invoice = await Purchase(supplier, 100m, "USD", 1000m);
        await Ok(await Pay(account, supplier, invoice, 108900m, rate: 900m, usd: 121m)); // bajó: corresponde NC
        var difference = (await Ledger(supplier)).Movements.Single(m => m.GetProperty("pending").ValueKind == JsonValueKind.Object).GetProperty("pending").GetProperty("imputationId").GetGuid();
        var url = $"/api/v1/finance/exchange-differences/payments/{difference}";

        await Rejected(await _client.PostAsJsonAsync($"{url}/close", new { reason = " " }), "por qué");
        await Ok(await _client.PostAsJsonAsync($"{url}/close", new { reason = "Precio pactado en pesos" }));
        var (summary, movements) = await Ledger(supplier);
        summary.GetProperty("pendingSupplierDifferencesArs").GetDecimal().Should().Be(0m);
        summary.GetProperty("payableBalance").GetDecimal().Should().Be(0m);
        movements.Should().Contain(m => m.GetProperty("description").GetString()!.Contains("Precio pactado en pesos (Finance IT)"));
        await Ok(await _client.PostAsync($"{url}/reopen", null));
        (await Ledger(supplier)).Summary.GetProperty("pendingSupplierDifferencesArs").GetDecimal().Should().Be(-12100m);
    }

    [Fact]
    public async Task Dollar_purchase_paid_in_dollars_is_settled_without_a_note()
    {
        var (account, supplier) = (await Account("USD"), Guid.NewGuid());
        var invoice = await Purchase(supplier, 100m, "USD", 1000m);
        await Rejected(await Pay(account, supplier, invoice, 121m, "USD"), "cotización");
        await Ok(await Pay(account, supplier, invoice, 121m, "USD", 1100m));
        var (summary, movements) = await Ledger(supplier);
        summary.GetProperty("payableBalance").GetDecimal().Should().Be(0m);
        summary.GetProperty("payableBalanceUsd").GetDecimal().Should().Be(0m);
        movements.Should().NotContain(m => m.GetProperty("pending").ValueKind == JsonValueKind.Object);
        await Rejected(await Pay(account, supplier, await Purchase(supplier, 100m), 121m, "USD", 1100m), "en pesos");
    }
}
