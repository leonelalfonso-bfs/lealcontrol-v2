using LealControl.BuildingBlocks.Security;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Sales.Contracts.Balances;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Finance.Infrastructure;

public sealed record DifferenceNoteRequest(Guid NoteId);
public sealed record CloseDifferenceRequest(string? Reason);

/// <summary>
/// Diferencias de cambio de facturas en dólares cobradas o pagadas en pesos. Se documentan con una ND o NC: la del cliente se
/// emite desde Ventas; la del proveedor se carga en Compras y se vincula acá. Por excepción se cierran sin nota, con motivo.
/// </summary>
public static class FinanceExchangeDifferences
{
    public static IEndpointRouteBuilder MapExchangeDifferenceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/finance/exchange-differences").WithTags("Finance").RequirePolicyOnWrites("RequireFinance");

        group.MapPost("/payments/{id:guid}/note", async (Guid id, DifferenceNoteRequest body, FinanceDbContext db, ITenantContext tenant,
            IInvoiceBalances balances, CancellationToken ct) =>
        {
            var t = tenant.TenantId.Value;
            await using var turn = await FinanceLock.AcquireAsync(db, t, ct);
            var imputation = await db.PaymentOrderImputations.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == t, ct);
            if (imputation?.ExchangeDifferenceArs is not { } difference || difference == 0m) return Results.NotFound("Esa diferencia de cambio no existe.");
            var order = await db.PaymentOrders.AsNoTracking().SingleAsync(x => x.Id == imputation.PaymentOrderId && x.TenantId == t, ct);
            if (order.Status == "Voided") return Results.Conflict("La orden de pago está anulada.");
            if (imputation.DifferenceClosedReason is not null) return Results.Conflict("La diferencia se cerró sin nota: reabrila primero.");

            var note = (await balances.PayablesAsync(t, [body.NoteId], ct))?.GetValueOrDefault(body.NoteId);
            var kind = difference > 0 ? "ND" : "NC";
            if (note is null || note.IsVoid) return Results.BadRequest("Esa nota no existe o está anulada.");
            if (note.PartyId != order.SupplierId) return Results.BadRequest("La nota es de otro proveedor.");
            if (!note.InvoiceType.StartsWith(kind, StringComparison.Ordinal))
                return Results.BadRequest($"Corresponde una {(kind == "ND" ? "nota de débito" : "nota de crédito")}: elegí otro comprobante.");
            if (await db.PaymentOrderImputations.AnyAsync(x => x.TenantId == t && x.Id != id && x.DifferenceNoteId == body.NoteId
                    && db.PaymentOrders.Any(o => o.Id == x.PaymentOrderId && o.Status != "Voided"), ct))
                return Results.Conflict("Esa nota ya documenta otra diferencia.");
            if (await db.PaymentOrderImputations.AnyAsync(x => x.TenantId == t && x.PurchaseInvoiceId == body.NoteId
                    && db.PaymentOrders.Any(o => o.Id == x.PaymentOrderId && o.Status != "Voided"), ct))
                return Results.Conflict("Esa nota ya se pagó con otra orden de pago.");

            imputation.DifferenceNoteId = body.NoteId;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapPost("/{side}/{id:guid}/close", (string side, Guid id, CloseDifferenceRequest body, FinanceDbContext db, ITenantContext tenant,
            HttpContext http, CancellationToken ct) => string.IsNullOrWhiteSpace(body.Reason)
                ? Task.FromResult(Results.BadRequest("Indicá por qué se cierra sin nota."))
                : SetClosedAsync(side, id, body.Reason.Trim(), FinanceUser.Name(http), db, tenant.TenantId.Value, ct));

        group.MapPost("/{side}/{id:guid}/reopen", (string side, Guid id, FinanceDbContext db, ITenantContext tenant, CancellationToken ct) =>
            SetClosedAsync(side, id, null, null, db, tenant.TenantId.Value, ct));

        return endpoints;
    }

    private static async Task<IResult> SetClosedAsync(string side, Guid id, string? reason, string? user, FinanceDbContext db, Guid tenantId, CancellationToken ct)
    {
        if (reason?.Length > 300) reason = reason[..300];
        DateTime? at = reason is null ? null : DateTime.UtcNow;
        if (side == "payments")
        {
            var i = await db.PaymentOrderImputations.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (i?.ExchangeDifferenceArs is null or 0m) return Results.NotFound("Esa diferencia de cambio no existe.");
            (i.DifferenceClosedReason, i.DifferenceClosedBy, i.DifferenceClosedAtUtc) = (reason, user, at);
        }
        else if (side == "collections")
        {
            var i = await db.CollectionReceiptImputations.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (i?.ExchangeDifferenceArs is null or 0m) return Results.NotFound("Esa diferencia de cambio no existe.");
            (i.DifferenceClosedReason, i.DifferenceClosedBy, i.DifferenceClosedAtUtc) = (reason, user, at);
        }
        else return Results.NotFound();
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
