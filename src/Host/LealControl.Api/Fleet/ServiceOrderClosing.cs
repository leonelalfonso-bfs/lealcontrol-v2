using System.Text.RegularExpressions;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Fleet.Infrastructure;
using LealControl.Modules.Sales.Application.Inventory;
using LealControl.Modules.Sales.Application.Orders;
using LealControl.Modules.Sales.Application.Orders.Models;
using LealControl.Modules.Sales.Application.Remitos;
using LealControl.Modules.Sales.Domain.Remitos;
using LealControl.Modules.Sales.Infrastructure.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Api.Fleet;

public sealed record ServiceOrderRemitoLine(Guid OrderLineId, decimal Quantity);
public sealed record CreateServiceOrderRemitoRequest(ServiceOrderRemitoLine[]? Lines);

/// <summary>Línea del pedido con lo que falta entregar. Los opcionales (repuestos posibles) no están.</summary>
public sealed record PendingOrderLine(Guid Id, Guid? ProductId, string Description, decimal Ordered, decimal Delivered, decimal Pending);

public sealed record ServiceOrderRemitoPreview(bool Ready, string? Problem, Guid? SalesOrderId, string? SalesOrderNumber, PendingOrderLine[] OrderLines);

public sealed record CompleteServiceOrderRequest(string? WorkPerformed, string? Observations = null, ServiceOrderItemWrite[]? Items = null);
public sealed record ServiceOrderReasonRequest(string? Reason);

/// <summary>Un repuesto con su precio. AgreedPrice es el del pedido (con sus descuentos), si estaba cotizado.</summary>
public sealed record ClosingItem(Guid Id, Guid? ProductId, string Code, string Description, decimal Quantity, string Unit, string? SerialNumbers,
    bool Billable, decimal? UnitPrice, decimal DiscountPercent, decimal? TaxRate, bool Quoted, decimal? AgreedPrice);

/// <summary>Lo que ve quien cierra: repuestos con precios y el neto del pedido, para avisar si se pasa.</summary>
public sealed record ServiceOrderClosingView(string Currency, decimal? OrderNet, string? CustomerPurchaseOrder, bool PartsEditable, ClosingItem[] Items);

/// <summary>
/// El circuito de una orden de servicio con Ventas. Vive en el host porque une Flota (la orden) con Ventas (remito y stock).
/// El remito sale antes del trabajo, con los servicios del pedido, y queda "En servicio". Quien cierra la orden carga lo
/// usado y revisa los precios: ahí se suman los repuestos al remito, sale su stock y se puede facturar.
/// </summary>
public static class ServiceOrderClosingEndpoints
{
    private static IResult Problem(string message) => Results.BadRequest(new { detail = message });

    /// <summary>La misma clave que usa Ventas para el saldo de un pedido (producto, o descripción sin número de serie).</summary>
    private static string DeliveryKey(Guid? productId, string description)
    {
        if (productId is Guid id && id != Guid.Empty) return "P:" + id.ToString("N");
        var clean = Regex.Replace(description ?? "", @"\s*\(S/N:.*\)\s*$", "", RegexOptions.IgnoreCase).Trim();
        return "D:" + clean.ToUpperInvariant();
    }

    private static decimal Net(decimal price, decimal discountPercent) => price * (100 - discountPercent) / 100;

    private static string UserName(HttpContext http) => http.User.FindFirst("name")?.Value ?? "";

    /// <summary>La orden, bloqueada hasta terminar la transacción: dos personas no la cierran a la vez.</summary>
    private static async Task<ServiceOrder?> LockAsync(FleetDbContext fleet, Guid tenantId, Guid id, CancellationToken ct)
    {
        await fleet.Database.ExecuteSqlInterpolatedAsync(
            $@"SELECT 1 FROM fleet.""ServiceOrders"" WHERE ""Id"" = {id} AND ""TenantId"" = {tenantId} FOR UPDATE", ct);
        return await fleet.ServiceOrders.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
    }

    private static Task<string?> RemitoStatusAsync(SalesDbContext sales, Guid tenantId, Guid remitoId, CancellationToken ct) =>
        sales.Remitos.AsNoTracking().Where(r => r.TenantId == new TenantId(tenantId) && r.Id == remitoId).Select(r => (string?)r.Status).FirstOrDefaultAsync(ct);

