using System;
using System.Collections.Generic;
using LealControl.BuildingBlocks.Results;
using MediatR;

namespace LealControl.Modules.Sales.Application.Remitos;

public sealed record RemitoItemDto(
    Guid Id,
    Guid? ProductId,
    string Code,
    string Description,
    decimal Quantity,
    string UnitMeasure,
    bool Billable = true,
    bool UsedInService = false,
    decimal? UnitPrice = null,
    decimal DiscountPercent = 0m,
    decimal? TaxRate = null,
    bool AlreadyInvoiced = false);

public sealed record RemitoDto(
    Guid Id,
    string RemitoNumber,
    Guid? OrderId,
    Guid? InvoiceId,
    string? InvoiceNumber,
    Guid CustomerId,
    string CustomerName,
    string CustomerDocument,
    string? DeliveryAddress,
    DateTime IssueDate,
    DateTime DeliveryDate,
    string? CarrierName,
    string? DriverLicense,
    string Status,
    string? Notes,
    IReadOnlyList<RemitoItemDto> Items,
    DateTime CreatedAtUtc,
    string? CancelReason = null,
    string? CancelledBy = null,
    DateTime? CancelledAtUtc = null);

public sealed record RemitoItemWriteDto(
    Guid? ProductId,
    string Code,
    string Description,
    decimal Quantity,
    string UnitMeasure,
    bool Billable = true);

public sealed record CreateRemitoCommand(
    Guid? OrderId,
    Guid CustomerId,
    string CustomerName,
    string CustomerDocument,
    string? DeliveryAddress,
    DateTime DeliveryDate,
    string? CarrierName,
    string? DriverLicense,
    string? Notes,
    IReadOnlyList<RemitoItemWriteDto> Items,
    /// <summary>Remito previo a un servicio: queda "En servicio" hasta cerrar la orden.</summary>
    bool ForService = false) : IRequest<Result<RemitoDto>>;

/// <summary>Anula un remito mal hecho, sin facturar: devuelve el stock y deja el motivo.</summary>
public sealed record CancelRemitoCommand(Guid Id, string Reason, string By) : IRequest<Result<RemitoDto>>;

public sealed record ListRemitosQuery(string? Search, string? Status) : IRequest<Result<IReadOnlyList<RemitoDto>>>;

public sealed record GetRemitoByIdQuery(Guid Id) : IRequest<Result<RemitoDto>>;
