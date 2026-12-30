using LealControl.BuildingBlocks.Security;
using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Finance.Infrastructure;

public sealed record CreateReceivedChequeRequest(string CheckNumber, decimal Amount, string Currency, DateTime? IssueDateUtc, DateTime? DueDateUtc, string? IssuerName, string? IssuerTaxId, string? BankName, string? Notes, ChequeDirection Direction = ChequeDirection.Received, Guid? SupplierId = null, Guid? CustomerId = null);
public sealed record ImportReceivedChequesRequest(string CsvContent);
public sealed record ImportIssuedChequesRequest(string CsvContent);
public sealed record LinkChequeMovementRequest(Guid AccountId, Guid MovementId);
public sealed record DepositChequeRequest(Guid BankAccountId, DateTime DepositDateUtc);
public sealed record RejectChequeRequest(DateTime RejectDateUtc, decimal? Fees, string? Note);
public sealed record CancelChequeRequest(string Reason);
public sealed record AssignChequeSupplierRequest(Guid? SupplierId);
public sealed record AssignChequeCustomerRequest(Guid? CustomerId);

/// <summary>
/// El recibo de cobranza y la orden de pago mandan en el circuito: un cheque recibido no se deposita ni se endosa si no
/// entró por un recibo, y uno propio no se concilia con el débito del banco si no salió en una orden de pago.
/// </summary>
public static class ChequeWorkflow
{
    public static string? MissingDocument(ReceivedCheque cheque) => cheque.Direction == ChequeDirection.Received
        ? cheque.CollectionReceiptId is null
            ? $"El cheque N° {cheque.CheckNumber} no está en ningún recibo de cobranza: primero cargalo en el recibo del cliente."
            : null
        : cheque.PaymentOrderId is null
            ? $"El cheque N° {cheque.CheckNumber} no está en ninguna orden de pago: primero hacé la orden de pago al proveedor."
            : null;

    /// <summary>Un cheque entra en un solo recibo, estando en cartera y por su importe.</summary>
    public static string? CannotCollect(ReceivedCheque? cheque, decimal amount, string currency)
    {
        if (cheque is null) return "El cheque elegido ya no existe.";
        var name = $"El cheque N° {cheque.CheckNumber}";
        if (cheque.Direction != ChequeDirection.Received) return $"{name} es propio: no se puede recibir en una cobranza.";
        if (cheque.CollectionReceiptId is not null) return $"{name} ya está en otro recibo.";
        if (cheque.Status != ReceivedChequeStatus.Available) return $"{name} no está en cartera.";
        return Mismatch(cheque, amount, currency);
    }

    public static string? CannotPayWith(ReceivedCheque? cheque, decimal amount)
    {
        if (cheque is null) return "El cheque elegido ya no existe.";
        if (cheque.Status is not ReceivedChequeStatus.Available and not ReceivedChequeStatus.Issued)
            return $"El cheque N° {cheque.CheckNumber} ya no está disponible para pagar.";
        return Mismatch(cheque, amount, cheque.Currency);
    }

    private static string? Mismatch(ReceivedCheque cheque, decimal amount, string currency) =>
        cheque.Currency != currency ? $"El cheque N° {cheque.CheckNumber} está en otra moneda."
        : Math.Abs(cheque.Amount - amount) > 0.01m
            ? $"El cheque N° {cheque.CheckNumber} es de {WithholdingCalculator.M(cheque.Amount)}: cargalo por ese importe."
            : null;

    /// <summary>El recibo no se anula mientras su cheque siga usado: primero se deshace el depósito o la entrega.</summary>
    public static string? BlocksVoid(ReceivedCheque cheque) => cheque.Status switch
    {
        ReceivedChequeStatus.Deposited or ReceivedChequeStatus.Presented =>
            $"El cheque N° {cheque.CheckNumber} está depositado: primero deshacé el depósito en Cheques.",
        ReceivedChequeStatus.Credited =>
            $"El cheque N° {cheque.CheckNumber} ya se acreditó en el banco: primero desvinculalo del movimiento en Cheques.",
        ReceivedChequeStatus.UsedForPayment =>
            $"El cheque N° {cheque.CheckNumber} se entregó a un proveedor: primero anulá esa orden de pago.",
        _ => null
    };

