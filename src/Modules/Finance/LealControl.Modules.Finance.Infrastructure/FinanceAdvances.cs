using LealControl.BuildingBlocks.Security;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Sales.Contracts.Balances;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using static LealControl.Modules.Finance.Infrastructure.WithholdingCalculator;

namespace LealControl.Modules.Finance.Infrastructure;

public sealed record AdvanceItem(Guid InvoiceId, decimal Amount);
/// <param name="ExchangeRate">Cotización del día del cobro o pago: hace falta si está en pesos y la factura en dólares.</param>
public sealed record ApplyAdvanceRequest(IReadOnlyList<AdvanceItem>? Items, decimal? ExchangeRate);
public sealed record RemoveAdvanceRequest(string? Reason);
public sealed record AppliedInvoice(Guid ImputationId, string InvoiceNumber, decimal Amount, string AppliedBy, DateTime AtUtc);
public sealed record AdvanceDocument(Guid Id, string Side, string Number, DateTime Date, string Currency, decimal Amount, decimal Available,
    decimal? ExchangeRate, IReadOnlyList<AppliedInvoice> Applied);

/// <summary>
/// Anticipos: lo que un recibo o una orden de pago dejó a cuenta, para aplicarlo después a facturas. No mueve plata ni cambia
/// Contabilidad (el recibo ya canceló Deudores, y la orden Proveedores, por el total): solo dice qué factura cancela.
/// </summary>
public static class FinanceAdvances
{
    public static IEndpointRouteBuilder MapAdvanceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/finance/advances").WithTags("Finance").RequirePolicyOnWrites("RequireFinance");

        group.MapGet("/{partyId:guid}", async (Guid partyId, FinanceDbContext db, ITenantContext tenant, IInvoiceBalances balances, CancellationToken ct) =>
        {
            var t = tenant.TenantId.Value;
            var documents = await DocumentsAsync(db, t, partyId, ct);
            return Results.Ok(new
            {
                Documents = documents,
                Receivables = documents.Any(d => d.Side == "collections") ? await balances.OpenAsync(t, partyId, false, ct) : [],
                Payables = documents.Any(d => d.Side == "payments") ? await balances.OpenAsync(t, partyId, true, ct) : []
            });
        });

        group.MapPost("/{side}/{id:guid}/apply", (string side, Guid id, ApplyAdvanceRequest body, FinanceDbContext db, ITenantContext tenant,
            IInvoiceBalances balances, HttpContext http, CancellationToken ct) =>
            ApplyAsync(side, id, body, db, tenant.TenantId.Value, balances, FinanceUser.Name(http) ?? "Usuario", ct));

        group.MapPost("/{side}/applied/{imputationId:guid}/remove", (string side, Guid imputationId, RemoveAdvanceRequest body, FinanceDbContext db,
            ITenantContext tenant, IInvoiceBalances balances, HttpContext http, CancellationToken ct) =>
            RemoveAsync(side, imputationId, body.Reason?.Trim(), db, tenant.TenantId.Value, balances, FinanceUser.Name(http) ?? "Usuario", ct));

