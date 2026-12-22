using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using LealControl.Modules.Finance.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace LealControl.Modules.Finance.Tests;

public sealed class ChequeLifecycleTests : IClassFixture<FinanceWebApplicationFactory>
{
    private readonly FinanceWebApplicationFactory _factory;

    public ChequeLifecycleTests(FinanceWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Received_cheque_deposit_then_reject_creates_bank_movements()
    {
        var tenantId = FinanceWebApplicationFactory.DemoTenantId;
        var client = _factory.CreateAuthenticatedClient(tenantId);

        Guid bankAccountId = default;
        await _factory.WithDbAsync(async db =>
        {
            bankAccountId = Guid.NewGuid();
            db.Accounts.Add(new FinancialAccount
            {
                Id = bankAccountId,
                TenantId = tenantId,
                Name = "Banco Depositos",
                Currency = "ARS",
                Type = FinancialAccountType.Bank,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        });

        var createRes = await client.PostAsJsonAsync("/api/v1/finance/echeqs", new
        {
            checkNumber = "CH-9001",
            amount = 25000m,
            currency = "ARS",
            issuerName = "Cliente SA",
            issueDateUtc = DateTime.UtcNow.Date,
            dueDateUtc = DateTime.UtcNow.Date.AddDays(30),
            direction = "Received"
        });
        if (!createRes.IsSuccessStatusCode)
        {
            var body = await createRes.Content.ReadAsStringAsync();
            throw new HttpRequestException($"HTTP {(int)createRes.StatusCode}: {body}");
        }
        using var createDoc = JsonDocument.Parse(await createRes.Content.ReadAsStringAsync());
        var chequeId = createDoc.RootElement.GetProperty("id").GetGuid();

        // El recibo manda: sin recibo de cobranza no se deposita.
        var loose = await client.PostAsJsonAsync($"/api/v1/finance/echeqs/{chequeId}/deposit", new { bankAccountId, depositDateUtc = DateTime.UtcNow });
        loose.StatusCode.Should().Be(System.Net.HttpStatusCode.Conflict);
        (await loose.Content.ReadAsStringAsync()).Should().Contain("recibo de cobranza");
        await _factory.WithDbAsync(async db =>
        {
            (await db.ReceivedCheques.SingleAsync(x => x.Id == chequeId)).CollectionReceiptId = Guid.NewGuid();
            await db.SaveChangesAsync();
        });

        var depositRes = await client.PostAsJsonAsync($"/api/v1/finance/echeqs/{chequeId}/deposit", new
        {
            bankAccountId,
            depositDateUtc = DateTime.UtcNow
        });
        depositRes.EnsureSuccessStatusCode();

        await _factory.WithDbAsync(async db =>
        {
            var cheque = await db.ReceivedCheques.SingleAsync(x => x.Id == chequeId);
            cheque.Status.Should().Be(ReceivedChequeStatus.Deposited);
            cheque.BankAccountId.Should().Be(bankAccountId);
            cheque.BankMovementId.Should().NotBeNull();

            var credit = await db.Movements.SingleAsync(x => x.Id == cheque.BankMovementId);
            credit.Kind.Should().Be(FinancialMovementKind.Credit);
            credit.Amount.Should().Be(25000m);
        });

        var rejectRes = await client.PostAsJsonAsync($"/api/v1/finance/echeqs/{chequeId}/reject", new
        {
            rejectDateUtc = DateTime.UtcNow,
            note = "Sin fondos",
            fees = 150m
        });
        rejectRes.EnsureSuccessStatusCode();

        await _factory.WithDbAsync(async db =>
        {
            var cheque = await db.ReceivedCheques.SingleAsync(x => x.Id == chequeId);
            cheque.Status.Should().Be(ReceivedChequeStatus.Rejected);

            var debit = await db.Movements
                .Where(x => x.TenantId == tenantId && x.LinkedEntityId == chequeId && x.Kind == FinancialMovementKind.Debit)
                .SingleAsync();
            debit.Amount.Should().Be(25150m);
        });
    }

    [Fact]
    public async Task Issued_cheque_can_move_to_debited_via_link_movement()
    {
        var tenantId = FinanceWebApplicationFactory.DemoTenantId;
        var client = _factory.CreateAuthenticatedClient(tenantId);
        Guid bankAccountId = default;
        Guid movementId = default;
        Guid chequeId = default;

        await _factory.WithDbAsync(async db =>
        {
            bankAccountId = Guid.NewGuid();
            movementId = Guid.NewGuid();
            chequeId = Guid.NewGuid();
            db.Accounts.Add(new FinancialAccount
            {
                Id = bankAccountId,
                TenantId = tenantId,
                Name = "Banco Emitidos",
                Currency = "ARS",
                Type = FinancialAccountType.Bank,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            });
            db.ReceivedCheques.Add(new ReceivedCheque
            {
                Id = chequeId,
                TenantId = tenantId,
                CheckNumber = "EMI-1",
                Amount = 8000m,
                Direction = ChequeDirection.Issued,
                Status = ReceivedChequeStatus.Issued,
                CreatedAtUtc = DateTime.UtcNow
            });
            db.Movements.Add(new FinancialMovement
            {
                Id = movementId,
                TenantId = tenantId,
                AccountId = bankAccountId,
                Kind = FinancialMovementKind.Debit,
                Amount = 8000m,
                OperationDateUtc = DateTime.UtcNow,
                Description = "Debito cheque EMI-1",
                Origin = FinancialMovementOrigin.Imported,
                ExternalReference = "EMI-1",
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        });

        object Link() => new { accountId = bankAccountId, movementId };
        // La orden de pago manda: sin orden, el débito no se concilia con el cheque.
        var loose = await client.PostAsJsonAsync($"/api/v1/finance/echeqs/{chequeId}/link-movement", Link());
        loose.StatusCode.Should().Be(System.Net.HttpStatusCode.Conflict);
        (await loose.Content.ReadAsStringAsync()).Should().Contain("orden de pago");
        var orderId = Guid.NewGuid();
        await _factory.WithDbAsync(async db =>
        {
            db.PaymentOrders.Add(new PaymentOrder { Id = orderId, TenantId = tenantId, SupplierName = "Proveedor Emitidos SA", OrderNumber = $"OP-{orderId:N}"[..20], Amount = 8000m, Currency = "ARS", PaymentDateUtc = DateTime.UtcNow, Status = "Confirmed", CreatedAtUtc = DateTime.UtcNow });
            (await db.ReceivedCheques.SingleAsync(x => x.Id == chequeId)).PaymentOrderId = orderId;
            await db.SaveChangesAsync();
        });

        // La pantalla del banco lo ofrece con su orden, aunque el cheque no tenga un movimiento propio.
        var options = await client.GetFromJsonAsync<JsonElement>($"/api/v1/finance/reconciliation/pending-for/{movementId}?accountId={bankAccountId}");
        options.GetProperty("pending").GetArrayLength().Should().Be(0);
        var option = options.GetProperty("cheques").EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == chequeId);
        option.GetProperty("party").GetString().Should().Be("Proveedor Emitidos SA");
        option.GetProperty("blocked").ValueKind.Should().Be(JsonValueKind.Null);

        var linkRes = await client.PostAsJsonAsync($"/api/v1/finance/echeqs/{chequeId}/link-movement", Link());
        linkRes.EnsureSuccessStatusCode();

        await _factory.WithDbAsync(async db =>
        {
            var cheque = await db.ReceivedCheques.SingleAsync(x => x.Id == chequeId);
            cheque.Status.Should().Be(ReceivedChequeStatus.Debited);
            cheque.BankMovementId.Should().Be(movementId);
            // El movimiento queda conciliado con la orden que ya existía: no pide otra.
            var movement = await db.Movements.SingleAsync(x => x.Id == movementId);
            movement.ReconciliationStatus.Should().Be(FinancialReconciliationStatus.Reconciled);
            movement.LinkedEntityType.Should().Be("PaymentOrder");
            movement.LinkedEntityId.Should().Be(orderId);
        });
        // Un movimiento ya vinculado no se usa dos veces.
        (await client.PostAsJsonAsync($"/api/v1/finance/echeqs/{chequeId}/link-movement", Link())).StatusCode.Should().Be(System.Net.HttpStatusCode.Conflict);

        // Desvincular deshace solo el vínculo: la orden sigue, y se puede volver a vincular.
        (await client.PostAsync($"/api/v1/finance/echeqs/{chequeId}/unlink-movement", null)).EnsureSuccessStatusCode();
        await _factory.WithDbAsync(async db =>
        {
            var cheque = await db.ReceivedCheques.SingleAsync(x => x.Id == chequeId);
            cheque.Status.Should().Be(ReceivedChequeStatus.Issued);
            cheque.BankMovementId.Should().BeNull();
            cheque.PaymentOrderId.Should().Be(orderId);
            var movement = await db.Movements.SingleAsync(x => x.Id == movementId);
            movement.ReconciliationStatus.Should().Be(FinancialReconciliationStatus.Available);
            movement.LinkedEntityId.Should().BeNull();
            (await db.PaymentOrders.SingleAsync(x => x.Id == orderId)).Status.Should().Be("Confirmed");
        });
        (await client.PostAsync($"/api/v1/finance/echeqs/{chequeId}/unlink-movement", null)).StatusCode.Should().Be(System.Net.HttpStatusCode.Conflict);
        (await client.PostAsJsonAsync($"/api/v1/finance/echeqs/{chequeId}/link-movement", Link())).EnsureSuccessStatusCode();

        // Anular la orden libera las dos puntas: el cheque vuelve a emitido y el débito queda disponible.
        (await client.PostAsJsonAsync($"/api/v1/finance/payments/{orderId}/void", new { reason = "Error de carga" })).EnsureSuccessStatusCode();
        await _factory.WithDbAsync(async db =>
        {
            var cheque = await db.ReceivedCheques.SingleAsync(x => x.Id == chequeId);
            cheque.Status.Should().Be(ReceivedChequeStatus.Issued);
            cheque.BankMovementId.Should().BeNull();
            cheque.PaymentOrderId.Should().BeNull();
            (await db.Movements.SingleAsync(x => x.Id == movementId)).ReconciliationStatus.Should().Be(FinancialReconciliationStatus.Available);
        });
    }

    [Theory]
    [InlineData("Echeq 48 Hs. Nro. 345", null, "345")]
    [InlineData("Echeq 48 Hs. Nro. 999", null, null)] // nombra otro: no se adivina
    [InlineData("Pago de cheque por clearing", "00000346", "346")]
    [InlineData("Pago de cheque por clearing", "1", null)] // dos del mismo importe: se elige a mano
    [InlineData("Transferencia a terceros", "345", null)]
    public void Issued_cheque_is_recognized_in_the_bank_row(string description, string? reference, string? expected)
    {
        ReceivedCheque[] sameAmount = [new() { CheckNumber = "00000345" }, new() { CheckNumber = "346" }];
        FinanceReconciliationTray.IssuedChequeFor(new FinancialMovement { Description = description, ExternalReference = reference }, sameAmount)
            ?.CheckNumber.TrimStart('0').Should().Be(expected);
        if (expected is null) FinanceReconciliationTray.IssuedChequeFor(new FinancialMovement { Description = description, ExternalReference = reference }, sameAmount).Should().BeNull();
    }

    [Fact]
    public async Task Issued_cheque_gets_supplier_then_goes_into_a_single_payment_order()
    {
        var tenantId = FinanceWebApplicationFactory.DemoTenantId;
        var client = _factory.CreateAuthenticatedClient(tenantId);
        var supplierId = Guid.NewGuid();

        var created = await client.PostAsJsonAsync("/api/v1/finance/echeqs", new
        {
            checkNumber = "9438", amount = 179300m, currency = "ARS", issuerName = "Proveedor Cheques SA",
            issueDateUtc = DateTime.UtcNow.Date, dueDateUtc = DateTime.UtcNow.Date.AddDays(10), direction = "Issued"
        });
        created.EnsureSuccessStatusCode();
        var chequeId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var assigned = await client.PostAsJsonAsync($"/api/v1/finance/echeqs/{chequeId}/supplier", new { supplierId });
        assigned.EnsureSuccessStatusCode();
        (await assigned.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("supplierId").GetGuid().Should().Be(supplierId);

        object Order() => new
        {
            supplierId, supplierName = "Proveedor Cheques SA", paymentDateUtc = DateTime.UtcNow, currency = "ARS", amount = 179300m,
            lines = new object[] { new { method = "ChequeOwn", amount = 179300m, currency = "ARS", chequeId } }
        };
        var order = await client.PostAsJsonAsync("/api/v1/finance/payments", Order());
        order.StatusCode.Should().Be(System.Net.HttpStatusCode.Created, await order.Content.ReadAsStringAsync());
        var orderId = (await order.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        await _factory.WithDbAsync(async db =>
        {
            var cheque = await db.ReceivedCheques.SingleAsync(x => x.Id == chequeId);
            cheque.PaymentOrderId.Should().Be(orderId);
            cheque.SupplierId.Should().Be(supplierId);
        });

        // El mismo cheque no entra en otra orden, y el proveedor ya no se cambia desde la cartera.
        (await client.PostAsJsonAsync("/api/v1/finance/payments", Order())).StatusCode.Should().Be(System.Net.HttpStatusCode.BadRequest);
        (await client.PostAsJsonAsync($"/api/v1/finance/echeqs/{chequeId}/supplier", new { supplierId = Guid.NewGuid() })).StatusCode.Should().Be(System.Net.HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Third_party_cheque_is_endorsed_only_after_entering_through_a_receipt()
    {
        var tenantId = FinanceWebApplicationFactory.DemoTenantId;
        var client = _factory.CreateAuthenticatedClient(tenantId);
        var supplierId = Guid.NewGuid();
        var created = await client.PostAsJsonAsync("/api/v1/finance/echeqs", new
        {
            checkNumber = "5521", amount = 42000m, currency = "ARS", issuerName = "Cliente Endoso SA",
            issueDateUtc = DateTime.UtcNow.Date, dueDateUtc = DateTime.UtcNow.Date.AddDays(15), direction = "Received"
        });
        created.EnsureSuccessStatusCode();
        var chequeId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        object Order() => new
        {
            supplierId, supplierName = "Proveedor Endoso SA", paymentDateUtc = DateTime.UtcNow, currency = "ARS", amount = 42000m,
            lines = new object[] { new { method = "ChequeThirdParty", amount = 42000m, currency = "ARS", chequeId } }
        };
        var blocked = await client.PostAsJsonAsync("/api/v1/finance/payments", Order());
        blocked.StatusCode.Should().Be(System.Net.HttpStatusCode.BadRequest);
        (await blocked.Content.ReadAsStringAsync()).Should().Contain("recibo de cobranza");

        await _factory.WithDbAsync(async db =>
        {
            (await db.ReceivedCheques.SingleAsync(x => x.Id == chequeId)).CollectionReceiptId = Guid.NewGuid();
            await db.SaveChangesAsync();
        });
        var order = await client.PostAsJsonAsync("/api/v1/finance/payments", Order());
        order.StatusCode.Should().Be(System.Net.HttpStatusCode.Created, await order.Content.ReadAsStringAsync());
        await _factory.WithDbAsync(async db =>
            (await db.ReceivedCheques.SingleAsync(x => x.Id == chequeId)).Status.Should().Be(ReceivedChequeStatus.UsedForPayment));
    }
}
