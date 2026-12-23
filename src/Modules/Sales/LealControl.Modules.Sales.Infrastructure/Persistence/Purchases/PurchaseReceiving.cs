using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Sales.Application.Purchases;
using LealControl.Modules.Sales.Domain.Products;
using LealControl.Modules.Sales.Domain.Purchases;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LealControl.Modules.Sales.Infrastructure.Persistence.Purchases;

public sealed class PurchaseInvoiceReceptionConfiguration : IEntityTypeConfiguration<PurchaseInvoiceReception>
{
    public void Configure(EntityTypeBuilder<PurchaseInvoiceReception> builder)
    {
        builder.ToTable("purchase_invoice_receptions", "purchases");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.TenantId).HasConversion(id => id.Value, value => new TenantId(value));
        builder.HasIndex(x => new { x.PurchaseInvoiceId, x.ReceptionId }).IsUnique();
        builder.HasIndex(x => x.ReceptionId);
    }
}

/// <summary>Lo pedido, lo facturado y lo recibido, renglón por renglón.</summary>
internal static class PurchaseReceiving
{
    public static bool Same(Guid? productA, string? codeA, Guid? productB, string? codeB) =>
        productA is { } a && a != Guid.Empty && productB is { } b && b != Guid.Empty
            ? a == b
            : !string.IsNullOrWhiteSpace(codeA) && string.Equals(codeA.Trim(), codeB?.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Los renglones de la orden que corresponden: el elegido primero y después los del mismo producto.</summary>
    private static List<PurchaseOrderItem> Lines(PurchaseOrder order, Guid? orderItemId, Guid? productId, string? code)
    {
        var chosen = order.Items.FirstOrDefault(i => i.Id == orderItemId);
        var lines = order.Items.Where(i => i != chosen && Same(i.ProductId, i.Code, productId, code)).ToList();
        if (chosen is not null) lines.Insert(0, chosen);
        return lines;
    }

    /// <summary>Anota lo recibido en la orden y devuelve lo que sobró (llegó de más, o no estaba pedido).</summary>
    public static decimal Receive(PurchaseOrder order, Guid? orderItemId, Guid? productId, string? code, decimal quantity)
    {
        var lines = Lines(order, orderItemId, productId, code);
        foreach (var line in lines)
        {
            var take = Math.Min(quantity, Math.Max(0, line.Quantity - line.ReceivedQuantity));
            line.RecordReceived(take);
            quantity -= take;
        }
        // Lo que llegó de más también queda anotado: es lo que realmente entró.
        if (quantity > 0 && lines.Count > 0) lines[0].RecordReceived(quantity);
        return quantity;
    }

    public static void Release(PurchaseOrder order, Guid? orderItemId, Guid? productId, string? code, decimal quantity)
    {
        foreach (var line in Lines(order, orderItemId, productId, code))
        {
            var take = Math.Min(quantity, line.ReceivedQuantity);
            line.RecordReceived(-take);
            quantity -= take;
        }
    }

    /// <summary>Completa cuando llegó cada renglón, no cuando suman las cantidades. Los servicios no se esperan.</summary>
    public static void RefreshStatus(PurchaseOrder order, IReadOnlySet<Guid> withoutStock)
    {
        if (order.Status == "Cancelled") return;
        var goods = order.Items.Where(i => i.ProductId is not { } p || !withoutStock.Contains(p)).ToList();
        if (goods.Count == 0) goods = order.Items.ToList();
        order.ChangeStatus(goods.Count > 0 && goods.All(i => i.ReceivedQuantity >= i.Quantity) ? "Received"
            : order.Items.Any(i => i.ReceivedQuantity > 0) ? "PartiallyReceived" : "Sent");
    }

    public static async Task<HashSet<Guid>> WithoutStockAsync(SalesDbContext db, TenantId tenantId, IEnumerable<Guid?> productIds, CancellationToken ct)
    {
        var ids = productIds.Where(p => p is not null).Select(p => new ProductId(p!.Value)).Distinct().ToList();
        if (ids.Count == 0) return [];
        return (await db.Products.AsNoTracking().Where(p => p.TenantId == tenantId && ids.Contains(p.Id))
            .ToListAsync(ct)).Where(p => !StockLedger.Tracks(p)).Select(p => p.Id.Value).ToHashSet();
    }

    /// <summary>Las recepciones vigentes de cada factura, en el orden en que llegaron.</summary>
    public static async Task<ILookup<Guid, PurchaseReception>> ReceptionsOfAsync(SalesDbContext db, TenantId tenantId, IReadOnlyCollection<Guid> invoiceIds, CancellationToken ct)
    {
        var links = await db.Set<PurchaseInvoiceReception>().AsNoTracking()
            .Where(l => l.TenantId == tenantId && invoiceIds.Contains(l.PurchaseInvoiceId)).ToListAsync(ct);
        var ids = links.Select(l => l.ReceptionId).Distinct().ToList();
        var receptions = ids.Count == 0 ? [] : await db.Set<PurchaseReception>().AsNoTracking().Include(r => r.Items)
            .Where(r => r.TenantId == tenantId && ids.Contains(r.Id) && r.Status != "Cancelled").ToListAsync(ct);
        return links.Join(receptions, l => l.ReceptionId, r => r.Id, (l, r) => (l.PurchaseInvoiceId, Reception: r))
            .OrderBy(x => x.Reception.CreatedAtUtc).ToLookup(x => x.PurchaseInvoiceId, x => x.Reception);
    }

    /// <summary>Las facturas vigentes de cada recepción.</summary>
    public static async Task<ILookup<Guid, PurchaseDocumentRef>> InvoicesOfAsync(SalesDbContext db, TenantId tenantId, IReadOnlyCollection<Guid> receptionIds, CancellationToken ct) =>
        (await (from l in db.Set<PurchaseInvoiceReception>().AsNoTracking()
                join i in db.Set<PurchaseInvoice>().AsNoTracking() on l.PurchaseInvoiceId equals i.Id
                where l.TenantId == tenantId && receptionIds.Contains(l.ReceptionId) && i.Status != "Cancelled"
                select new { l.ReceptionId, i.Id, i.InvoiceType, i.FormattedNumber }).ToListAsync(ct))
        .ToLookup(x => x.ReceptionId, x => new PurchaseDocumentRef(x.Id, $"{x.InvoiceType} {x.FormattedNumber}"));

    /// <summary>Lo ya recibido de un renglón de la factura (si el producto se repite, se reparte en orden).</summary>
    public static Dictionary<Guid, decimal> ReceivedByLine(PurchaseInvoice invoice, IEnumerable<PurchaseReception> receptions)
    {
        var result = invoice.Items.ToDictionary(i => i.Id, _ => 0m);
        foreach (var item in receptions.SelectMany(r => r.Items))
        {
            var left = item.Quantity;
            var lines = invoice.Items.Where(i => Same(i.ProductId, i.Code, item.ProductId, item.Code)).ToList();
            foreach (var line in lines)
            {
                var take = Math.Min(left, Math.Max(0, line.Quantity - result[line.Id]));
                result[line.Id] += take;
                left -= take;
            }
            if (left > 0 && lines.Count > 0) result[lines[0].Id] += left;
        }
        return result;
    }

    /// <summary>None (no lleva stock), Pending, Partial o Complete.</summary>
    public static string StatusOf(PurchaseInvoice invoice, IReadOnlySet<Guid> stockProducts, IReadOnlyCollection<PurchaseReception> receptions)
    {
        var goods = invoice.Items.Where(i => i.ProductId is { } p && stockProducts.Contains(p)).ToList();
        if (goods.Count == 0 || invoice.InvoiceType.StartsWith("NC", StringComparison.Ordinal)) return "None";
        if (invoice.ReceptionClosed) return "Complete";
        var received = ReceivedByLine(invoice, receptions);
        return goods.All(i => received[i.Id] >= i.Quantity) ? "Complete" : receptions.Count > 0 ? "Partial" : "Pending";
    }
}