    private static async Task<(ServiceOrderRemitoPreview Preview, ServiceOrder? Order)> PreviewAsync(
        Guid id, FleetDbContext fleet, SalesDbContext sales, ISender sender, Guid tenantId, CancellationToken ct)
    {
        var o = await fleet.ServiceOrders.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
        if (o is null) return (new ServiceOrderRemitoPreview(false, "Orden no encontrada.", null, null, []), null);

        string? problem = o.RemitoId is not null ? $"La orden ya tiene el remito {o.RemitoNumber}."
            : o.Status == ServiceOrderStatus.Completed ? "La orden está cerrada. Para hacerle el remito, reabrila."
            : o.Status is ServiceOrderStatus.Pending or ServiceOrderStatus.Cancelled ? "Solo se genera el remito de una orden programada o en curso."
            : o.CustomerId is null ? "Para generar el remito, la orden tiene que tener un cliente de la base o un pedido de venta."
            : null;

        var lines = new List<PendingOrderLine>();
        if (o.SalesOrderId is { } salesOrderId)
        {
            var order = await sender.Send(new GetOrderQuery(salesOrderId), ct);
            if (!order.IsSuccess) problem ??= "No se encontró el pedido de venta.";
            else
            {
                var delivered = (await sales.Remitos.AsNoTracking().Include(r => r.Items)
                        .Where(r => r.TenantId == new TenantId(tenantId) && r.OrderId == salesOrderId && r.Status != "Cancelled").ToListAsync(ct))
                    .SelectMany(r => r.Items).Where(i => !i.UsedInService)
                    .GroupBy(i => DeliveryKey(i.ProductId, i.Description))
                    .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
                foreach (var line in order.Value.Lines.Where(l => !l.IsOptional))
                {
                    var key = DeliveryKey(line.ProductId, line.Description);
                    var done = Math.Min(line.Quantity, delivered.GetValueOrDefault(key));
                    delivered[key] = delivered.GetValueOrDefault(key) - done;
                    lines.Add(new PendingOrderLine(line.Id, line.ProductId, line.Description, line.Quantity, done, line.Quantity - done));
                }
            }
        }
        return (new ServiceOrderRemitoPreview(problem is null, problem, o.SalesOrderId, o.SalesOrderNumber, lines.ToArray()), o);
    }

    /// <summary>Precio pactado (neto de descuentos) de los repuestos posibles del pedido.</summary>
    private static Dictionary<string, decimal> AgreedPrices(OrderDto? order) =>
        (order?.Lines ?? []).Where(l => l.IsOptional).GroupBy(l => DeliveryKey(l.ProductId, l.Description))
            .ToDictionary(g => g.Key, g => Net(Net(g.First().UnitPrice, g.First().DiscountPercent), order!.DiscountPercent));

    private static async Task<OrderDto?> SalesOrderAsync(ServiceOrder o, ISender sender, CancellationToken ct) =>
        o.SalesOrderId is { } id && await sender.Send(new GetOrderQuery(id), ct) is { IsSuccess: true } found ? found.Value : null;

