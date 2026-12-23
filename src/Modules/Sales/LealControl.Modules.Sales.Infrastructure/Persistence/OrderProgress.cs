using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Crm.Contracts.Opportunities;
using LealControl.Modules.Sales.Application.Orders;
using LealControl.Modules.Sales.Domain.Orders;
using LealControl.Modules.Sales.Domain.Remitos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LealControl.Modules.Sales.Infrastructure.Persistence;

/// <summary>Calcula el avance de los pedidos desde sus remitos y facturas, y mueve su estado.</summary>
internal sealed class OrderProgress(SalesDbContext db, ITenantContext tenant, IOpportunityQuoteSync crm, ILogger<OrderProgress> logger) : IOrderProgress
{
    private sealed class Tally
    {
        public decimal Remitted, Completed, Direct, ViaRemito, Free, AfterInvoice;
        public OrderKeyProgress Build() => new(Remitted, Completed, Direct + ViaRemito, Free, Math.Max(0m, Direct - AfterInvoice));
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<string, OrderKeyProgress>>> ForAsync(
        IReadOnlyCollection<Order> orders, CancellationToken ct)
    {
        var tenantId = tenant.TenantId;
        var ids = orders.Select(o => o.Id.Value).Distinct().ToList();
        var tallies = ids.ToDictionary(id => id, _ => new Dictionary<string, Tally>());
        Tally At(Guid orderId, string key)
        {
            var order = tallies[orderId];
            if (!order.TryGetValue(key, out var t)) order[key] = t = new Tally();
            return t;
        }

        var remitos = await db.Remitos.AsNoTracking().Include(r => r.Items)
            .Where(r => r.TenantId == tenantId && r.OrderId != null && ids.Contains(r.OrderId.Value) && r.Status != "Cancelled")
            .ToListAsync(ct);
        var remitoIds = remitos.Select(r => r.Id).ToList();
        var returned = (await db.RemitoReturns.AsNoTracking().Include(r => r.Items)
                .Where(r => r.TenantId == tenantId && remitoIds.Contains(r.RemitoId)).ToListAsync(ct))
            .SelectMany(r => r.Items).GroupBy(i => i.RemitoItemId).ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
        foreach (var remito in remitos)
        {
            // Los repuestos usados en el servicio no son renglones a entregar del pedido.
            foreach (var item in remito.Items.Where(i => !i.UsedInService))
            {
                var quantity = item.Quantity - returned.GetValueOrDefault(item.Id);
                var tally = At(remito.OrderId!.Value, OrderLineKey.For(item.ProductId, item.Description));
                tally.Remitted += quantity;
                if (remito.Status != Remito.InService) tally.Completed += quantity;
                if (item.AlreadyInvoiced) tally.AfterInvoice += quantity;
                else if (!item.Billable) tally.Free += quantity;
                else if (remito.InvoiceId.HasValue) tally.ViaRemito += quantity;
            }
        }

        // Facturas hechas directo desde el pedido. Los borradores también cuentan: no se factura dos veces lo mismo.
        var invoices = await db.Invoices.AsNoTracking().Include(i => i.Items)
            .Where(i => i.TenantId == tenantId && i.OrderId != null && ids.Contains(i.OrderId.Value) && i.RemitoId == null
                && i.AssociatedInvoiceId == null && i.Status != "Cancelled" && i.Status != "Rejected")
            .ToListAsync(ct);
        var invoiceIds = invoices.Select(i => (Guid?)i.Id).ToList();
        var credited = (await db.Invoices.AsNoTracking()
                .Where(n => n.TenantId == tenantId && invoiceIds.Contains(n.AssociatedInvoiceId) && n.Status == "Authorized"
                    && n.InvoiceType.StartsWith("NC") && n.ExchangeDifferenceImputationId == null)
                .Select(n => new { n.AssociatedInvoiceId, n.Total }).ToListAsync(ct))
            .GroupBy(n => n.AssociatedInvoiceId!.Value).ToDictionary(g => g.Key, g => g.Sum(n => n.Total));
        var lineKeys = orders.SelectMany(o => o.Lines).ToDictionary(l => l.Id.Value, OrderLineKey.For);
        foreach (var invoice in invoices)
        {
            // Una factura anulada por completo con su nota de crédito deja el pedido otra vez por facturar.
            if (invoice.Total > 0m && credited.GetValueOrDefault(invoice.Id) >= invoice.Total) continue;
            foreach (var item in invoice.Items.Where(i => i.RemitoItemId is null))
                At(invoice.OrderId!.Value, item.OrderLineId is { } line && lineKeys.TryGetValue(line, out var key)
                    ? key : OrderLineKey.For(item.ProductId, item.Description)).Direct += item.Quantity;
        }
        return tallies.ToDictionary(t => t.Key,
            t => (IReadOnlyDictionary<string, OrderKeyProgress>)t.Value.ToDictionary(k => k.Key, k => k.Value.Build()));
    }

    /// <summary>
    /// Pone el pedido en el estado que corresponde a sus remitos y facturas. Se llama después de guardar el documento.
    /// </summary>
    /// <param name="undone">Se anuló, descartó o devolvió algo: el pedido puede volver atrás.</param>
    public async Task RefreshAsync(Guid? orderId, bool undone, CancellationToken ct)
    {
        if (orderId is not { } id) return;
        var tenantId = tenant.TenantId;
        var order = await db.Orders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == new OrderId(id) && o.TenantId == tenantId, ct);
        if (order is null) return;
        var progress = (await ForAsync([order], ct))[id];
        var wasDraft = order.Status == OrderStatus.Draft;
        if (!order.ApplyProgress(progress.ToDictionary(p => p.Key, p => (p.Value.Completed, p.Value.Settled)), undone, DateTime.UtcNow)) return;
        await db.SaveChangesAsync(ct);
        if (!wasDraft || order.OpportunityId is not { } opportunityId) return;
        try
        {
            await crm.MarkWonAsync(opportunityId, order.Total, order.Currency, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "El pedido {OrderNumber} avanzó, pero falló la sincronización con CRM.", order.OrderNumber);
        }
    }

    public Task LockAsync(Guid orderId, CancellationToken ct) => db.Database.ExecuteSqlInterpolatedAsync(
        $@"SELECT 1 FROM sales.orders WHERE ""Id"" = {orderId} AND ""TenantId"" = {tenant.TenantId.Value} FOR UPDATE", ct);
}
