using System.Text.RegularExpressions;
using LealControl.BuildingBlocks.Security;
using LealControl.BuildingBlocks.Tenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Finance.Infrastructure;

/// <summary>Un renglón del extracto unido con uno o más movimientos del sistema que estaban "Pendiente banco".</summary>
public sealed record AutoMatchPair(
    Guid ImportedId, DateTime ImportedDateUtc, string ImportedDescription, decimal Amount,
    IReadOnlyList<Guid> SystemIds, string SystemDescription);

public sealed record LinkPendingRequest(Guid AccountId, Guid ImportedId, IReadOnlyList<Guid> SystemIds);

/// <summary>
/// Une los movimientos del sistema "Pendiente banco" (depósitos de cheques, cobros, pagos) con su renglón del extracto
/// cuando el renglón ya estaba importado: por ejemplo, el extracto se importó (y hasta se clasificó a mano) antes de
/// registrar el depósito. Queda un solo movimiento conciliado, con el concepto y el vínculo del documento.
/// Solo une con certeza: el número de cheque presente en el renglón del banco, o un único candidato de cada lado
/// (mismo tipo, importe exacto y fecha cercana). Lo dudoso queda para "Vincular con un pendiente".
/// </summary>
public static partial class FinanceAutoMatch
{
    /// <summary>Un cheque depositado se acredita a las 48-72 h o, si es de pago diferido, en su fecha de pago.</summary>
    private static readonly TimeSpan ChequeCreditWindow = TimeSpan.FromDays(60);

    /// <summary>Renglones del extracto que todavía pueden recibir un movimiento del sistema.</summary>
    internal static async Task<List<FinancialMovement>> FreeImportedAsync(FinanceDbContext db, Guid tenantId, Guid accountId, CancellationToken ct)
    {
        var taken = await db.Movements.Where(x => x.TenantId == tenantId && x.AccountId == accountId && x.MatchedMovementId != null)
            .Select(x => x.MatchedMovementId!.Value).ToListAsync(ct);
        var takenSet = taken.ToHashSet();
        var imported = await db.Movements.Where(x => x.TenantId == tenantId && x.AccountId == accountId
                && x.Origin == FinancialMovementOrigin.Imported
                && (x.ReconciliationStatus == FinancialReconciliationStatus.Available
                    || x.ReconciliationStatus == FinancialReconciliationStatus.Suggested
                    // Clasificado a mano con un concepto, sin documento (confirmar un concepto "solo movimiento", como
                    // "Depósito de cheque en banco", lo deja Excluido): todavía puede recibir el suyo.
                    || ((x.ReconciliationStatus == FinancialReconciliationStatus.Reconciled || x.ReconciliationStatus == FinancialReconciliationStatus.Excluded)
                        && x.LinkedEntityId == null && x.TransferId == null)))
            .ToListAsync(ct);
        return imported.Where(x => !takenSet.Contains(x.Id)).ToList();
    }

    private static bool IsChequeDeposit(FinancialMovement system) =>
        system.LinkedEntityType == "ReceivedCheque" && system.Kind == FinancialMovementKind.Credit;

    /// <summary>El número de cheque de un movimiento del sistema vinculado a un cheque ("Depósito cheque N° 71018017").</summary>
    private static string? ChequeNumberOf(FinancialMovement system)
    {
        if (system.LinkedEntityType != "ReceivedCheque") return null;
        var match = NumberAfterSign().Match(system.Description ?? "");
        return match.Success ? match.Groups[1].Value.TrimStart('0') : null;
    }

    /// <summary>¿El renglón del banco nombra ese número (en la leyenda o el comprobante), aunque venga pegado a letras ("Q71018017")?</summary>
    private static bool Mentions(FinancialMovement imported, string number) =>
        DigitRuns().Matches($"{imported.Description} {imported.ExternalReference}")
            .Any(m => m.Value.TrimStart('0') == number);

    private static bool InWindow(FinancialMovement imported, FinancialMovement system)
    {
        var days = (imported.OperationDateUtc.Date - system.OperationDateUtc.Date).TotalDays;
        if (Math.Abs(days) <= FinanceReconciliationTray.DateTolerance.TotalDays) return true;
        return IsChequeDeposit(system) && days > 0 && days <= ChequeCreditWindow.TotalDays;
    }

    private static bool Near(FinancialMovement imported, FinancialMovement system) =>
        Math.Abs((imported.OperationDateUtc.Date - system.OperationDateUtc.Date).TotalDays) <= FinanceReconciliationTray.DateTolerance.TotalDays;

