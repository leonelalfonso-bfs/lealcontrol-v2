using System;

namespace LealControl.Modules.Fleet.Infrastructure;

// Los valores numéricos se guardan en la base: solo se agregan al final.
public enum VehicleType { Pickup, Van, Truck, Car, Forklift, SemiTrailer, TractorUnit, Trailer, Other }
public enum VehicleStatus { Active, InMaintenance, OutOfService, Sold }
/// <summary>Cómo se mide el uso de la unidad (los semirremolques no miden nada).</summary>
public enum MeterType { Kilometers, Hours, Both, None }
/// <summary>El RUTA se eliminó (Decreto 1109/2024): queda solo para mostrar los del historial.</summary>
public enum FleetDocType { VtvRto, InsurancePolicy, GreenCard, GncCard, Senasa, Ruta, Other, FireExtinguisher, ForkliftCertification }
public enum MaintenanceType { Preventive, Corrective, Urgent, Inspection }
/// <summary>Credencial de una persona de la flota (se guarda como número: solo se agregan al final).</summary>
public enum CredentialType { DrivingLicense, ForkliftOperator, MedicalFitness, Other }
public enum MaintenanceStatus { Scheduled, InProgress, Completed, Cancelled }
/// <summary>Estado de una orden de servicio (se guarda como número: solo se agregan al final).</summary>
public enum ServiceOrderStatus { Pending, Scheduled, InProgress, Completed, Cancelled }

