using System.Text.Json;
using System.Net.Http.Json;
using FluentAssertions;
using LealControl.Modules.Finance.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace LealControl.Modules.Finance.Tests;

public sealed class ImportConfirmAndVoidTests : IClassFixture<FinanceWebApplicationFactory>
{
    private readonly FinanceWebApplicationFactory _factory;

    public ImportConfirmAndVoidTests(FinanceWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Same_amount_text_and_voucher_on_another_day_is_another_movement()
    {
        var tenantId = FinanceWebApplicationFactory.DemoTenantId;
        var client = _factory.CreateAuthenticatedClient(tenantId);
        var accountId = Guid.NewGuid();
        await _factory.WithDbAsync(async db =>
        {
            db.Accounts.Add(new FinancialAccount { Id = accountId, TenantId = tenantId, Name = "Galicia fondos QA", Currency = "ARS", Type = FinancialAccountType.Bank, IsActive = true, CreatedAtUtc = DateTime.UtcNow });
            await db.SaveChangesAsync();
        });
        const string header = "\"Fecha\";\"Descripción\";\"Origen\";\"Débitos\";\"Créditos\";\"Grupo de Conceptos\";\"Concepto\";\"Número de Terminal\";\"Observaciones Cliente\";\"Número de Comprobante\";\"Leyendas Adicionales1\";\"Leyendas Adicionales2\";\"Leyendas Adicionales3\";\"Leyendas Adicionales4\";\"Tipo de Movimiento\";\"Saldo\"\n";
        static string Fund(string day, string operation, string balance) =>
            $"\"{day}/12/2026\";\"Suscripcion Fondo\";\"\";\"1500000,00\";\"0\";\"\";\"\";\"\";\"\";\"1\";\"FONDO CLASE A\";\"Nro Operacion: {operation}\";\"\";\"\";\"Imputado\";\"{balance}\"\n";
        async Task Import(string rows) => (await client.PostAsJsonAsync("/api/v1/finance/imports/bank/confirm", new { accountId, csvContent = header + rows, fileName = "Extracto_CC.csv" })).EnsureSuccessStatusCode();
        async Task<int[]> Days()
        {
            int[] days = [];
            await _factory.WithDbAsync(async db => days = [.. (await db.Movements.Where(m => m.AccountId == accountId).ToListAsync()).Select(m => m.OperationDateUtc.Day).Order()]);
            return days;
        }

        var (first, second) = (Fund("28", "100001", "3500000,00"), Fund("29", "100002", "2000000,00"));
        await Import(first);
        await Import(second); // El extracto del día siguiente, sin el renglón anterior.
        (await Days()).Should().Equal(28, 29);
        await Import(first + second);
        (await Days()).Should().Equal(28, 29);

        // El que se había corrido de fecha se recupera al volver a importar esos días.
        await _factory.WithDbAsync(async db =>
        {
            db.Movements.Remove(await db.Movements.SingleAsync(m => m.AccountId == accountId && m.OperationDateUtc.Day == 28));
            await db.SaveChangesAsync();
        });
        await Import(second + first);
        (await Days()).Should().Equal(28, 29);
    }

    [Fact]
    public async Task Import_confirm_dedups_by_file_hash_and_fingerprint()
    {
        var tenantId = FinanceWebApplicationFactory.DemoTenantId;
        var client = _factory.CreateAuthenticatedClient(tenantId);

        Guid accountId = default;
        await _factory.WithDbAsync(async db =>
        {
            accountId = Guid.NewGuid();
            db.Accounts.Add(new FinancialAccount
            {
                Id = accountId,
                TenantId = tenantId,
                Name = "Galicia QA",
                Currency = "ARS",
                Type = FinancialAccountType.Bank,
                OpeningBalance = 0m,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        });

        var csv = """
            Fecha;Descripción;Débitos;Créditos;Saldo;Número de comprobante
            10/03/2026;TRANSF IN;;1000,00;1000,00;REF-1
            """;

        var first = await client.PostAsJsonAsync("/api/v1/finance/imports/bank/confirm", new
        {
            accountId,
            csvContent = csv,
            fileName = "galicia.csv"
        });
        first.EnsureSuccessStatusCode();
        var firstBody = await first.Content.ReadFromJsonAsync<ImportConfirmResponse>();
        firstBody!.Imported.Should().Be(1);
        firstBody.Status.Should().Be("Balanced");

        var secondSameFile = await client.PostAsJsonAsync("/api/v1/finance/imports/bank/confirm", new
        {
            accountId,
            csvContent = csv,
            fileName = "galicia.csv"
        });
        ((int)secondSameFile.StatusCode).Should().Be(409);

        var csvAgainDifferentFileNameSameHash = csv; // same content → same hash
        _ = csvAgainDifferentFileNameSameHash;

        // Same movements already present → reimport of different content that matches fingerprint counts as duplicate/update
        var csvFingerprintDup = """
            Fecha;Descripción;Débitos;Créditos;Saldo;Número de comprobante
            10/03/2026;TRANSF IN;;1000,00;1000,00;REF-1
            11/03/2026;OTRA;;200,00;1200,00;REF-2
            """;
        // Different file hash so not blocked by hash unique index
        var third = await client.PostAsJsonAsync("/api/v1/finance/imports/bank/confirm", new
        {
            accountId,
            csvContent = csvFingerprintDup,
            fileName = "galicia-2.csv"
        });
        third.EnsureSuccessStatusCode();
        var thirdBody = await third.Content.ReadFromJsonAsync<ImportConfirmResponse>();
        thirdBody!.Imported.Should().Be(1);
        (thirdBody.Duplicates + thirdBody.Updated).Should().BeGreaterThanOrEqualTo(1);

        await _factory.WithDbAsync(async db =>
        {
            var count = await db.Movements.CountAsync(x => x.TenantId == tenantId && x.AccountId == accountId);
            count.Should().Be(2);
        });
    }

    [Fact]
    public async Task Statement_reset_deletes_imports_and_keeps_what_documents_point_to()
    {
        var tenantId = FinanceWebApplicationFactory.DemoTenantId;
        var client = _factory.CreateAuthenticatedClient(tenantId);
        var accountId = Guid.NewGuid();
        await _factory.WithDbAsync(async db =>
        {
            db.Accounts.Add(new FinancialAccount
            {
                Id = accountId, TenantId = tenantId, Name = "Banco a reiniciar", Currency = "ARS",
                Type = FinancialAccountType.Bank, OpeningBalance = 0m, IsActive = true, CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        });
        const string csv = "Fecha;Descripción;Débitos;Créditos;Saldo;Número de comprobante\n10/03/2026;COBRO CLIENTE;;1000,00;1000,00;R-1\n11/03/2026;IMP DEB;6,00;;994,00;\n";
        async Task<HttpResponseMessage> Import() => await client.PostAsJsonAsync("/api/v1/finance/imports/bank/confirm", new { accountId, csvContent = csv, fileName = "e.csv" });
        (await Import()).EnsureSuccessStatusCode();

        // El cobro quedó vinculado a un recibo: ese vínculo no se pierde.
        Guid collected = default;
        await _factory.WithDbAsync(async db => collected = (await db.Movements.SingleAsync(x => x.AccountId == accountId && x.Amount == 1000m)).Id);
        (await client.PostAsJsonAsync($"/api/v1/finance/movements/{collected}/reconcile", new { entityType = "CollectionReceipt", entityId = Guid.NewGuid() })).EnsureSuccessStatusCode();

        var preview = await client.GetFromJsonAsync<JsonElement>($"/api/v1/finance/accounts/{accountId}/reset-statement");
        preview.GetProperty("imported").GetInt32().Should().Be(2);
        preview.GetProperty("deleted").GetInt32().Should().Be(1);
        preview.GetProperty("keptAsPending").GetInt32().Should().Be(1);

        ((int)(await client.PostAsJsonAsync($"/api/v1/finance/accounts/{accountId}/reset-statement", new { confirmName = "otra" })).StatusCode).Should().Be(400);
        (await client.PostAsJsonAsync($"/api/v1/finance/accounts/{accountId}/reset-statement", new { confirmName = "banco a reiniciar", openingBalance = 250m })).EnsureSuccessStatusCode();

        await _factory.WithDbAsync(async db =>
        {
            var left = await db.Movements.SingleAsync(x => x.AccountId == accountId);
            left.Id.Should().Be(collected);
            left.Origin.Should().Be(FinancialMovementOrigin.System);
            left.ReconciliationStatus.Should().Be(FinancialReconciliationStatus.PendingBank);
            (await db.Accounts.SingleAsync(x => x.Id == accountId)).OpeningBalance.Should().Be(250m);
        });

        // El mismo archivo se puede volver a subir y el cobro se empareja solo.
        (await Import()).EnsureSuccessStatusCode();
        await _factory.WithDbAsync(async db =>
        {
            (await db.Movements.CountAsync(x => x.AccountId == accountId && x.Origin == FinancialMovementOrigin.Imported)).Should().Be(2);
            (await db.Movements.SingleAsync(x => x.Id == collected)).ReconciliationStatus.Should().Be(FinancialReconciliationStatus.MatchedToImport);
        });
    }

    [Fact]
    public async Task Void_receipt_releases_linked_movement_and_cheque()
    {
        var tenantId = FinanceWebApplicationFactory.DemoTenantId;
        var receiptId = Guid.NewGuid();
        var movementId = Guid.NewGuid();
        var chequeId = Guid.NewGuid();
        var accountId = Guid.NewGuid();

        await _factory.WithDbAsync(async db =>
        {
            db.Accounts.Add(new FinancialAccount
            {
                Id = accountId,
                TenantId = tenantId,
                Name = "Caja",
                Currency = "ARS",
                Type = FinancialAccountType.Cash,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            });
            db.CollectionReceipts.Add(new CollectionReceipt
            {
                Id = receiptId,
                TenantId = tenantId,
                AccountId = accountId,
                ReceiptNumber = "RC-1",
                Amount = 500m,
                ReceiptDateUtc = DateTime.UtcNow,
                Status = "Confirmed",
                CreatedAtUtc = DateTime.UtcNow
            });
            db.CollectionReceiptLines.Add(new CollectionReceiptLine
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                ReceiptId = receiptId,
                Method = "Transfer",
                Amount = 500m,
                BankMovementId = movementId,
                CreatedAtUtc = DateTime.UtcNow
            });
            db.Movements.Add(new FinancialMovement
            {
                Id = movementId,
                TenantId = tenantId,
                AccountId = accountId,
                Kind = FinancialMovementKind.Credit,
                Amount = 500m,
                ReconciliationStatus = FinancialReconciliationStatus.Reconciled,
                LinkedEntityType = "CollectionReceipt",
                LinkedEntityId = receiptId,
                OperationDateUtc = DateTime.UtcNow,
                Description = "Cobro",
                CreatedAtUtc = DateTime.UtcNow
            });
            db.ReceivedCheques.Add(new ReceivedCheque
            {
                Id = chequeId,
                TenantId = tenantId,
                CheckNumber = "123",
                Amount = 500m,
                Status = ReceivedChequeStatus.Available,
                CollectionReceiptId = receiptId,
                Direction = ChequeDirection.Received,
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        });

        await _factory.WithDbAsync(async db =>
        {
            var result = await FinanceVoid.VoidCollectionReceiptAsync(
                receiptId,
                new VoidFinanceDocumentRequest("Error de carga"),
                db,
                tenantId,
                CancellationToken.None);
            result.GetType().Name.Should().Contain("Ok");

            var receipt = await db.CollectionReceipts.SingleAsync(x => x.Id == receiptId);
            receipt.Status.Should().Be("Voided");
            receipt.VoidReason.Should().Be("Error de carga");

            var movement = await db.Movements.SingleAsync(x => x.Id == movementId);
            movement.ReconciliationStatus.Should().Be(FinancialReconciliationStatus.Available);
            movement.LinkedEntityId.Should().BeNull();

            var cheque = await db.ReceivedCheques.SingleAsync(x => x.Id == chequeId);
            cheque.CollectionReceiptId.Should().BeNull();
            cheque.Status.Should().Be(ReceivedChequeStatus.Available);
        });
    }

    private sealed record ImportConfirmResponse(int Imported, int Updated, int Duplicates, int Rejected, string Status);
}
