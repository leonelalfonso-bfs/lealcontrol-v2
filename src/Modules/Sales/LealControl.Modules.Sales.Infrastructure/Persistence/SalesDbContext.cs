using LealControl.BuildingBlocks.Persistence;
using LealControl.Modules.Sales.Application.Abstractions;
using LealControl.Modules.Sales.Domain.Orders;
using LealControl.Modules.Sales.Domain.Products;
using LealControl.Modules.Sales.Domain.Purchases;
using LealControl.Modules.Sales.Domain.Quotes;
using LealControl.Modules.Sales.Domain.Production;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LealControl.Modules.Sales.Infrastructure.Persistence;

public sealed class SalesDbContext : DbContext, ISalesUnitOfWork
{
    public const string Schema = "sales";

    public SalesDbContext(DbContextOptions<SalesDbContext> options)
        : base(options)
    {
    }

    private IDbContextTransaction? _numbering;

    /// <summary>Abre una transacción para tomar un número, si no hay una: la cierra el próximo guardado, junto con el documento.</summary>
    internal async Task JoinNumberingTransactionAsync(CancellationToken cancellationToken)
    {
        if (Database.CurrentTransaction is null) _numbering = await Database.BeginTransactionAsync(cancellationToken);
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        if (_numbering is null) return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        await using var transaction = _numbering;
        _numbering = null;
        var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return saved;
    }

    public DbSet<Quote> Quotes => Set<Quote>();

    public DbSet<HistoricalQuote> HistoricalQuotes => Set<HistoricalQuote>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductionBom> ProductionBoms => Set<ProductionBom>();
    public DbSet<ProductionBomLine> ProductionBomLines => Set<ProductionBomLine>();
    public DbSet<ProductionOrder> ProductionOrders => Set<ProductionOrder>();
    public DbSet<ProductionWorkCenter> ProductionWorkCenters => Set<ProductionWorkCenter>();
    public DbSet<ProductionRoute> ProductionRoutes => Set<ProductionRoute>();
    public DbSet<ProductionOperation> ProductionOperations => Set<ProductionOperation>();
    public DbSet<ProductionExecutionEntry> ProductionExecutionEntries => Set<ProductionExecutionEntry>();
    public DbSet<ProductionVariant> ProductionVariants => Set<ProductionVariant>();

    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();

    public DbSet<LealControl.Modules.Sales.Domain.Inventory.Warehouse> Warehouses => Set<LealControl.Modules.Sales.Domain.Inventory.Warehouse>();

    public DbSet<LealControl.Modules.Sales.Domain.Inventory.StockItem> StockItems => Set<LealControl.Modules.Sales.Domain.Inventory.StockItem>();

    public DbSet<LealControl.Modules.Sales.Domain.Inventory.StockMovement> StockMovements => Set<LealControl.Modules.Sales.Domain.Inventory.StockMovement>();

    public DbSet<LealControl.Modules.Sales.Domain.Inventory.StockTransfer> StockTransfers => Set<LealControl.Modules.Sales.Domain.Inventory.StockTransfer>();

    public DbSet<LealControl.Modules.Sales.Domain.Inventory.StockTransferItem> StockTransferItems => Set<LealControl.Modules.Sales.Domain.Inventory.StockTransferItem>();

    public DbSet<LealControl.Modules.Sales.Domain.Inventory.ProductSupplier> ProductSuppliers => Set<LealControl.Modules.Sales.Domain.Inventory.ProductSupplier>();

    public DbSet<LealControl.Modules.Sales.Domain.Remitos.Remito> Remitos => Set<LealControl.Modules.Sales.Domain.Remitos.Remito>();

    public DbSet<LealControl.Modules.Sales.Domain.Remitos.RemitoReturn> RemitoReturns => Set<LealControl.Modules.Sales.Domain.Remitos.RemitoReturn>();

    public DbSet<LealControl.Modules.Sales.Domain.Invoices.Invoice> Invoices => Set<LealControl.Modules.Sales.Domain.Invoices.Invoice>();

    public DbSet<LealControl.Modules.Sales.Domain.Invoices.FiscalAuthorizationAttempt> FiscalAuthorizationAttempts => Set<LealControl.Modules.Sales.Domain.Invoices.FiscalAuthorizationAttempt>();

    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();

    public DbSet<PurchaseReception> PurchaseReceptions => Set<PurchaseReception>();

    public DbSet<PurchaseInvoice> PurchaseInvoices => Set<PurchaseInvoice>();

    public DbSet<PurchaseArcaVoucher> PurchaseArcaVouchers => Set<PurchaseArcaVoucher>();

    public DbSet<PurchaseRequest> PurchaseRequests => Set<PurchaseRequest>();

