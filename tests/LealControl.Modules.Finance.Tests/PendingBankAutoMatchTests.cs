using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using LealControl.Modules.Finance.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace LealControl.Modules.Finance.Tests;

/// <summary>
/// Movimientos "Pendiente banco" registrados después de importar el extracto: se unen con su renglón ya importado
/// (aunque se haya clasificado a mano) y queda uno solo conciliado; lo dudoso se une a mano.
/// </summary>
public sealed class PendingBankAutoMatchTests : IClassFixture<FinanceWebApplicationFactory>
{
    private readonly FinanceWebApplicationFactory _factory;
    private readonly Guid _tenantId = FinanceWebApplicationFactory.DemoTenantId;

    public PendingBankAutoMatchTests(FinanceWebApplicationFactory factory) => _factory = factory;

    private async Task<Guid> BankAsync(string name)
    {
        var id = Guid.NewGuid();
        await _factory.WithDbAsync(async db =>
        {
            db.Accounts.Add(new FinancialAccount { Id = id, TenantId = _tenantId, Name = name, Currency = "ARS", Type = FinancialAccountType.Bank, IsActive = true, CreatedAtUtc = DateTime.UtcNow });
            await db.SaveChangesAsync();
        });
        return id;
    }

    /// <summary>Un renglón del extracto ya importado; <paramref name="classified"/>: clasificado a mano con un concepto ("Cerrado").</summary>
    private async Task<Guid> ImportedAsync(Guid accountId, DateTime date, decimal amount, string description, string? reference, bool classified = false)
    {
        var id = Guid.NewGuid();
        await _factory.WithDbAsync(async db =>
        {
            db.Movements.Add(new FinancialMovement
            {
                Id = id, TenantId = _tenantId, AccountId = accountId, Kind = FinancialMovementKind.Credit, Amount = amount, Currency = "ARS",
                OperationDateUtc = date, Description = description, ExternalReference = reference, Origin = FinancialMovementOrigin.Imported,
                // Confirmar un concepto "solo movimiento" (Depósito de cheque en banco) deja el renglón Excluido.
                ReconciliationStatus = classified ? FinancialReconciliationStatus.Excluded : FinancialReconciliationStatus.Available,
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        });
        return id;
    }

    private async Task<Guid> DepositChequeAsync(HttpClient client, Guid accountId, string number, decimal amount, DateTime depositDate)
    {
        var created = await client.PostAsJsonAsync("/api/v1/finance/echeqs", new
        {
            checkNumber = number, amount, currency = "ARS", issuerName = "Cliente de prueba SA",
            issueDateUtc = depositDate.AddDays(-10), dueDateUtc = depositDate.AddDays(20), direction = "Received"
        });
        created.EnsureSuccessStatusCode();
        var chequeId = JsonDocument.Parse(await created.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
        await _factory.WithDbAsync(async db =>
        {
            (await db.ReceivedCheques.SingleAsync(x => x.Id == chequeId)).CollectionReceiptId = Guid.NewGuid();
            await db.SaveChangesAsync();
        });
        (await client.PostAsJsonAsync($"/api/v1/finance/echeqs/{chequeId}/deposit", new { bankAccountId = accountId, depositDateUtc = depositDate }))
            .EnsureSuccessStatusCode();
        return chequeId;
    }

    [Fact]
    public async Task Cheque_deposited_after_importing_the_statement_joins_the_classified_row()
    {
        var client = _factory.CreateAuthenticatedClient(_tenantId);
        var account = await BankAsync("Banco extracto primero");
        var day = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
        var row = await ImportedAsync(account, day, 2819388.55m, "G.de Echeq Q71018017 Bol78971365", "71018017", classified: true);

        var chequeId = await DepositChequeAsync(client, account, "71018017", 2819388.55m, day);

        await _factory.WithDbAsync(async db =>
        {
            var system = await db.Movements.SingleAsync(x => x.AccountId == account && x.Origin == FinancialMovementOrigin.System);
            system.ReconciliationStatus.Should().Be(FinancialReconciliationStatus.MatchedToImport);
            system.MatchedMovementId.Should().Be(row);
            var bank = await db.Movements.SingleAsync(x => x.Id == row);
            bank.ReconciliationStatus.Should().Be(FinancialReconciliationStatus.Reconciled);
            bank.LinkedEntityType.Should().Be("ReceivedCheque");
            bank.LinkedEntityId.Should().Be(chequeId);
            (await db.ReceivedCheques.SingleAsync(x => x.Id == chequeId)).Status.Should().Be(ReceivedChequeStatus.Credited);
            // Un solo movimiento suma al saldo.
            (await db.Movements.Where(x => x.AccountId == account).ToListAsync()).Count(FinanceImport.CountsTowardBankBalance).Should().Be(1);
        });
        // Y en la pantalla se ve una sola línea: la del banco, conciliada.
        var rows = await client.GetFromJsonAsync<JsonElement>($"/api/v1/finance/accounts/{account}/movements-detail");
        rows.GetArrayLength().Should().Be(1);
        rows[0].GetProperty("id").GetGuid().Should().Be(row);

        // Desvincular: el depósito vuelve a esperar al banco, el cheque a Depositado y el renglón queda libre.
        (await client.PostAsync($"/api/v1/finance/echeqs/{chequeId}/unlink-movement", null)).EnsureSuccessStatusCode();
        await _factory.WithDbAsync(async db =>
        {
            var cheque = await db.ReceivedCheques.SingleAsync(x => x.Id == chequeId);
            cheque.Status.Should().Be(ReceivedChequeStatus.Deposited);
            var system = await db.Movements.SingleAsync(x => x.AccountId == account && x.Origin == FinancialMovementOrigin.System);
            cheque.BankMovementId.Should().Be(system.Id);
            system.ReconciliationStatus.Should().Be(FinancialReconciliationStatus.PendingBank);
            system.MatchedMovementId.Should().BeNull();
            (await db.Movements.SingleAsync(x => x.Id == row)).LinkedEntityId.Should().BeNull();
        });
    }

    [Fact]
    public async Task Deferred_cheque_credited_weeks_later_joins_only_by_its_number()
    {
        var client = _factory.CreateAuthenticatedClient(_tenantId);
        var account = await BankAsync("Banco diferidos");
        var deposit = new DateTime(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc);
        // Acreditado 20 días después: otro renglón del mismo importe sin el número no se toma.
        var other = await ImportedAsync(account, deposit.AddDays(20), 150000m, "Transferencia recibida", "998877");
        var credited = await ImportedAsync(account, deposit.AddDays(20), 150000m, "Acred. Echeq Nro 55443322", null);

        await DepositChequeAsync(client, account, "55443322", 150000m, deposit);

        await _factory.WithDbAsync(async db =>
        {
            var system = await db.Movements.SingleAsync(x => x.AccountId == account && x.Origin == FinancialMovementOrigin.System);
            system.MatchedMovementId.Should().Be(credited);
            (await db.Movements.SingleAsync(x => x.Id == other)).LinkedEntityId.Should().BeNull();
        });
    }

    [Fact]
    public async Task Two_equal_rows_are_not_guessed_and_can_be_joined_by_hand()
    {
        var client = _factory.CreateAuthenticatedClient(_tenantId);
        var account = await BankAsync("Banco ambiguo");
        var day = new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);
        var first = await ImportedAsync(account, day, 50000m, "Transferencia recibida", "111");
        await ImportedAsync(account, day, 50000m, "Transferencia recibida", "222");

        (await client.PostAsJsonAsync("/api/v1/finance/movements", new CreateMovementRequest(
            account, FinancialMovementKind.Credit, 50000m, "ARS", day, "Cobro a cliente (RC-0001-00000099)", "RC-0001-00000099"))).EnsureSuccessStatusCode();

        // Dos renglones iguales: no adivina.
        (await client.GetFromJsonAsync<JsonElement>($"/api/v1/finance/reconciliation/pending-matches?accountId={account}")).GetArrayLength().Should().Be(0);

        // A mano: elige el pendiente y lo une con el primer renglón.
        var options = await client.GetFromJsonAsync<JsonElement>($"/api/v1/finance/reconciliation/pending-for/{first}?accountId={account}");
        var pendingId = options.GetProperty("pending")[0].GetProperty("id").GetGuid();
        (await client.PostAsJsonAsync("/api/v1/finance/reconciliation/link-pending", new LinkPendingRequest(account, first, [pendingId]))).EnsureSuccessStatusCode();

        await _factory.WithDbAsync(async db =>
        {
            (await db.Movements.SingleAsync(x => x.Id == pendingId)).MatchedMovementId.Should().Be(first);
            (await db.Movements.SingleAsync(x => x.Id == first)).ReconciliationStatus.Should().Be(FinancialReconciliationStatus.Reconciled);
        });
        // El mismo renglón no se puede volver a usar.
        (await client.PostAsJsonAsync("/api/v1/finance/reconciliation/link-pending", new LinkPendingRequest(account, first, [pendingId])))
            .StatusCode.Should().Be(System.Net.HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Receipt_reference_does_not_block_and_button_joins_what_was_left_pending()
    {
        var client = _factory.CreateAuthenticatedClient(_tenantId);
        var account = await BankAsync("Banco cobros");
        var day = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        // Pendiente viejo con número de recibo; el banco trae su propio comprobante.
        Guid pendingId = Guid.NewGuid();
        await _factory.WithDbAsync(async db =>
        {
            db.Movements.Add(new FinancialMovement
            {
                Id = pendingId, TenantId = _tenantId, AccountId = account, Kind = FinancialMovementKind.Credit, Amount = 113667.40m, Currency = "ARS",
                OperationDateUtc = day, Description = "Cobro a cliente (RC-0001-00000005)", ExternalReference = "RC-0001-00000005",
                Origin = FinancialMovementOrigin.System, ReconciliationStatus = FinancialReconciliationStatus.PendingBank, CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        });
        var row = await ImportedAsync(account, day.AddDays(1), 113667.40m, "Transferencia de terceros", "4471235");

        var preview = await client.GetFromJsonAsync<JsonElement>($"/api/v1/finance/reconciliation/pending-matches?accountId={account}");
        preview.GetArrayLength().Should().Be(1);
        var applied = await (await client.PostAsync($"/api/v1/finance/reconciliation/pending-matches?accountId={account}", null)).Content.ReadFromJsonAsync<JsonElement>();
        applied.GetProperty("joined").GetInt32().Should().Be(1);

        await _factory.WithDbAsync(async db => (await db.Movements.SingleAsync(x => x.Id == pendingId)).MatchedMovementId.Should().Be(row));
        FinanceImport.FindSystemCandidates([new FinancialMovement { Id = Guid.NewGuid(), Kind = FinancialMovementKind.Credit, Amount = 10m, OperationDateUtc = day, ExternalReference = "RC-1" }],
            FinancialMovementKind.Credit, 10m, day, "BANCO-9", []).Should().ContainSingle();
    }
}

/// <summary>Los cargos del banco se reconocen por el texto aunque el renglón traiga un CUIT (no son pagos a proveedor).</summary>
public sealed class BankChargeBeforeCuitTests : IClassFixture<FinanceWebApplicationFactory>
{
    private readonly FinanceWebApplicationFactory _factory;
    public BankChargeBeforeCuitTests(FinanceWebApplicationFactory factory) => _factory = factory;

    [Theory]
    [InlineData("Com. Deposito De Cheque 71018017", "COMISION")]
    [InlineData("Percep. Iva", "IMPUESTO_RETENCION")]
    [InlineData("Iva", "IMPUESTO_RETENCION")]
    public async Task Bank_charge_with_a_cuit_is_suggested_by_its_text(string description, string expected)
    {
        var tenantId = FinanceWebApplicationFactory.DemoTenantId;
        await _factory.WithDbAsync(async db =>
        {
            await FinanceConcepts.EnsureBaseConceptsAsync(db, tenantId, default);
            var movement = new FinancialMovement
            {
                Id = Guid.NewGuid(), TenantId = tenantId, AccountId = Guid.NewGuid(), Kind = FinancialMovementKind.Debit, Amount = 100m, Currency = "ARS",
                OperationDateUtc = DateTime.UtcNow, Description = description, CounterpartyTaxId = "30712345671", Origin = FinancialMovementOrigin.Imported
            };
            await FinanceConcepts.ApplySuggestionAsync(db, tenantId, movement, default);
            var code = await db.FinancialConcepts.Where(x => x.Id == movement.ConceptId).Select(x => x.Code).SingleAsync();
            code.Should().Be(expected);
            movement.ClassificationStatus.Should().Be(FinancialClassificationStatus.Suggested);
        });
    }
}
