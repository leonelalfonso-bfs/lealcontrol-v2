using System;
using System.Collections.Generic;

namespace LealControl.Modules.Sales.Application.Orders.Models;

public sealed record OrderLineDto(
    Guid Id,
    Guid? ProductId,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    string CurrencyCode,
    decimal DiscountPercent,
    decimal TaxRate,
    bool IsOptional,
    decimal LineSubtotal,
    Guid? SourceQuoteLineId = null,
    /// <summary>En remitos vigentes, menos lo devuelto.</summary>
    decimal RemittedQuantity = 0m,
    /// <summary>En facturas vigentes (borradores incluidos) o entregado sin cargo.</summary>
    decimal InvoicedQuantity = 0m);

public sealed record OrderDto(
    Guid Id,
    string OrderNumber,
    Guid? QuoteId,
    string? QuoteNumber,
    Guid CustomerId,
    Guid? LocationId,
    Guid? ContactId,
    Guid? OpportunityId,
    string Status,
    string Currency,
    decimal ExchangeRateUsdBillete,
    decimal ExchangeRateUsdDivisa,
    decimal DiscountPercent,
    decimal Subtotal,
    decimal Total,
    string? PaymentTerms,
    string? PaymentMethod,
    int? DeliveryTimeDays,
    string? Transportation,
    string? Warranty,
    string? Notes,
    string? OwnerName,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    IReadOnlyList<OrderLineDto> Lines,
    string? DeliveryTimeText,
    string? CustomerPurchaseOrder = null);

public sealed record OrderLineWriteModel(
    Guid? ProductId,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    string CurrencyCode,
    decimal DiscountPercent,
    decimal TaxRate,
    bool IsOptional,
    /// <summary>Al editar, el renglón existente. Sin Id es nuevo.</summary>
    Guid? Id = null);

public sealed record OrderWriteModel(
    Guid CustomerId,
    Guid? LocationId,
    Guid? ContactId,
    Guid? OpportunityId,
    Guid? QuoteId,
    string? QuoteNumber,
    string Currency,
    decimal ExchangeRateUsdBillete,
    decimal ExchangeRateUsdDivisa,
    decimal DiscountPercent,
    string? PaymentTerms,
    string? PaymentMethod,
    int? DeliveryTimeDays,
    string? Transportation,
    string? Warranty,
    string? Notes,
    string? OwnerName,
    IReadOnlyList<OrderLineWriteModel> Lines,
    string? DeliveryTimeText = null);