    /// <summary>
    /// Busca (y con <paramref name="apply"/> aplica) las parejas seguras de una cuenta. Idempotente: lo ya unido no se toca.
    /// </summary>
    public static async Task<List<AutoMatchPair>> MatchAccountAsync(FinanceDbContext db, Guid tenantId, Guid accountId, bool apply, CancellationToken ct)
    {
        var pending = await db.Movements.Where(x => x.TenantId == tenantId && x.AccountId == accountId
                && x.Origin == FinancialMovementOrigin.System && x.ReconciliationStatus == FinancialReconciliationStatus.PendingBank)
            .OrderBy(x => x.OperationDateUtc).ToListAsync(ct);
        if (pending.Count == 0) return [];
        var imported = await FreeImportedAsync(db, tenantId, accountId, ct);
        if (imported.Count == 0) return [];

        var pairs = new List<(FinancialMovement Imported, FinancialMovement System)>();
        var usedImported = new HashSet<Guid>();
        var usedSystem = new HashSet<Guid>();

        // Primero los que se reconocen por número de cheque; después los de candidato único.
        foreach (var system in pending.OrderBy(s => ChequeNumberOf(s) is null ? 1 : 0).ThenBy(s => s.OperationDateUtc))
        {
            var candidates = imported.Where(i => !usedImported.Contains(i.Id) && i.Kind == system.Kind && i.Amount == system.Amount
                && InWindow(i, system)).ToList();
            if (candidates.Count == 0) continue;

            FinancialMovement? pick = null;
            if (ChequeNumberOf(system) is { Length: >= 4 } number)
            {
                var byNumber = candidates.Where(i => Mentions(i, number)).ToList();
                if (byNumber.Count == 1) pick = byNumber[0];
            }
            if (pick is null)
            {
                // Sin número: un único renglón cerca de la fecha, y ese renglón con un único pendiente posible.
                var near = candidates.Where(i => Near(i, system)).ToList();
                if (near.Count == 1)
                {
                    var rivals = pending.Count(p => !usedSystem.Contains(p.Id) && p.Kind == near[0].Kind && p.Amount == near[0].Amount && Near(near[0], p));
                    if (rivals == 1) pick = near[0];
                }
            }
            if (pick is null) continue;
            usedImported.Add(pick.Id);
            usedSystem.Add(system.Id);
            pairs.Add((pick, system));
        }

        if (apply && pairs.Count > 0)
        {
            foreach (var (imp, sys) in pairs) Join(imp, [sys]);
            await FinanceEcheqs.CreditMatchedDepositsAsync(db, tenantId, ct);
            await db.SaveChangesAsync(ct);
        }

        return pairs.Select(p => new AutoMatchPair(p.Imported.Id, p.Imported.OperationDateUtc, p.Imported.Description, p.Imported.Amount,
            [p.System.Id], p.System.Description)).ToList();
    }

