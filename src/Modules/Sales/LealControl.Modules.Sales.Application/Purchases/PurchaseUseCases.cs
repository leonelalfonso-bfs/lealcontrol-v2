using System;
using System.Collections.Generic;
using LealControl.BuildingBlocks.Results;
using MediatR;

namespace LealControl.Modules.Sales.Application.Purchases;

// DTOs
public sealed record PurchaseOrderItemDto(
    Guid Id,
    Guid? ProductId,
    string Code,
    string Description,
    decimal Quantity,
    decimal ReceivedQuantity,
    decimal UnitPrice,
    decimal DiscountPercent,
    decimal TaxRate,
    decimal NetSubtotal,
    decimal Total);

public sealed record PurchaseOrderDto(
    Guid Id,
    string OrderNumber,
    Guid SupplierId,
    string SupplierName,
    string SupplierDocument,
    DateTime IssueDate,
    DateTime? ExpectedDeliveryDate,
    string Currency,
    decimal ExchangeRate,
    string? PaymentTerms,
    string? PaymentMethod,
    string? DeliveryAddress,
    decimal Subtotal,
    decimal TaxAmount,
    decimal Total,
    string Status,
    string? Notes,
    DateTime CreatedAtUtc,
    IReadOnlyList<PurchaseOrderItemDto> Items);

/// <summary>Referencia a otro comprobante de compra.</summary>
public sealed record PurchaseDocumentRef(Guid Id, string Number);

public sealed record PurchaseReceptionItemDto(
    Guid Id,
    Guid? ProductId,
    string Code,
    string Description,
    decimal Quantity,
    string UnitMeasure,
    string? SerialNumber);

public sealed record PurchaseReceptionDto(
    Guid Id,
    string ReceptionNumber,
    Guid? PurchaseOrderId,
    Guid SupplierId,
    string SupplierName,
    string? SupplierRemitoNumber,
    DateTime ReceptionDate,
    string WarehouseLocation,
    string? ReceivedBy,
    string? Notes,
    string Status,
    DateTime CreatedAtUtc,
    IReadOnlyList<PurchaseReceptionItemDto> Items,
    /// <summary>Las facturas vigentes que la incluyen (vacío: sin factura).</summary>
    IReadOnlyList<PurchaseDocumentRef>? Invoices = null);

public sealed record PurchaseInvoiceItemDto(
    Guid Id,
    Guid? ProductId,
    string Code,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal VatRate,
    decimal NetSubtotal,
    decimal VatAmount,
    decimal Total,
    Guid? ExpenseCategoryId = null,
    /// <summary>El producto del renglón lleva stock: hay que recibirlo. Servicios, gastos y renglones sin producto, no.</summary>
    bool TracksStock = false,
    decimal ReceivedQuantity = 0);

public sealed record PurchaseInvoiceDto(
    Guid Id,
    string InvoiceType,
    int PointOfSale,
    long InvoiceNumber,
    string FormattedNumber,
    Guid? PurchaseOrderId,
    Guid? PurchaseReceptionId,
    Guid SupplierId,
    string SupplierName,
    string SupplierDocument,
    string SupplierTaxCondition,
    DateTime IssueDate,
    DateTime DueDate,
    string Currency,
    decimal ExchangeRate,
    decimal Subtotal,
    decimal Iva21,
    decimal Iva105,
    decimal Iva27,
    decimal ExemptAmount,
    decimal IibbPerception,
    decimal IvaPerception,
    decimal OtherTaxes,
    decimal Total,
    string? Cae,
    DateTime? CaeDueDate,
    string Status,
    string? Notes,
    DateTime CreatedAtUtc,
    IReadOnlyList<PurchaseInvoiceItemDto> Items,
    DateTime? ImputationPeriod = null,
    string? SupplierProvince = null,
    decimal InternalTaxes = 0,
    decimal GananciasPerception = 0,
    decimal MunicipalTaxes = 0,
    /// <summary>Tiene al menos un renglón con un producto que lleva stock: espera una recepción (remito).</summary>
    bool RequiresReception = false,
    DateTime? CancelledAtUtc = null,
    string? CancelledBy = null,
    string? CancellationReason = null,
    /// <summary>None (servicio o gasto), Pending, Partial o Complete.</summary>
    string ReceptionStatus = "None",
    IReadOnlyList<PurchaseDocumentRef>? Receptions = null);

public sealed record PurchaseArcaVoucherDto(
    Guid Id,
    DateTime IssueDate,
    string VoucherType,
    int VoucherTypeCode,
    string InvoiceLetter,
    int PointOfSale,
    long VoucherNumber,
    string FormattedNumber,
    string? Cae,
    string IssuerDocType,
    string IssuerCuit,
    string IssuerName,
    string CurrencyCode,
    decimal ExchangeRate,
    decimal NetAmount,
    decimal ExemptAmount,
    decimal VatAmount,
    decimal OtherTaxes,
    decimal TotalAmount,
    Guid? SupplierId,
    Guid? PurchaseInvoiceId,
    string ImportBatch,
    string Status,
    DateTime CreatedAtUtc,
    IReadOnlyList<ArcaVatLine> VatLines);

