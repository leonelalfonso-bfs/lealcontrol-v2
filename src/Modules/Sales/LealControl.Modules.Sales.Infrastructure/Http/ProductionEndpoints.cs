using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Sales.Domain.Production;
using LealControl.Modules.Sales.Domain.Products;
using LealControl.Modules.Sales.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LealControl.Modules.Sales.Infrastructure.Http;

public sealed record ProductionBomLineRequest(Guid ComponentProductId, decimal Quantity, string Unit, decimal ScrapPercent, string? AppliesToVariant, bool IsOptional, int SortOrder, Guid? SubstituteProductId);
public sealed record ProductionBomRequest(Guid ProductId, string Version, string Name, string? Description, decimal OutputQuantity, string OutputUnit, bool IsActive, DateTime? ValidFromUtc, DateTime? ValidToUtc, IReadOnlyList<ProductionBomLineRequest> Lines);
/// <summary>El número lo pone el sistema.</summary>
public sealed record ProductionOrderRequest(Guid ProductId, Guid? BomId, decimal PlannedQuantity, string Unit, DateTime? PlannedStartUtc, DateTime? PlannedEndUtc, string? Notes);
public sealed record ProductionOrderStatusRequest(ProductionOrderStatus Status);
public sealed record ProductionWorkCenterRequest(string Code, string Name, string? Description, decimal CapacityHoursPerDay);
public sealed record ProductionOperationRequest(Guid WorkCenterId, int Sequence, string Code, string Name, decimal SetupMinutes, decimal RunMinutesPerUnit, bool IsQualityCheckpoint);
public sealed record ProductionRouteRequest(Guid ProductId, string Version, string Name, bool IsActive, IReadOnlyList<ProductionOperationRequest> Operations);
public sealed record ProductionExecutionRequest(Guid ProductId, decimal Quantity, string Unit, ProductionExecutionType Type, string? LotNumber, string? SerialNumbers, string? Notes);
public sealed record ProductionVariantRequest(Guid ProductId, string Code, string Name, string? AttributesJson);
/// <summary>CostSource: "LastPurchase", "ProductCost" o "Missing" (sin costo: suma cero y se avisa). En pesos.</summary>
public sealed record ProductionCostLine(Guid ProductId, decimal Quantity, decimal ScrapPercent, decimal UnitCost, decimal ExtendedCost, string CostSource);
public sealed record ProductionCostSummary(Guid ProductId, Guid BomId, string Version, decimal OutputQuantity, decimal MaterialCost, decimal CostPerOutputUnit, IReadOnlyList<ProductionCostLine> Lines);

/// <summary>Producción: listas de materiales, rutas, variantes, órdenes y sus movimientos.</summary>
internal static class ProductionEndpoints
{
    private const string Base = "/api/v1/sales/production";

    private static IResult Invalid(string detail) => Results.BadRequest(new { detail });