    public DbSet<PurchaseQuotation> PurchaseQuotations => Set<PurchaseQuotation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddSearchTextFunctions();
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SalesDbContext).Assembly);
        modelBuilder.Entity<ProductionBom>(b => { b.ToTable("ProductionBoms"); b.HasKey(x => x.Id); b.Property(x => x.Version).HasMaxLength(40); b.Property(x => x.Name).HasMaxLength(160); b.Property(x => x.OutputQuantity).HasPrecision(18, 4); b.HasIndex(x => new { x.TenantId, x.ProductId, x.Version }).IsUnique(); b.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.ProductionBomId).OnDelete(DeleteBehavior.Cascade); });
        modelBuilder.Entity<ProductionBomLine>(b => { b.ToTable("ProductionBomLines"); b.HasKey(x => x.Id); b.Property(x => x.Quantity).HasPrecision(18, 4); b.Property(x => x.ScrapPercent).HasPrecision(8, 4); b.Property(x => x.Unit).HasMaxLength(20); b.Property(x => x.AppliesToVariant).HasMaxLength(160); });
        modelBuilder.Entity<ProductionOrder>(b => { b.ToTable("ProductionOrders"); b.HasKey(x => x.Id); b.Property(x => x.Number).HasMaxLength(50); b.Property(x => x.PlannedQuantity).HasPrecision(18, 4); b.Property(x => x.ProducedQuantity).HasPrecision(18, 4); b.Property(x => x.ScrappedQuantity).HasPrecision(18, 4); b.Property(x => x.Unit).HasMaxLength(20); b.Property(x => x.Notes).HasMaxLength(1000); b.HasIndex(x => new { x.TenantId, x.Number }).IsUnique(); });
        modelBuilder.Entity<ProductionWorkCenter>(b => { b.ToTable("ProductionWorkCenters"); b.HasKey(x => x.Id); b.Property(x => x.Code).HasMaxLength(40); b.Property(x => x.Name).HasMaxLength(160); b.Property(x => x.Description).HasMaxLength(500); b.Property(x => x.CapacityHoursPerDay).HasPrecision(8, 2); b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique(); });
        modelBuilder.Entity<ProductionRoute>(b => { b.ToTable("ProductionRoutes"); b.HasKey(x => x.Id); b.Property(x => x.Version).HasMaxLength(40); b.Property(x => x.Name).HasMaxLength(160); b.HasIndex(x => new { x.TenantId, x.ProductId, x.Version }).IsUnique(); b.HasMany(x => x.Operations).WithOne().HasForeignKey(x => x.ProductionRouteId).OnDelete(DeleteBehavior.Cascade); });
        modelBuilder.Entity<ProductionOperation>(b => { b.ToTable("ProductionOperations"); b.HasKey(x => x.Id); b.Property(x => x.Code).HasMaxLength(40); b.Property(x => x.Name).HasMaxLength(160); b.Property(x => x.SetupMinutes).HasPrecision(10, 2); b.Property(x => x.RunMinutesPerUnit).HasPrecision(10, 4); });
        modelBuilder.Entity<ProductionExecutionEntry>(b => { b.ToTable("ProductionExecutionEntries"); b.HasKey(x => x.Id); b.Property(x => x.Quantity).HasPrecision(18, 4); b.Property(x => x.Unit).HasMaxLength(20); b.Property(x => x.LotNumber).HasMaxLength(120); b.Property(x => x.SerialNumbers).HasMaxLength(2000); b.Property(x => x.Notes).HasMaxLength(1000); });
        modelBuilder.Entity<ProductionVariant>(b => { b.ToTable("ProductionVariants"); b.HasKey(x => x.Id); b.Property(x => x.Code).HasMaxLength(80); b.Property(x => x.Name).HasMaxLength(160); b.Property(x => x.AttributesJson).HasMaxLength(2000); b.HasIndex(x => new { x.TenantId, x.ProductId, x.Code }).IsUnique(); });
    }

    public Task EnsureTablesCreatedAsync(CancellationToken cancellationToken = default) =>
        SchemaInitializationGate.RunOnceAsync(this, "sales", EnsureTablesCreatedCoreAsync);

    private async Task EnsureTablesCreatedCoreAsync(CancellationToken cancellationToken = default)
    {
        var sql = @"
            CREATE SCHEMA IF NOT EXISTS sales;

            CREATE TABLE IF NOT EXISTS sales.""Warehouses"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""Code"" character varying(50) NOT NULL,
                ""Name"" character varying(200) NOT NULL,
                ""Type"" integer NOT NULL,
                ""Address"" character varying(500),
                ""AssignedTechnicianName"" character varying(200),
                ""IsActive"" boolean NOT NULL DEFAULT true,
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );

            CREATE TABLE IF NOT EXISTS sales.""StockItems"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""ProductId"" uuid NOT NULL,
                ""WarehouseId"" uuid,
                ""WarehouseName"" character varying(200),
                ""PhysicalStock"" numeric(18,4) NOT NULL DEFAULT 0,
                ""ReservedStock"" numeric(18,4) NOT NULL DEFAULT 0,
                ""IncomingStock"" numeric(18,4) NOT NULL DEFAULT 0,
                ""MinimumStock"" numeric(18,4) NOT NULL DEFAULT 0,
                ""ReorderPoint"" numeric(18,4) NOT NULL DEFAULT 0,
                ""WarehouseLocation"" character varying(200),
                ""UpdatedAtUtc"" timestamp with time zone NOT NULL
            );

            CREATE TABLE IF NOT EXISTS sales.""StockMovements"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""ProductId"" uuid NOT NULL,
                ""WarehouseId"" uuid,
                ""WarehouseName"" character varying(200),
                ""MovementType"" character varying(100) NOT NULL,
                ""Quantity"" numeric(18,4) NOT NULL,
                ""PreviousPhysicalStock"" numeric(18,4) NOT NULL,
                ""NewPhysicalStock"" numeric(18,4) NOT NULL,
                ""UnitCostArs"" numeric(18,4),
                ""UnitCostUsd"" numeric(18,4),
                ""SerialNumbers"" character varying(1000),
                ""LotNumber"" character varying(200),
                ""ReferenceId"" uuid,
                ""ReferenceType"" character varying(100),
                ""ReferenceNumber"" character varying(100),
                ""OperatorName"" character varying(200),
                ""Notes"" character varying(1000),
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );

            CREATE TABLE IF NOT EXISTS sales.""StockTransfers"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""TransferNumber"" character varying(50) NOT NULL,
                ""OriginWarehouseId"" uuid NOT NULL,
                ""OriginWarehouseName"" character varying(200) NOT NULL,
                ""DestinationWarehouseId"" uuid NOT NULL,
                ""DestinationWarehouseName"" character varying(200) NOT NULL,
                ""Status"" integer NOT NULL,
                ""OperatorName"" character varying(200),
                ""DispatchedAtUtc"" timestamp with time zone,
                ""ReceivedAtUtc"" timestamp with time zone,
                ""Notes"" character varying(1000),
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );

            CREATE TABLE IF NOT EXISTS sales.""StockTransferItems"" (
                ""Id"" uuid PRIMARY KEY,
                ""StockTransferId"" uuid NOT NULL REFERENCES sales.""StockTransfers""(""Id"") ON DELETE CASCADE,
                ""ProductId"" uuid NOT NULL,
                ""ProductCode"" character varying(100) NOT NULL,
                ""ProductName"" character varying(200) NOT NULL,
                ""Quantity"" numeric(18,4) NOT NULL,
                ""SerialNumbers"" character varying(1000),
                ""LotNumber"" character varying(200)
            );

            -- Pedido de venta compartía el valor con Aceptado: los presupuestos con pedido quedaron como Aceptado.
            UPDATE sales.quotes q SET ""Status"" = 'Ordered'
            WHERE q.""Status"" = 'Accepted'
              AND EXISTS (SELECT 1 FROM sales.orders o WHERE o.""QuoteId"" = q.""Id"" AND o.""Status"" <> 'Cancelled');

            CREATE SCHEMA IF NOT EXISTS purchases;
            CREATE TABLE IF NOT EXISTS purchases.purchase_invoice_arca_checks (
                purchase_invoice_id uuid PRIMARY KEY,
                tenant_id uuid NOT NULL,
                outcome character varying(20) NOT NULL,
                detail character varying(500) NOT NULL,
                checked_at timestamp with time zone NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_purchase_invoice_arca_checks_tenant ON purchases.purchase_invoice_arca_checks (tenant_id);

            ALTER TABLE sales.quote_lines ADD COLUMN IF NOT EXISTS ""TechnicalDetail"" text;

            ALTER TABLE sales.""StockItems"" ADD COLUMN IF NOT EXISTS ""WarehouseId"" uuid;
            ALTER TABLE sales.""StockItems"" ADD COLUMN IF NOT EXISTS ""WarehouseName"" character varying(200);
            ALTER TABLE sales.""StockItems"" ADD COLUMN IF NOT EXISTS ""IncomingStock"" numeric(18,4) NOT NULL DEFAULT 0;

            ALTER TABLE sales.""StockMovements"" ADD COLUMN IF NOT EXISTS ""WarehouseId"" uuid;
            ALTER TABLE sales.""StockMovements"" ADD COLUMN IF NOT EXISTS ""WarehouseName"" character varying(200);
            ALTER TABLE sales.""StockMovements"" ADD COLUMN IF NOT EXISTS ""UnitCostArs"" numeric(18,4);
            ALTER TABLE sales.""StockMovements"" ADD COLUMN IF NOT EXISTS ""UnitCostUsd"" numeric(18,4);
            ALTER TABLE sales.""StockMovements"" ADD COLUMN IF NOT EXISTS ""SerialNumbers"" character varying(1000);
            ALTER TABLE sales.""StockMovements"" ADD COLUMN IF NOT EXISTS ""LotNumber"" character varying(200);
            ALTER TABLE sales.""StockMovements"" ADD COLUMN IF NOT EXISTS ""ReferenceNumber"" character varying(100);
            ALTER TABLE sales.""StockMovements"" ADD COLUMN IF NOT EXISTS ""OperatorName"" character varying(200);

            CREATE TABLE IF NOT EXISTS sales.""ProductionBoms"" (
                ""Id"" uuid PRIMARY KEY, ""TenantId"" uuid NOT NULL, ""ProductId"" uuid NOT NULL,
                ""Version"" character varying(40) NOT NULL, ""Name"" character varying(160) NOT NULL,
                ""Description"" character varying(1000), ""OutputQuantity"" numeric(18,4) NOT NULL DEFAULT 1,
                ""OutputUnit"" character varying(20) NOT NULL, ""IsActive"" boolean NOT NULL DEFAULT true,
                ""ValidFromUtc"" timestamp with time zone, ""ValidToUtc"" timestamp with time zone,
                ""CreatedAtUtc"" timestamp with time zone NOT NULL, ""UpdatedAtUtc"" timestamp with time zone NOT NULL,
                CONSTRAINT ""UX_ProductionBoms_Tenant_Product_Version"" UNIQUE (""TenantId"", ""ProductId"", ""Version"")
            );
            CREATE TABLE IF NOT EXISTS sales.""ProductionBomLines"" (
                ""Id"" uuid PRIMARY KEY, ""ProductionBomId"" uuid NOT NULL REFERENCES sales.""ProductionBoms""(""Id"") ON DELETE CASCADE,
                ""ComponentProductId"" uuid NOT NULL, ""SubstituteProductId"" uuid, ""Quantity"" numeric(18,4) NOT NULL, ""Unit"" character varying(20) NOT NULL,
                ""ScrapPercent"" numeric(8,4) NOT NULL DEFAULT 0, ""AppliesToVariant"" character varying(160),
                ""IsOptional"" boolean NOT NULL DEFAULT false, ""SortOrder"" integer NOT NULL DEFAULT 0
            );
            ALTER TABLE sales.""ProductionBomLines"" ADD COLUMN IF NOT EXISTS ""SubstituteProductId"" uuid;
            CREATE TABLE IF NOT EXISTS sales.""ProductionOrders"" (
                ""Id"" uuid PRIMARY KEY, ""TenantId"" uuid NOT NULL, ""Number"" character varying(50) NOT NULL,
                ""ProductId"" uuid NOT NULL, ""BomId"" uuid, ""PlannedQuantity"" numeric(18,4) NOT NULL,
                ""ProducedQuantity"" numeric(18,4) NOT NULL DEFAULT 0, ""ScrappedQuantity"" numeric(18,4) NOT NULL DEFAULT 0,
                ""Unit"" character varying(20) NOT NULL, ""Status"" integer NOT NULL DEFAULT 0,
                ""PlannedStartUtc"" timestamp with time zone, ""PlannedEndUtc"" timestamp with time zone,
                ""StartedAtUtc"" timestamp with time zone, ""CompletedAtUtc"" timestamp with time zone,
                ""Notes"" character varying(1000), ""CreatedAtUtc"" timestamp with time zone NOT NULL,
                ""UpdatedAtUtc"" timestamp with time zone NOT NULL,
                CONSTRAINT ""UX_ProductionOrders_Tenant_Number"" UNIQUE (""TenantId"", ""Number"")
            );
            CREATE TABLE IF NOT EXISTS sales.""ProductionWorkCenters"" (
                ""Id"" uuid PRIMARY KEY, ""TenantId"" uuid NOT NULL, ""Code"" character varying(40) NOT NULL,
                ""Name"" character varying(160) NOT NULL, ""Description"" character varying(500),
                ""CapacityHoursPerDay"" numeric(8,2) NOT NULL DEFAULT 8, ""IsActive"" boolean NOT NULL DEFAULT true,
                ""CreatedAtUtc"" timestamp with time zone NOT NULL, ""UpdatedAtUtc"" timestamp with time zone NOT NULL,
                CONSTRAINT ""UX_ProductionWorkCenters_Tenant_Code"" UNIQUE (""TenantId"", ""Code"")
            );
            CREATE TABLE IF NOT EXISTS sales.""ProductionRoutes"" (
                ""Id"" uuid PRIMARY KEY, ""TenantId"" uuid NOT NULL, ""ProductId"" uuid NOT NULL,
                ""Version"" character varying(40) NOT NULL, ""Name"" character varying(160) NOT NULL,
                ""IsActive"" boolean NOT NULL DEFAULT true, ""CreatedAtUtc"" timestamp with time zone NOT NULL,
                ""UpdatedAtUtc"" timestamp with time zone NOT NULL,
                CONSTRAINT ""UX_ProductionRoutes_Tenant_Product_Version"" UNIQUE (""TenantId"", ""ProductId"", ""Version"")
            );
            CREATE TABLE IF NOT EXISTS sales.""ProductionOperations"" (
                ""Id"" uuid PRIMARY KEY, ""ProductionRouteId"" uuid NOT NULL REFERENCES sales.""ProductionRoutes""(""Id"") ON DELETE CASCADE,
                ""WorkCenterId"" uuid NOT NULL, ""Sequence"" integer NOT NULL, ""Code"" character varying(40) NOT NULL,
                ""Name"" character varying(160) NOT NULL, ""SetupMinutes"" numeric(10,2) NOT NULL DEFAULT 0,
                ""RunMinutesPerUnit"" numeric(10,4) NOT NULL DEFAULT 0, ""IsQualityCheckpoint"" boolean NOT NULL DEFAULT false
            );
            CREATE TABLE IF NOT EXISTS sales.""ProductionExecutionEntries"" (
                ""Id"" uuid PRIMARY KEY, ""TenantId"" uuid NOT NULL, ""ProductionOrderId"" uuid NOT NULL,
                ""ProductId"" uuid NOT NULL, ""Quantity"" numeric(18,4) NOT NULL, ""Unit"" character varying(20) NOT NULL,
                ""Type"" integer NOT NULL, ""LotNumber"" character varying(120), ""SerialNumbers"" character varying(2000),
                ""Notes"" character varying(1000), ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );
            CREATE TABLE IF NOT EXISTS sales.""ProductionVariants"" (
                ""Id"" uuid PRIMARY KEY, ""TenantId"" uuid NOT NULL, ""ProductId"" uuid NOT NULL,
                ""Code"" character varying(80) NOT NULL, ""Name"" character varying(160) NOT NULL,
                ""AttributesJson"" character varying(2000), ""IsActive"" boolean NOT NULL DEFAULT true,
                ""CreatedAtUtc"" timestamp with time zone NOT NULL, ""UpdatedAtUtc"" timestamp with time zone NOT NULL,
                CONSTRAINT ""UX_ProductionVariants_Tenant_Product_Code"" UNIQUE (""TenantId"", ""ProductId"", ""Code"")
            );
            DO $$ 
            BEGIN 
                IF EXISTS (
                    SELECT 1 FROM information_schema.columns 
                    WHERE table_schema = 'sales' AND table_name = 'products' AND column_name = 'image_path'
                ) THEN 
                    ALTER TABLE sales.products ALTER COLUMN image_path TYPE text;
                END IF;
                IF EXISTS (
                    SELECT 1 FROM information_schema.columns 
                    WHERE table_schema = 'sales' AND table_name = 'products' AND column_name = 'ImagePath'
                ) THEN 
                    ALTER TABLE sales.products ALTER COLUMN ""ImagePath"" TYPE text;
                END IF;
                IF EXISTS (
                    SELECT 1 FROM information_schema.columns 
                    WHERE table_schema = 'public' AND table_name = 'products' AND column_name = 'image_path'
                ) THEN 
                    ALTER TABLE public.products ALTER COLUMN image_path TYPE text;
                END IF;
                IF EXISTS (
                    SELECT 1 FROM information_schema.columns 
                    WHERE table_schema = 'public' AND table_name = 'products' AND column_name = 'ImagePath'
                ) THEN 
                    ALTER TABLE public.products ALTER COLUMN ""ImagePath"" TYPE text;
                END IF;
            END $$;

            CREATE TABLE IF NOT EXISTS sales.""GrainContracts"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""ContractNumber"" character varying(50) NOT NULL,
                ""ContractType"" character varying(30) NOT NULL DEFAULT 'Compra',
                ""GrainType"" character varying(50) NOT NULL,
                ""Harvest"" character varying(20) NOT NULL DEFAULT '2025/2026',
                ""PricingMode"" character varying(30) NOT NULL DEFAULT 'PrecioHecho',
                ""PricePerTon"" numeric(18,2) NOT NULL DEFAULT 0,
                ""Currency"" character varying(10) NOT NULL DEFAULT 'USD',
                ""PricingReference"" character varying(100),
                ""TotalTons"" numeric(18,2) NOT NULL,
                ""DeliveredTons"" numeric(18,2) NOT NULL DEFAULT 0,
                ""FixedTons"" numeric(18,2) NOT NULL DEFAULT 0,
                ""LiquidatedTons"" numeric(18,2) NOT NULL DEFAULT 0,
                ""SellerCustomerId"" uuid,
                ""SellerName"" character varying(200) NOT NULL,
                ""BuyerCustomerId"" uuid,
                ""BuyerName"" character varying(200) NOT NULL,
                ""BrokerCommissionPercentage"" numeric(8,4) NOT NULL DEFAULT 1.0,
                ""BrokerCommissionAmount"" numeric(18,2) NOT NULL DEFAULT 0,
                ""DeliveryPort"" character varying(150),
                ""DeliveryStartDate"" timestamp with time zone,
                ""DeliveryEndDate"" timestamp with time zone,
                ""Status"" character varying(30) NOT NULL DEFAULT 'Activo',
                ""Notes"" character varying(1000),
                ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT now(),
                ""UpdatedAtUtc"" timestamp with time zone NOT NULL DEFAULT now()
            );

            CREATE TABLE IF NOT EXISTS sales.""GrainPriceFixations"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""ContractId"" uuid NOT NULL,
                ""FixationNumber"" character varying(50) NOT NULL,
                ""FixationDateUtc"" timestamp with time zone NOT NULL DEFAULT now(),
                ""FixedTons"" numeric(18,2) NOT NULL,
                ""PricePerTon"" numeric(18,2) NOT NULL,
                ""Currency"" character varying(10) NOT NULL DEFAULT 'USD',
                ""MarketReference"" character varying(100),
                ""BrokerageAmount"" numeric(18,2) NOT NULL DEFAULT 0,
                ""Notes"" character varying(500),
                ""Status"" character varying(30) NOT NULL DEFAULT 'Confirmada',
                ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT now()
            );

            CREATE TABLE IF NOT EXISTS sales.""GrainDeliveries"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""ContractId"" uuid NOT NULL,
                ""DeliveryNumber"" character varying(50) NOT NULL,
                ""CpeNumber"" character varying(50),
                ""CtgNumber"" character varying(50),
                ""TruckPlate"" character varying(20),
                ""TrailerPlate"" character varying(20),
                ""DriverName"" character varying(150),
                ""GrossWeightKg"" numeric(18,2) NOT NULL DEFAULT 0,
                ""TareWeightKg"" numeric(18,2) NOT NULL DEFAULT 0,
                ""NetWeightKg"" numeric(18,2) NOT NULL DEFAULT 0,
                ""HumidityPercentage"" numeric(8,2) NOT NULL DEFAULT 14.0,
                ""ForeignMatterPercentage"" numeric(8,2) NOT NULL DEFAULT 0,
                ""DamagedPercentage"" numeric(8,2) NOT NULL DEFAULT 0,
                ""CommercialNetWeightTons"" numeric(18,2) NOT NULL DEFAULT 0,
                ""QualityGrade"" character varying(30) NOT NULL DEFAULT 'Grado 2 (Cámara)',
                ""DestinationSiloOrPort"" character varying(150),
                ""ReceivedAtUtc"" timestamp with time zone NOT NULL DEFAULT now(),
                ""Status"" character varying(30) NOT NULL DEFAULT 'Descargado'
            );

            CREATE TABLE IF NOT EXISTS sales.""GrainSettlements"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""ContractId"" uuid,
                ""SettlementNumber"" character varying(50) NOT NULL,
                ""SettlementType"" character varying(40) NOT NULL DEFAULT 'LPG_Primaria',
                ""GrainType"" character varying(50) NOT NULL,
                ""SellerName"" character varying(200) NOT NULL,
                ""BuyerName"" character varying(200) NOT NULL,
                ""Tons"" numeric(18,2) NOT NULL,
                ""PricePerTon"" numeric(18,2) NOT NULL,
                ""GrossAmount"" numeric(18,2) NOT NULL,
                ""DryingAndConditioningAmount"" numeric(18,2) NOT NULL DEFAULT 0,
                ""StorageAmount"" numeric(18,2) NOT NULL DEFAULT 0,
                ""BrokerageAmount"" numeric(18,2) NOT NULL DEFAULT 0,
                ""VatRate"" numeric(8,2) NOT NULL DEFAULT 10.5,
                ""VatAmount"" numeric(18,2) NOT NULL DEFAULT 0,
                ""SisaRetentionPercentage"" numeric(8,2) NOT NULL DEFAULT 5.0,
                ""SisaRetentionAmount"" numeric(18,2) NOT NULL DEFAULT 0,
                ""NetAmount"" numeric(18,2) NOT NULL,
                ""Currency"" character varying(10) NOT NULL DEFAULT 'USD',
                ""Status"" character varying(30) NOT NULL DEFAULT 'Emitida',
                ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT now()
            );

            CREATE TABLE IF NOT EXISTS sales.""GrainMarketPrices"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""PriceDate"" timestamp with time zone NOT NULL,
                ""GrainType"" character varying(50) NOT NULL,
                ""Market"" character varying(100) NOT NULL DEFAULT 'Pizarra Rosario',
                ""Currency"" character varying(10) NOT NULL DEFAULT 'USD',
                ""SettlementPrice"" numeric(18,2) NOT NULL,
                ""MinPrice"" numeric(18,2),
                ""MaxPrice"" numeric(18,2),
                ""DailyVariationPercentage"" numeric(8,2) NOT NULL DEFAULT 0,
                ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT now()
            );

            DO $$ 
            BEGIN 
                IF NOT EXISTS (
                    SELECT 1 FROM information_schema.columns 
                    WHERE table_schema = 'sales' AND table_name = 'remitos' AND (column_name = 'InvoiceId' OR column_name = 'invoice_id')
                ) THEN 
                    ALTER TABLE sales.remitos ADD COLUMN ""InvoiceId"" uuid;
                END IF;
                IF NOT EXISTS (
                    SELECT 1 FROM information_schema.columns 
                    WHERE table_schema = 'sales' AND table_name = 'remitos' AND (column_name = 'InvoiceNumber' OR column_name = 'invoice_number')
                ) THEN 
                    ALTER TABLE sales.remitos ADD COLUMN ""InvoiceNumber"" character varying(32);
                END IF;

                IF EXISTS (
                    SELECT 1 FROM information_schema.columns 
                    WHERE table_schema = 'purchases' AND table_name = 'purchase_receptions' AND (column_name = 'SupplierRemitoNumber' OR column_name = 'supplier_remito_number')
                ) THEN 
                    ALTER TABLE purchases.purchase_receptions ALTER COLUMN ""SupplierRemitoNumber"" DROP NOT NULL;
                END IF;

                IF NOT EXISTS (
                    SELECT 1 FROM information_schema.columns
                    WHERE table_schema = 'purchases' AND table_name = 'purchase_receptions'
                      AND (column_name = 'Status' OR column_name = 'status')
                ) THEN
                    ALTER TABLE purchases.purchase_receptions
                        ADD COLUMN ""Status"" character varying(32) NOT NULL DEFAULT 'Received';
                END IF;
            END $$;
        ";

        Exception? schemaError = null;
        try
        {
            await Database.ExecuteSqlRawAsync(sql, cancellationToken);
        }
        catch (Exception ex)
        {
            schemaError = ex;
        }

        // Una factura de compra puede tener varias recepciones: el vínculo que estaba en la factura pasa a esta tabla.
        await Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                IF to_regclass('purchases.purchase_invoices') IS NOT NULL AND to_regclass('purchases.purchase_reception_items') IS NOT NULL THEN
                    ALTER TABLE purchases.purchase_invoices ADD COLUMN IF NOT EXISTS "ReceptionClosed" boolean NOT NULL DEFAULT false;
                    ALTER TABLE purchases.purchase_reception_items ADD COLUMN IF NOT EXISTS "PurchaseOrderItemId" uuid;
                    CREATE TABLE IF NOT EXISTS purchases.purchase_invoice_receptions (
                        "Id" uuid PRIMARY KEY,
                        "TenantId" uuid NOT NULL,
                        "PurchaseInvoiceId" uuid NOT NULL,
                        "ReceptionId" uuid NOT NULL,
                        "CreatedAtUtc" timestamp with time zone NOT NULL DEFAULT now()
                    );
                    CREATE UNIQUE INDEX IF NOT EXISTS "IX_purchase_invoice_receptions_PurchaseInvoiceId_ReceptionId"
                        ON purchases.purchase_invoice_receptions ("PurchaseInvoiceId", "ReceptionId");
                    CREATE INDEX IF NOT EXISTS "IX_purchase_invoice_receptions_ReceptionId" ON purchases.purchase_invoice_receptions ("ReceptionId");
                    INSERT INTO purchases.purchase_invoice_receptions ("Id", "TenantId", "PurchaseInvoiceId", "ReceptionId", "CreatedAtUtc")
                    SELECT gen_random_uuid(), i."TenantId", i."Id", i."PurchaseReceptionId", i."CreatedAtUtc"
                      FROM purchases.purchase_invoices i
                      JOIN purchases.purchase_receptions r ON r."Id" = i."PurchaseReceptionId"
                    ON CONFLICT DO NOTHING;
                END IF;
            END $$;
            """,
            cancellationToken);

        // Aparte del script grande: sin esta columna, guardar un presupuesto responde 500.
        await Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM information_schema.tables
                    WHERE table_schema = 'sales' AND table_name = 'quote_lines'
                ) THEN
                    ALTER TABLE sales.quote_lines ADD COLUMN IF NOT EXISTS "TechnicalDetail" text;
                END IF;
            END $$;
            """,
            cancellationToken);

        await Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS sales.historical_quotes (
                "Id" uuid PRIMARY KEY,
                "TenantId" uuid NOT NULL,
                "SourceSystem" character varying(40) NOT NULL,
                "LegacyId" bigint NOT NULL,
                "LegacyParentId" bigint,
                "QuoteNumber" character varying(100) NOT NULL,
                "Revision" integer NOT NULL,
                "CustomerId" uuid NOT NULL,
                "CustomerName" character varying(200) NOT NULL,
                "QuoteDate" date NOT NULL,
                "Currency" character varying(32) NOT NULL,
                "Status" character varying(32) NOT NULL,
                "NetTotal" numeric(18,2) NOT NULL,
                "SourceSnapshot" jsonb NOT NULL,
                "LinesSnapshot" jsonb NOT NULL,
                CONSTRAINT "UX_HistoricalQuotes_Tenant_Source_Legacy" UNIQUE ("TenantId", "SourceSystem", "LegacyId")
            );
            """,
            cancellationToken);

        await Database.ExecuteSqlRawAsync(
            """
            ALTER TABLE sales.quotes ADD COLUMN IF NOT EXISTS "DeliveryTimeText" character varying(200);
            ALTER TABLE sales.orders ADD COLUMN IF NOT EXISTS "DeliveryTimeText" character varying(200);
            ALTER TABLE sales.historical_quotes ADD COLUMN IF NOT EXISTS "PromotedQuoteId" uuid;
            """,
            cancellationToken);

        await Database.ExecuteSqlRawAsync("""