    /// <summary>Deshace un depósito que el banco todavía no acreditó: se borra el movimiento que generó y el cheque vuelve a cartera.</summary>
    public static async Task<string?> UndoDepositAsync(FinanceDbContext db, ReceivedCheque cheque, CancellationToken ct)
    {
        if (cheque.Status == ReceivedChequeStatus.Credited)
            return $"El cheque N° {cheque.CheckNumber} ya se acreditó: primero desvinculalo del movimiento del banco.";
        if (cheque.Status != ReceivedChequeStatus.Deposited) return $"El cheque N° {cheque.CheckNumber} no está depositado.";
        var deposits = await db.Movements.Where(x => x.TenantId == cheque.TenantId && x.LinkedEntityType == "ReceivedCheque"
            && x.LinkedEntityId == cheque.Id && x.Kind == FinancialMovementKind.Credit && x.Origin == FinancialMovementOrigin.System).ToListAsync(ct);
        if (deposits.Any(x => x.MatchedMovementId is not null || x.ReconciliationStatus == FinancialReconciliationStatus.MatchedToImport))
            return $"El depósito del cheque N° {cheque.CheckNumber} ya está conciliado con el banco: primero desvinculalo.";
        db.Movements.RemoveRange(deposits);
        (cheque.Status, cheque.BankMovementId, cheque.BankAccountId, cheque.DepositedAtUtc) = (ReceivedChequeStatus.Available, null, null, null);
        return null;
    }

    /// <summary>Emitidos sin debitar o recibidos en cartera: los que pueden ser un movimiento del banco.</summary>
    public static IQueryable<ReceivedCheque> AwaitingBank(FinanceDbContext db, Guid tenantId, ChequeDirection direction) =>
        db.ReceivedCheques.Where(x => x.TenantId == tenantId && x.Direction == direction && x.BankMovementId == null
            && x.Status == (direction == ChequeDirection.Issued ? ReceivedChequeStatus.Issued : ReceivedChequeStatus.Available));

    /// <summary>
    /// Cierra el circuito del cheque con su renglón del banco: el emitido pasa a Debitado y el recibido a Acreditado; el
    /// movimiento queda conciliado con la orden de pago (o el cheque recibido). Devuelve el motivo si no se puede.
    /// </summary>
    public static string? LinkToBank(ReceivedCheque cheque, FinancialMovement movement, Guid? conceptId)
    {
        var issued = movement.Kind == FinancialMovementKind.Debit;
        if (cheque.Direction != (issued ? ChequeDirection.Issued : ChequeDirection.Received) || cheque.BankMovementId is not null
            || cheque.Status != (issued ? ReceivedChequeStatus.Issued : ReceivedChequeStatus.Available)
            || cheque.Amount != movement.Amount || cheque.Currency != movement.Currency)
            return $"No se pudo vincular el cheque N° {cheque.CheckNumber} con el movimiento del {movement.OperationDateUtc:dd/MM}: ya no está pendiente o no coincide.";
        if (MissingDocument(cheque) is { } missing) return missing;

        cheque.BankAccountId = movement.AccountId;
        cheque.BankMovementId = movement.Id;
        cheque.Status = issued ? ReceivedChequeStatus.Debited : ReceivedChequeStatus.Credited;
        if (!issued) cheque.DepositedAtUtc = movement.OperationDateUtc;
        cheque.CreditedAtUtc = movement.OperationDateUtc;
        movement.ReconciliationStatus = FinancialReconciliationStatus.Reconciled;
        movement.LinkedEntityType = issued ? "PaymentOrder" : "ReceivedCheque";
        movement.LinkedEntityId = issued ? cheque.PaymentOrderId : cheque.Id;
        if (conceptId is not null) movement.ConceptId = conceptId;
        movement.ClassificationStatus = FinancialClassificationStatus.Confirmed;
        movement.ClassifiedAtUtc = DateTime.UtcNow;
        return null;
    }

