using LealControl.BuildingBlocks.Security;
using LealControl.Modules.Finance.Application.Collections;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Finance.Infrastructure;

public static class FinanceReceipts
{
    public static IEndpointRouteBuilder MapFinanceReceiptEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/finance/collections").WithTags("Finance Collections").RequirePolicyOnWrites("RequireFinance");

        // List receipts
        group.MapGet("", async (FinanceDbContext db, LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var receipts = await db.CollectionReceipts
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId)
                .OrderByDescending(x => x.ReceiptDateUtc)
                .ThenByDescending(x => x.CreatedAtUtc)
                .Take(250)
                .ToListAsync(ct);

            var receiptIds = receipts.Select(x => x.Id).ToList();

            var linesSummary = await db.CollectionReceiptLines
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId && receiptIds.Contains(x.ReceiptId))
                .GroupBy(x => x.ReceiptId)
                .Select(g => new { ReceiptId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.ReceiptId, x => x.Count, ct);

            var imputationsSummary = await db.CollectionReceiptImputations
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId && receiptIds.Contains(x.ReceiptId))
                .GroupBy(x => x.ReceiptId)
                .Select(g => new { ReceiptId = g.Key, Count = g.Count(), Invoices = string.Join(", ", g.Select(i => i.InvoiceNumber)) })
                .ToDictionaryAsync(x => x.ReceiptId, ct);