public sealed class Vehicle
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    /// <summary>Patente / dominio. Vacía en unidades sin patente (autoelevadores).</summary>
    public string Plate { get; set; } = "";
    /// <summary>Código interno (por ejemplo "AE-01"). Patente o código: al menos uno.</summary>
    public string? InternalCode { get; set; }
    public string Brand { get; set; } = "";
    public string Model { get; set; } = "";
    public int Year { get; set; } = DateTime.UtcNow.Year;
    public VehicleType Type { get; set; } = VehicleType.Pickup;
    public MeterType MeterType { get; set; } = MeterType.Kilometers;
    public string VinChassis { get; set; } = "";
    public string EngineNumber { get; set; } = "";
    public int CurrentKilometers { get; set; }
    public decimal CurrentEngineHours { get; set; }
    public string FuelType { get; set; } = "Diesel";
    public VehicleStatus Status { get; set; } = VehicleStatus.Active;
    public Guid? AssignedDriverId { get; set; }
    public string? AssignedDriverName { get; set; }
    public string? PhotoPath { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

/// <summary>Lectura de odómetro u horómetro. El valor actual de la unidad es la última lectura.</summary>
public sealed class VehicleMeterReading
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid VehicleId { get; set; }
    public DateTime ReadAtUtc { get; set; }
    public int? Kilometers { get; set; }
    public decimal? Hours { get; set; }
    /// <summary>Corrección de un error de carga: puede bajar el valor, con motivo.</summary>
    public bool IsCorrection { get; set; }
    public string? Note { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class VehicleDocument
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid VehicleId { get; set; }
    public FleetDocType DocumentType { get; set; } = FleetDocType.VtvRto;
    public string Title { get; set; } = "";
    public string PolicyOrDocNumber { get; set; } = "";
    public string? IssuerCompany { get; set; }
    public DateTime IssueDateUtc { get; set; }
    /// <summary>Fecha civil de vencimiento, guardada a las 12:00 UTC.</summary>
    public DateTime ExpirationDateUtc { get; set; }
    public decimal Cost { get; set; }
    public int AlertDaysBefore { get; set; } = 30;
    /// <summary>Archivo escaneado (PDF o imagen) en el almacenamiento de archivos.</summary>
    public string? FileStorageKey { get; set; }
    public string? FileName { get; set; }
    public string? FileContentType { get; set; }
    /// <summary>False cuando se renovó (hay uno más nuevo del mismo tipo).</summary>
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class VehicleDriver
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid? EmployeeId { get; set; }
    public string FullName { get; set; } = "";
    public string DocumentNumber { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string LicenseNumber { get; set; } = "";
    public string LicenseCategory { get; set; } = "B1";
    public DateTime LicenseExpirationUtc { get; set; }
    public DateTime? LintiExpirationUtc { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

/// <summary>Trabajo de taller: service, reparación o inspección. "En taller" deja la unidad no disponible.</summary>
public sealed class VehicleMaintenance
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid VehicleId { get; set; }
    public MaintenanceType Type { get; set; } = MaintenanceType.Preventive;
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>0 cuando la unidad no se mide por km o no se cargó.</summary>
    public int KmAtService { get; set; }
    public decimal? HoursAtService { get; set; }
    /// <summary>Fecha civil (12:00 UTC): la del service hecho, o la programada.</summary>
    public DateTime ServiceDateUtc { get; set; }
    public string WorkshopName { get; set; } = "Taller Propio";
    public string? InvoiceReference { get; set; }
    public decimal TotalCost { get; set; }
    public int? NextServiceKm { get; set; }
    public DateTime? NextServiceDateUtc { get; set; }
    public MaintenanceStatus Status { get; set; } = MaintenanceStatus.Completed;
    /// <summary>Ítems del plan que este trabajo cumple (al completarse, vuelven a contar desde acá).</summary>
    public Guid[] PlanIds { get; set; } = [];
    public string? CreatedBy { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

/// <summary>
/// Ítem del plan de mantenimiento de una unidad: cada cuántos km, horas o días se hace.
/// El último hecho es el último trabajo completado que lo incluye o, si no hay, el punto de partida.
/// </summary>
public sealed class MaintenancePlan
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid VehicleId { get; set; }
    public string Title { get; set; } = "";
    public int? IntervalKm { get; set; }
    public decimal? IntervalHours { get; set; }
    public int? IntervalDays { get; set; }
    public int AlertKm { get; set; } = 1000;
    public decimal AlertHours { get; set; } = 25;
    public int AlertDays { get; set; } = 15;
    public DateTime BaselineDateUtc { get; set; }
    public int? BaselineKm { get; set; }
    public decimal? BaselineHours { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class VehicleFuelLog
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid VehicleId { get; set; }
    /// <summary>Maqueta anterior (fleet.VehicleDrivers). Las cargas nuevas usan <see cref="EmployeeId"/>.</summary>
    public Guid? DriverId { get; set; }
    /// <summary>Empleado de RRHH que cargó (persona de la flota).</summary>
    public Guid? EmployeeId { get; set; }
    public DateTime LogDateUtc { get; set; }
    public int? KilometersAtFueling { get; set; }
    public decimal? HoursAtFueling { get; set; }
    public decimal Liters { get; set; }
    public decimal PricePerLiter { get; set; }
    public decimal TotalCost { get; set; }
    public string GasStation { get; set; } = "";
    public string PaymentMethod { get; set; } = "";
    /// <summary>Km recorridos desde la carga anterior / litros de esta carga.</summary>
    public decimal? CalculatedKmPerLiter { get; set; }
    public decimal? CalculatedLitersPerHour { get; set; }
    public string? Notes { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

/// <summary>Empleado de RRHH que trabaja con la flota, con sus roles.</summary>
public sealed class FleetMember
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid EmployeeId { get; set; }
    public bool IsDriver { get; set; }
    /// <summary>Chofer de transporte de cargas: necesita la licencia nacional profesional.</summary>
    public bool IsCargoDriver { get; set; }
    public bool IsForkliftOperator { get; set; }
    public bool IsTechnician { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

/// <summary>Licencia, carnet o apto médico vigente de una persona. Se carga en su legajo de RRHH; Flota solo la lee.</summary>
public sealed record PersonCredential(Guid Id, Guid EmployeeId, CredentialType Type, DateOnly Expiration, int AlertDaysBefore);

/// <summary>
/// Por qué una orden de servicio no tiene pedido de venta. La garantía va con su remito: el que ya se hizo o el que
/// se genera desde la orden.
/// </summary>
public enum NoSalesOrderReason { Warranty = 1, Visit = 2, Courtesy = 3, Internal = 4 }

/// <summary>
/// Orden de servicio (de Ventas): un trabajo de un pedido de venta, o con el motivo por el que no lo tiene, con fecha y hora,
/// técnicos (empleados de RRHH) y unidades. Sin fecha queda pendiente de coordinar.
/// </summary>
public sealed class ServiceOrder
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public int Number { get; set; }
    public ServiceOrderStatus Status { get; set; } = ServiceOrderStatus.Pending;
    public Guid? CustomerId { get; set; }
    public string CustomerName { get; set; } = "";
    public Guid? SalesOrderId { get; set; }
    public string? SalesOrderNumber { get; set; }
    /// <summary>Sin pedido: el motivo. Vacío también en las órdenes sin pedido anteriores a pedirlo.</summary>
    public NoSalesOrderReason? NoOrderReason { get; set; }
    public string? Location { get; set; }
    public string Description { get; set; } = "";
    public DateTime? StartUtc { get; set; }
    public DateTime? EndUtc { get; set; }
    /// <summary>Empleados de RRHH asignados (personas de la flota).</summary>
    public Guid[] EmployeeIds { get; set; } = [];
    public Guid[] VehicleIds { get; set; } = [];
    public string? WorkPerformed { get; set; }
    public string? Observations { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    /// <summary>Remito de Ventas: el generado desde la orden, antes del trabajo, o el que ya existía en una garantía.</summary>
    public Guid? RemitoId { get; set; }
    public string? RemitoNumber { get; set; }
    /// <summary>El remito salió de esta orden. Falso en una garantía vinculada a uno que ya existía (ese ya movió su stock).</summary>
    public bool RemitoGenerated { get; set; }
    /// <summary>Cuándo se descontó el stock de los repuestos: al cerrar la orden. Después ya no se editan.</summary>
    public DateTime? StockAppliedAtUtc { get; set; }
    /// <summary>Quién controló los repuestos y los precios y cerró la orden. Vacío en las cerradas antes de este circuito.</summary>
    public string? ClosedBy { get; set; }
    /// <summary>Remito firmado por el cliente (PDF o foto).</summary>
    public string? SignedFileKey { get; set; }
    public string? SignedFileName { get; set; }
    public string? SignedFileType { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

/// <summary>Lo que pasó con una orden: remito, cierre, reapertura, cancelación. No se edita ni se borra.</summary>
public sealed class ServiceOrderEvent
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ServiceOrderId { get; set; }
    public DateTime AtUtc { get; set; }
    public string By { get; set; } = "";
    public string Text { get; set; } = "";
}

/// <summary>Repuesto o material de una orden de servicio: posible (cantidad 0) o usado.</summary>
public sealed class ServiceOrderItem
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ServiceOrderId { get; set; }
    /// <summary>Producto de Ventas; sin producto es un ítem libre (no mueve stock).</summary>
    public Guid? ProductId { get; set; }
    public string Code { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = "UN";
    public string? SerialNumbers { get; set; }
    public int Position { get; set; }
    /// <summary>Se cobra. Sin cargo sale igual del stock.</summary>
    public bool Billable { get; set; } = true;
    /// <summary>Precio en la moneda del pedido (pesos si no hay). Solo lo ve quien tiene Ventas.</summary>
    public decimal? UnitPrice { get; set; }
    /// <summary>Descuento con el general del pedido ya combinado.</summary>
    public decimal DiscountPercent { get; set; }
    public decimal? TaxRate { get; set; }
    /// <summary>Estaba cotizado como opcional en el pedido.</summary>
    public bool Quoted { get; set; }
}