    /// <summary>
    /// Deshace el vínculo con el banco. El emitido vuelve a Emitido (la orden de pago no se toca) y el recibido a cartera o, si se
    /// había depositado desde la cartera, a Depositado, junto con los demás cheques de ese mismo depósito.
    /// </summary>
    public static async Task<string?> UnlinkFromBankAsync(FinanceDbContext db, ReceivedCheque cheque, CancellationToken ct)
    {
        if (cheque.Status is not ReceivedChequeStatus.Debited and not ReceivedChequeStatus.Credited || cheque.BankMovementId is not { } movementId)
            return $"El cheque N° {cheque.CheckNumber} no está vinculado a un movimiento del banco.";
        var movement = await db.Movements.SingleOrDefaultAsync(x => x.Id == movementId && x.TenantId == cheque.TenantId, ct);
        var bankRowId = movement is { Origin: FinancialMovementOrigin.System } ? movement.MatchedMovementId : movement?.Id;
        var deposits = bankRowId is null ? [] : await db.Movements.Where(x => x.TenantId == cheque.TenantId && x.MatchedMovementId == bankRowId).ToListAsync(ct);
        if (deposits.Count > 0)
        {
            var depositIds = deposits.Select(x => x.Id).ToList();
            foreach (var deposit in deposits)
                (deposit.ReconciliationStatus, deposit.MatchedMovementId) = (FinancialReconciliationStatus.PendingBank, null);
            foreach (var other in await db.ReceivedCheques.Where(x => x.TenantId == cheque.TenantId && x.BankMovementId != null
                         && depositIds.Contains(x.BankMovementId.Value) && x.Status == ReceivedChequeStatus.Credited).ToListAsync(ct))
                (other.Status, other.CreditedAtUtc) = (ReceivedChequeStatus.Deposited, null);
        }
        else
        {
            var issued = cheque.Direction == ChequeDirection.Issued;
            cheque.Status = issued ? ReceivedChequeStatus.Issued : ReceivedChequeStatus.Available;
            (cheque.BankMovementId, cheque.CreditedAtUtc, cheque.DepositedAtUtc) = (null, null, null);
        }
        var bankRow = await db.Movements.SingleOrDefaultAsync(x => x.Id == bankRowId && x.TenantId == cheque.TenantId, ct);
        if (bankRow is not null)
            (bankRow.ReconciliationStatus, bankRow.LinkedEntityType, bankRow.LinkedEntityId) = (FinancialReconciliationStatus.Available, null, null);
        return null;
    }

    /// <summary>Conceptos con los que queda el movimiento: cheque emitido (débito) y cheque depositado (crédito).</summary>
    public static async Task<Dictionary<FinancialMovementKind, Guid>> ConceptsAsync(FinanceDbContext db, Guid tenantId, CancellationToken ct)
    {
        await FinanceConcepts.EnsureBaseConceptsAsync(db, tenantId, ct);
        return await db.FinancialConcepts.AsNoTracking().Where(x => x.TenantId == tenantId && (x.Code == "CHEQUE_EMITIDO" || x.Code == "CHEQUE_DEPOSITADO"))
            .ToDictionaryAsync(x => x.Code == "CHEQUE_EMITIDO" ? FinancialMovementKind.Debit : FinancialMovementKind.Credit, x => x.Id, ct);
    }
}

