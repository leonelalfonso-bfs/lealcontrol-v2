using System;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using LealControl.BuildingBlocks.Security;
using LealControl.Modules.Sales.Application.Orders;
using LealControl.Modules.Sales.Application.Orders.Models;
using LealControl.Modules.Sales.Application.Products;
using LealControl.Modules.Sales.Application.Products.Models;
using LealControl.Modules.Sales.Application.Quotes;
using LealControl.Modules.Sales.Application.Inventory;
using LealControl.Modules.Sales.Domain.Orders;
using LealControl.Modules.Sales.Domain.Products;
using LealControl.Modules.Sales.Infrastructure.Services;
using LealControl.Modules.Sales.Infrastructure.Persistence;
using LealControl.BuildingBlocks.Tenancy;
using Microsoft.EntityFrameworkCore;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LealControl.Modules.Sales.Infrastructure.Http;

public record UpdateOrderStatusRequest(OrderStatus Status);
public sealed record CreateOrderFromQuoteRequest(
    IReadOnlyList<Guid>? IncludeOptionalLineIds = null,
    IReadOnlyList<Guid>? SelectedLineIds = null,
    string? CustomerPurchaseOrder = null,
    bool KeepOptionalLines = false);

public static class SalesEndpoints
{
    public static IEndpointRouteBuilder MapSalesModule(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapInventoryEndpoints();
        endpoints.MapRemitoEndpoints();
        endpoints.MapInvoiceEndpoints();
        endpoints.MapPurchaseEndpoints();
        endpoints.MapPurchasesOperationalReset();
        var sales = endpoints.MapGroup("/api/v1/sales").RequirePolicyOnWrites("RequireSales");

        // Quotes Endpoints
        sales.MapGet("/quotes/historical", async (
            SalesDbContext db,
            ITenantContext tenant,
            CancellationToken cancellationToken) =>
        {
            var records = await db.HistoricalQuotes.AsNoTracking()
                .Where(q => q.TenantId == tenant.TenantId.Value && q.PromotedQuoteId == null)
                .OrderByDescending(q => q.QuoteDate)
                .ThenByDescending(q => q.QuoteNumber)
                .Select(q => new
                {
                    q.Id, q.SourceSystem, q.LegacyId, q.LegacyParentId,
                    q.QuoteNumber, q.Revision, q.CustomerId, q.CustomerName, q.QuoteDate,
                    q.Currency, q.Status, q.NetTotal
                })
                .ToListAsync(cancellationToken);
            return Results.Ok(records);
        });

        sales.MapGet("/quotes/historical/{id:guid}", async (
            Guid id,
            SalesDbContext db,
            ITenantContext tenant,
            CancellationToken cancellationToken) =>
        {
            var q = await db.HistoricalQuotes.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, cancellationToken);
            if (q is null) return Results.NotFound();
            return Results.Ok(new
            {
                q.Id, q.SourceSystem, q.LegacyId, q.LegacyParentId,
                q.QuoteNumber, q.Revision, q.CustomerId, q.CustomerName, q.QuoteDate,
                q.Currency, q.Status, q.NetTotal,
                Source = JsonSerializer.Deserialize<JsonElement>(q.SourceSnapshot),
                Lines = JsonSerializer.Deserialize<JsonElement>(q.LinesSnapshot)
            });
        });

