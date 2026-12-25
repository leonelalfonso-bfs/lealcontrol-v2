using System;
using System.Collections.Generic;
using LealControl.BuildingBlocks.Results;
using LealControl.Modules.Sales.Domain.Inventory;
using MediatR;

namespace LealControl.Modules.Sales.Application.Inventory;

public sealed record WarehouseDto(
    Guid Id,
    string Code,
    string Name,
    string Type,
    string? Address,
    string? AssignedTechnicianName,
    bool IsActive,
    DateTime CreatedAtUtc);

public sealed record CreateWarehouseCommand(
    string Code,
    string Name,
    string Type,
    string? Address,
    string? AssignedTechnicianName) : IRequest<Result<WarehouseDto>>;

public sealed record UpdateWarehouseCommand(
    Guid Id,
    string Code,
    string Name,
    string Type,
    string? Address,
    string? AssignedTechnicianName,
    bool IsActive) : IRequest<Result<WarehouseDto>>;

public sealed record ListWarehousesQuery() : IRequest<Result<IReadOnlyList<WarehouseDto>>>;

public sealed record StockItemDto(
    Guid Id,
    Guid ProductId,
    string ProductCode,
    string ProductName,
    Guid? WarehouseId,
    string WarehouseName,
    decimal PhysicalStock,
    decimal ReservedStock,
    decimal AvailableStock,
    decimal IncomingStock,
    decimal InTransitStock,
    decimal ForecastedStock,
    decimal MinimumStock,
    decimal ReorderPoint,
    string? WarehouseLocation,
    string Status, // 'StockOK', 'LowStock', 'OutStock'
    decimal UnitCostArs,
    decimal UnitCostUsd,
    decimal PriceArs,
    decimal PriceUsd,
    DateTime UpdatedAtUtc);

public sealed record AdjustStockCommand(
    Guid ProductId,
    decimal NewPhysicalStock,
    decimal MinimumStock,
    Guid? WarehouseId,
    string? WarehouseName,
    string? WarehouseLocation,
    string? ReasonNotes,
    string? OperatorName,
    string? SerialNumbers,
    string? LotNumber,
    string? Reason = null) : IRequest<Result<StockItemDto>>;

/// <summary>Por qué se corrige el stock a mano. Queda en el tipo del movimiento ("Adjust" + motivo).</summary>
public static class StockAdjustReasons
{
    public const string Count = "Count", Initial = "Initial", Breakage = "Breakage", Loss = "Loss", LoadError = "LoadError", Internal = "Internal", Production = "Production";

    /// <summary>Los que elige una persona.</summary>
    public static readonly IReadOnlySet<string> Manual = new HashSet<string> { Count, Initial, Breakage, Loss, LoadError, Internal };
    /// <summary>Solo pueden sacar.</summary>
    public static readonly IReadOnlySet<string> OnlyOut = new HashSet<string> { Breakage, Loss, Internal };
    /// <summary>Hay que contar qué pasó o dónde se usó.</summary>
    public static readonly IReadOnlySet<string> NeedsDetail = new HashSet<string> { Breakage, Loss, LoadError, Internal };
}

public sealed record ProductSupplierDto(
    Guid Id,
    Guid ProductId,
    Guid SupplierId,
    string SupplierName,
    string? SupplierProductCode,
    decimal PurchasePrice,
    string Currency,
    int LeadTimeDays,
    decimal MinimumOrderQuantity,
    bool IsPreferred,
    DateTime CreatedAtUtc);

public sealed record LinkProductSupplierCommand(
    Guid ProductId,
    Guid SupplierId,
    string? SupplierProductCode,
    decimal PurchasePrice,
    string Currency,
    int LeadTimeDays,
    decimal MinimumOrderQuantity,
    bool IsPreferred) : IRequest<Result<ProductSupplierDto>>;

public sealed record ListInventoryQuery(string? Search, string? StatusFilter, Guid? WarehouseId = null) : IRequest<Result<IReadOnlyList<StockItemDto>>>;

public sealed record ListProductSuppliersQuery(Guid ProductId) : IRequest<Result<IReadOnlyList<ProductSupplierDto>>>;

public sealed record StockTransferItemWrite(
    Guid ProductId,
    string ProductCode,
    string ProductName,
    decimal Quantity,
    string? SerialNumbers,
    string? LotNumber);

public sealed record StockTransferItemDto(
    Guid Id,
    Guid ProductId,
    string ProductCode,
    string ProductName,
    decimal Quantity,
    string? SerialNumbers,
    string? LotNumber);

public sealed record StockTransferDto(
    Guid Id,
    string TransferNumber,
    Guid OriginWarehouseId,
    string OriginWarehouseName,
    Guid DestinationWarehouseId,
    string DestinationWarehouseName,
    string Status,
    string? OperatorName,
    DateTime? DispatchedAtUtc,
    DateTime? ReceivedAtUtc,
    string? Notes,
    IReadOnlyList<StockTransferItemDto> Items,
    DateTime CreatedAtUtc);

public sealed record CreateStockTransferCommand(
    Guid OriginWarehouseId,
    Guid DestinationWarehouseId,
    string? OperatorName,
    string? Notes,
    IReadOnlyList<StockTransferItemWrite> Items) : IRequest<Result<StockTransferDto>>;

public sealed record ReceiveStockTransferCommand(
    Guid StockTransferId,
    string? OperatorName) : IRequest<Result<StockTransferDto>>;

public sealed record ListStockTransfersQuery(string? Status) : IRequest<Result<IReadOnlyList<StockTransferDto>>>;

public sealed record StockMovementDto(
    Guid Id,
    Guid ProductId,
    string ProductCode,
    string ProductName,
    Guid? WarehouseId,
    string WarehouseName,
    string MovementType,
    decimal Quantity,
    decimal PreviousPhysicalStock,
    decimal NewPhysicalStock,
    decimal? UnitCostArs,
    decimal? UnitCostUsd,
    string? SerialNumbers,
    string? LotNumber,
    string? ReferenceType,
    string? ReferenceNumber,
    string? OperatorName,
    string? Notes,
    DateTime CreatedAtUtc);

public sealed record ListKardexQuery(
    Guid? ProductId = null,
    Guid? WarehouseId = null,
    string? MovementType = null,
    string? Search = null,
    int Limit = 100) : IRequest<Result<IReadOnlyList<StockMovementDto>>>;

public sealed record GeneratePurchaseRequestFromStockCommand(
    string? Notes) : IRequest<Result<Guid>>;

public sealed record ConsumeStockItem(Guid ProductId, decimal Quantity, string? SerialNumbers = null);

/// <summary>
/// Salida de stock por consumo (por ejemplo, repuestos usados en una orden de servicio).
/// Una misma referencia se aplica una sola vez: repetir el pedido no vuelve a descontar.
/// </summary>
public sealed record ConsumeStockCommand(
    Guid ReferenceId,
    string ReferenceType,
    string ReferenceNumber,
    string Notes,
    string? OperatorName,
    IReadOnlyList<ConsumeStockItem> Items) : IRequest<Result<int>>;