CREATE TABLE IF NOT EXISTS sales.remito_returns (
    "Id" uuid PRIMARY KEY,
    "TenantId" uuid NOT NULL,
    "RemitoId" uuid NOT NULL REFERENCES sales.remitos("Id"),
    "ReturnNumber" character varying(40) NOT NULL,
    "WarehouseId" uuid,
    "WarehouseName" character varying(120) NOT NULL,
    "Reason" character varying(400) NOT NULL,
    "Notes" character varying(1000),
    "ReceivedAtUtc" timestamp with time zone NOT NULL
);
CREATE INDEX IF NOT EXISTS "IX_remito_returns_TenantId_RemitoId"
    ON sales.remito_returns("TenantId", "RemitoId");
CREATE TABLE IF NOT EXISTS sales.remito_return_items (
    "Id" uuid PRIMARY KEY,
    "ReturnId" uuid NOT NULL REFERENCES sales.remito_returns("Id") ON DELETE CASCADE,
    "RemitoItemId" uuid NOT NULL REFERENCES sales.remito_items("Id"),
    "Quantity" numeric(18,4) NOT NULL CHECK ("Quantity" > 0)
);
CREATE INDEX IF NOT EXISTS "IX_remito_return_items_RemitoItemId"
    ON sales.remito_return_items("RemitoItemId");