        sales.MapGet("/quotes", async (
            string? search,
            ISender sender,
            CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new ListQuotesQuery(), cancellationToken);
            return result.ToHttp();
        });

        sales.MapGet("/quotes/{id:guid}", async (Guid id, ISender sender, CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new GetQuoteQuery(id), cancellationToken);
            return result.ToHttp();
        });

        // Revisiones reemplazadas: solo consulta, se ven e imprimen tal como se mandaron.
        sales.MapGet("/quotes/{id:guid}/revisions", async (Guid id, LealControl.Modules.Sales.Application.Abstractions.IQuoteRepository quotes, ITenantContext tenant, CancellationToken cancellationToken) =>
            Results.Ok(await quotes.ListRevisionsAsync(tenant.TenantId, id, cancellationToken)));

        sales.MapGet("/quotes/{id:guid}/revisions/{revision:int}", async (Guid id, int revision, LealControl.Modules.Sales.Application.Abstractions.IQuoteRepository quotes, ITenantContext tenant, CancellationToken cancellationToken) =>
        {
            var snapshot = await quotes.GetRevisionSnapshotAsync(tenant.TenantId, id, revision, cancellationToken);
            return snapshot is null
                ? Results.NotFound(new { detail = "No se encontró esa revisión." })
                : Results.Content(snapshot, "application/json");
        });

        sales.MapPost("/quotes", async (QuoteWriteModel body, ISender sender, CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new CreateQuoteCommand(body), cancellationToken);
            return result.IsSuccess
                ? result.ToCreated($"/api/v1/sales/quotes/{result.Value.Id}")
                : result.ToHttp();
        });

        sales.MapPut("/quotes/{id:guid}", async (
            Guid id,
            QuoteWriteModel body,
            ISender sender,
            CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new UpdateQuoteCommand(id, body), cancellationToken);
            return result.ToHttp();
        });

        sales.MapPost("/quotes/from-opportunity/{opportunityId:guid}", async (
            Guid opportunityId,
            ISender sender,
            CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new CreateDraftFromOpportunityCommand(opportunityId), cancellationToken);
            return result.IsSuccess
                ? result.ToCreated($"/api/v1/sales/quotes/{result.Value.Id}")
                : result.ToHttp();
        });

        sales.MapPost("/quotes/{id:guid}/accept", async (Guid id, ISender sender, CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new AcceptQuoteCommand(id), cancellationToken);
            return result.ToHttp();
        });

        sales.MapPost("/quotes/{id:guid}/send", async (Guid id, ISender sender, CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new SendQuoteCommand(id), cancellationToken);
            return result.ToHttp();
        });

        sales.MapPost("/quotes/{id:guid}/reject", async (Guid id, ISender sender, CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new RejectQuoteCommand(id), cancellationToken);
            return result.ToHttp();
        });

        sales.MapPost("/quotes/{id:guid}/cancel", async (Guid id, ISender sender, CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new CancelQuoteCommand(id), cancellationToken);
            return result.ToHttp();
        });

        sales.MapDelete("/quotes/{id:guid}", async (Guid id, ISender sender, CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new DeleteQuoteCommand(id), cancellationToken);
            return result.ToHttp();
        });

        // Orders Endpoints (Pedidos de Venta)
        sales.MapGet("/orders", async (
            string? search,
            string? status,
            ISender sender,
            CancellationToken cancellationToken) =>
        {
            OrderStatus? parsedStatus = Enum.TryParse<OrderStatus>(status, true, out var s) ? s : null;
            var result = await sender.Send(new ListOrdersQuery(search, parsedStatus), cancellationToken);
            return result.ToHttp();
        });

        sales.MapGet("/orders/{id:guid}", async (Guid id, ISender sender, CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new GetOrderQuery(id), cancellationToken);
            return result.ToHttp();
        });

        sales.MapPost("/orders", async (OrderWriteModel body, ISender sender, CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new CreateOrderCommand(body), cancellationToken);
            return result.IsSuccess
                ? result.ToCreated($"/api/v1/sales/orders/{result.Value.Id}")
                : result.ToHttp();
        });

        sales.MapPost("/orders/from-quote/{quoteId:guid}", async (
            Guid quoteId,
            CreateOrderFromQuoteRequest? body,
            ISender sender,
            CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(
                new CreateOrderFromQuoteCommand(quoteId, body?.IncludeOptionalLineIds, body?.SelectedLineIds, body?.CustomerPurchaseOrder, body?.KeepOptionalLines ?? false),
                cancellationToken);
            return result.IsSuccess
                ? result.ToCreated($"/api/v1/sales/orders/{result.Value.Id}")
                : result.ToHttp();
        });

        sales.MapPut("/orders/{id:guid}", async (
            Guid id,
            OrderWriteModel body,
            ISender sender,
            CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new UpdateOrderCommand(id, body), cancellationToken);
            return result.ToHttp();
        });

        sales.MapPut("/orders/{id:guid}/status", async (
            Guid id,
            UpdateOrderStatusRequest body,
            ISender sender,
            CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new UpdateOrderStatusCommand(id, body.Status), cancellationToken);
            return result.ToHttp();
        });

        // Exchange Rates Endpoints (DolarApi BNA Billete & BNA Mayorista Divisas)
        sales.MapGet("/exchange-rates", async (IExchangeRateService rateService, CancellationToken cancellationToken) =>
        {
            var rates = await rateService.GetLiveRatesAsync(cancellationToken);
            return Results.Ok(rates);
        });

        sales.MapGet("/quotes/exchange-rates", async (IExchangeRateService rateService, CancellationToken cancellationToken) =>
        {
            var rates = await rateService.GetLiveRatesAsync(cancellationToken);
            return Results.Ok(rates);
        });

        // Cuentas corrientes de clientes y proveedores, calculadas en el servidor.
        sales.MapGet("/current-accounts", async (LealControl.Modules.Sales.Infrastructure.Persistence.SalesDbContext db,
            LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken cancellationToken) =>
        {
            var snapshot = await LealControl.Modules.Sales.Infrastructure.Persistence.CurrentAccounts
                .LoadAsync(db, tenant.TenantId, cancellationToken);
            var summaries = LealControl.Modules.Sales.Infrastructure.Persistence.CurrentAccounts.Entities(snapshot)
                .Select(id => LealControl.Modules.Sales.Infrastructure.Persistence.CurrentAccounts.Summary(snapshot, id))
                .ToList();
            return Results.Ok(summaries);
        });

        sales.MapGet("/current-accounts/{entityId:guid}", async (Guid entityId,
            LealControl.Modules.Sales.Infrastructure.Persistence.SalesDbContext db,
            LealControl.BuildingBlocks.Tenancy.ITenantContext tenant, CancellationToken cancellationToken) =>
        {
            var snapshot = await LealControl.Modules.Sales.Infrastructure.Persistence.CurrentAccounts
                .LoadAsync(db, tenant.TenantId, cancellationToken);
            return Results.Ok(new
            {
                summary = LealControl.Modules.Sales.Infrastructure.Persistence.CurrentAccounts.Summary(snapshot, entityId),
                movements = LealControl.Modules.Sales.Infrastructure.Persistence.CurrentAccounts.Ledger(snapshot, entityId)
            });
        });

        // Cotización BNA (billete o divisa) de una fecha y del día hábil anterior.
        sales.MapGet("/quotes/bna", async (string type, string? date, IExchangeRateService rateService,
            CancellationToken cancellationToken) =>
        {
            if (type is not ("billete" or "divisa"))
                return Results.BadRequest("Tipo de cotización inválido: usar billete o divisa.");
            var day = DateOnly.TryParseExact(date, "yyyy-MM-dd", out var parsed)
                ? parsed : DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
            try
            {
                var rows = await rateService.GetBnaHistoryAsync(type, day, cancellationToken);
                var current = rows.FirstOrDefault(r => r.Date == day.ToString("yyyy-MM-dd"));
                var previous = rows.FirstOrDefault(r => string.CompareOrdinal(r.Date, day.ToString("yyyy-MM-dd")) < 0);
                if (previous is null)
                {
                    var older = await rateService.GetBnaHistoryAsync(type, day.AddDays(-5), cancellationToken);
                    previous = older.FirstOrDefault(r => string.CompareOrdinal(r.Date, day.ToString("yyyy-MM-dd")) < 0);
                }
                return Results.Ok(new BnaRateHistoryDto(type, day.ToString("yyyy-MM-dd"), current, previous));
            }
            catch (Exception)
            {
                return Results.Problem("No se pudo consultar la cotización del Banco Nación.", statusCode: 502);
            }
        });

        // Product Catalog Endpoints
        sales.MapGet("/categories", async (ISender sender, CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new ListCategoriesQuery(), cancellationToken);
            return result.ToHttp();
        });

        sales.MapPost("/categories", async (ProductCategoryWriteModel model, ISender sender, CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new CreateCategoryCommand(model), cancellationToken);
            return result.IsSuccess
                ? result.ToCreated($"/api/v1/sales/categories/{result.Value.Id}")
                : result.ToHttp();
        });

        sales.MapGet("/products", async (
            string? search,
            string? type,
            string? categoryId,
            bool? onlyActive,
            ISender sender,
            CancellationToken cancellationToken) =>
        {
            ProductType? parsedType = Enum.TryParse<ProductType>(type, true, out var t) ? t : null;
            Guid? parsedCatId = Guid.TryParse(categoryId, out var catId) ? catId : null;

            var query = new ListProductsQuery(search, parsedType, parsedCatId);
            var result = await sender.Send(query, cancellationToken);
            return result.ToHttp();
        });

        // Fotos de productos aparte del listado: { id: dataUrl } solo para los ids pedidos.
        sales.MapGet("/products/images", async (string? ids, ITenantContext tenant, SalesDbContext db, CancellationToken ct) =>
        {
            var wanted = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(x => Guid.TryParse(x, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).Distinct().Take(200)
                .Select(g => new ProductId(g)).ToList();
            if (wanted.Count == 0) return Results.Ok(new Dictionary<Guid, string>());
            var rows = await db.Products.AsNoTracking()
                .Where(p => p.TenantId == tenant.TenantId && wanted.Contains(p.Id) && p.ImagePath != null && p.ImagePath != "")
                .Select(p => new { p.Id, p.ImagePath }).ToListAsync(ct);
            return Results.Ok(rows.ToDictionary(r => r.Id.Value, r => r.ImagePath!));
        });

        sales.MapProductImageEndpoints();

        sales.MapGet("/products/{id:guid}", async (Guid id, ISender sender, CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new GetProductQuery(id), cancellationToken);
            return result.ToHttp();
        });

        sales.MapPost("/products", async (ProductWriteModel body, ISender sender, CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new CreateProductCommand(body), cancellationToken);
            return result.IsSuccess
                ? result.ToCreated($"/api/v1/sales/products/{result.Value.Id}")
                : result.ToHttp();
        });

        sales.MapPut("/products/{id:guid}", async (
            Guid id,
            ProductWriteModel body,
            ISender sender,
            CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new UpdateProductCommand(id, body), cancellationToken);
            return result.ToHttp();
        });

        sales.MapDelete("/products/{id:guid}", async (Guid id, ISender sender, CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(new DeleteProductCommand(id), cancellationToken);
            return result.ToHttp();
        });

        sales.MapProduction();
        // Antes de despachar o facturar: qué falta en el depósito principal. No guarda nada.
        sales.MapPost("/stock-check", async (StockCheckRequest body, SalesDbContext db, ITenantContext tenant, CancellationToken ct) =>
            Results.Ok(await StockShortages.FindAsync(db, tenant.TenantId, body.Items ?? [], ct)));

        endpoints.MapGrainsModule();

        return endpoints;
    }
}