    public static void MapServiceOrderClosing(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/sales/service-orders").WithTags("Service orders").RequireAuthorization();

        group.MapGet("/{id:guid}/remito-preview", async (Guid id, FleetDbContext fleet, SalesDbContext sales, ISender sender, ITenantContext tenant, CancellationToken ct) =>
        {
            var (preview, order) = await PreviewAsync(id, fleet, sales, sender, tenant.TenantId.Value, ct);
            return order is null ? Results.NotFound(new { detail = "Orden no encontrada." }) : Results.Ok(preview);
        });

        // Remito previo: solo los servicios (o lo que se entrega) del pedido. Los repuestos se suman al cerrar.
        group.MapPost("/{id:guid}/remito", async (Guid id, CreateServiceOrderRemitoRequest req, HttpContext http, FleetDbContext fleet, SalesDbContext sales,
            ISender sender, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            await using var transaction = await fleet.Database.BeginTransactionAsync(ct);
            await LockAsync(fleet, tenantId, id, ct);
            var (preview, o) = await PreviewAsync(id, fleet, sales, sender, tenantId, ct);
            if (o is null) return Results.NotFound(new { detail = "Orden no encontrada." });
            if (!preview.Ready) return Problem(preview.Problem!);

            var code = FleetServiceOrders.Code(o.Number);
            var remitoItems = new List<RemitoItemWriteDto>();
            if (o.SalesOrderId is not null)
            {
                var products = await sales.Products.AsNoTracking().Where(p => p.TenantId == new TenantId(tenantId))
                    .Select(p => new { Id = p.Id.Value, p.Code }).ToDictionaryAsync(p => p.Id, p => p.Code, ct);
                foreach (var line in req.Lines ?? [])
                {
                    if (line.Quantity <= 0) continue;
                    var pending = preview.OrderLines.FirstOrDefault(l => l.Id == line.OrderLineId);
                    if (pending is null) return Problem("Hay una línea que no es del pedido.");
                    if (line.Quantity > pending.Pending) return Problem($"\"{pending.Description}\": quedan {pending.Pending:0.##} por entregar.");
                    var productCode = pending.ProductId is { } pid && products.TryGetValue(pid, out var found) ? found : "ITEM";
                    remitoItems.Add(new RemitoItemWriteDto(pending.ProductId, productCode, pending.Description, line.Quantity, "UN"));
                }
            }
            else
            {
                var text = o.Description.Length > 200 ? o.Description[..200] + "…" : o.Description;
                // El trabajo en garantía, de cortesía o interno no se cobra.
                remitoItems.Add(new RemitoItemWriteDto(null, "SERV", $"Servicio {code}: {text}", 1, "UN", o.NoOrderReason is null or NoSalesOrderReason.Visit));
            }
            if (remitoItems.Count == 0) return Problem("Elegí al menos una línea del pedido para el remito.");

            // Si un intento anterior creó el remito pero no llegó a marcar la orden, se reutiliza.
            var marker = $"[{o.Id}]";
            var existing = await sales.Remitos.AsNoTracking()
                .Where(r => r.TenantId == new TenantId(tenantId) && r.Status != "Cancelled" && r.Notes != null && r.Notes.Contains(marker))
                .Select(r => new { r.Id, r.RemitoNumber }).FirstOrDefaultAsync(ct);
            if (existing is not null) (o.RemitoId, o.RemitoNumber) = (existing.Id, existing.RemitoNumber);
            else
            {
                var document = await fleet.Database
                    .SqlQuery<string>($@"SELECT COALESCE(document_number, '') AS ""Value"" FROM crm.customers WHERE ""Id"" = {o.CustomerId!.Value}")
                    .FirstOrDefaultAsync(ct) ?? "";
                var vehicles = o.VehicleIds.Length == 0 ? null : await fleet.Vehicles.AsNoTracking()
                    .Where(v => o.VehicleIds.Contains(v.Id)).Select(v => v.Plate != "" ? v.Plate : v.InternalCode ?? "").ToListAsync(ct);
                // Día civil de Argentina (UTC-3).
                var deliveryDate = DateTime.SpecifyKind((o.EndUtc ?? clock.GetUtcNow().UtcDateTime).AddHours(-3).Date, DateTimeKind.Utc);
                var created = await sender.Send(new CreateRemitoCommand(
                    o.SalesOrderId, o.CustomerId.Value, o.CustomerName, document, o.Location, deliveryDate,
                    vehicles is { Count: > 0 } ? "Unidades: " + string.Join(", ", vehicles) : null, null,
                    $"Orden de servicio {code} {marker}", remitoItems, ForService: true), ct);
                if (!created.IsSuccess) return Problem(created.Error.Message);
                (o.RemitoId, o.RemitoNumber) = (created.Value.Id, created.Value.RemitoNumber);
            }
            o.RemitoGenerated = true;
            FleetServiceOrders.Log(fleet, o, http, clock.GetUtcNow(), $"Remito {o.RemitoNumber} emitido, para llevar al servicio.");
            await fleet.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.Ok(new { o.RemitoId, o.RemitoNumber });
        });

        group.MapGet("/{id:guid}/closing", async (Guid id, FleetDbContext fleet, ISender sender, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var o = await fleet.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (o is null) return Results.NotFound(new { detail = "Orden no encontrada." });
            var items = await fleet.ServiceOrderItems.AsNoTracking().Where(i => i.TenantId == tenantId && i.ServiceOrderId == id).OrderBy(i => i.Position).ToListAsync(ct);
            var order = await SalesOrderAsync(o, sender, ct);
            var agreed = AgreedPrices(order);
            var editable = o.Status is not (ServiceOrderStatus.Completed or ServiceOrderStatus.Cancelled) && o.StockAppliedAtUtc is null && (o.RemitoId is null || o.RemitoGenerated);
            return Results.Ok(new ServiceOrderClosingView(order?.Currency ?? "ARS", order is null ? null : Math.Round(Net(order.Subtotal, order.DiscountPercent), 2),
                order?.CustomerPurchaseOrder, editable,
                items.Select(i => new ClosingItem(i.Id, i.ProductId, i.Code, i.Description, i.Quantity, i.Unit, i.SerialNumbers, i.Billable, i.UnitPrice,
                    i.DiscountPercent, i.TaxRate, i.Quoted, agreed.TryGetValue(DeliveryKey(i.ProductId, i.Description), out var price) ? Math.Round(price, 4) : null)).ToArray()));
        });

        // Cierre y revisión en un solo paso: lo usado queda en el remito, sale del stock y se puede facturar.
        group.MapPost("/{id:guid}/complete", async (Guid id, CompleteServiceOrderRequest req, HttpContext http, FleetDbContext fleet, SalesDbContext sales,
            ISender sender, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var now = clock.GetUtcNow();
            await using var transaction = await fleet.Database.BeginTransactionAsync(ct);
            var o = await LockAsync(fleet, tenantId, id, ct);
            if (o is null) return Results.NotFound(new { detail = "Orden no encontrada." });
            if (o.Status is not (ServiceOrderStatus.Scheduled or ServiceOrderStatus.InProgress)) return Problem("Solo se cierra una orden programada o en curso.");
            if (string.IsNullOrWhiteSpace(req.WorkPerformed)) return Problem("Contá qué trabajo se hizo.");
            if (req.WorkPerformed.Trim().Length > 4000 || (req.Observations ?? "").Trim().Length > 2000) return Problem("El texto es demasiado largo.");
            if (o.NoOrderReason == NoSalesOrderReason.Warranty && o.RemitoId is null) return Problem("Una garantía se termina con su remito: elegilo o generalo desde la orden.");

            // El remito vinculado de una garantía y las órdenes del circuito anterior ya movieron su stock.
            var settled = o.StockAppliedAtUtc is not null || (o.RemitoId is not null && !o.RemitoGenerated);
            var log = new List<string>();
            if (!settled)
            {
                if (req.Items is not null)
                {
                    if (await FleetServiceOrders.SetItemsAsync(fleet, tenantId, id, req.Items, ct) is { } error) return Problem(error);
                    await fleet.SaveChangesAsync(ct);
                }
                var used = await fleet.ServiceOrderItems.Where(i => i.TenantId == tenantId && i.ServiceOrderId == id && i.Quantity > 0).OrderBy(i => i.Position).ToListAsync(ct);
                var isInternal = o.NoOrderReason == NoSalesOrderReason.Internal;
                if (used.Count > 0 && o.RemitoId is null && !isInternal) return Problem("Se usaron repuestos: generá primero el remito de la orden, así quedan en él.");
                if (isInternal) foreach (var i in used) i.Billable = false;
                if (used.FirstOrDefault(i => i.Billable && i.UnitPrice is not > 0) is { } missing) return Problem($"\"{missing.Description}\" no tiene precio: cargalo, o marcá que no se cobra.");
                if (used.FirstOrDefault(i => i.Billable && i.TaxRate is null) is { } noTax) return Problem($"\"{noTax.Description}\" no tiene IVA.");

                var agreed = AgreedPrices(await SalesOrderAsync(o, sender, ct));
                foreach (var i in used)
                {
                    var had = agreed.TryGetValue(DeliveryKey(i.ProductId, i.Description), out var price);
                    var charged = Net(i.UnitPrice ?? 0, i.DiscountPercent);
                    log.Add($"{i.Quantity:0.##} {i.Description}" + (!i.Billable ? " (sin cargo)"
                        : !had ? $" a {charged:0.00} (no estaba cotizado)"
                        : Math.Abs(charged - price) >= 0.01m ? $" a {charged:0.00} (pactado {price:0.00})" : ""));
                }

                if (o.RemitoId is { } remitoId)
                {
                    // Un intento anterior pudo cerrar el remito sin llegar a guardar la orden: se deshace y se cierra con lo de ahora.
                    if (await RemitoStatusAsync(sales, tenantId, remitoId, ct) == Remito.DeliveredStatus
                        && await sender.Send(new ReopenServiceRemitoCommand(remitoId, UserName(http), "se repite un cierre incompleto"), ct) is { IsSuccess: false } undo)
                        return Problem(undo.Error.Message);
                    var closed = await sender.Send(new CloseServiceRemitoCommand(remitoId, UserName(http), used.Select(i =>
                        new ServicePartWriteDto(i.ProductId, i.Code, i.Description, i.Quantity, i.Unit, i.SerialNumbers, i.Billable, i.UnitPrice, i.DiscountPercent, i.TaxRate)).ToList()), ct);
                    if (!closed.IsSuccess) return Problem(closed.Error.Message);
                }
                else if (used.Where(i => i.ProductId is not null).ToList() is { Count: > 0 } consumed)
                {
                    var code = FleetServiceOrders.Code(o.Number);
                    var result = await sender.Send(new ConsumeStockCommand(o.Id, "ServiceOrder", code, $"Trabajo interno {code}", UserName(http),
                        consumed.Select(i => new ConsumeStockItem(i.ProductId!.Value, i.Quantity, i.SerialNumbers)).ToList()), ct);
                    if (!result.IsSuccess) return Problem(result.Error.Message);
                }
                if (used.Count > 0 || o.RemitoId is not null) o.StockAppliedAtUtc = now.UtcDateTime;
                o.ClosedBy = UserName(http);
            }

            o.Status = ServiceOrderStatus.Completed;
            o.WorkPerformed = req.WorkPerformed.Trim();
            o.Observations = string.IsNullOrWhiteSpace(req.Observations) ? null : req.Observations.Trim();
            o.CompletedAtUtc = now.UtcDateTime;
            FleetServiceOrders.Log(fleet, o, http, now, settled ? "Orden cerrada." : log.Count == 0 ? "Orden cerrada, sin repuestos usados." : $"Orden cerrada. Repuestos: {string.Join("; ", log)}.");
            await fleet.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return await FleetServiceOrders.ViewAsync(fleet, tenantId, o, clock, ct);
        });

        // Corregir un cierre: solo mientras no esté facturado. Devuelve el stock y deja el motivo.
        group.MapPost("/{id:guid}/reopen", async (Guid id, ServiceOrderReasonRequest req, HttpContext http, FleetDbContext fleet, SalesDbContext sales,
            ISender sender, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            if (string.IsNullOrWhiteSpace(req.Reason)) return Problem("Contá por qué se reabre.");
            await using var transaction = await fleet.Database.BeginTransactionAsync(ct);
            var o = await LockAsync(fleet, tenantId, id, ct);
            if (o is null) return Results.NotFound(new { detail = "Orden no encontrada." });
            if (o.Status != ServiceOrderStatus.Completed) return Problem("Solo se reabre una orden cerrada.");
            if (o.StockAppliedAtUtc is not null && o.ClosedBy is null) return Problem("Esta orden se cerró con el circuito anterior y no se puede reabrir.");
            if (o.StockAppliedAtUtc is not null && o.RemitoId is null) return Problem("Los repuestos de este trabajo interno ya salieron como consumo: corregilos con un ajuste en Inventario.");
            if (o.RemitoGenerated && o.RemitoId is { } remitoId && await RemitoStatusAsync(sales, tenantId, remitoId, ct) != Remito.InService)
            {
                var reopened = await sender.Send(new ReopenServiceRemitoCommand(remitoId, UserName(http), req.Reason.Trim()), ct);
                if (!reopened.IsSuccess) return Problem(reopened.Error.Message);
            }
            o.Status = o.StartUtc is null ? ServiceOrderStatus.Pending : ServiceOrderStatus.InProgress;
            o.StockAppliedAtUtc = null;
            o.CompletedAtUtc = null;
            o.ClosedBy = null;
            FleetServiceOrders.Log(fleet, o, http, clock.GetUtcNow(), $"Orden reabierta: {req.Reason.Trim()}");
            await fleet.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return await FleetServiceOrders.ViewAsync(fleet, tenantId, o, clock, ct);
        });

        // Cancelar anula también el remito que se había emitido para llevar.
        group.MapPost("/{id:guid}/cancel", async (Guid id, ServiceOrderReasonRequest req, HttpContext http, FleetDbContext fleet, SalesDbContext sales,
            ISender sender, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            if (string.IsNullOrWhiteSpace(req.Reason)) return Problem("Contá por qué se cancela.");
            await using var transaction = await fleet.Database.BeginTransactionAsync(ct);
            var o = await LockAsync(fleet, tenantId, id, ct);
            if (o is null) return Results.NotFound(new { detail = "Orden no encontrada." });
            if (o.Status == ServiceOrderStatus.Completed) return Problem("Una orden terminada no se cancela.");
            if (o.Status == ServiceOrderStatus.Cancelled) return Problem("La orden ya está cancelada.");
            var voided = false;
            if (o.RemitoGenerated && o.RemitoId is { } remitoId && await RemitoStatusAsync(sales, tenantId, remitoId, ct) == Remito.InService)
            {
                var cancelled = await sender.Send(new CancelServiceRemitoCommand(remitoId, UserName(http), req.Reason.Trim()), ct);
                if (!cancelled.IsSuccess) return Problem(cancelled.Error.Message);
                voided = true;
            }
            o.Status = ServiceOrderStatus.Cancelled;
            FleetServiceOrders.Log(fleet, o, http, clock.GetUtcNow(), $"Orden cancelada{(voided ? $" y remito {o.RemitoNumber} anulado" : "")}: {req.Reason.Trim()}");
            await fleet.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return await FleetServiceOrders.ViewAsync(fleet, tenantId, o, clock, ct);
        });
    }
}
