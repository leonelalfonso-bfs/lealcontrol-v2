using System;
using System.Collections.Generic;
using LealControl.BuildingBlocks.Results;
using MediatR;

namespace LealControl.Modules.Sales.Application.Invoices;

public sealed record InvoiceItemDto(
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
    Guid? RemitoItemId,
    Guid? OrderLineId = null);

public sealed record InvoiceDto(
    Guid Id,
    string InvoiceType,
    int PointOfSale,
    int InvoiceNumber,
    string FormattedNumber,
    Guid? OrderId,
    Guid? RemitoId,
    Guid CustomerId,
    string CustomerName,
    string CustomerDocument,
    string CustomerTaxCondition,
    string? CustomerAddress,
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
    decimal Total,
    string? Cae,
    DateTime? CaeDueDate,
    string? QrUrl,
    string Status,
    string? AfipRawResponse,
    string? Notes,
    IReadOnlyList<InvoiceItemDto> Items,
    DateTime CreatedAtUtc,
    int FiscalConcept,
    DateTime? ServiceFrom,
    DateTime? ServiceTo,
    Guid? AssociatedInvoiceId = null,
    bool PaidInForeignCurrency = false,
    string? ExchangeRateType = null,
    Guid? ExchangeDifferenceImputationId = null,
    string? FceCbu = null,
    string? FceAlias = null,
    string? FceTransferMode = null,
    bool? FceCancellation = null,
    // Saldo calculado en el servidor, en la moneda del comprobante.
    decimal? Collected = null,
    decimal? Credited = null,
    decimal? Pending = null,
    /// <summary>Todos los remitos facturados (RemitoId solo se completa cuando es uno). Se informa al pedir una factura.</summary>
    IReadOnlyList<Guid>? RemitoIds = null,
    /// <summary>Borrador que espera su autorización de ARCA: todavía no es deuda del cliente.</summary>
    bool AwaitsAuthorization = false,
    string? CancelReason = null,
    string? CancelledBy = null,
    DateTime? CancelledAtUtc = null);

public sealed record InvoiceItemWriteDto(
    Guid? ProductId,
    string Code,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal VatRate,
    Guid? RemitoItemId = null,
    Guid? OrderLineId = null);

public sealed record CreateInvoiceCommand(
    string InvoiceType,
    int PointOfSale,
    Guid? OrderId,
    Guid? RemitoId,
    Guid CustomerId,
    string CustomerName,
    string CustomerDocument,
    string CustomerTaxCondition,
    string? CustomerAddress,
    DateTime DueDate,
    string Currency,
    decimal ExchangeRate,
    string? Notes,
    IReadOnlyList<InvoiceItemWriteDto> Items,
    DateTime? IssueDate = null,
    int FiscalConcept = 0,
    DateTime? ServiceFrom = null,
    DateTime? ServiceTo = null,
    Guid? AssociatedInvoiceId = null,
    // Solo notas de crédito: si reingresan al stock los productos devueltos.
    bool RestockItems = true,
    bool PaidInForeignCurrency = false,
    // "Divisa" o "Billete": cotización BNA pactada para cancelar en pesos.
    string? ExchangeRateType = null,
    // Imputación de cobro cuya diferencia de cambio documenta esta nota (en pesos).
    Guid? ExchangeDifferenceImputationId = null,
    // Factura de Crédito Electrónica: CBU/alias de cobro, modalidad SCA/ADC y, en notas, anulación.
    string? FceCbu = null,
    string? FceAlias = null,
    string? FceTransferMode = null,
    bool? FceCancellation = null,
    // Borrador rechazado por ARCA que este comprobante corrige: se anula al crear el nuevo.
    Guid? ReplacesInvoiceId = null,
    /// <summary>Varios remitos del mismo cliente en una factura. Con uno solo alcanza RemitoId.</summary>
    IReadOnlyList<Guid>? RemitoIds = null) : IRequest<Result<InvoiceDto>>;

/// <summary>Descarta un borrador: queda anulado con su motivo, y devuelve lo que había movido.</summary>
public sealed record DiscardInvoiceCommand(Guid Id, string Reason, string By) : IRequest<Result<InvoiceDto>>;

public sealed record AuthorizeInvoiceArcaCommand(Guid Id) : IRequest<Result<InvoiceDto>>;

public sealed record ListInvoicesQuery(string? Search, string? Status, string? Type) : IRequest<Result<IReadOnlyList<InvoiceDto>>>;

public sealed record GetInvoiceByIdQuery(Guid Id) : IRequest<Result<InvoiceDto>>;
