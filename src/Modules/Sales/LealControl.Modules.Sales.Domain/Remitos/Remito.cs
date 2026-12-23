using System;
using System.Collections.Generic;
using System.Linq;
using LealControl.BuildingBlocks.Domain;
using LealControl.BuildingBlocks.Tenancy;

namespace LealControl.Modules.Sales.Domain.Remitos;

public sealed class Remito : Entity<Guid>
{
    private readonly List<RemitoItem> _items = new();

    private Remito()
    {
    }

    public Remito(
        Guid id,
        TenantId tenantId,
        string remitoNumber,
        Guid? orderId,
        Guid customerId,
        string customerName,
        string customerDocument,
        string? deliveryAddress,
        DateTime issueDate,
        DateTime deliveryDate,
        string? carrierName,
        string? driverLicense,
        string status,
        string? notes,
        DateTime createdAtUtc)
        : base(id)
    {
        TenantId = tenantId;
        RemitoNumber = remitoNumber;
        OrderId = orderId;
        CustomerId = customerId;
        CustomerName = customerName;
        CustomerDocument = customerDocument;
        DeliveryAddress = deliveryAddress;
        IssueDate = issueDate;
        DeliveryDate = deliveryDate;
        CarrierName = carrierName;
        DriverLicense = driverLicense;
        Status = status;
        Notes = notes;
        CreatedAtUtc = createdAtUtc;
    }

    public TenantId TenantId { get; private set; }

    public string RemitoNumber { get; private set; } = string.Empty;

    public Guid? OrderId { get; private set; }

    public Guid CustomerId { get; private set; }

    public string CustomerName { get; private set; } = string.Empty;

    public string CustomerDocument { get; private set; } = string.Empty;

    public string? DeliveryAddress { get; private set; }

    public DateTime IssueDate { get; private set; }

    public DateTime DeliveryDate { get; private set; }

    public string? CarrierName { get; private set; }

    public string? DriverLicense { get; private set; }

    public const string DeliveredStatus = "Delivered";

    /// <summary>Emitido antes de un servicio, para que el cliente lo firme al terminar. No se factura hasta cerrar la orden.</summary>
    public const string InService = "InService";

    /// <summary>El cliente devolvió todo lo entregado.</summary>
    public const string Returned = "Returned";

    /// <summary>Delivered, InService, Returned, Draft o Cancelled.</summary>
    public string Status { get; private set; } = DeliveredStatus;

    public Guid? InvoiceId { get; private set; }

    public string? InvoiceNumber { get; private set; }

    public string? Notes { get; private set; }
    /// <summary>Quién, cuándo y por qué se anuló.</summary>
    public string? CancelReason { get; private set; }
    public string? CancelledBy { get; private set; }
    public DateTime? CancelledAtUtc { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public IReadOnlyList<RemitoItem> Items => _items.AsReadOnly();

    public void MarkAsInvoiced(Guid invoiceId, string invoiceNumber)
    {
        InvoiceId = invoiceId;
        InvoiceNumber = invoiceNumber;
    }

    /// <summary>La factura que lo facturaba se borró (un borrador sin CAE): el remito vuelve a estar por facturar.</summary>
    public void ClearInvoice()
    {
        InvoiceId = null;
        InvoiceNumber = null;
    }

    public static Remito Create(
        TenantId tenantId,
        string remitoNumber,
        Guid? orderId,
        Guid customerId,
        string customerName,
        string customerDocument,
        string? deliveryAddress,
        DateTime deliveryDate,
        string? carrierName,
        string? driverLicense,
        string? notes,
        bool forService = false)
    {
        var utcDeliveryDate = deliveryDate.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(deliveryDate, DateTimeKind.Utc)
            : deliveryDate.ToUniversalTime();
        // Una fecha sin hora se guarda al mediodía: a medianoche UTC, en Argentina se imprimía el día anterior.
        if (utcDeliveryDate.TimeOfDay == TimeSpan.Zero) utcDeliveryDate = utcDeliveryDate.AddHours(12);

        return new Remito(
            Guid.NewGuid(),
            tenantId,
            remitoNumber,
            orderId,
            customerId,
            customerName,
            customerDocument,
            deliveryAddress,
            DateTime.UtcNow,
            utcDeliveryDate,
            carrierName,
            driverLicense,
            forService ? InService : DeliveredStatus,
            notes,
            DateTime.UtcNow);
    }

    public void AddItem(Guid? productId, string code, string description, decimal quantity, string unitMeasure = "u", bool billable = true, bool alreadyInvoiced = false)
    {
        var item = new RemitoItem(
            Guid.NewGuid(),
            Id,
            productId,
            code,
            description,
            quantity,
            unitMeasure,
            billable && !alreadyInvoiced) { AlreadyInvoiced = alreadyInvoiced };

        _items.Add(item);
    }

    /// <summary>Se cerró la orden de servicio: el remito queda para facturar.</summary>
    public void CloseService() => Status = DeliveredStatus;

    /// <summary>Se reabrió la orden de servicio para corregirla.</summary>
    public void ReopenService() => Status = InService;

    /// <summary>Volvió todo: no queda nada para facturar.</summary>
    public void MarkReturned() => Status = Returned;

    public void Cancel(string reason, string by)
    {
        Status = "Cancelled";
        CancelReason = reason;
        CancelledBy = by;
        CancelledAtUtc = DateTime.UtcNow;
    }
}

public sealed class RemitoItem : Entity<Guid>
{
    private RemitoItem()
    {
    }

    public RemitoItem(
        Guid id,
        Guid remitoId,
        Guid? productId,
        string code,
        string description,
        decimal quantity,
        string unitMeasure,
        bool billable = true)
        : base(id)
    {
        Billable = billable;
        RemitoId = remitoId;
        ProductId = productId;
        Code = code;
        Description = description;
        Quantity = quantity;
        UnitMeasure = unitMeasure;
    }

    public Guid RemitoId { get; private set; }

    public Guid? ProductId { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    public decimal Quantity { get; private set; }

    public string UnitMeasure { get; private set; } = "u";

    /// <summary>Falso en lo que se entrega sin cargo (garantía, cortesía): no va a la factura.</summary>
    public bool Billable { get; private set; } = true;

    /// <summary>Se facturó antes, directo desde el pedido: no se vuelve a facturar ni a descontar del stock.</summary>
    public bool AlreadyInvoiced { get; internal set; }

    /// <summary>Repuesto cargado al cerrar la orden de servicio.</summary>
    public bool UsedInService { get; private set; }

    /// <summary>Precio de un repuesto usado, en la moneda del pedido (pesos si no hay). Los demás ítems toman el del pedido.</summary>
    public decimal? UnitPrice { get; private set; }

    /// <summary>Descuento del repuesto, con el general del pedido ya combinado.</summary>
    public decimal DiscountPercent { get; private set; }

    public decimal? TaxRate { get; private set; }

    public static RemitoItem ForUsedPart(Guid remitoId, Guid? productId, string code, string description, decimal quantity,
        string unitMeasure, bool billable, decimal? unitPrice, decimal discountPercent, decimal? taxRate) =>
        new(Guid.NewGuid(), remitoId, productId, code, description, quantity, unitMeasure, billable)
        {
            UsedInService = true,
            UnitPrice = billable ? unitPrice : null,
            DiscountPercent = billable ? discountPercent : 0m,
            TaxRate = billable ? taxRate : null
        };
}