    /// <summary>Busca parejas en las cuentas tocadas por un registro nuevo (depósito, cobro, pago). No frena nunca el registro.</summary>
    public static async Task TryMatchAccountsAsync(FinanceDbContext db, Guid tenantId, IEnumerable<Guid> accountIds, CancellationToken ct)
    {
        foreach (var accountId in accountIds.Distinct())
        {
            try { await MatchAccountAsync(db, tenantId, accountId, apply: true, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // El documento ya quedó guardado; la pareja se puede buscar después con "Buscar parejas pendientes".
                foreach (var entry in db.ChangeTracker.Entries().Where(e => e.State != EntityState.Unchanged).ToList()) entry.State = EntityState.Detached;
            }
        }
    }

    /// <summary>Une a mano un renglón del extracto con uno o varios pendientes que suman su importe.</summary>
    public static async Task<string?> LinkAsync(FinanceDbContext db, Guid tenantId, LinkPendingRequest request, CancellationToken ct)
    {
        if (request.SystemIds is not { Count: > 0 }) return "Elegí al menos un movimiento pendiente.";
        var imported = (await FreeImportedAsync(db, tenantId, request.AccountId, ct)).FirstOrDefault(x => x.Id == request.ImportedId);
        if (imported is null) return "El renglón del extracto no existe o ya está vinculado a un documento.";
        var ids = request.SystemIds.Distinct().ToList();
        var systems = await db.Movements.Where(x => x.TenantId == tenantId && x.AccountId == request.AccountId && ids.Contains(x.Id)
                && x.Origin == FinancialMovementOrigin.System && x.ReconciliationStatus == FinancialReconciliationStatus.PendingBank)
            .ToListAsync(ct);
        if (systems.Count != ids.Count) return "Alguno de los movimientos elegidos ya no está pendiente.";
        if (systems.Any(s => s.Kind != imported.Kind)) return "Los movimientos tienen que ser del mismo tipo (ingreso o egreso) que el renglón del banco.";
        if (systems.Sum(s => s.Amount) != imported.Amount)
            return $"Los movimientos elegidos suman {systems.Sum(s => s.Amount):N2} y el renglón del banco es de {imported.Amount:N2}.";

        Join(imported, systems.OrderBy(s => s.OperationDateUtc).ToList());
        await FinanceEcheqs.CreditMatchedDepositsAsync(db, tenantId, ct);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>
    /// Queda un solo movimiento: el del banco, conciliado, con el concepto y el vínculo del documento del sistema
    /// (con varios, el del primero); los del sistema quedan como "unidos al extracto" y dejan de sumar al saldo.
    /// </summary>
    private static void Join(FinancialMovement imported, IReadOnlyList<FinancialMovement> systems)
    {
        if (systems[0].ConceptId is { } conceptId) imported.ConceptId = conceptId;
        FinanceImport.ApplyMatchInMemory(imported, systems[0]);
        foreach (var other in systems.Skip(1))
        {
            other.ReconciliationStatus = FinancialReconciliationStatus.MatchedToImport;
            other.MatchedMovementId = imported.Id;
        }
    }

    public static IEndpointRouteBuilder MapFinanceAutoMatch(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/finance/reconciliation").WithTags("Finance").RequirePolicyOnWrites("RequireFinance");

        // Vista previa: qué parejas une "Buscar parejas pendientes", sin cambiar nada.
        group.MapGet("/pending-matches", async (Guid accountId, FinanceDbContext db, ITenantContext tenant, CancellationToken ct) =>
            Results.Ok(await MatchAccountAsync(db, tenant.TenantId.Value, accountId, apply: false, ct)));

        group.MapPost("/pending-matches", async (Guid accountId, FinanceDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var applied = await MatchAccountAsync(db, tenant.TenantId.Value, accountId, apply: true, ct);
            return Results.Ok(new { joined = applied.Count, pairs = applied });
        });

        // Con qué se puede unir a mano un renglón del banco: los pendientes del mismo tipo (primero los de igual importe) y los
        // cheques del mismo importe. Un cheque emitido no genera movimiento: se debita recién acá.
        group.MapGet("/pending-for/{importedId:guid}", async (Guid importedId, Guid accountId, FinanceDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var imported = (await FreeImportedAsync(db, tenantId, accountId, ct)).FirstOrDefault(x => x.Id == importedId);
            if (imported is null) return Results.NotFound("El renglón del extracto no existe o ya está vinculado a un documento.");
            var pending = await db.Movements.AsNoTracking().Where(x => x.TenantId == tenantId && x.AccountId == accountId
                    && x.Origin == FinancialMovementOrigin.System && x.ReconciliationStatus == FinancialReconciliationStatus.PendingBank
                    && x.Kind == imported.Kind && x.Amount <= imported.Amount)
                .ToListAsync(ct);
            var cheques = await ChequeWorkflow.AwaitingBank(db, tenantId, imported.Kind == FinancialMovementKind.Debit ? ChequeDirection.Issued : ChequeDirection.Received)
                .AsNoTracking().Where(x => x.Amount == imported.Amount && x.Currency == imported.Currency).OrderBy(x => x.DueDateUtc).ToListAsync(ct);
            var orderIds = cheques.Where(x => x.PaymentOrderId != null).Select(x => x.PaymentOrderId!.Value).ToList();
            var orders = await db.PaymentOrders.AsNoTracking().Where(x => x.TenantId == tenantId && orderIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
            var pendingRows = pending
                .OrderBy(x => x.Amount == imported.Amount ? 0 : 1)
                .ThenBy(x => Math.Abs((x.OperationDateUtc - imported.OperationDateUtc).TotalDays))
                .Take(50)
                .Select(x => new { x.Id, x.OperationDateUtc, x.Description, x.Amount, x.ExternalReference });
            return Results.Ok(new
            {
                Pending = pendingRows,
                Cheques = cheques.Select(x =>
                {
                    var order = x.PaymentOrderId is { } orderId ? orders.GetValueOrDefault(orderId) : null;
                    return new { x.Id, x.CheckNumber, x.DueDateUtc, x.Amount, Party = order?.SupplierName ?? x.IssuerName ?? x.ReceivedFrom, order?.OrderNumber, Blocked = ChequeWorkflow.MissingDocument(x) };
                })
            });
        });

        group.MapPost("/link-pending", async (LinkPendingRequest body, FinanceDbContext db, ITenantContext tenant, CancellationToken ct) =>
            await LinkAsync(db, tenant.TenantId.Value, body, ct) is { } error ? Results.BadRequest(error) : Results.Ok(new { joined = true }));

        return endpoints;
    }

    [GeneratedRegex(@"N[º°o]\.?\s*0*(\d{4,})", RegexOptions.IgnoreCase)]
    private static partial Regex NumberAfterSign();

    [GeneratedRegex(@"\d{4,}")]
    private static partial Regex DigitRuns();
}