public static class FinanceEcheqs
{
    public static IEndpointRouteBuilder MapFinanceEcheqEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/finance/echeqs").WithTags("Finance eCheqs").RequirePolicyOnWrites("RequireFinance");
        group.MapGet("", async (FinanceDbContext db, LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
            Results.Ok(await db.ReceivedCheques.AsNoTracking().Where(x => x.TenantId == tenant.TenantId.Value).OrderByDescending(x => x.DueDateUtc).ThenByDescending(x => x.CreatedAtUtc).ToListAsync(ct)));
        // Con qué está vinculado cada cheque, para la cartera.
        group.MapGet("/links", async (FinanceDbContext db, LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
            Results.Ok(await FinanceMovementLinks.ForChequesAsync(db, tenant.TenantId.Value, ct)));
        group.MapPost("", async (CreateReceivedChequeRequest body, FinanceDbContext db, LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.CheckNumber) || body.Amount <= 0) return Results.BadRequest("Número e importe son obligatorios.");
            if (body.IssueDateUtc is null) return Results.BadRequest("La fecha de emisión es obligatoria.");
            if (body.DueDateUtc is null) return Results.BadRequest("La fecha de vencimiento (pago) es obligatoria.");
            if (body.DueDateUtc.Value.Date < body.IssueDateUtc.Value.Date)
                return Results.BadRequest("El vencimiento no puede ser anterior a la fecha de emisión.");
            var direction = body.Direction;
            var item = new ReceivedCheque
            {
                Id = Guid.NewGuid(),
                TenantId = tenant.TenantId.Value,
                CheckNumber = body.CheckNumber.Trim(),
                Amount = body.Amount,
                Currency = string.IsNullOrWhiteSpace(body.Currency) ? "ARS" : body.Currency.Trim().ToUpperInvariant(),
                IssueDateUtc = body.IssueDateUtc,
                DueDateUtc = body.DueDateUtc,
                IssuerName = body.IssuerName?.Trim(),
                IssuerTaxId = body.IssuerTaxId?.Trim(),
                BankName = body.BankName?.Trim(),
                Notes = body.Notes?.Trim(),
                Direction = direction,
                Status = direction == ChequeDirection.Issued ? ReceivedChequeStatus.Issued : ReceivedChequeStatus.Available,
                CreatedAtUtc = DateTime.UtcNow
            };
            if (direction == ChequeDirection.Issued) item.SupplierId = body.SupplierId ?? await SupplierByCuitAsync(db, item.TenantId, item.IssuerTaxId, ct);
            else item.CustomerId = body.CustomerId ?? await CustomerByCuitAsync(db, item.TenantId, item.IssuerTaxId, ct);
            db.ReceivedCheques.Add(item); await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/finance/echeqs/{item.Id}", item);
        });
        group.MapPost("/import", async (ImportReceivedChequesRequest body, FinanceDbContext db, LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
        {
            var lines = body.CsvContent.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries); if (lines.Length < 3) return Results.BadRequest("El archivo no contiene el formato de cheques recibidos.");
            var tenantId = tenant.TenantId.Value; var imported = 0; var duplicates = 0;
            foreach (var raw in lines.Skip(2))
            {
                var c = raw.Split(';'); if (c.Length < 9) continue; var number = c[0].Trim(); var amount = ParseMoney(c[6]); if (string.IsNullOrWhiteSpace(number) || amount <= 0) continue;
                var echeqId = c.Length > 9 ? c[9].Trim() : null; if (await db.ReceivedCheques.AnyAsync(x => x.TenantId == tenantId && x.Direction == ChequeDirection.Received && x.CheckNumber == number && x.Amount == amount && x.EcheqId == echeqId, ct)) { duplicates++; continue; }
                db.ReceivedCheques.Add(new ReceivedCheque { Id = Guid.NewGuid(), TenantId = tenantId, CheckNumber = number, EcheqId = echeqId, Cmc7 = c.Length > 10 ? c[10].Trim() : null, Amount = amount, Currency = "ARS", DueDateUtc = ParseDate(c[4]), IssueDateUtc = ParseDate(c[5]), Direction = ChequeDirection.Received, Status = ReceivedChequeStatus.Available, BankName = c[8].Trim(), ReceivedFrom = c.Length > 2 ? c[2].Trim() : null, IssuerTaxId = c.Length > 3 ? c[3].Trim() : null, IssuerName = c.Length > 16 ? c[16].Trim() : null, Notes = c.Length > 11 ? c[11].Trim() : null, CustomerId = await CustomerByCuitAsync(db, tenantId, c.Length > 3 ? c[3] : null, ct), CreatedAtUtc = DateTime.UtcNow }); imported++;
            }
            await db.SaveChangesAsync(ct); return Results.Ok(new { imported, duplicates });
        });
        group.MapPost("/import-issued", async (ImportIssuedChequesRequest body, FinanceDbContext db, LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
        {
            var lines = body.CsvContent.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries); if (lines.Length < 3) return Results.BadRequest("El archivo no contiene el formato de cheques emitidos.");
            var tenantId = tenant.TenantId.Value; var imported = 0; var duplicates = 0;
            foreach (var raw in lines.Skip(2))
            {
                var c = raw.Split(';'); if (c.Length < 13) continue; var number = c[0].Trim(); var amount = ParseMoney(c[6]); if (string.IsNullOrWhiteSpace(number) || amount <= 0) continue;
                var echeqId = c.Length > 10 ? c[10].Trim() : null;
                if (await db.ReceivedCheques.AnyAsync(x => x.TenantId == tenantId && x.Direction == ChequeDirection.Issued && x.CheckNumber == number && x.Amount == amount && x.EcheqId == echeqId, ct)) { duplicates++; continue; }
                var taxId = c.Length > 3 ? c[3].Trim() : null;
                db.ReceivedCheques.Add(new ReceivedCheque { Id = Guid.NewGuid(), TenantId = tenantId, CheckNumber = number, EcheqId = echeqId, Cmc7 = c.Length > 11 ? c[11].Trim() : null, Amount = amount, Currency = "ARS", DueDateUtc = ParseDate(c[4]), IssueDateUtc = ParseDate(c[5]), Direction = ChequeDirection.Issued, Status = ReceivedChequeStatus.Issued, BankName = c.Length > 9 ? c[9].Trim() : null, ReceivedFrom = c.Length > 1 ? c[1].Trim() : null, IssuerTaxId = taxId, IssuerName = c.Length > 17 ? c[17].Trim() : null, Notes = c.Length > 12 ? c[12].Trim() : null, SupplierId = await SupplierByCuitAsync(db, tenantId, taxId, ct), CreatedAtUtc = DateTime.UtcNow });
                imported++;
            }
            await db.SaveChangesAsync(ct); return Results.Ok(new { imported, duplicates });
        });
        // Cheque propio cargado o importado del banco: a qué proveedor se le entregó. Con el proveedor se genera la orden de pago.
        group.MapPost("/{id:guid}/supplier", async (Guid id, AssignChequeSupplierRequest body, FinanceDbContext db, LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
        {
            var cheque = await db.ReceivedCheques.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (cheque is null) return Results.NotFound("Cheque inexistente.");
            if (cheque.Direction != ChequeDirection.Issued) return Results.BadRequest("Solo aplica a cheques emitidos.");
            if (cheque.PaymentOrderId.HasValue) return Results.Conflict("El cheque ya está en una orden de pago: el proveedor es el de la orden.");
            cheque.SupplierId = body.SupplierId;
            await db.SaveChangesAsync(ct);
            return Results.Ok(cheque);
        });
        // Cheque recibido: qué cliente lo entregó. Si vino en un recibo de cobranza, el cliente es el del recibo.
        group.MapPost("/{id:guid}/customer", async (Guid id, AssignChequeCustomerRequest body, FinanceDbContext db, LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
        {
            var cheque = await db.ReceivedCheques.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (cheque is null) return Results.NotFound("Cheque inexistente.");
            if (cheque.Direction != ChequeDirection.Received) return Results.BadRequest("Solo aplica a cheques recibidos.");
            if (cheque.CollectionReceiptId.HasValue) return Results.Conflict("El cheque vino en un recibo de cobranza: el cliente es el del recibo.");
            cheque.CustomerId = body.CustomerId;
            await db.SaveChangesAsync(ct);
            return Results.Ok(cheque);
        });
        group.MapPost("/{id:guid}/link-movement", async (Guid id, LinkChequeMovementRequest body, FinanceDbContext db, LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var cheque = await db.ReceivedCheques.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (cheque is null) return Results.NotFound("Cheque inexistente.");
            var movement = (await FinanceAutoMatch.FreeImportedAsync(db, tenantId, body.AccountId, ct)).FirstOrDefault(x => x.Id == body.MovementId);
            if (movement is null) return Results.Conflict("El movimiento del banco no existe o ya está vinculado a un documento.");
            var concepts = await ChequeWorkflow.ConceptsAsync(db, tenantId, ct);
            if (ChequeWorkflow.LinkToBank(cheque, movement, concepts.TryGetValue(movement.Kind, out var concept) ? concept : null) is { } error) return Results.Conflict(error);
            await db.SaveChangesAsync(ct);
            return Results.Ok(cheque);
        });
        group.MapPost("/{id:guid}/unlink-movement", async (Guid id, FinanceDbContext db, LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
        {
            var cheque = await db.ReceivedCheques.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (cheque is null) return Results.NotFound("Cheque inexistente.");
            if (await ChequeWorkflow.UnlinkFromBankAsync(db, cheque, ct) is { } error) return Results.Conflict(error);
            await db.SaveChangesAsync(ct);
            return Results.Ok(cheque);
        });
        group.MapPost("/{id:guid}/deposit", async (Guid id, DepositChequeRequest body, FinanceDbContext db, LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            await using var turn = await FinanceLock.AcquireAsync(db, tenantId, ct);
            var cheque = await db.ReceivedCheques.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (cheque is null) return Results.NotFound("Cheque inexistente.");
            if (cheque.Direction != ChequeDirection.Received) return Results.BadRequest("Solo aplica a cheques recibidos.");
            if (cheque.Status is ReceivedChequeStatus.Deposited && cheque.BankMovementId is not null)
                return Results.Conflict($"El cheque N° {cheque.CheckNumber} ya está depositado.");
            if (cheque.Status is not ReceivedChequeStatus.Available and not ReceivedChequeStatus.Deposited)
                return Results.Conflict("El cheque no está en cartera para depositar.");
            if (ChequeWorkflow.MissingDocument(cheque) is { } missing) return Results.Conflict(missing);

            var account = await db.Accounts.SingleOrDefaultAsync(x => x.Id == body.BankAccountId && x.TenantId == tenantId && x.IsActive, ct);
            if (account is null) return Results.NotFound("Cuenta bancaria inexistente.");
            await FinanceConcepts.EnsureBaseConceptsAsync(db, tenantId, ct);
            var conceptId = await db.FinancialConcepts.Where(x => x.TenantId == tenantId && x.Code == "CHEQUE_DEPOSITADO").Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);

            var movement = new FinancialMovement
            {
                Id = Guid.NewGuid(), TenantId = tenantId, AccountId = body.BankAccountId,
                Kind = FinancialMovementKind.Credit, Amount = cheque.Amount, Currency = cheque.Currency,
                OperationDateUtc = body.DepositDateUtc,
                // Sin referencia: el extracto trae el número de la boleta de depósito, no el del cheque,
                // y una referencia distinta impedía emparejar el crédito al importar.
                Description = $"Depósito cheque N° {cheque.CheckNumber}",
                ConceptId = conceptId,
                LinkedEntityType = "ReceivedCheque", LinkedEntityId = cheque.Id,
                CreatedAtUtc = DateTime.UtcNow
            };
            FinanceSystemMovementHelper.ApplySystemDefaults(movement, account);
            db.Movements.Add(movement);
            cheque.Status = ReceivedChequeStatus.Deposited;
            cheque.BankAccountId = body.BankAccountId;
            cheque.BankMovementId = movement.Id;
            cheque.DepositedAtUtc = body.DepositDateUtc;
            await db.SaveChangesAsync(ct);
            // Si el extracto con la acreditación ya estaba importado, se une ahora (queda un solo movimiento conciliado).
            await FinanceAutoMatch.TryMatchAccountsAsync(db, tenantId, [body.BankAccountId], ct);
            return Results.Ok(cheque);
        });
        group.MapPost("/{id:guid}/undo-deposit", async (Guid id, FinanceDbContext db, LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            await using var turn = await FinanceLock.AcquireAsync(db, tenantId, ct);
            var cheque = await db.ReceivedCheques.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (cheque is null) return Results.NotFound("Cheque inexistente.");
            if (await ChequeWorkflow.UndoDepositAsync(db, cheque, ct) is { } error) return Results.Conflict(error);
            await db.SaveChangesAsync(ct);
            return Results.Ok(cheque);
        });
        group.MapPost("/{id:guid}/reject", async (Guid id, RejectChequeRequest body, FinanceDbContext db, LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var cheque = await db.ReceivedCheques.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (cheque is null) return Results.NotFound("Cheque inexistente.");
            if (cheque.Direction != ChequeDirection.Received) return Results.BadRequest("Solo aplica a cheques recibidos.");

            cheque.Status = ReceivedChequeStatus.Rejected;
            cheque.Notes = string.IsNullOrWhiteSpace(body.Note) ? $"Rechazado {body.RejectDateUtc:dd/MM/yyyy}" : body.Note.Trim();

            if (cheque.CollectionReceiptId.HasValue)
            {
                var imputations = await db.CollectionReceiptImputations
                    .Where(x => x.ReceiptId == cheque.CollectionReceiptId && x.TenantId == tenantId && x.Status == "Active")
                    .ToListAsync(ct);
                foreach (var imp in imputations) imp.Status = "Reversed";
            }

            if (cheque.BankAccountId.HasValue)
            {
                var account = await db.Accounts.SingleOrDefaultAsync(x => x.Id == cheque.BankAccountId && x.TenantId == tenantId, ct);
                if (account is not null)
                {
                    var total = cheque.Amount + (body.Fees ?? 0);
                    var movement = new FinancialMovement
                    {
                        Id = Guid.NewGuid(), TenantId = tenantId, AccountId = cheque.BankAccountId.Value,
                        Kind = FinancialMovementKind.Debit, Amount = total, Currency = cheque.Currency,
                        OperationDateUtc = body.RejectDateUtc,
                        Description = $"Cheque rechazado N° {cheque.CheckNumber}",
                        ExternalReference = cheque.CheckNumber,
                        LinkedEntityType = "ReceivedCheque", LinkedEntityId = cheque.Id,
                        CreatedAtUtc = DateTime.UtcNow
                    };
                    FinanceSystemMovementHelper.ApplySystemDefaults(movement, account);
                    db.Movements.Add(movement);
                }
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok(cheque);
        });
        group.MapPost("/{id:guid}/cancel", async (Guid id, CancelChequeRequest body, FinanceDbContext db, LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Reason)) return Results.BadRequest("Indicá el motivo de anulación.");
            var cheque = await db.ReceivedCheques.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (cheque is null) return Results.NotFound("Cheque inexistente.");
            if (cheque.Status is ReceivedChequeStatus.UsedForPayment or ReceivedChequeStatus.Credited or ReceivedChequeStatus.Debited)
                return Results.Conflict("No se puede anular un cheque ya aplicado o acreditado.");
            cheque.Status = ReceivedChequeStatus.Cancelled;
            cheque.Notes = body.Reason.Trim();
            await db.SaveChangesAsync(ct);
            return Results.Ok(cheque);
        });
        group.MapPost("/normalize-imported", async (FinanceDbContext db, LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
        {
            var rows = await db.ReceivedCheques.Where(x => x.TenantId == tenant.TenantId.Value && x.EcheqId != null && x.Direction == ChequeDirection.Received).ToListAsync(ct);
            foreach (var cheque in rows)
            {
                cheque.Direction = ChequeDirection.Received; cheque.Status = ReceivedChequeStatus.Available;
                cheque.BankAccountId = null; cheque.BankMovementId = null; cheque.DepositedAtUtc = null; cheque.CreditedAtUtc = null; cheque.CollectionReceiptId = null;
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { normalized = rows.Count });
        });
        return endpoints;
    }
    private static decimal ParseMoney(string value) { var n = value.Trim().Replace("$", "").Replace(".", "").Replace(",", "."); return decimal.TryParse(n, NumberStyles.Any, CultureInfo.InvariantCulture, out var amount) ? amount : 0; }
    private static DateTime? ParseDate(string value) => DateTime.TryParseExact(value.Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? date.ToUniversalTime() : null;

    /// <summary>Proveedor con ese CUIT, si hay uno solo (el CUIT del beneficiario viene en el archivo del banco).</summary>
    private static async Task<Guid?> CustomerByCuitAsync(FinanceDbContext db, Guid tenantId, string? taxId, CancellationToken ct)
    {
        var cuit = new string((taxId ?? "").Where(char.IsDigit).ToArray());
        if (cuit.Length != 11) return null;
        return (await FinanceCounterpartyLookup.TryResolveUniqueAsync(db, tenantId, cuit, FinancialMovementKind.Credit, ct))?.Id;
    }

    /// <summary>
    /// El depósito de un cheque recibido queda como movimiento del sistema pendiente de banco; cuando se concilia con
    /// el crédito del extracto (al importar o desde la bandeja), el cheque pasa a acreditado.
    /// </summary>
    internal static async Task CreditMatchedDepositsAsync(FinanceDbContext db, Guid tenantId, CancellationToken ct)
    {
        var deposits = db.ChangeTracker.Entries<FinancialMovement>()
            .Select(e => e.Entity)
            .Where(m => m.Origin == FinancialMovementOrigin.System && m.LinkedEntityType == "ReceivedCheque"
                && m.LinkedEntityId.HasValue && m.ReconciliationStatus == FinancialReconciliationStatus.MatchedToImport && m.Kind == FinancialMovementKind.Credit)
            .ToList();
        if (deposits.Count == 0) return;
        var ids = deposits.Select(m => m.LinkedEntityId!.Value).ToList();
        var cheques = await db.ReceivedCheques.Where(x => x.TenantId == tenantId && ids.Contains(x.Id) && x.Status == ReceivedChequeStatus.Deposited).ToListAsync(ct);
        foreach (var cheque in cheques)
        {
            var deposit = deposits.First(m => m.LinkedEntityId == cheque.Id);
            var credit = db.ChangeTracker.Entries<FinancialMovement>().Select(e => e.Entity).FirstOrDefault(m => m.Id == deposit.MatchedMovementId);
            cheque.Status = ReceivedChequeStatus.Credited;
            cheque.CreditedAtUtc = credit?.OperationDateUtc ?? deposit.OperationDateUtc;
        }
    }

    private static async Task<Guid?> SupplierByCuitAsync(FinanceDbContext db, Guid tenantId, string? taxId, CancellationToken ct)
    {
        var cuit = new string((taxId ?? "").Where(char.IsDigit).ToArray());
        if (cuit.Length != 11) return null;
        return (await FinanceCounterpartyLookup.TryResolveUniqueAsync(db, tenantId, cuit, FinancialMovementKind.Debit, ct))?.Id;
    }
}