/// <summary>Un renglón de la factura a cargar desde ARCA: neto e IVA de una alícuota (0 = exento / no gravado).</summary>
public sealed record ArcaVatLine(decimal Rate, decimal Net, decimal Vat);

// Write Models
public sealed record PurchaseOrderItemWrite(
    Guid? ProductId,
    string Code,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountPercent,
    decimal TaxRate);

public sealed record CreatePurchaseOrderCommand(
    Guid SupplierId,
    string SupplierName,
    string SupplierDocument,
    DateTime? ExpectedDeliveryDate,
    string Currency,
    decimal ExchangeRate,
    string? PaymentTerms,
    string? PaymentMethod,
    string? DeliveryAddress,
    string? Notes,
    IReadOnlyList<PurchaseOrderItemWrite> Items) : IRequest<Result<PurchaseOrderDto>>;

public sealed record UpdatePurchaseOrderStatusCommand(
    Guid Id,
    string Status) : IRequest<Result<PurchaseOrderDto>>;

public sealed record ListPurchaseOrdersQuery(
    string? Search = null,
    string? Status = null) : IRequest<Result<IReadOnlyList<PurchaseOrderDto>>>;

public sealed record GetPurchaseOrderQuery(
    Guid Id) : IRequest<Result<PurchaseOrderDto>>;

// Receptions Write Models
public sealed record PurchaseReceptionItemWrite(
    Guid? ProductId,
    string Code,
    string Description,
    decimal Quantity,
    string UnitMeasure = "u",
    string? SerialNumber = null,
    Guid? PurchaseOrderItemId = null);

public sealed record CreatePurchaseReceptionCommand(
    Guid? PurchaseOrderId,
    Guid? PurchaseInvoiceId,
    Guid SupplierId,
    string SupplierName,
    string? SupplierRemitoNumber,
    DateTime ReceptionDate,
    string WarehouseLocation,
    string? ReceivedBy,
    string? Notes,
    IReadOnlyList<PurchaseReceptionItemWrite> Items,
    /// <summary>Confirmado: llegó más de lo pedido o facturado.</summary>
    bool AllowExcess = false) : IRequest<Result<PurchaseReceptionDto>>;

public sealed record ListPurchaseReceptionsQuery(
    string? Search = null) : IRequest<Result<IReadOnlyList<PurchaseReceptionDto>>>;

public sealed record GetPurchaseReceptionQuery(
    Guid Id) : IRequest<Result<PurchaseReceptionDto>>;

/// <param name="EvenIfInvoiced">Solo para el reinicio, que borra también la factura.</param>
public sealed record CancelPurchaseReceptionCommand(
    Guid Id,
    string? Reason,
    bool EvenIfInvoiced = false) : IRequest<Result<PurchaseReceptionDto>>;

// Invoices Write Models
public sealed record PurchaseInvoiceItemWrite(
    Guid? ProductId,
    string Code,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal VatRate,
    Guid? ExpenseCategoryId = null);

public sealed record CreatePurchaseInvoiceCommand(
    string InvoiceType,
    int PointOfSale,
    long InvoiceNumber,
    Guid? PurchaseOrderId,
    Guid? PurchaseReceptionId,
    Guid SupplierId,
    string SupplierName,
    string SupplierDocument,
    string SupplierTaxCondition,
    DateTime IssueDate,
    DateTime DueDate,
    string Currency,
    decimal ExchangeRate,
    decimal IibbPerception,
    decimal IvaPerception,
    decimal OtherTaxes,
    string? Cae,
    DateTime? CaeDueDate,
    string? Notes,
    Guid? ArcaVoucherId,
    IReadOnlyList<PurchaseInvoiceItemWrite> Items,
    DateTime? ImputationPeriod = null,
    string? SupplierProvince = null,
    decimal InternalTaxes = 0,
    decimal GananciasPerception = 0,
    decimal MunicipalTaxes = 0,
    /// <summary>Las recepciones de esta factura. Null: las de la orden que estén sin factura.</summary>
    IReadOnlyList<Guid>? PurchaseReceptionIds = null) : IRequest<Result<PurchaseInvoiceDto>>;

/// <param name="Status">Vacío: las vigentes. Las anuladas solo salen pidiendo "Cancelled".</param>
public sealed record ListPurchaseInvoicesQuery(
    string? Search = null,
    string? Status = null) : IRequest<Result<IReadOnlyList<PurchaseInvoiceDto>>>;

public sealed record GetPurchaseInvoiceQuery(
    Guid Id) : IRequest<Result<PurchaseInvoiceDto>>;

