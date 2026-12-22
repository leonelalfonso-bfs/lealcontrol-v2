using System;
using System.Collections.Generic;
using LealControl.BuildingBlocks.Results;
using MediatR;

namespace LealControl.Modules.Sales.Application.Remitos;

/// <summary>Repuesto o material usado en el servicio. Con cargo lleva precio e IVA; sin producto no mueve stock.</summary>
public sealed record ServicePartWriteDto(Guid? ProductId, string Code, string Description, decimal Quantity, string UnitMeasure,
    string? SerialNumbers, bool Billable, decimal? UnitPrice, decimal DiscountPercent, decimal? TaxRate);

/// <summary>Cierra el remito previo a un servicio: suma los repuestos usados, descuenta su stock y lo deja para facturar.</summary>
public sealed record CloseServiceRemitoCommand(Guid RemitoId, string? OperatorName, IReadOnlyList<ServicePartWriteDto> Parts) : IRequest<Result<RemitoDto>>;

/// <summary>Deshace el cierre mientras no esté facturado: saca los repuestos y devuelve su stock, con su movimiento.</summary>
public sealed record ReopenServiceRemitoCommand(Guid RemitoId, string? OperatorName, string Reason) : IRequest<Result<RemitoDto>>;

/// <summary>Anula el remito de un servicio que no se hizo y devuelve al stock lo que había salido con él.</summary>
public sealed record CancelServiceRemitoCommand(Guid RemitoId, string? OperatorName, string Reason) : IRequest<Result<RemitoDto>>;
