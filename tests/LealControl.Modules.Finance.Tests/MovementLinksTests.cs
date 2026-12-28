using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using LealControl.Modules.Finance.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace LealControl.Modules.Finance.Tests;

/// <summary>Cada movimiento del banco dice con qué está vinculado: el pago, sus facturas, lo que quedó a cuenta y el cheque.</summary>
public sealed class MovementLinksTests(FinanceWebApplicationFactory factory) : IClassFixture<FinanceWebApplicationFactory>
{
    private static readonly Guid Tenant = FinanceWebApplicationFactory.DemoTenantId;
    private readonly HttpClient _client = factory.CreateAuthenticatedClient();

    private static async Task<JsonElement> Ok(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(text);
        return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
    }

    private async Task<Guid> Bank()
    {
        var id = Guid.NewGuid();
        await factory.WithDbAsync(async db =>
        {
            db.Accounts.Add(new FinancialAccount { Id = id, TenantId = Tenant, Name = $"Banco {id:N}", Currency = "ARS", Type = FinancialAccountType.Bank, IsActive = true, CreatedAtUtc = DateTime.UtcNow });
            await db.SaveChangesAsync();
        });
        return id;
    }

    private async Task<Guid> Debit(Guid account, decimal amount)
    {
        var id = Guid.NewGuid();
        await factory.WithDbAsync(async db =>
        {
            db.Movements.Add(new FinancialMovement
            {
                Id = id, TenantId = Tenant, AccountId = account, Kind = FinancialMovementKind.Debit, Amount = amount, Currency = "ARS", OperationDateUtc = DateTime.UtcNow,
                Description = "TRANSF PROVEEDOR", Origin = FinancialMovementOrigin.Imported, CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        });
        return id;
    }

    private async Task<Guid> Concept(string code) =>
        (await Ok(await _client.GetAsync("/api/v1/finance/concepts"))).EnumerateArray().Single(c => c.GetProperty("code").GetString() == code).GetProperty("id").GetGuid();

    private async Task<Guid> Purchase(Guid supplier, long number, decimal total) => (await Ok(await _client.PostAsJsonAsync("/api/v1/purchases/invoices", new
    {
        supplierId = supplier, supplierName = "Proveedor de prueba", supplierDocument = "30709876542", supplierTaxCondition = "ResponsableInscripto",
        invoiceType = "A", pointOfSale = 7, invoiceNumber = number, issueDate = DateTime.UtcNow.ToString("yyyy-MM-dd"), dueDate = DateTime.UtcNow.ToString("yyyy-MM-dd"),
        currency = "ARS", exchangeRate = 1m, iibbPerception = 0m, ivaPerception = 0m, otherTaxes = 0m,
        items = new[] { new { code = "MAT", description = "Material", quantity = 1m, unitPrice = total, vatRate = 0m } }
    }))).GetProperty("id").GetGuid();

    private async Task<JsonElement> Row(Guid account, Guid movement) =>
        (await Ok(await _client.GetAsync($"/api/v1/finance/accounts/{account}/movements-detail"))).EnumerateArray().Single(m => m.GetProperty("id").GetGuid() == movement);

    [Fact]
    public async Task A_movement_closed_as_an_expense_can_become_the_payment_of_its_invoice_and_says_so()
    {
        var account = await Bank();
        var supplier = Guid.NewGuid();
        var invoice = await Purchase(supplier, 70001, 700m);
        var movement = await Debit(account, 1000m);

        // Confirmado como gasto: queda cerrado, sin vínculo, y la factura sigue impaga.
        await Ok(await _client.PostAsJsonAsync($"/api/v1/finance/movements/{movement}/classification", new { financialConceptId = await Concept("OTROS_GASTOS"), confirm = true }));
        var row = await Row(account, movement);
        row.GetProperty("links").GetArrayLength().Should().Be(0);
        row.GetProperty("reconciliationStatus").GetString().Should().Be("Excluded");

        // Era el pago de una factura: se cambia el concepto y vuelve a esperar su orden de pago.
        var payment = await Concept("PAGO_PROVEEDOR");
        await Ok(await _client.PostAsJsonAsync($"/api/v1/finance/movements/{movement}/classification", new { financialConceptId = payment, confirm = true }));
        (await Row(account, movement)).GetProperty("reconciliationStatus").GetString().Should().Be("Available");

        await Ok(await _client.PostAsJsonAsync("/api/v1/finance/payments", new
        {
            supplierId = supplier, supplierName = "Proveedor de prueba", paymentDateUtc = DateTime.UtcNow, currency = "ARS", amount = 1000m,
            lines = new[] { new { method = "BankTransfer", amount = 1000m, currency = "ARS", accountId = account, bankMovementId = movement, conceptId = payment } },
            imputations = new[] { new { purchaseInvoiceId = invoice, invoiceNumber = "0007-00070001", invoiceTotal = 700m, amountImputed = 700m } }
        }));

        var link = (await Row(account, movement)).GetProperty("links").EnumerateArray().Single();
        link.GetProperty("type").GetString().Should().Be("PaymentOrder");
        link.GetProperty("partyName").GetString().Should().Be("Proveedor de prueba");
        link.GetProperty("onAccount").GetDecimal().Should().Be(300m);
        var paid = link.GetProperty("invoices").EnumerateArray().Single();
        paid.GetProperty("id").GetGuid().Should().Be(invoice);
        paid.GetProperty("amount").GetDecimal().Should().Be(700m);
    }

    [Fact]
    public async Task One_bank_row_shows_every_document_it_groups_the_cheque_and_the_other_account()
    {
        var account = await Bank();
        var other = await Bank();
        var row = await Debit(account, 300m);
        var transfer = await Debit(account, 50m);
        await factory.WithDbAsync(async db =>
        {
            var orders = new[] { 100m, 200m }.Select((amount, i) => new PaymentOrder
            {
                Id = Guid.NewGuid(), TenantId = Tenant, SupplierName = $"Proveedor {i + 1}", OrderNumber = $"OP-TEST-{i + 1}", Amount = amount, PaymentDateUtc = DateTime.UtcNow, CreatedAtUtc = DateTime.UtcNow
            }).ToList();
            db.PaymentOrders.AddRange(orders);
            foreach (var o in orders)
                db.Movements.Add(new FinancialMovement
                {
                    Id = Guid.NewGuid(), TenantId = Tenant, AccountId = account, Kind = FinancialMovementKind.Debit, Amount = o.Amount, OperationDateUtc = DateTime.UtcNow, Description = o.OrderNumber,
                    LinkedEntityType = "PaymentOrder", LinkedEntityId = o.Id, ReconciliationStatus = FinancialReconciliationStatus.MatchedToImport, MatchedMovementId = row, CreatedAtUtc = DateTime.UtcNow
                });
            var bank = await db.Movements.SingleAsync(m => m.Id == row);
            (bank.LinkedEntityType, bank.LinkedEntityId, bank.ReconciliationStatus) = ("PaymentOrder", orders[0].Id, FinancialReconciliationStatus.Reconciled);
            db.ReceivedCheques.Add(new ReceivedCheque
            {
                Id = Guid.NewGuid(), TenantId = Tenant, CheckNumber = "555", Amount = 200m, Direction = ChequeDirection.Issued, Status = ReceivedChequeStatus.Debited,
                PaymentOrderId = orders[1].Id, BankMovementId = row, CreatedAtUtc = DateTime.UtcNow
            });
            var id = Guid.NewGuid();
            (await db.Movements.SingleAsync(m => m.Id == transfer)).TransferId = id;
            db.Movements.Add(new FinancialMovement
            {
                Id = Guid.NewGuid(), TenantId = Tenant, AccountId = other, Kind = FinancialMovementKind.Credit, Amount = 50m, OperationDateUtc = DateTime.UtcNow, Description = "Transferencia", TransferId = id, CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        });

        (await Row(account, row)).GetProperty("links").EnumerateArray().Select(l => $"{l.GetProperty("type").GetString()} {l.GetProperty("number").GetString()}")
            .Should().Equal("PaymentOrder OP-TEST-1", "PaymentOrder OP-TEST-2", "Cheque 555");
        var link = (await Row(account, transfer)).GetProperty("links").EnumerateArray().Single();
        link.GetProperty("type").GetString().Should().Be("Transfer");
        link.GetProperty("id").GetGuid().Should().Be(other);
    }
}