/// <param name="VoidPaymentOrders">Si la factura ya está en una orden de pago: anular también la orden (si no, no se anula).</param>
public sealed record CancelPurchaseInvoiceCommand(
    Guid Id,
    string? Reason,
    string CancelledBy,
    bool VoidPaymentOrders = false) : IRequest<Result<PurchaseInvoiceDto>>;

public sealed record UnlinkPurchaseReceptionCommand(Guid ReceptionId) : IRequest<Result<PurchaseReceptionDto>>;

public sealed record ClosePurchaseInvoiceReceptionCommand(
    Guid InvoiceId, bool Closed, string? Reason, string By) : IRequest<Result<PurchaseInvoiceDto>>;

public sealed record LinkPurchaseInvoiceReceptionCommand(
    Guid InvoiceId,
    Guid ReceptionId) : IRequest<Result<PurchaseInvoiceDto>>;

// ARCA Import Commands
public sealed record ImportArcaCsvCommand(
    string CsvContent) : IRequest<Result<ImportArcaCsvResult>>;

public sealed record ImportArcaCsvResult(
    string BatchId,
    int TotalProcessed,
    int Imported,
    int Skipped,
    int Linked,
    string Message);

public sealed record ListArcaVouchersQuery(
    string? Status = "Pending",
    string? Search = null) : IRequest<Result<IReadOnlyList<PurchaseArcaVoucherDto>>>;

public sealed record IgnoreArcaVoucherCommand(
    Guid Id) : IRequest<Result<bool>>;

// Purchase Requests (Requisiciones Internas)
public sealed record PurchaseRequestItemDto(
    Guid Id,
    Guid? ProductId,
    string Code,
    string Description,
    decimal Quantity,
    string UnitMeasure,
    decimal EstimatedUnitPrice,
    string? Notes);

public sealed record PurchaseQuotationDto(
    Guid Id,
    Guid PurchaseRequestId,
    Guid SupplierId,
    string SupplierName,
    string? SupplierQuoteRef,
    DateTime IssueDate,
    string Currency,
    decimal ExchangeRate,
    decimal NetAmount,
    decimal TaxPercent,
    decimal TaxAmount,
    decimal TotalAmount,
    string? DeliveryTime,
    string? PaymentTerms,
    string? Notes,
    string? AttachmentBase64,
    string? AttachmentFileName,
    bool IsSelected,
    DateTime CreatedAtUtc);

public sealed record PurchaseRequestDto(
    Guid Id,
    string RequestNumber,
    string RequestedBy,
    string Department,
    string Priority,
    DateTime? RequiredDate,
    string Reason,
    string Status,
    string? RejectionReason,
    Guid? PurchaseOrderId,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    IReadOnlyList<PurchaseRequestItemDto> Items,
    IReadOnlyList<PurchaseQuotationDto> Quotations);

public sealed record PurchaseRequestItemWrite(
    Guid? ProductId,
    string Code,
    string Description,
    decimal Quantity,
    string UnitMeasure = "u",
    decimal EstimatedUnitPrice = 0,
    string? Notes = null);

public sealed record CreatePurchaseRequestCommand(
    string RequestedBy,
    string Department,
    string Priority,
    DateTime? RequiredDate,
    string Reason,
    IReadOnlyList<PurchaseRequestItemWrite> Items) : IRequest<Result<PurchaseRequestDto>>;

public sealed record ListPurchaseRequestsQuery(
    string? Search = null,
    string? Status = null) : IRequest<Result<IReadOnlyList<PurchaseRequestDto>>>;

public sealed record GetPurchaseRequestQuery(
    Guid Id) : IRequest<Result<PurchaseRequestDto>>;

public sealed record ApprovePurchaseRequestCommand(
    Guid Id) : IRequest<Result<PurchaseRequestDto>>;

public sealed record RejectPurchaseRequestCommand(
    Guid Id,
    string Reason) : IRequest<Result<PurchaseRequestDto>>;

public sealed record AddPurchaseQuotationCommand(
    Guid PurchaseRequestId,
    Guid SupplierId,
    string SupplierName,
    string? SupplierQuoteRef,
    DateTime IssueDate,
    string Currency,
    decimal ExchangeRate,
    decimal NetAmount,
    decimal TaxPercent,
    decimal TaxAmount,
    decimal TotalAmount,
    string? DeliveryTime,
    string? PaymentTerms,
    string? Notes,
    string? AttachmentBase64,
    string? AttachmentFileName) : IRequest<Result<PurchaseRequestDto>>;

public sealed record SelectPurchaseQuotationCommand(
    Guid PurchaseRequestId,
    Guid QuotationId) : IRequest<Result<PurchaseRequestDto>>;

public sealed record DeletePurchaseQuotationCommand(
    Guid PurchaseRequestId,
    Guid QuotationId) : IRequest<Result<PurchaseRequestDto>>;