        return endpoints;
    }

    /// <summary>Recibos y órdenes vigentes con algo a cuenta, o con algo aplicado después de emitidos.</summary>
    private static async Task<List<AdvanceDocument>> DocumentsAsync(FinanceDbContext db, Guid t, Guid partyId, CancellationToken ct)
    {
        var receipts = await db.CollectionReceipts.AsNoTracking().Where(r => r.TenantId == t && r.CustomerId == partyId && r.Status != "Voided").ToListAsync(ct);
        var receiptIds = receipts.Select(r => r.Id).ToList();
        var collected = (await db.CollectionReceiptImputations.AsNoTracking()
            .Where(i => i.TenantId == t && receiptIds.Contains(i.ReceiptId)).ToListAsync(ct)).ToLookup(i => i.ReceiptId);
        var orders = await db.PaymentOrders.AsNoTracking().Where(o => o.TenantId == t && o.SupplierId == partyId && o.Status != "Voided").ToListAsync(ct);
        var orderIds = orders.Select(o => o.Id).ToList();
        var paid = (await db.PaymentOrderImputations.AsNoTracking()
            .Where(i => i.TenantId == t && orderIds.Contains(i.PaymentOrderId)).ToListAsync(ct)).ToLookup(i => i.PaymentOrderId);

        return receipts
            // Los recibos viejos de una sola factura no tienen imputación: están aplicados enteros.
            .Where(r => r.InvoiceId is null || collected[r.Id].Any())
            .Select(r => new AdvanceDocument(r.Id, "collections", r.ReceiptNumber, r.ReceiptDateUtc, r.Currency, r.Amount,
                r.Amount - collected[r.Id].Where(i => i.Status == "Active").Sum(i => i.AmountImputed), r.PaymentExchangeRate,
                collected[r.Id].Where(i => i.Status == "Active" && i.AppliedBy != null)
                    .Select(i => new AppliedInvoice(i.Id, i.InvoiceNumber, i.AmountImputed, i.AppliedBy!, i.CreatedAtUtc)).ToList()))
            .Concat(orders.Select(o => new AdvanceDocument(o.Id, "payments", o.OrderNumber, o.PaymentDateUtc, o.Currency, o.Amount,
                o.Amount - paid[o.Id].Sum(i => i.AmountImputed), o.PaymentExchangeRate,
                paid[o.Id].Where(i => i.AppliedBy != null)
                    .Select(i => new AppliedInvoice(i.Id, i.InvoiceNumber, i.AmountImputed, i.AppliedBy!, i.CreatedAtUtc)).ToList())))
            .Where(d => d.Available > 0.01m || d.Applied.Count > 0)
            .OrderBy(d => d.Date).ToList();
    }

    private static async Task<IResult> ApplyAsync(string side, Guid id, ApplyAdvanceRequest body, FinanceDbContext db, Guid t,
        IInvoiceBalances balances, string user, CancellationToken ct)
    {
        if (side is not ("collections" or "payments")) return Results.NotFound();
        var purchases = side == "payments";
        if (body.Items is not { Count: > 0 } items) return Results.BadRequest("Elegí al menos una factura.");
        if (items.Any(i => i.Amount != decimal.Round(i.Amount, 2))) return Results.BadRequest("Los importes llevan hasta dos decimales.");

        await using var turn = await FinanceLock.AcquireAsync(db, t, ct);
        var receipt = purchases ? null : await db.CollectionReceipts.SingleOrDefaultAsync(r => r.Id == id && r.TenantId == t, ct);
        var order = purchases ? await db.PaymentOrders.SingleOrDefaultAsync(o => o.Id == id && o.TenantId == t, ct) : null;
        var party = receipt?.CustomerId ?? order?.SupplierId;
        if (party is null) return Results.NotFound("No se encontró el recibo o la orden de pago.");
        if ((receipt?.Status ?? order!.Status) == "Voided") return Results.Conflict("Está anulado: no tiene nada para aplicar.");

        var document = (await DocumentsAsync(db, t, party.Value, ct)).SingleOrDefault(d => d.Id == id);
        var total = items.Sum(i => i.Amount);
        if (document is null || document.Available <= 0.01m) return Results.Conflict("Ya no le queda nada a cuenta. Actualizá la pantalla.");
        var symbol = document.Currency == "USD" ? "US$" : "$";
        if (total > document.Available + 0.001m)
            return Results.BadRequest($"{document.Number} tiene {symbol} {M(document.Available)} a cuenta y se quieren aplicar {symbol} {M(total)}.");

        var ids = items.Select(i => i.InvoiceId).Distinct().ToList();
        var invoices = purchases ? await balances.PayablesAsync(t, ids, ct) : await balances.ReceivablesAsync(t, ids, ct);
        if (invoices is null) return Results.BadRequest("No hay facturas para aplicar.");
        // La cotización con la que se cobró o pagó es la que vale; si el documento no la tiene, se indica acá.
        var rate = document.ExchangeRate is > 1m ? document.ExchangeRate : body.ExchangeRate;
        var applications = items.Select(i => new InvoiceApplicationItem(i.InvoiceId, i.Amount, null, rate)).ToList();
        if (InvoiceApplication.Problem(invoices, applications, party, document.Currency, purchases) is { } problem) return Results.BadRequest(problem);
        if (!purchases && invoices.Values.Any(i => string.Equals(i.InvoiceType, "Proforma", StringComparison.OrdinalIgnoreCase)))
            return Results.BadRequest("Una Proforma (X) se cobra en un recibo aparte: el anticipo ya está en Contabilidad.");

        var now = DateTime.UtcNow;
        foreach (var item in applications)
        {
            var invoice = invoices[item.InvoiceId];
            if (purchases)
            {
                var imputation = InvoiceApplication.ToImputation(id, t, invoice.Id, invoice.Number, invoice.Total, item, invoice, document.Currency);
                imputation.AppliedBy = user;
                db.PaymentOrderImputations.Add(imputation);
            }
            else
            {
                var foreign = invoice.Currency != "ARS";
                var usd = foreign && document.Currency == "ARS" ? InvoiceApplication.Settled(invoice, item, document.Currency) : null;
                db.CollectionReceiptImputations.Add(new CollectionReceiptImputation
                {
                    Id = Guid.NewGuid(), TenantId = t, ReceiptId = id, InvoiceId = invoice.Id, InvoiceNumber = invoice.Number,
                    InvoiceTotal = invoice.Total, AmountImputed = item.Amount, AmountUsd = usd,
                    InvoiceExchangeRate = foreign ? invoice.ExchangeRate : null, PaymentExchangeRate = foreign ? rate : null,
                    ExchangeDifferenceArs = usd is null || invoice.ExchangeRate <= 1m ? null : decimal.Round(item.Amount - usd.Value * invoice.ExchangeRate, 2),
                    AppliedBy = user, CreatedAtUtc = now
                });
            }
            Log(db, t, id, invoice.Id, invoice.Number, item.Amount, document.Currency, "Applied", null, user, now);
        }
        await SetAvailableAsync(db, t, receipt, order, document.Available - total, ct);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Solo se quita lo aplicado después; lo que el recibo o la orden cancelaba al emitirse se corrige anulándolo.</summary>
    private static async Task<IResult> RemoveAsync(string side, Guid imputationId, string? reason, FinanceDbContext db, Guid t,
        IInvoiceBalances balances, string user, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(reason)) return Results.BadRequest("Indicá el motivo.");
        if (reason.Length > 300) reason = reason[..300];
        await using var turn = await FinanceLock.AcquireAsync(db, t, ct);
        const string original = "Esa factura se canceló al emitir el documento: para cambiarla hay que anularlo.";
        const string documented = "La diferencia de cambio ya tiene su nota: no se puede quitar.";
        if (side == "collections")
        {
            var i = await db.CollectionReceiptImputations.SingleOrDefaultAsync(x => x.Id == imputationId && x.TenantId == t && x.Status == "Active", ct);
            if (i is null) return Results.NotFound("Ya no está aplicada. Actualizá la pantalla.");
            if (i.AppliedBy is null) return Results.Conflict(original);
            if (await balances.HasDifferenceNoteAsync(t, i.Id, ct)) return Results.Conflict(documented);
            var receipt = await db.CollectionReceipts.SingleAsync(r => r.Id == i.ReceiptId && r.TenantId == t, ct);
            i.Status = "Voided";
            Log(db, t, receipt.Id, i.InvoiceId, i.InvoiceNumber, i.AmountImputed, receipt.Currency, "Removed", reason, user, DateTime.UtcNow);
            await SetAvailableAsync(db, t, receipt, null, receipt.AdvanceAmount + i.AmountImputed, ct);
        }
        else if (side == "payments")
        {
            var i = await db.PaymentOrderImputations.SingleOrDefaultAsync(x => x.Id == imputationId && x.TenantId == t, ct);
            if (i is null) return Results.NotFound("Ya no está aplicada. Actualizá la pantalla.");
            if (i.AppliedBy is null) return Results.Conflict(original);
            if (i.DifferenceNoteId is not null) return Results.Conflict(documented);
            var order = await db.PaymentOrders.SingleAsync(o => o.Id == i.PaymentOrderId && o.TenantId == t, ct);
            if (order.Status == "Voided") return Results.Conflict("La orden de pago está anulada.");
            db.PaymentOrderImputations.Remove(i);
            Log(db, t, order.Id, i.PurchaseInvoiceId, i.InvoiceNumber, i.AmountImputed, order.Currency, "Removed", reason, user, DateTime.UtcNow);
            await SetAvailableAsync(db, t, null, order, order.AdvanceAmount + i.AmountImputed, ct);
        }
        else return Results.NotFound();
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task SetAvailableAsync(FinanceDbContext db, Guid t, CollectionReceipt? receipt, PaymentOrder? order, decimal available, CancellationToken ct)
    {
        if (order is not null) order.AdvanceAmount = available;
        if (receipt is null) return;
        receipt.AdvanceAmount = available;
        if (await db.CustomerAdvances.FirstOrDefaultAsync(a => a.TenantId == t && a.CollectionReceiptId == receipt.Id, ct) is { } advance)
            advance.RemainingAmount = available;
    }

    private static void Log(FinanceDbContext db, Guid t, Guid documentId, Guid invoiceId, string number, decimal amount, string currency,
        string action, string? reason, string user, DateTime at) =>
        db.AdvanceApplications.Add(new AdvanceApplication
        {
            Id = Guid.NewGuid(), TenantId = t, DocumentId = documentId, InvoiceId = invoiceId, InvoiceNumber = number, Amount = amount,
            Currency = currency, Action = action, Reason = reason, UserName = user, AtUtc = at
        });
}
