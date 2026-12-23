using LealControl.BuildingBlocks.Domain;
using LealControl.BuildingBlocks.Tenancy;

namespace LealControl.Modules.Sales.Domain.Purchases;

/// <summary>Una recepción de la mercadería de una factura. Una factura puede llegar en varias entregas.</summary>
public sealed class PurchaseInvoiceReception : Entity<Guid>
{
    private PurchaseInvoiceReception()
    {
    }

    public PurchaseInvoiceReception(TenantId tenantId, Guid purchaseInvoiceId, Guid receptionId)
        : base(Guid.NewGuid())
    {
        TenantId = tenantId;
        PurchaseInvoiceId = purchaseInvoiceId;
        ReceptionId = receptionId;
        CreatedAtUtc = DateTime.UtcNow;
    }

    public TenantId TenantId { get; private set; }
    public Guid PurchaseInvoiceId { get; private set; }
    public Guid ReceptionId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
}