            // Imputación exacta por factura: el resumen por número no distingue tipo ni cliente
            // (Factura A y B, o una nota, pueden compartir 0001-00000001).
            var imputations = (await db.CollectionReceiptImputations
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId && receiptIds.Contains(x.ReceiptId) && x.Status == "Active")
                .Select(x => new { x.Id, x.ReceiptId, x.InvoiceId, x.AmountImputed, x.AmountUsd,
                    x.InvoiceExchangeRate, x.PaymentExchangeRate, x.ExchangeDifferenceArs })
                .ToListAsync(ct))
                .GroupBy(x => x.ReceiptId)
                .ToDictionary(g => g.Key, g => g.Select(x => new
                {
                    x.Id, x.InvoiceId, Amount = x.AmountImputed, x.AmountUsd,
                    x.InvoiceExchangeRate, x.PaymentExchangeRate, x.ExchangeDifferenceArs
                }).ToList());

            var result = receipts.Select(r => new
            {
                r.Id,
                r.CustomerId,
                r.AccountId,
                r.InvoiceId,
                r.ReceiptNumber,
                r.Amount,
                r.Currency,
                r.InvoiceAmount,
                r.InvoiceCurrency,
                r.InvoiceExchangeRate,
                r.PaymentExchangeRate,
                r.SuggestedAdjustmentArs,
                r.SuggestedAdjustmentType,
                r.ReceiptDateUtc,
                r.Description,
                r.Status,
                r.VoidReason,
                r.VoidedAtUtc,
                r.VoidedBy,
                r.AdvanceAmount,
                r.CreatedAtUtc,
                LinesCount = linesSummary.TryGetValue(r.Id, out var lc) ? lc : 0,
                InvoicesCount = imputationsSummary.TryGetValue(r.Id, out var imp) ? imp.Count : (r.InvoiceId.HasValue ? 1 : 0),
                InvoicesSummary = imputationsSummary.TryGetValue(r.Id, out var imp2) ? imp2.Invoices : "",
                Imputations = imputations.TryGetValue(r.Id, out var list) ? list : []
            });

            return Results.Ok(result);
        });

        // Una imputación con su diferencia de cambio, para emitir la ND/NC que la documenta.
        group.MapGet("/imputations/{id:guid}", async (Guid id, FinanceDbContext db,
            LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var imputation = await db.CollectionReceiptImputations.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId && x.Status == "Active", ct);
            if (imputation is null) return Results.NotFound("Imputación inexistente.");
            var receipt = await db.CollectionReceipts.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == imputation.ReceiptId && x.TenantId == tenantId, ct);
            if (receipt is null || receipt.Status == "Voided") return Results.NotFound("El recibo fue anulado.");
            if (imputation.DifferenceClosedReason is not null) return Results.Conflict("La diferencia se cerró sin nota: reabrila desde la cuenta corriente.");
            return Results.Ok(new
            {
                imputation.Id, imputation.InvoiceId, imputation.InvoiceNumber, imputation.AmountImputed,
                imputation.AmountUsd, imputation.InvoiceExchangeRate, imputation.PaymentExchangeRate,
                imputation.ExchangeDifferenceArs, receipt.ReceiptNumber, receipt.ReceiptDateUtc
            });
        });

        // Get single receipt with detail
        group.MapGet("/{id:guid}", async (Guid id, FinanceDbContext db, LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var receipt = await db.CollectionReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (receipt is null) return Results.NotFound("Recibo de cobro inexistente.");

            var lines = await db.CollectionReceiptLines.AsNoTracking().Where(x => x.ReceiptId == id && x.TenantId == tenantId).ToListAsync(ct);
            var imputations = await db.CollectionReceiptImputations.AsNoTracking().Where(x => x.ReceiptId == id && x.TenantId == tenantId).ToListAsync(ct);

            return Results.Ok(new
            {
                receipt.Id,
                receipt.CustomerId,
                receipt.AccountId,
                receipt.InvoiceId,
                receipt.ReceiptNumber,
                receipt.Amount,
                receipt.Currency,
                receipt.InvoiceAmount,
                receipt.InvoiceCurrency,
                receipt.InvoiceExchangeRate,
                receipt.PaymentExchangeRate,
                receipt.SuggestedAdjustmentArs,
                receipt.SuggestedAdjustmentType,
                receipt.ReceiptDateUtc,
                receipt.Description,
                receipt.Status,
                receipt.VoidReason,
                receipt.VoidedAtUtc,
                receipt.VoidedBy,
                receipt.AdvanceAmount,
                receipt.CreatedAtUtc,
                Lines = lines,
                Imputations = imputations
            });
        });

        group.MapPost("", async (CreateCollectionReceiptCommand body, ISender sender, CancellationToken ct) =>
        {
            var result = await sender.Send(body, ct);
            return result.ToCreatedOrBadRequest(x => $"/api/v1/finance/collections/{x.Id}");
        });

        group.MapPost("/{id:guid}/void", async (
            Guid id,
            VoidFinanceDocumentRequest body,
            HttpContext http,
            FinanceDbContext db,
            LealControl.BuildingBlocks.Tenancy.ITenantContext tenant,
            LealControl.Modules.Accounting.Contracts.Posting.IAccountingPostingGateway accounting,
            Microsoft.Extensions.Logging.ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var result = await FinanceVoid.VoidCollectionReceiptAsync(id, body, db, tenant.TenantId.Value, ct, voidedBy: FinanceUser.Name(http));
            var voided = await db.CollectionReceipts.AsNoTracking()
                .AnyAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value && x.Status == "Voided", ct);
            if (voided)
            {
                await FinanceAccountingPublisher.TryReverseAsync(
                    accounting, id.ToString(), body.Reason ?? "", loggerFactory.CreateLogger("FinanceAccounting"), ct);
            }
            return result;
        });

        var detail = endpoints.MapGroup("/api/v1/finance").WithTags("Finance Detail").RequirePolicyOnWrites("RequireFinance");
        detail.MapGet("/accounts/{accountId:guid}/movements-detail", async (Guid accountId, FinanceDbContext db, LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == accountId && x.TenantId == tenantId, ct);
            if (account is null) return Results.NotFound("Cuenta financiera inexistente.");
            // Un movimiento del sistema ya unido a su renglón del extracto (MatchedToImport) no se lista: lo representa el
            // renglón del banco, conciliado y con el vínculo al documento. Tampoco suma al saldo.
            var rows = FinanceImport.StatementOrder(await db.Movements.AsNoTracking()
                .Where(x => x.AccountId == accountId && x.TenantId == tenantId && x.ReconciliationStatus != FinancialReconciliationStatus.MatchedToImport)
                .ToListAsync(ct));
            var conceptIds = rows.Where(x => x.ConceptId.HasValue).Select(x => x.ConceptId!.Value).Distinct().ToList();
            var concepts = await db.FinancialConcepts.AsNoTracking().Where(x => x.TenantId == tenantId && conceptIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
            var links = await FinanceMovementLinks.LoadAsync(db, tenantId, rows, ct);
            var running = account.OpeningBalance;
            var result = rows.Select(x =>
            {
                if (FinanceImport.CountsTowardBankBalance(x))
                    running += x.Kind == FinancialMovementKind.Credit ? x.Amount : -x.Amount;
                return new
                {
                    x.Id,
                    x.OperationDateUtc,
                    x.Description,
                    x.ExternalReference,
                    x.Kind,
                    x.Amount,
                    x.Currency,
                    x.ReportedBalance,
                    SystemBalance = running,
                    Difference = x.ReportedBalance.HasValue ? running - x.ReportedBalance.Value : (decimal?)null,
                    x.ReconciliationStatus,
                    Origin = x.Origin.ToString(),
                    x.LinkedEntityId,
                    x.TransferId,
                    Links = links[x.Id],
                    x.ConceptId,
                    ConceptName = x.ConceptId.HasValue && concepts.TryGetValue(x.ConceptId.Value, out var name) ? name : null,
                    x.ClassificationStatus
                };
            }).Reverse();
            return Results.Ok(result);
        });

        return endpoints;
    }
}