""", cancellationToken);

        await Database.ExecuteSqlRawAsync("""
            ALTER TABLE sales.invoice_items ADD COLUMN IF NOT EXISTS "RemitoItemId" uuid;
            CREATE INDEX IF NOT EXISTS "IX_invoice_items_RemitoItemId"
                ON sales.invoice_items("RemitoItemId");
            """, cancellationToken);

        await Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS sales.fiscal_authorization_attempts (
                "Id" uuid PRIMARY KEY,
                "TenantId" uuid NOT NULL,
                "InvoiceId" uuid NOT NULL REFERENCES sales.invoices("Id"),
                "PointOfSale" integer NOT NULL CHECK ("PointOfSale" > 0),
                "VoucherType" integer NOT NULL CHECK ("VoucherType" > 0),
                "VoucherNumber" bigint NOT NULL CHECK ("VoucherNumber" > 0),
                "IssuerCuit" character varying(11) NOT NULL,
                "Production" boolean NOT NULL,
                "RequestHash" character varying(64) NOT NULL,
                "RecipientDocument" character varying(32) NOT NULL,
                "Total" numeric(18,2) NOT NULL CHECK ("Total" > 0),
                "Status" character varying(20) NOT NULL CHECK ("Status" IN ('Reserved','Pending','Unknown','Confirmed','Rejected')),
                "CreatedAtUtc" timestamp with time zone NOT NULL,
                "ResolvedAtUtc" timestamp with time zone,
                "Cae" character varying(14),
                "CaeDueDate" timestamp with time zone
            );
            ALTER TABLE sales.fiscal_authorization_attempts
                ADD COLUMN IF NOT EXISTS "IssuerCuit" character varying(11) NOT NULL DEFAULT '';
            ALTER TABLE sales.fiscal_authorization_attempts
                ADD COLUMN IF NOT EXISTS "Production" boolean NOT NULL DEFAULT false;
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_fiscal_attempt_invoice"
                ON sales.fiscal_authorization_attempts ("TenantId", "InvoiceId");
            -- Un número rechazado por ARCA no se consumió: el próximo envío puede reservarlo.
            DROP INDEX IF EXISTS sales."UX_fiscal_attempt_number";
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_fiscal_attempt_number_live"
                ON sales.fiscal_authorization_attempts ("TenantId", "PointOfSale", "VoucherType", "VoucherNumber")
                WHERE "Status" <> 'Rejected';
            ALTER TABLE sales.fiscal_authorization_attempts
                ADD COLUMN IF NOT EXISTS "RejectionDetail" character varying(1000);
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_invoice_authorized_number"
                ON sales.invoices ("TenantId", "PointOfSale", "InvoiceType", "InvoiceNumber")
                WHERE "Status" = 'Authorized';
            """, cancellationToken);

        await Database.ExecuteSqlRawAsync(FiscalReservationSchema.UpgradeSql, cancellationToken);

        await Database.ExecuteSqlRawAsync("""
            ALTER TABLE sales.invoices
                ADD COLUMN IF NOT EXISTS "FiscalConcept" integer NOT NULL DEFAULT 0;
            ALTER TABLE sales.invoices
                ADD COLUMN IF NOT EXISTS "ServiceFrom" timestamp with time zone;
            ALTER TABLE sales.invoices
                ADD COLUMN IF NOT EXISTS "ServiceTo" timestamp with time zone;
            ALTER TABLE sales.invoices
                ADD COLUMN IF NOT EXISTS "AssociatedInvoiceId" uuid;
            ALTER TABLE sales.invoices
                ADD COLUMN IF NOT EXISTS "PaidInForeignCurrency" boolean NOT NULL DEFAULT false;
            ALTER TABLE sales.invoices
                ADD COLUMN IF NOT EXISTS "ExchangeRateType" character varying(16);
            ALTER TABLE sales.invoices
                ADD COLUMN IF NOT EXISTS "ExchangeDifferenceImputationId" uuid;
            ALTER TABLE sales.invoices ADD COLUMN IF NOT EXISTS "FceCbu" character varying(22);
            ALTER TABLE sales.invoices ADD COLUMN IF NOT EXISTS "FceAlias" character varying(20);
            ALTER TABLE sales.invoices ADD COLUMN IF NOT EXISTS "FceTransferMode" character varying(3);
            ALTER TABLE sales.invoices ADD COLUMN IF NOT EXISTS "FceCancellation" boolean;
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_invoices_exchange_difference"
                ON sales.invoices ("TenantId", "ExchangeDifferenceImputationId")
                WHERE "ExchangeDifferenceImputationId" IS NOT NULL AND "Status" NOT IN ('Cancelled', 'Rejected');
            CREATE INDEX IF NOT EXISTS "IX_invoices_associated"
                ON sales.invoices ("TenantId", "AssociatedInvoiceId")
                WHERE "AssociatedInvoiceId" IS NOT NULL;
            -- Próximo número de cada documento, y quién lo cambió a mano.
            CREATE TABLE IF NOT EXISTS sales.document_numbers (
                "TenantId" uuid NOT NULL, "Kind" character varying(30) NOT NULL, "Prefix" character varying(10) NOT NULL DEFAULT '0001',
                "NextNumber" bigint NOT NULL DEFAULT 1, "UpdatedAtUtc" timestamp with time zone NOT NULL DEFAULT now(), PRIMARY KEY ("TenantId", "Kind")
            );
            CREATE TABLE IF NOT EXISTS sales.document_number_changes (
                "Id" uuid PRIMARY KEY, "TenantId" uuid NOT NULL, "Kind" character varying(30) NOT NULL, "Name" character varying(200) NOT NULL,
                "ChangedBy" character varying(200) NOT NULL, "ChangedAtUtc" timestamp with time zone NOT NULL DEFAULT now()
            );
            ALTER TABLE sales.orders
                ADD COLUMN IF NOT EXISTS "CustomerPurchaseOrder" character varying(100);
            ALTER TABLE sales.order_lines
                ADD COLUMN IF NOT EXISTS "SourceQuoteLineId" uuid;
            ALTER TABLE sales.invoice_items ADD COLUMN IF NOT EXISTS "OrderLineId" uuid;
            ALTER TABLE sales.invoices ADD COLUMN IF NOT EXISTS "ReplacesInvoiceId" uuid;
            ALTER TABLE sales.invoices ADD COLUMN IF NOT EXISTS "CancelReason" character varying(400);
            ALTER TABLE sales.invoices ADD COLUMN IF NOT EXISTS "CancelledBy" character varying(200);
            ALTER TABLE sales.invoices ADD COLUMN IF NOT EXISTS "CancelledAtUtc" timestamp with time zone;
            ALTER TABLE sales.remitos ADD COLUMN IF NOT EXISTS "CancelReason" character varying(400);
            ALTER TABLE sales.remitos ADD COLUMN IF NOT EXISTS "CancelledBy" character varying(200);
            ALTER TABLE sales.remitos ADD COLUMN IF NOT EXISTS "CancelledAtUtc" timestamp with time zone;
            ALTER TABLE sales.remito_items ADD COLUMN IF NOT EXISTS "AlreadyInvoiced" boolean NOT NULL DEFAULT false;
            -- El stock del producto es la suma de sus depósitos.
            UPDATE sales.products p SET "Stock" = s.total
            FROM (SELECT "TenantId", "ProductId", SUM("PhysicalStock") AS total FROM sales."StockItems" GROUP BY 1, 2) s
            WHERE s."ProductId" = p."Id" AND s."TenantId" = p."TenantId" AND p."TrackStock" AND p."Stock" <> s.total;
            -- Los remitos que ya se habían devuelto enteros dejan de figurar pendientes de facturar.
            UPDATE sales.remitos r SET "Status" = 'Returned'
            WHERE r."Status" = 'Delivered' AND r."InvoiceId" IS NULL
              AND EXISTS (SELECT 1 FROM sales.remito_returns x WHERE x."RemitoId" = r."Id")
              AND NOT EXISTS (SELECT 1 FROM sales.remito_items i WHERE i."RemitoId" = r."Id" AND i."Quantity" >
                  COALESCE((SELECT SUM(ri."Quantity") FROM sales.remito_return_items ri WHERE ri."RemitoItemId" = i."Id"), 0));
            """, cancellationToken);

        if (schemaError is not null)
        {
            throw schemaError;
        }
    }
}
