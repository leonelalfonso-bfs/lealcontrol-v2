using LealControl.BuildingBlocks.Persistence;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LealControl.BuildingBlocks.Domain;
using LealControl.BuildingBlocks.Results;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Sales.Application.Inventory;
using LealControl.Modules.Sales.Domain.Inventory;
using LealControl.Modules.Sales.Domain.Products;
using LealControl.Modules.Sales.Domain.Purchases;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Sales.Infrastructure.Persistence;

internal sealed class InventoryQueryHandlers
    : IRequestHandler<ListWarehousesQuery, Result<IReadOnlyList<WarehouseDto>>>,
      IRequestHandler<CreateWarehouseCommand, Result<WarehouseDto>>,
      IRequestHandler<UpdateWarehouseCommand, Result<WarehouseDto>>,
      IRequestHandler<ListInventoryQuery, Result<IReadOnlyList<StockItemDto>>>,
      IRequestHandler<AdjustStockCommand, Result<StockItemDto>>,
      IRequestHandler<CreateStockTransferCommand, Result<StockTransferDto>>,
      IRequestHandler<ReceiveStockTransferCommand, Result<StockTransferDto>>,
      IRequestHandler<ListStockTransfersQuery, Result<IReadOnlyList<StockTransferDto>>>,
      IRequestHandler<ListKardexQuery, Result<IReadOnlyList<StockMovementDto>>>,
      IRequestHandler<GeneratePurchaseRequestFromStockCommand, Result<Guid>>,
      IRequestHandler<ListProductSuppliersQuery, Result<IReadOnlyList<ProductSupplierDto>>>,
      IRequestHandler<LinkProductSupplierCommand, Result<ProductSupplierDto>>
{
    private readonly SalesDbContext _dbContext;
    private readonly ITenantContext _tenantContext;

    public InventoryQueryHandlers(SalesDbContext dbContext, ITenantContext tenantContext)
    {
        _dbContext = dbContext;
        _tenantContext = tenantContext;
    }

    private async Task EnsureDefaultWarehousesAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        Task<bool> Exist() => _dbContext.Warehouses.AnyAsync(w => w.TenantId == tenantId, cancellationToken);
        if (await Exist()) return;
        // La pantalla hace varios pedidos a la vez: el segundo espera, y ya los encuentra creados.
        await StockLedger.LockAsync(_dbContext, tenantId, cancellationToken);
        if (!await Exist())
        {
            _dbContext.Warehouses.AddRange(
                Warehouse.Create(tenantId, "DEP-01", "Casa Central - Almacén Principal", WarehouseType.MainWarehouse, "Casa Matriz - San Lorenzo", null),
                Warehouse.Create(tenantId, "LAB-01", "Taller & Laboratorio Metrológico", WarehouseType.Workshop, "Sector Calibraciones", null),
                Warehouse.Create(tenantId, "MOV-01", "Móvil Técnico 1 - Furgón Sprinter", WarehouseType.MobileUnit, "Patente AF-123-JK", "Técnico Metrología 1")
            );
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task<Result<IReadOnlyList<WarehouseDto>>> Handle(ListWarehousesQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        await EnsureDefaultWarehousesAsync(tenantId, cancellationToken);

        var warehouses = await _dbContext.Warehouses
            .AsNoTracking()
            .Where(w => w.TenantId == tenantId)
            .OrderBy(w => w.Code)
            .ToListAsync(cancellationToken);

        var dtos = warehouses.Select(w => new WarehouseDto(
            w.Id,
            w.Code,
            w.Name,
            w.Type.ToString(),
            w.Address,
            w.AssignedTechnicianName,
            w.IsActive,
            w.CreatedAtUtc)).ToList();

        return Result<IReadOnlyList<WarehouseDto>>.Success(dtos);
    }

    public async Task<Result<WarehouseDto>> Handle(CreateWarehouseCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        if (string.IsNullOrWhiteSpace(request.Code) || string.IsNullOrWhiteSpace(request.Name))
        {
            return Result<WarehouseDto>.Failure(Error.Validation("Sales.Warehouse.Invalid", "El código y el nombre del depósito son obligatorios."));
        }

        if (!Enum.TryParse<WarehouseType>(request.Type, true, out var type))
        {
            type = WarehouseType.MainWarehouse;
        }

        var warehouse = Warehouse.Create(
            tenantId,
            request.Code,
            request.Name,
            type,
            request.Address,
            request.AssignedTechnicianName);

        _dbContext.Warehouses.Add(warehouse);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<WarehouseDto>.Success(new WarehouseDto(
            warehouse.Id,
            warehouse.Code,
            warehouse.Name,
            warehouse.Type.ToString(),
            warehouse.Address,
            warehouse.AssignedTechnicianName,
            warehouse.IsActive,
            warehouse.CreatedAtUtc));
    }

    public async Task<Result<WarehouseDto>> Handle(UpdateWarehouseCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var warehouse = await _dbContext.Warehouses.FirstOrDefaultAsync(w => w.Id == request.Id && w.TenantId == tenantId, cancellationToken);
        if (warehouse == null) return Result<WarehouseDto>.Failure(Error.NotFound("Sales.Warehouse.NotFound", "Depósito no encontrado."));

        if (!Enum.TryParse<WarehouseType>(request.Type, true, out var type))
        {
            type = warehouse.Type;
        }

        warehouse.Update(request.Code, request.Name, type, request.Address, request.AssignedTechnicianName, request.IsActive);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<WarehouseDto>.Success(new WarehouseDto(
            warehouse.Id,
            warehouse.Code,
            warehouse.Name,
            warehouse.Type.ToString(),
            warehouse.Address,
            warehouse.AssignedTechnicianName,
            warehouse.IsActive,
            warehouse.CreatedAtUtc));
    }

    public async Task<Result<IReadOnlyList<StockItemDto>>> Handle(ListInventoryQuery request, CancellationToken cancellationToken)
    {
        var searchTokens = SearchText.Parse(request.Search);
        var tenantId = _tenantContext.TenantId;
        await EnsureDefaultWarehousesAsync(tenantId, cancellationToken);
        var products = await _dbContext.Products.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.TrackStock && p.Type != ProductType.Service).OrderBy(p => p.Name).ToListAsync(cancellationToken);
        var stockItems = await _dbContext.StockItems.Where(s => s.TenantId == tenantId).ToListAsync(cancellationToken);
        var mainWarehouse = await StockLedger.MainWarehouseAsync(_dbContext, tenantId, cancellationToken);

        // Products without inventory start at zero; demo quantities must never distort a real balance.
        var known = stockItems.Select(s => s.ProductId).ToHashSet();
        if (products.Any(p => !known.Contains(p.Id.Value)))
        {
            await StockLedger.LockAsync(_dbContext, tenantId, cancellationToken);
            stockItems = await _dbContext.StockItems.Where(s => s.TenantId == tenantId).ToListAsync(cancellationToken);
            known = stockItems.Select(s => s.ProductId).ToHashSet();
        }
        foreach (var product in products.Where(p => !known.Contains(p.Id.Value)))
        {
            var stock = StockItem.Create(tenantId, product.Id.Value, 0, 0, "Sin ubicación", mainWarehouse?.Id, mainWarehouse?.Name);
            _dbContext.StockItems.Add(stock);
            stockItems.Add(stock);
        }
        // Lo que se movió antes de que hubiera depósitos es del principal.
        if (mainWarehouse is not null)
            foreach (var orphan in stockItems.Where(s => s.WarehouseId is null).ToList())
                if (!stockItems.Any(s => s.ProductId == orphan.ProductId && s.WarehouseId == mainWarehouse.Id)) orphan.AssignWarehouse(mainWarehouse.Id, mainWarehouse.Name);
        if (_dbContext.ChangeTracker.HasChanges()) await _dbContext.SaveChangesAsync(cancellationToken);

        var transit = (await _dbContext.StockTransfers.Include(t => t.Items)
            .Where(t => t.TenantId == tenantId && t.Status == StockTransferStatus.InTransit).ToListAsync(cancellationToken))
            .SelectMany(t => t.Items).GroupBy(i => i.ProductId).ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
        var productsById = products.ToDictionary(p => p.Id.Value);

        var results = stockItems.Where(s => productsById.ContainsKey(s.ProductId))
            .Where(s => !request.WarehouseId.HasValue || s.WarehouseId == request.WarehouseId.Value)
            .Select(s =>
            {
                var product = productsById[s.ProductId];
                var available = s.AvailableStock;
                var status = available <= 0 ? "OutStock" : available <= s.MinimumStock ? "LowStock" : "StockOK";
                var costUsd = product.PurchaseCurrency is CurrencyCode.USD_BILLETE or CurrencyCode.USD_DIVISA;
                var priceUsd = product.SaleCurrency is CurrencyCode.USD_BILLETE or CurrencyCode.USD_DIVISA;
                return new StockItemDto(s.Id, s.ProductId, product.Code, product.Name, s.WarehouseId, s.WarehouseName,
                    s.PhysicalStock, s.ReservedStock, available, s.IncomingStock, transit.GetValueOrDefault(s.ProductId),
                    s.ForecastedStock, s.MinimumStock, s.ReorderPoint, s.WarehouseLocation, status,
                    product.PurchaseCurrency == CurrencyCode.ARS ? product.CostPrice : 0, costUsd ? product.CostPrice : 0,
                    product.SaleCurrency == CurrencyCode.ARS ? product.BasePrice : 0, priceUsd ? product.BasePrice : 0, s.UpdatedAtUtc);
            })
            .Where(x => searchTokens.All(t => SearchText.Fold(x.ProductName).Contains(t.Text) || SearchText.Fold(x.ProductCode).Contains(t.Text)))
            .Where(x => string.IsNullOrWhiteSpace(request.StatusFilter) || request.StatusFilter == "All" || x.Status == request.StatusFilter)
            .OrderBy(x => x.ProductName).ThenBy(x => x.WarehouseName).ToList();
        return Result<IReadOnlyList<StockItemDto>>.Success(results);
    }

    public async Task<Result<StockItemDto>> Handle(AdjustStockCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var prodId = new ProductId(request.ProductId);
        var product = await _dbContext.Products.FirstOrDefaultAsync(p => p.Id == prodId && p.TenantId == tenantId, cancellationToken);
        if (product == null) return Result<StockItemDto>.Failure(Error.NotFound("Sales.Product.NotFound", "Producto no encontrado."));

        if (request.NewPhysicalStock < 0) return Result<StockItemDto>.Failure(Error.Validation("Sales.Stock.Negative", "La cantidad contada no puede ser negativa."));

        // El recuento es de un depósito: los demás no cambian.
        var prevStock = await StockLedger.OnHandAsync(_dbContext, tenantId, request.ProductId, request.WarehouseId, cancellationToken);
        var diff = request.NewPhysicalStock - prevStock;
        var reason = request.Reason ?? StockAdjustReasons.Count;
        if (StockAdjustReasons.OnlyOut.Contains(reason) && diff >= 0)
            return Result<StockItemDto>.Failure(Error.Validation("Sales.Stock.ReasonOut", $"Con ese motivo el stock tiene que bajar: hay {prevStock:0.###} y pusiste {request.NewPhysicalStock:0.###}. Poné cuántos quedan."));
        if (StockAdjustReasons.NeedsDetail.Contains(reason) && string.IsNullOrWhiteSpace(request.ReasonNotes))
            return Result<StockItemDto>.Failure(Error.Validation("Sales.Stock.ReasonDetail", reason == StockAdjustReasons.Internal ? "Escribí dónde o para qué se usó." : "Escribí qué pasó."));

        var isCostUsd = product.PurchaseCurrency is CurrencyCode.USD_BILLETE or CurrencyCode.USD_DIVISA;
        var isPriceUsd = product.SaleCurrency is CurrencyCode.USD_BILLETE or CurrencyCode.USD_DIVISA;
        var costArs = product.PurchaseCurrency == CurrencyCode.ARS ? product.CostPrice : 0;
        var costUsd = isCostUsd ? product.CostPrice : 0;
        var priceArs = product.SaleCurrency == CurrencyCode.ARS ? product.BasePrice : 0;
        var priceUsd = isPriceUsd ? product.BasePrice : 0;

        var stock = await StockLedger.MoveAsync(_dbContext, tenantId, new StockChange(request.ProductId, "Adjust" + reason, diff, request.WarehouseId, request.WarehouseName,
            null, "PhysicalCount", $"Ajuste Conteo Físico ({product.Code})", request.OperatorName ?? "Operador Logística",
            !string.IsNullOrWhiteSpace(request.ReasonNotes) ? request.ReasonNotes.Trim() : (diff >= 0 ? $"Sobrante de {diff} u. por recuento físico" : $"Faltante de {Math.Abs(diff)} u. por recuento físico"),
            request.SerialNumbers, request.LotNumber, costArs, costUsd), cancellationToken);
        if (stock is null) return Result<StockItemDto>.Failure(Error.Validation("Sales.Stock.NotTracked", $"\"{product.Name}\" no lleva control de stock."));
        stock.SetMinimum(request.MinimumStock, request.WarehouseLocation);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var avail = stock.PhysicalStock - stock.ReservedStock;
        var status = avail <= 0 ? "OutStock" : avail <= stock.MinimumStock ? "LowStock" : "StockOK";

        return Result<StockItemDto>.Success(new StockItemDto(
            stock.Id,
            product.Id.Value,
            product.Code,
            product.Name,
            stock.WarehouseId,
            stock.WarehouseName,
            stock.PhysicalStock,
            stock.ReservedStock,
            avail,
            stock.IncomingStock,
            0,
            stock.ForecastedStock,
            stock.MinimumStock,
            stock.ReorderPoint,
            stock.WarehouseLocation,
            status,
            costArs,
            costUsd,
            priceArs,
            priceUsd,
            stock.UpdatedAtUtc));
    }

    public async Task<Result<StockTransferDto>> Handle(CreateStockTransferCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var origin = await _dbContext.Warehouses.FirstOrDefaultAsync(w => w.Id == request.OriginWarehouseId && w.TenantId == tenantId, cancellationToken);
        var destination = await _dbContext.Warehouses.FirstOrDefaultAsync(w => w.Id == request.DestinationWarehouseId && w.TenantId == tenantId, cancellationToken);

        if (origin == null || destination == null)
        {
            return Result<StockTransferDto>.Failure(Error.NotFound("Sales.Warehouse.NotFound", "Depósito de origen o destino no encontrado."));
        }

        if (origin.Id == destination.Id)
        {
            return Result<StockTransferDto>.Failure(Error.Validation("Sales.Transfer.SameWarehouse", "El depósito de origen y destino no pueden ser iguales."));
        }

        if (request.Items == null || request.Items.Count == 0)
        {
            return Result<StockTransferDto>.Failure(Error.Validation("Sales.Transfer.EmptyItems", "Debe incluir al menos un artículo en la transferencia."));
        }

        var transferNumber = await _dbContext.NextNumberAsync(tenantId, DocumentKind.Transfer, cancellationToken);

        var transfer = StockTransfer.Create(
            tenantId,
            transferNumber,
            origin.Id,
            origin.Name,
            destination.Id,
            destination.Name,
            request.OperatorName ?? "Logística",
            request.Notes);

        foreach (var item in request.Items)
        {
            transfer.AddItem(item.ProductId, item.ProductCode, item.ProductName, item.Quantity, item.SerialNumbers, item.LotNumber);

            var onHand = await StockLedger.OnHandAsync(_dbContext, tenantId, item.ProductId, origin.Id, cancellationToken);
            if (item.Quantity <= 0 || onHand < item.Quantity)
                return Result<StockTransferDto>.Failure(Error.Validation("Sales.Transfer.OriginStockMissing", item.Quantity <= 0
                    ? $"La cantidad de {item.ProductCode} tiene que ser mayor a cero."
                    : $"En {origin.Name} hay {onHand:0.##} de {item.ProductCode}: no se pueden transferir {item.Quantity:0.##}."));
            await StockLedger.MoveAsync(_dbContext, tenantId, new StockChange(item.ProductId, "TransferOut", -item.Quantity, origin.Id, origin.Name,
                transfer.Id, "StockTransfer", transferNumber, request.OperatorName ?? "Logística", $"Salida por transferencia {transferNumber} hacia {destination.Name}",
                item.SerialNumbers, item.LotNumber), cancellationToken);
        }

        _dbContext.StockTransfers.Add(transfer);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<StockTransferDto>.Success(MapTransfer(transfer));
    }

    public async Task<Result<StockTransferDto>> Handle(ReceiveStockTransferCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        await StockLedger.LockAsync(_dbContext, tenantId, cancellationToken);
        var transfer = await _dbContext.StockTransfers
            .Include(t => t.Items)
            .FirstOrDefaultAsync(t => t.Id == request.StockTransferId && t.TenantId == tenantId, cancellationToken);

        if (transfer == null) return Result<StockTransferDto>.Failure(Error.NotFound("Sales.Transfer.NotFound", "Transferencia no encontrada."));
        if (transfer.Status == StockTransferStatus.Received)
        {
            return Result<StockTransferDto>.Failure(Error.Validation("Sales.Transfer.AlreadyReceived", "La transferencia ya fue recibida anteriormente."));
        }

        transfer.MarkReceived(request.OperatorName);

        foreach (var item in transfer.Items)
        {
            await StockLedger.MoveAsync(_dbContext, tenantId, new StockChange(item.ProductId, "TransferIn", item.Quantity, transfer.DestinationWarehouseId, transfer.DestinationWarehouseName,
                transfer.Id, "StockTransfer", transfer.TransferNumber, request.OperatorName ?? "Receptor",
                $"Ingreso por recepción de transferencia {transfer.TransferNumber} desde {transfer.OriginWarehouseName}", item.SerialNumbers, item.LotNumber), cancellationToken);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<StockTransferDto>.Success(MapTransfer(transfer));
    }

    public async Task<Result<IReadOnlyList<StockTransferDto>>> Handle(ListStockTransfersQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var query = _dbContext.StockTransfers
            .Include(t => t.Items)
            .AsNoTracking()
            .Where(t => t.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(request.Status) && Enum.TryParse<StockTransferStatus>(request.Status, true, out var status))
        {
            query = query.Where(t => t.Status == status);
        }

        var transfers = await query.OrderByDescending(t => t.CreatedAtUtc).ToListAsync(cancellationToken);
        var dtos = transfers.Select(MapTransfer).ToList();
        return Result<IReadOnlyList<StockTransferDto>>.Success(dtos);
    }

    public async Task<Result<IReadOnlyList<StockMovementDto>>> Handle(ListKardexQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var query = _dbContext.StockMovements
            .AsNoTracking()
            .Where(m => m.TenantId == tenantId);

        if (request.ProductId.HasValue) query = query.Where(m => m.ProductId == request.ProductId.Value);
        if (request.WarehouseId.HasValue) query = query.Where(m => m.WarehouseId == request.WarehouseId.Value);
        if (!string.IsNullOrWhiteSpace(request.MovementType) && request.MovementType != "All") query = query.Where(m => m.MovementType == request.MovementType);

        var limit = request.Limit <= 0 ? 100 : request.Limit;
        var movements = await query.OrderByDescending(m => m.CreatedAtUtc).Take(limit).ToListAsync(cancellationToken);

        var productIds = movements.Select(m => m.ProductId).Distinct().ToList();
        var typedProductIds = productIds.Select(id => new ProductId(id)).ToList();
        var products = await _dbContext.Products.AsNoTracking().Where(p => typedProductIds.Contains(p.Id)).ToListAsync(cancellationToken);
        var productMap = products.ToDictionary(p => p.Id.Value);

        var dtos = movements.Select(m =>
        {
            productMap.TryGetValue(m.ProductId, out var prod);
            return new StockMovementDto(
                m.Id,
                m.ProductId,
                prod?.Code ?? "ART-000",
                prod?.Name ?? "Artículo",
                m.WarehouseId,
                m.WarehouseName,
                m.MovementType,
                m.Quantity,
                m.PreviousPhysicalStock,
                m.NewPhysicalStock,
                m.UnitCostArs,
                m.UnitCostUsd,
                m.SerialNumbers,
                m.LotNumber,
                m.ReferenceType,
                m.ReferenceNumber,
                m.OperatorName,
                m.Notes,
                m.CreatedAtUtc);
        }).ToList();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var tokens = SearchText.Parse(request.Search);
            dtos = dtos.Where(d => tokens.All(t =>
                SearchText.Fold(d.ProductName).Contains(t.Text)
                || SearchText.Fold(d.ProductCode).Contains(t.Text)
                || SearchText.Fold(d.ReferenceNumber).Contains(t.Text))).ToList();
        }

        return Result<IReadOnlyList<StockMovementDto>>.Success(dtos);
    }

    public async Task<Result<Guid>> Handle(GeneratePurchaseRequestFromStockCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var stocks = await _dbContext.StockItems
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        var criticalStocks = stocks.Where(s => (s.PhysicalStock - s.ReservedStock) <= s.MinimumStock).ToList();
        if (criticalStocks.Count == 0)
        {
            return Result<Guid>.Failure(Error.Validation("Sales.Reorder.NoItems", "No hay artículos con stock crítico por debajo del mínimo actualmente."));
        }

        var productIds = criticalStocks.Select(s => s.ProductId).ToList();
        var typedProductIds = productIds.Select(id => new ProductId(id)).ToList();
        var products = await _dbContext.Products.AsNoTracking().Where(p => typedProductIds.Contains(p.Id)).ToListAsync(cancellationToken);
        var prodMap = products.ToDictionary(p => p.Id.Value);

        var reqNumber = await _dbContext.NextNumberAsync(tenantId, DocumentKind.PurchaseRequest, cancellationToken);

        var purchaseRequest = PurchaseRequest.Create(
            tenantId,
            reqNumber,
            "Motor de Inventario",
            "Logística y Almacén",
            "Normal",
            DateTime.UtcNow.AddDays(7),
            request.Notes ?? "Generado automáticamente por el motor de inventario al detectar stock crítico.");

        foreach (var cs in criticalStocks)
        {
            if (prodMap.TryGetValue(cs.ProductId, out var prod))
            {
                var neededQty = Math.Max(cs.MinimumStock * 2, 5); // Sugerencia de compra
                purchaseRequest.AddItem(prod.Id.Value, prod.Code, prod.Name, neededQty, prod.BaseUnit ?? "u", prod.CostPrice, "Reabastecimiento");
            }
        }

        _dbContext.PurchaseRequests.Add(purchaseRequest);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(purchaseRequest.Id);
    }

    public async Task<Result<IReadOnlyList<ProductSupplierDto>>> Handle(ListProductSuppliersQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var links = await _dbContext.ProductSuppliers
            .AsNoTracking()
            .Where(ps => ps.ProductId == request.ProductId && ps.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        var supplierIds = links.Select(l => l.SupplierId).Distinct().ToList();
        var suppliers = await _dbContext.Database
            .SqlQueryRaw<SupplierRaw>("SELECT \"Id\", \"LegalName\" FROM crm.suppliers WHERE \"TenantId\" = {0}", tenantId.Value)
            .ToListAsync(cancellationToken);

        var suppMap = suppliers.ToDictionary(s => s.Id, s => s.LegalName);

        IReadOnlyList<ProductSupplierDto> dtos = links.Select(l => new ProductSupplierDto(
            l.Id,
            l.ProductId,
            l.SupplierId,
            suppMap.TryGetValue(l.SupplierId, out var name) ? name : "Proveedor",
            l.SupplierProductCode,
            l.PurchasePrice,
            l.Currency,
            l.LeadTimeDays,
            l.MinimumOrderQuantity,
            l.IsPreferred,
            l.CreatedAtUtc)).ToList();

        return Result<IReadOnlyList<ProductSupplierDto>>.Success(dtos);
    }

    public async Task<Result<ProductSupplierDto>> Handle(LinkProductSupplierCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenantContext.TenantId;
        var link = LealControl.Modules.Sales.Domain.Inventory.ProductSupplier.Create(
            tenantId,
            request.ProductId,
            request.SupplierId,
            request.SupplierProductCode,
            request.PurchasePrice,
            request.Currency,
            request.LeadTimeDays,
            request.MinimumOrderQuantity,
            request.IsPreferred);

        _dbContext.ProductSuppliers.Add(link);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<ProductSupplierDto>.Success(new ProductSupplierDto(
            link.Id,
            link.ProductId,
            link.SupplierId,
            "Proveedor Registrado",
            link.SupplierProductCode,
            link.PurchasePrice,
            link.Currency,
            link.LeadTimeDays,
            link.MinimumOrderQuantity,
            link.IsPreferred,
            link.CreatedAtUtc));
    }

    private static StockTransferDto MapTransfer(StockTransfer t)
    {
        return new StockTransferDto(
            t.Id,
            t.TransferNumber,
            t.OriginWarehouseId,
            t.OriginWarehouseName,
            t.DestinationWarehouseId,
            t.DestinationWarehouseName,
            t.Status.ToString(),
            t.OperatorName,
            t.DispatchedAtUtc,
            t.ReceivedAtUtc,
            t.Notes,
            t.Items.Select(i => new StockTransferItemDto(
                i.Id,
                i.ProductId,
                i.ProductCode,
                i.ProductName,
                i.Quantity,
                i.SerialNumbers,
                i.LotNumber)).ToList(),
            t.CreatedAtUtc);
    }

    private sealed record SupplierRaw(Guid Id, string LegalName);
}