    /// <summary>Guarda; si choca con uno que ya existe, lo dice en vez de dar error.</summary>
    private static async Task<IResult?> SaveAsync(SalesDbContext db, string duplicated, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); return null; }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Results.Conflict(new { detail = duplicated });
        }
    }

    private static Task<bool> ProductExistsAsync(SalesDbContext db, ITenantContext tenant, Guid id, CancellationToken ct)
    {
        var productId = new ProductId(id);
        return db.Products.AnyAsync(x => x.TenantId == tenant.TenantId && x.Id == productId, ct);
    }

    private static async Task<bool> WouldCreateBomCycle(SalesDbContext db, Guid tenantId, Guid rootProductId, IEnumerable<Guid> components, CancellationToken ct)
    {
        var visited = new HashSet<Guid> { rootProductId };
        var pending = new Stack<Guid>(components.Where(x => x != Guid.Empty));
        while (pending.Count > 0)
        {
            var productId = pending.Pop();
            if (!visited.Add(productId)) continue;
            var next = await db.ProductionBoms.AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.ProductId == productId && x.IsActive)
                .SelectMany(x => x.Lines.Select(line => line.ComponentProductId))
                .ToListAsync(ct);
            foreach (var child in next)
            {
                if (child == rootProductId) return true;
                pending.Push(child);
            }
        }
        return false;
    }

    private static async Task<string?> BomProblemAsync(SalesDbContext db, ITenantContext tenant, Guid productId, ProductionBomRequest body, CancellationToken ct)
    {
        if (body.OutputQuantity <= 0 || string.IsNullOrWhiteSpace(body.Version) || string.IsNullOrWhiteSpace(body.Name)) return "Completá versión, nombre y cantidad de salida.";
        if (!await ProductExistsAsync(db, tenant, productId, ct)) return "El producto terminado no existe.";
        if (body.Lines.Count == 0) return "Agregá al menos un componente.";
        if (body.Lines.Any(x => x.Quantity <= 0 || x.ScrapPercent < 0 || string.IsNullOrWhiteSpace(x.Unit))) return "Cada componente lleva cantidad, unidad y una merma que no sea negativa.";
        if (body.Lines.Any(x => x.ComponentProductId == productId)) return "El producto terminado no puede ser componente de sí mismo.";
        if (body.Lines.GroupBy(x => new { x.ComponentProductId, Variant = (x.AppliesToVariant ?? "").Trim().ToLowerInvariant() }).Any(g => g.Count() > 1)) return "No repitas el mismo componente y variante dentro de la lista de materiales.";
        var ids = body.Lines.Select(x => new ProductId(x.ComponentProductId)).Distinct().ToList();
        if (await db.Products.CountAsync(x => x.TenantId == tenant.TenantId && ids.Contains(x.Id), ct) != ids.Count) return "Hay un componente sin elegir o que ya no existe.";
        if (await WouldCreateBomCycle(db, tenant.TenantId.Value, productId, body.Lines.Select(x => x.ComponentProductId), ct)) return "La estructura genera un ciclo entre productos.";
        return null;
    }

    private static List<ProductionBomLine> BomLines(Guid bomId, ProductionBomRequest body) => body.Lines
        .Select(x => ProductionBomLine.Create(bomId, x.ComponentProductId, x.Quantity, x.Unit, x.ScrapPercent, x.AppliesToVariant, x.IsOptional, x.SortOrder, x.SubstituteProductId)).ToList();

    private static async Task<string?> RouteProblemAsync(SalesDbContext db, ITenantContext tenant, Guid productId, ProductionRouteRequest body, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(body.Version) || string.IsNullOrWhiteSpace(body.Name) || body.Operations.Count == 0) return "Completá versión, nombre y al menos una operación.";
        if (body.Operations.Any(x => string.IsNullOrWhiteSpace(x.Name) || x.SetupMinutes < 0 || x.RunMinutesPerUnit < 0)) return "Cada operación lleva nombre y tiempos que no sean negativos.";
        if (!await ProductExistsAsync(db, tenant, productId, ct)) return "El producto no existe.";
        if (body.Operations.GroupBy(x => x.Sequence).Any(x => x.Count() > 1)) return "No repitas la secuencia de una operación.";
        var centerIds = body.Operations.Select(x => x.WorkCenterId).Distinct().ToList();
        if (await db.ProductionWorkCenters.CountAsync(x => x.TenantId == tenant.TenantId.Value && centerIds.Contains(x.Id) && x.IsActive, ct) != centerIds.Count) return "Hay centros de trabajo inválidos o inactivos.";
        return null;
    }

    private static List<ProductionOperation> Operations(Guid routeId, ProductionRouteRequest body) => body.Operations.OrderBy(x => x.Sequence)
        .Select(x => ProductionOperation.Create(routeId, x.WorkCenterId, x.Sequence, x.Code, x.Name, x.SetupMinutes, x.RunMinutesPerUnit, x.IsQualityCheckpoint)).ToList();

    public static void MapProduction(this IEndpointRouteBuilder sales)
    {
        MapBoms(sales);
        MapRoutes(sales);
        MapOrders(sales);

        sales.MapGet("/production/variants", async (Guid? productId, SalesDbContext db, ITenantContext tenant, CancellationToken ct) =>
            Results.Ok(await db.ProductionVariants.AsNoTracking().Where(x => x.TenantId == tenant.TenantId.Value && (!productId.HasValue || x.ProductId == productId)).OrderBy(x => x.Code).ToListAsync(ct)));
        sales.MapPost("/production/variants", async (ProductionVariantRequest body, SalesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Code) || string.IsNullOrWhiteSpace(body.Name)) return Invalid("Completá código y nombre de variante.");
            if (!await ProductExistsAsync(db, tenant, body.ProductId, ct)) return Invalid("El producto base no existe.");
            var variant = ProductionVariant.Create(tenant.TenantId.Value, body.ProductId, body.Code, body.Name, body.AttributesJson, DateTime.UtcNow);
            db.Add(variant);
            return await SaveAsync(db, "Ese producto ya tiene una variante con ese código.", ct) ?? Results.Created($"{Base}/variants/{variant.Id}", variant);
        });
    }

    private static void MapBoms(IEndpointRouteBuilder sales)
    {
        sales.MapGet("/production/boms", async (Guid? productId, SalesDbContext db, ITenantContext tenant, CancellationToken ct) =>
            Results.Ok(await db.ProductionBoms.AsNoTracking().Where(x => x.TenantId == tenant.TenantId.Value && (!productId.HasValue || x.ProductId == productId))
                .Include(x => x.Lines.OrderBy(l => l.SortOrder)).OrderBy(x => x.ProductId).ThenByDescending(x => x.IsActive).ThenByDescending(x => x.CreatedAtUtc).ToListAsync(ct)));
        sales.MapPost("/production/boms", async (ProductionBomRequest body, SalesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            if (await BomProblemAsync(db, tenant, body.ProductId, body, ct) is { } problem) return Invalid(problem);
            var now = DateTime.UtcNow;
            var bom = ProductionBom.Create(tenant.TenantId.Value, body.ProductId, body.Version, body.Name, body.Description, body.OutputQuantity, body.OutputUnit, now);
            bom.Update(body.Version, body.Name, body.Description, body.OutputQuantity, body.OutputUnit, body.IsActive, body.ValidFromUtc, body.ValidToUtc, now);
            bom.Lines.AddRange(BomLines(bom.Id, body));
            db.Add(bom);
            return await SaveAsync(db, "Ese producto ya tiene una lista de materiales con esa versión.", ct) ?? Results.Created($"{Base}/boms/{bom.Id}", bom);
        });
        sales.MapPut("/production/boms/{id:guid}", async (Guid id, ProductionBomRequest body, SalesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var bom = await db.ProductionBoms.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (bom is null) return Results.NotFound();
            // El producto de una lista no cambia: se controla el que tiene, no el que llega.
            if (await BomProblemAsync(db, tenant, bom.ProductId, body, ct) is { } problem) return Invalid(problem);
            bom.Update(body.Version, body.Name, body.Description, body.OutputQuantity, body.OutputUnit, body.IsActive, body.ValidFromUtc, body.ValidToUtc, DateTime.UtcNow);
            db.RemoveRange(bom.Lines);
            // Ya traen su Id: sin esto se tomarían como existentes y no habría nada que actualizar.
            db.AddRange(BomLines(bom.Id, body));
            return await SaveAsync(db, "Ese producto ya tiene una lista de materiales con esa versión.", ct) ?? Results.Ok(bom);
        });

        sales.MapGet("/production/costs/{productId:guid}", async (Guid productId, Guid? bomId, decimal? usdRate, SalesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var boms = db.ProductionBoms.AsNoTracking().Include(x => x.Lines.OrderBy(l => l.SortOrder)).Where(x => x.TenantId == tenant.TenantId.Value && x.ProductId == productId);
            var bom = await (bomId.HasValue ? boms.FirstOrDefaultAsync(x => x.Id == bomId.Value, ct) : boms.OrderByDescending(x => x.IsActive).ThenByDescending(x => x.CreatedAtUtc).FirstOrDefaultAsync(ct));
            if (bom is null) return Results.NotFound(new { detail = "Este producto todavía no tiene lista de materiales." });
            // La misma cuenta que Contabilidad y el informe anual: última compra o costo del producto, todo en pesos.
            var costs = await StockCosts.LoadAsync(db, tenant.TenantId, usdRate, ct);
            var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
            var lines = bom.Lines.Select(x =>
            {
                var (unit, source) = costs.At(x.ComponentProductId, today);
                return new ProductionCostLine(x.ComponentProductId, x.Quantity, x.ScrapPercent, unit, Math.Round(x.Quantity * (1 + x.ScrapPercent / 100m) * unit, 2, MidpointRounding.AwayFromZero), source);
            }).ToList();
            var total = lines.Sum(x => x.ExtendedCost);
            return Results.Ok(new ProductionCostSummary(productId, bom.Id, bom.Version, bom.OutputQuantity, total, Math.Round(total / bom.OutputQuantity, 2, MidpointRounding.AwayFromZero), lines));
        });
    }

    private static void MapRoutes(IEndpointRouteBuilder sales)
    {
        sales.MapGet("/production/work-centers", async (SalesDbContext db, ITenantContext tenant, CancellationToken ct) =>
            Results.Ok(await db.ProductionWorkCenters.AsNoTracking().Where(x => x.TenantId == tenant.TenantId.Value).OrderBy(x => x.Code).ToListAsync(ct)));
        sales.MapPost("/production/work-centers", async (ProductionWorkCenterRequest body, SalesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Code) || string.IsNullOrWhiteSpace(body.Name) || body.CapacityHoursPerDay <= 0) return Invalid("Completá código, nombre y capacidad del centro.");
            var center = ProductionWorkCenter.Create(tenant.TenantId.Value, body.Code, body.Name, body.CapacityHoursPerDay, DateTime.UtcNow, body.Description);
            db.Add(center);
            return await SaveAsync(db, "Ya hay un centro de trabajo con ese código.", ct) ?? Results.Created($"{Base}/work-centers/{center.Id}", center);
        });
        sales.MapGet("/production/routes", async (Guid? productId, SalesDbContext db, ITenantContext tenant, CancellationToken ct) =>
            Results.Ok(await db.ProductionRoutes.AsNoTracking().Include(x => x.Operations.OrderBy(o => o.Sequence)).Where(x => x.TenantId == tenant.TenantId.Value && (!productId.HasValue || x.ProductId == productId))
                .OrderBy(x => x.ProductId).ThenByDescending(x => x.CreatedAtUtc).ToListAsync(ct)));
        sales.MapPost("/production/routes", async (ProductionRouteRequest body, SalesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            if (await RouteProblemAsync(db, tenant, body.ProductId, body, ct) is { } problem) return Invalid(problem);
            var route = ProductionRoute.Create(tenant.TenantId.Value, body.ProductId, body.Version, body.Name, DateTime.UtcNow);
            route.Operations.AddRange(Operations(route.Id, body));
            db.Add(route);
            return await SaveAsync(db, "Ese producto ya tiene una ruta con esa versión.", ct) ?? Results.Created($"{Base}/routes/{route.Id}", route);
        });
        sales.MapPut("/production/routes/{id:guid}", async (Guid id, ProductionRouteRequest body, SalesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var route = await db.ProductionRoutes.Include(x => x.Operations).FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (route is null) return Results.NotFound();
            if (await RouteProblemAsync(db, tenant, route.ProductId, body, ct) is { } problem) return Invalid(problem);
            route.Update(body.Version, body.Name, body.IsActive, DateTime.UtcNow);
            db.RemoveRange(route.Operations);
            db.AddRange(Operations(route.Id, body));
            return await SaveAsync(db, "Ese producto ya tiene una ruta con esa versión.", ct) ?? Results.Ok(route);
        });
    }

    private static void MapOrders(IEndpointRouteBuilder sales)
    {
        sales.MapGet("/production/orders", async (ProductionOrderStatus? status, SalesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var query = db.ProductionOrders.AsNoTracking().Where(x => x.TenantId == tenant.TenantId.Value);
            if (status.HasValue) query = query.Where(x => x.Status == status.Value);
            return Results.Ok(await query.OrderByDescending(x => x.CreatedAtUtc).ToListAsync(ct));
        });
        sales.MapPost("/production/orders", async (ProductionOrderRequest body, SalesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            if (body.PlannedQuantity <= 0 || string.IsNullOrWhiteSpace(body.Unit)) return Invalid("Completá unidad y cantidad planificada.");
            if (body.PlannedEndUtc < body.PlannedStartUtc) return Invalid("La fecha de fin no puede ser anterior a la de inicio.");
            if (!await ProductExistsAsync(db, tenant, body.ProductId, ct)) return Invalid("El producto terminado no existe.");
            if (body.BomId.HasValue && !await db.ProductionBoms.AnyAsync(x => x.Id == body.BomId && x.TenantId == tenant.TenantId.Value && x.ProductId == body.ProductId, ct)) return Invalid("La lista de materiales no corresponde al producto.");
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var number = await db.NextNumberAsync(tenant.TenantId, DocumentKind.Production, ct);
            var order = ProductionOrder.Create(tenant.TenantId.Value, number, body.ProductId, body.BomId, body.PlannedQuantity, body.Unit, DateTime.UtcNow, body.PlannedStartUtc, body.PlannedEndUtc, body.Notes);
            db.Add(order);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.Created($"{Base}/orders/{order.Id}", order);
        });
        sales.MapPatch("/production/orders/{id:guid}/status", async (Guid id, ProductionOrderStatusRequest body, SalesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            if (!Enum.IsDefined(body.Status)) return Invalid("Ese estado no existe.");
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await StockLedger.LockAsync(db, tenant.TenantId, ct);
            var order = await db.ProductionOrders.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (order is null) return Results.NotFound();
            if (body.Status is ProductionOrderStatus.Draft or ProductionOrderStatus.Cancelled && await HasOpenMovementsAsync(db, order, ct))
                return Invalid(body.Status == ProductionOrderStatus.Cancelled
                    ? "La orden ya movió stock: devolvé los materiales que no se usaron, o dala por completada."
                    : "La orden ya movió stock: no puede volver a borrador.");
            try { order.ChangeStatus(body.Status, DateTime.UtcNow); }
            catch (InvalidOperationException ex) { return Invalid(ex.Message); }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.Ok(order);
        });

        sales.MapGet("/production/orders/{id:guid}/executions", async (Guid id, SalesDbContext db, ITenantContext tenant, CancellationToken ct) =>
            Results.Ok(await db.ProductionExecutionEntries.AsNoTracking().Where(x => x.TenantId == tenant.TenantId.Value && x.ProductionOrderId == id).OrderByDescending(x => x.CreatedAtUtc).ToListAsync(ct)));
        sales.MapPost("/production/orders/{id:guid}/executions", async (Guid id, ProductionExecutionRequest body, SalesDbContext db, ITenantContext tenant, HttpContext http, CancellationToken ct) =>
        {
            if (body.Quantity <= 0 || string.IsNullOrWhiteSpace(body.Unit)) return Invalid("Completá cantidad y unidad.");
            if (!Enum.IsDefined(body.Type)) return Invalid("Ese tipo de movimiento no existe.");
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            // De a uno por vez: dos cargas juntas no pisan lo producido ni el saldo.
            await StockLedger.LockAsync(db, tenant.TenantId, ct);
            var order = await db.ProductionOrders.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (order is null) return Results.NotFound();
            if (!order.AcceptsMovements) return Invalid(order.Status == ProductionOrderStatus.Draft
                ? "La orden está en borrador: pasala a planificada o liberada para registrar movimientos."
                : "La orden ya está cerrada: no acepta más movimientos.");
            if (!await ProductExistsAsync(db, tenant, body.ProductId, ct)) return Invalid("El producto no existe.");
            var finished = body.ProductId == order.ProductId;
            if (body.Type == ProductionExecutionType.Output && !finished) return Invalid("Como producto terminado solo entra el producto de la orden.");
            if (body.Type is ProductionExecutionType.Consumption or ProductionExecutionType.Return && finished) return Invalid("El producto de la orden no es un material: cargalo como producto terminado o merma.");
            if (body.Type == ProductionExecutionType.Return)
            {
                var consumed = await db.ProductionExecutionEntries.Where(x => x.TenantId == tenant.TenantId.Value && x.ProductionOrderId == id && x.ProductId == body.ProductId
                        && (x.Type == ProductionExecutionType.Consumption || x.Type == ProductionExecutionType.Return))
                    .SumAsync(x => x.Type == ProductionExecutionType.Consumption ? x.Quantity : -x.Quantity, ct);
                if (body.Quantity > consumed) return Invalid($"No se puede devolver más de lo que se consumió en esta orden ({consumed:0.####}).");
            }
            if (body.Type == ProductionExecutionType.Scrap && finished && body.Quantity > order.ProducedQuantity - order.ScrappedQuantity)
                return Invalid("La merma del producto terminado no puede superar lo producido: cargá primero lo que se fabricó.");

            var now = DateTime.UtcNow;
            var (sign, label) = body.Type switch
            {
                ProductionExecutionType.Consumption => (-1, "Consumo"),
                ProductionExecutionType.Return => (1, "Devolución"),
                ProductionExecutionType.Scrap => (-1, "Merma"),
                _ => (1, "Producto terminado")
            };
            // Lo que no lleva stock (servicios) queda anotado igual, sin mover nada. Si falta, queda en negativo como en el resto del sistema.
            await StockLedger.MoveAsync(db, tenant.TenantId, new StockChange(body.ProductId, "AdjustProduction", sign * body.Quantity, null, null, order.Id, "ProductionOrder", order.Number,
                http.User.FindFirst("name")?.Value ?? http.User.FindFirst("email")?.Value ?? "Producción", string.IsNullOrWhiteSpace(body.Notes) ? $"{label} · Orden {order.Number}" : $"{label} · Orden {order.Number} · {body.Notes.Trim()}",
                body.SerialNumbers, body.LotNumber), ct);
            order.Register(body.Type, body.ProductId, body.Quantity, now);
            var entry = ProductionExecutionEntry.Create(tenant.TenantId.Value, id, body.ProductId, body.Quantity, body.Unit, body.Type, body.LotNumber, body.SerialNumbers, body.Notes, now);
            db.Add(entry);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.Created($"{Base}/orders/{id}/executions/{entry.Id}", entry);
        });
    }

    /// <summary>Quedó stock movido sin deshacer: un consumo devuelto entero o un terminado dado de baja no cuentan.</summary>
    private static async Task<bool> HasOpenMovementsAsync(SalesDbContext db, ProductionOrder order, CancellationToken ct) =>
        (await db.ProductionExecutionEntries.AsNoTracking().Where(x => x.TenantId == order.TenantId && x.ProductionOrderId == order.Id).ToListAsync(ct))
            .GroupBy(x => x.ProductId)
            .Any(g => g.Sum(x => x.Type is ProductionExecutionType.Consumption or ProductionExecutionType.Scrap ? -x.Quantity : x.Quantity) != 0);
}
