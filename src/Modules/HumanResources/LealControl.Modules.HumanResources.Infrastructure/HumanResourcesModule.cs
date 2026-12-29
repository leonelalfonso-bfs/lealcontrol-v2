using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LealControl.BuildingBlocks.People;
using LealControl.BuildingBlocks.Persistence;
using LealControl.BuildingBlocks.Tenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LealControl.Modules.HumanResources.Infrastructure;

public enum EmployeeStatus { Active, Leave, Terminated }
public enum ContractType { Indefinite, FixedTerm, Eventual, TrialPeriod, Internship }

public sealed class Employee
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string FileNumber { get; set; } = ""; // Legajo N°
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string DocumentNumber { get; set; } = ""; // DNI
    public string Cuil { get; set; } = "";
    public DateTime? BirthDate { get; set; }
    public string Gender { get; set; } = "M";
    public string Nationality { get; set; } = "Argentina";
    public string CivilStatus { get; set; } = "Soltero";
    
    public string Address { get; set; } = "";
    public string City { get; set; } = "San Lorenzo";
    public string Province { get; set; } = "SantaFe";
    public string PostalCode { get; set; } = "2200";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string? EmergencyContactName { get; set; }
    public string? EmergencyContactPhone { get; set; }

    public DateTime HireDate { get; set; }
    public DateTime? SeniorityRecognitionDate { get; set; }
    public DateTime? TerminationDate { get; set; }
    public ContractType ContractType { get; set; } = ContractType.Indefinite;
    public string JobTitle { get; set; } = "";
    public string Department { get; set; } = "Técnica";
    public string CostCenter { get; set; } = "Operaciones";
    public string WorkplaceLocation { get; set; } = "Planta Principal";
    
    public string UnionCct { get; set; } = "Comercio 130/75"; // Convenio Colectivo
    public string UnionCategory { get; set; } = "Administrativo A";
    public string HealthInsurance { get; set; } = "OSECAC"; // Obra Social
    public decimal BaseSalary { get; set; } // Sueldo básico mensual
    public decimal HourlyRate { get; set; } // Valor hora

    public string BankName { get; set; } = "Banco Nación";
    public string Cbu { get; set; } = "";
    public string BankAlias { get; set; } = "";
    public EmployeeStatus Status { get; set; } = EmployeeStatus.Active;
    public string? PhotoPath { get; set; }
    /// <summary>Persona (public.people): la misma en todos los módulos. La asigna el sistema, nunca el pedido.</summary>
    public Guid? PersonId { get; set; }
    /// <summary>"Dependencia" o "Contratado" (monotributista o autónomo que presta servicios: no cobra sueldo por el sistema).</summary>
    public string EngagementType { get; set; } = Engagements.Employee;
    /// <summary>Aporta como autónomo: el socio que además es empleado, o el contratado que no es monotributista.</summary>
    public bool AlsoSelfEmployed { get; set; }
    /// <summary>Puesto del organigrama: define qué documentos se le piden. Un puesto admite varias personas.</summary>
    public Guid? PositionId { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAtUtc { get; set; }

    // Seguridad social (ARCA: Libro de Sueldos Digital y F.931). Códigos de las tablas de SICOSS / Declaración en línea.
    public bool IsUnionMember { get; set; }
    /// <summary>Situación de revista (1 = Activo).</summary>
    public int SocialSecuritySituation { get; set; } = 1;
    /// <summary>Condición (1 = Servicios comunes mayor de 18 años, 2 = Jubilado).</summary>
    public int SocialSecurityCondition { get; set; } = 1;
    /// <summary>Actividad del trabajador; vacía, la del empleador.</summary>
    public int? SocialSecurityActivity { get; set; }
    /// <summary>Modalidad de contratación (8 = A tiempo completo indeterminado).</summary>
    public int ContractModalityCode { get; set; } = 8;
    /// <summary>Código de siniestrado según la Ley de Riesgos del Trabajo (0 = no incapacitado).</summary>
    public int CasualtyCode { get; set; }
    public string? LocalityCode { get; set; }
    /// <summary>Código de la obra social en el RNOS (6 dígitos).</summary>
    public string? HealthInsuranceCode { get; set; }
    public int HealthInsuranceAdherents { get; set; }
    public bool HasSpouse { get; set; }
    public int ChildrenCount { get; set; }
    public bool PartTime { get; set; }
    public decimal? WeeklyHours { get; set; }

    // Convenio colectivo (nota 68, S2). Sin convenio, rige el sueldo pactado del legajo.
    public Guid? AgreementId { get; set; }
    public Guid? AgreementCategoryId { get; set; }
    public string? AgreementZone { get; set; }
    /// <summary>Marcas del empleado que piden las reglas del convenio (por ejemplo, "titulo-a,fallo-caja").</summary>
    public string? AgreementFlags { get; set; }
}

public sealed class OrganizationPosition
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Title { get; set; } = ""; // Nombre del Puesto
    public string Department { get; set; } = "Operaciones";
    public Guid? ReportsToPositionId { get; set; } // Puesto Superior
    public Guid? AssignedEmployeeId { get; set; } // Empleado Ocupante
    public string Mission { get; set; } = ""; // Misión / Propósito
    public string Responsibilities { get; set; } = ""; // Tareas y responsabilidades clave
    public string RequiredQualifications { get; set; } = ""; // Requisitos y formación
    public string Competencies { get; set; } = ""; // Competencias técnicas y conductuales
    public string Kpis { get; set; } = ""; // Indicadores de desempeño
    public int Level { get; set; } = 3; // 1: Dirección, 2: Gerencia, 3: Jefatura, 4: Operativo
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class EmployeeDocument
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid EmployeeId { get; set; }
    public string DocumentType { get; set; } = "CV"; // CV, DNI, CUIL, AltaTemprana, Preocupacional, PeriodicoArt, CargasFamilia, DomicilioReal, TituloEstudios, DatosBancarios, LicenciaConducir, ReciboLiquidacionFinal, CertificadoArt80, CertificadoAfip57, TelegramaRenunciaDespido, Otro
    public string Category { get; set; } = "Ingreso"; // "Ingreso", "Egreso"
    public string FileName { get; set; } = "";
    public string? FileUrl { get; set; }
    public DateTime? IssueDate { get; set; }
    public DateTime? ExpiryDate { get; set; }
    /// <summary>Columna vieja: el estado ahora se calcula por fecha (HrDossier.StateOf) y esto no se lee.</summary>
    public string Status { get; set; } = "Presentado";
    public string? Notes { get; set; }
    public DateTime UploadedAtUtc { get; set; }
    public string? FileStorageKey { get; set; }
    public string? FileContentType { get; set; }
    /// <summary>Categoría de la licencia (B1, C, E1…) u otro detalle.</summary>
    public string? Detail { get; set; }
    public string? Number { get; set; }
    public string? Issuer { get; set; }
    /// <summary>Días de aviso propios de este documento; vacío, los del tipo.</summary>
    public int? WarnDays { get; set; }
    /// <summary>Mes que cubre (día 1), en los tipos que se presentan todos los meses.</summary>
    public DateOnly? Period { get; set; }
    /// <summary>Los tipos con dos archivos (recibo de sueldo y acreditación): el segundo. FileName y los de arriba son el primero.</summary>
    public string? SecondFileStorageKey { get; set; }
    public string? SecondFileName { get; set; }
    public string? SecondFileContentType { get; set; }
    /// <summary>Uno más del mismo mes, opcional (aguinaldo).</summary>
    public string? ExtraFileStorageKey { get; set; }
    public string? ExtraFileName { get; set; }
    public string? ExtraFileContentType { get; set; }
}

public sealed class ProcedureManual
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Code { get; set; } = ""; // Ej: PO-MET-001, IT-TAL-002
    public string Title { get; set; } = "";
    public string Area { get; set; } = "Metrología"; // Metrología, Calidad, Ventas, Logística, Taller, Administración, RRHH
    public string Version { get; set; } = "v1.0";
    public DateTime EffectiveDate { get; set; } = DateTime.UtcNow;
    public string Status { get; set; } = "Vigente"; // Vigente, EnRevisión, Obsoleto
    public string Description { get; set; } = "";
    /// <summary>Enlace externo opcional (Drive, SharePoint…); el documento se sube como archivo.</summary>
    public string? DocumentUrl { get; set; }
    public string? FileStorageKey { get; set; }
    public string? FileName { get; set; }
    public string? FileContentType { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class EmployeeTimeTracking
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid EmployeeId { get; set; }
    public DateTime Date { get; set; }
    public DateTime? ClockInUtc { get; set; }
    public DateTime? ClockOutUtc { get; set; }
    public decimal RegularHours { get; set; } = 8;
    public decimal Overtime50Hours { get; set; }
    public decimal Overtime100Hours { get; set; }
    public decimal NightHours { get; set; }
    public string? AbsenceReason { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class HumanResourcesDbContext(DbContextOptions<HumanResourcesDbContext> options) : DbContext(options)
{
    public const string Schema = "hr";
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<OrganizationPosition> Positions => Set<OrganizationPosition>();
    public DbSet<EmployeeDocument> EmployeeDocuments => Set<EmployeeDocument>();
    public DbSet<HrDocumentType> DocumentTypes => Set<HrDocumentType>();
    public DbSet<PositionRequirement> PositionRequirements => Set<PositionRequirement>();
    public DbSet<RequirementOverride> RequirementOverrides => Set<RequirementOverride>();
    public DbSet<CompanyDocument> CompanyDocuments => Set<CompanyDocument>();
    public DbSet<PlantAccessSettings> PlantAccessSettings => Set<PlantAccessSettings>();
    public DbSet<PlantAccessRule> PlantAccessRules => Set<PlantAccessRule>();
    public DbSet<PlantAccessDelivery> PlantAccessDeliveries => Set<PlantAccessDelivery>();
    public DbSet<HrArea> Areas => Set<HrArea>();
    public DbSet<ProcedureManual> ProcedureManuals => Set<ProcedureManual>();
    public DbSet<Payroll.PayrollEmployerSettings> PayrollEmployerSettings => Set<Payroll.PayrollEmployerSettings>();
    public DbSet<Payroll.PayrollLegalParameter> PayrollLegalParameters => Set<Payroll.PayrollLegalParameter>();
    public DbSet<Payroll.CollectiveAgreement> CollectiveAgreements => Set<Payroll.CollectiveAgreement>();
    public DbSet<Payroll.AgreementCategory> AgreementCategories => Set<Payroll.AgreementCategory>();
    public DbSet<Payroll.AgreementScale> AgreementScales => Set<Payroll.AgreementScale>();
    public DbSet<Payroll.AgreementRule> AgreementRules => Set<Payroll.AgreementRule>();
    public DbSet<Payroll.PayrollRun> PayrollRuns => Set<Payroll.PayrollRun>();
    public DbSet<Payroll.PayrollNovelty> PayrollNovelties => Set<Payroll.PayrollNovelty>();
    public DbSet<Payroll.Payslip> Payslips => Set<Payroll.Payslip>();
    public DbSet<Payroll.PayslipLine> PayslipLines => Set<Payroll.PayslipLine>();
    public DbSet<Payroll.VacationLeave> VacationLeaves => Set<Payroll.VacationLeave>();
    public DbSet<Payroll.PayrollConceptMapping> PayrollConceptMappings => Set<Payroll.PayrollConceptMapping>();
    public DbSet<EmployeeTimeTracking> TimeTrackings => Set<EmployeeTimeTracking>();
    public DbSet<EppDelivery> EppDeliveries => Set<EppDelivery>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddSearchTextFunctions();
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<Employee>(b =>
        {
            b.ToTable("Employees");
            b.HasKey(x => x.Id);
            b.Property(x => x.FileNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.FirstName).HasMaxLength(120).IsRequired();
            b.Property(x => x.LastName).HasMaxLength(120).IsRequired();
            b.Property(x => x.DocumentNumber).HasMaxLength(30).IsRequired();
            b.Property(x => x.Cuil).HasMaxLength(30).IsRequired();
            b.Property(x => x.BaseSalary).HasPrecision(18, 2);
            b.Property(x => x.HourlyRate).HasPrecision(18, 2);
            b.Property(x => x.PhotoPath).HasColumnType("text");
            b.HasIndex(x => new { x.TenantId, x.FileNumber }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.Cuil });
        });

        modelBuilder.Entity<OrganizationPosition>(b =>
        {
            b.ToTable("OrganizationPositions");
            b.HasKey(x => x.Id);
            b.Property(x => x.Title).HasMaxLength(160).IsRequired();
            b.Property(x => x.Department).HasMaxLength(100).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.Department });
        });

        modelBuilder.Entity<HrArea>(b =>
        {
            b.ToTable("Areas");
            b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(80).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        });
        modelBuilder.Entity<PlantAccessSettings>(b => { b.ToTable("PlantAccessSettings"); b.HasKey(x => x.TenantId); });
        modelBuilder.Entity<PlantAccessRule>(b => { b.ToTable("PlantAccessRules"); b.HasKey(x => x.Id); b.HasIndex(x => new { x.TenantId, x.CustomerId }).IsUnique(); });
        modelBuilder.Entity<PlantAccessDelivery>(b => { b.ToTable("PlantAccessDeliveries"); b.HasKey(x => x.Id); b.HasIndex(x => new { x.TenantId, x.ServiceOrderId }); });
        modelBuilder.Entity<CompanyDocument>(b =>
        {
            b.ToTable("CompanyDocuments");
            b.HasKey(x => x.Id);
            b.Property(x => x.Category).HasMaxLength(30);
            b.Property(x => x.Title).HasMaxLength(160);
            b.Property(x => x.Number).HasMaxLength(80);
            b.Property(x => x.Issuer).HasMaxLength(160);
            b.Property(x => x.FileStorageKey).HasMaxLength(300);
            b.Property(x => x.FileName).HasMaxLength(200);
            b.Property(x => x.FileContentType).HasMaxLength(100);
            b.HasIndex(x => x.TenantId);
        });
        modelBuilder.Entity<EmployeeDocument>(b =>
        {
            b.ToTable("EmployeeDocuments");
            b.HasKey(x => x.Id);
            b.Property(x => x.DocumentType).HasMaxLength(80).IsRequired();
            b.Property(x => x.Category).HasMaxLength(40).IsRequired();
            b.Property(x => x.FileName).HasMaxLength(250).IsRequired();
            b.Property(x => x.FileUrl).HasColumnType("text");
            b.Property(x => x.FileStorageKey).HasMaxLength(300);
            b.Property(x => x.FileContentType).HasMaxLength(100);
            foreach (var p in new[] { nameof(EmployeeDocument.SecondFileStorageKey), nameof(EmployeeDocument.ExtraFileStorageKey) }) b.Property(p).HasMaxLength(300);
            foreach (var p in new[] { nameof(EmployeeDocument.SecondFileName), nameof(EmployeeDocument.ExtraFileName) }) b.Property(p).HasMaxLength(250);
            foreach (var p in new[] { nameof(EmployeeDocument.SecondFileContentType), nameof(EmployeeDocument.ExtraFileContentType) }) b.Property(p).HasMaxLength(100);
            b.Property(x => x.Detail).HasMaxLength(40);
            b.Property(x => x.Number).HasMaxLength(60);
            b.Property(x => x.Issuer).HasMaxLength(120);
            b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.DocumentType });
        });
        modelBuilder.Entity<HrDocumentType>(b =>
        {
            b.ToTable("DocumentTypes");
            b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(80).IsRequired();
            b.Property(x => x.Name).HasMaxLength(160).IsRequired();
            b.Property(x => x.Category).HasMaxLength(20).IsRequired();
            b.Property(x => x.AppliesTo).HasMaxLength(20).IsRequired();
            b.Property(x => x.FileLabel).HasMaxLength(80);
            b.Property(x => x.SecondFileLabel).HasMaxLength(80);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });
        modelBuilder.Entity<PositionRequirement>(b =>
        {
            b.ToTable("PositionRequirements");
            b.HasKey(x => x.Id);
            b.Property(x => x.DocumentTypeCode).HasMaxLength(80).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.PositionId, x.DocumentTypeCode }).IsUnique();
        });
        modelBuilder.Entity<RequirementOverride>(b =>
        {
            b.ToTable("RequirementOverrides");
            b.HasKey(x => x.Id);
            b.Property(x => x.DocumentTypeCode).HasMaxLength(80).IsRequired();
            b.Property(x => x.Mode).HasMaxLength(20).IsRequired();
            b.Property(x => x.Reason).HasMaxLength(300);
            b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.DocumentTypeCode }).IsUnique();
        });

        modelBuilder.Entity<ProcedureManual>(b =>
        {
            b.ToTable("ProcedureManuals");
            b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(50).IsRequired();
            b.Property(x => x.Title).HasMaxLength(200).IsRequired();
            b.Property(x => x.Area).HasMaxLength(80).IsRequired();
            b.Property(x => x.Version).HasMaxLength(30).IsRequired();
            b.Property(x => x.DocumentUrl).HasColumnType("text");
            b.HasIndex(x => new { x.TenantId, x.Code });
            b.HasIndex(x => new { x.TenantId, x.Area });
        });

        modelBuilder.Entity<Payroll.PayrollEmployerSettings>(b =>
        {
            b.ToTable("PayrollEmployerSettings");
            b.HasKey(x => x.Id);
            b.HasIndex(x => x.TenantId).IsUnique();
            b.Property(x => x.ArtInsurer).HasMaxLength(120);
            b.Property(x => x.ArtContractNumber).HasMaxLength(60);
            b.Property(x => x.FalId).HasMaxLength(60);
            b.Property(x => x.ArtVariablePercent).HasPrecision(9, 4);
            b.Property(x => x.ArtFixedAmount).HasPrecision(18, 2);
            b.Property(x => x.LifeInsurancePremium).HasPrecision(18, 2);
        });

        modelBuilder.Entity<Payroll.PayrollLegalParameter>(b =>
        {
            b.ToTable("PayrollLegalParameters");
            b.HasKey(x => x.Id);
            b.Property(x => x.Key).HasMaxLength(60).IsRequired();
            b.Property(x => x.Norm).HasMaxLength(160).IsRequired();
            b.Property(x => x.Value).HasPrecision(18, 4);
            b.HasIndex(x => new { x.TenantId, x.Key, x.ValidFrom });
        });

        modelBuilder.Entity<Payroll.PayrollRun>(b =>
        {
            b.ToTable("PayrollRuns");
            b.HasKey(x => x.Id);
            b.Property(x => x.Kind).HasMaxLength(20).IsRequired();
            b.Property(x => x.Status).HasMaxLength(20).IsRequired();
            b.Property(x => x.LastDepositPeriod).HasMaxLength(7);
            b.Property(x => x.LastDepositBank).HasMaxLength(120);
            b.Property(x => x.ClosedBy).HasMaxLength(160);
            b.Property(x => x.TerminationCause).HasMaxLength(40);
            b.Property(x => x.AgreedAmount).HasPrecision(18, 2);
            b.Property(x => x.PriorBestSalary).HasPrecision(18, 2);
            b.HasIndex(x => new { x.TenantId, x.Year, x.Month, x.Number }).IsUnique();
        });
        modelBuilder.Entity<Payroll.PayrollConceptMapping>(b =>
        {
            b.ToTable("PayrollConceptMappings");
            b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(10).IsRequired();
            b.Property(x => x.ArcaCode).HasMaxLength(6).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });
        modelBuilder.Entity<Payroll.VacationLeave>(b =>
        {
            b.ToTable("VacationLeaves");
            b.HasKey(x => x.Id);
            b.Property(x => x.Notes).HasMaxLength(300);
            b.Ignore(x => x.EndDate);
            b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.Year });
        });
        modelBuilder.Entity<Payroll.PayrollNovelty>(b =>
        {
            b.ToTable("PayrollNovelties");
            b.HasKey(x => x.Id);
            b.Property(x => x.Kind).HasMaxLength(40).IsRequired();
            b.Property(x => x.Description).HasMaxLength(200);
            b.Property(x => x.Quantity).HasPrecision(9, 2);
            b.Property(x => x.Amount).HasPrecision(18, 2);
            b.HasOne<Payroll.PayrollRun>().WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.RunId, x.EmployeeId });
        });
        modelBuilder.Entity<Payroll.Payslip>(b =>
        {
            b.ToTable("Payslips");
            b.HasKey(x => x.Id);
            b.Property(x => x.EmployeeName).HasMaxLength(250).IsRequired();
            b.Property(x => x.Cuil).HasMaxLength(30);
            b.Property(x => x.FileNumber).HasMaxLength(40);
            b.Property(x => x.Agreement).HasMaxLength(160);
            b.Property(x => x.Category).HasMaxLength(160);
            b.Property(x => x.Warnings).HasMaxLength(4000);
            b.Property(x => x.ContentHash).HasMaxLength(64);
            foreach (var p in new[] { nameof(Payroll.Payslip.AssignedSalary), nameof(Payroll.Payslip.Remunerative), nameof(Payroll.Payslip.NonRemunerative),
                nameof(Payroll.Payslip.Deductions), nameof(Payroll.Payslip.Net), nameof(Payroll.Payslip.ContributionsBase), nameof(Payroll.Payslip.EmployeeContributionsBase), nameof(Payroll.Payslip.Detraction),
                nameof(Payroll.Payslip.EmployeeSocialSecurity), nameof(Payroll.Payslip.UnionDeductions), nameof(Payroll.Payslip.Advances), nameof(Payroll.Payslip.Garnishments),
                nameof(Payroll.Payslip.OtherDeductions), nameof(Payroll.Payslip.EmployerSocialSecurity), nameof(Payroll.Payslip.Fal), nameof(Payroll.Payslip.EmployerHealth),
                nameof(Payroll.Payslip.Art), nameof(Payroll.Payslip.LifeInsurance), nameof(Payroll.Payslip.AgreementContributions) })
                b.Property(p).HasPrecision(18, 2);
            b.Property(x => x.DaysWorked).HasPrecision(5, 2);
            b.Ignore(x => x.EmployerCost);
            b.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.PayslipId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<Payroll.PayrollRun>().WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.RunId, x.EmployeeId }).IsUnique();
        });
        modelBuilder.Entity<Payroll.PayslipLine>(b =>
        {
            b.ToTable("PayslipLines");
            b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(20).IsRequired();
            b.Property(x => x.Name).HasMaxLength(200).IsRequired();
            b.Property(x => x.Kind).HasMaxLength(20).IsRequired();
            b.Property(x => x.Detail).HasMaxLength(300);
            b.Property(x => x.Quantity).HasPrecision(9, 2);
            b.Property(x => x.Amount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<Payroll.CollectiveAgreement>(b =>
        {
            b.ToTable("CollectiveAgreements");
            b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(30).IsRequired();
            b.Property(x => x.Name).HasMaxLength(160).IsRequired();
            b.Property(x => x.Union).HasMaxLength(120);
            b.Property(x => x.Zones).HasMaxLength(120);
            b.Property(x => x.Notes).HasMaxLength(1000);
            b.Property(x => x.SeveranceCap).HasPrecision(18, 2);
            b.Property(x => x.SeveranceCapSource).HasMaxLength(300);
            b.Property(x => x.HourDivisor).HasPrecision(9, 2);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });
        modelBuilder.Entity<Payroll.AgreementCategory>(b =>
        {
            b.ToTable("AgreementCategories");
            b.HasKey(x => x.Id);
            b.Property(x => x.Group).HasMaxLength(120);
            b.Property(x => x.Name).HasMaxLength(160).IsRequired();
            b.HasIndex(x => new { x.AgreementId, x.Name }).IsUnique();
            b.HasOne<Payroll.CollectiveAgreement>().WithMany().HasForeignKey(x => x.AgreementId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Payroll.AgreementScale>(b =>
        {
            b.ToTable("AgreementScales");
            b.HasKey(x => x.Id);
            b.Property(x => x.Zone).HasMaxLength(20);
            b.Property(x => x.Source).HasMaxLength(300);
            b.Property(x => x.Basic).HasPrecision(18, 2);
            b.Property(x => x.NonRemunerative).HasPrecision(18, 2);
            b.HasIndex(x => new { x.AgreementId, x.CategoryId, x.Zone, x.ValidFrom }).IsUnique();
            b.HasOne<Payroll.CollectiveAgreement>().WithMany().HasForeignKey(x => x.AgreementId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<Payroll.AgreementCategory>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Payroll.AgreementRule>(b =>
        {
            b.ToTable("AgreementRules");
            b.HasKey(x => x.Id);
            b.Property(x => x.Type).HasMaxLength(30).IsRequired();
            b.Property(x => x.Code).HasMaxLength(20).IsRequired();
            b.Property(x => x.Name).HasMaxLength(160).IsRequired();
            b.Property(x => x.Basis).HasMaxLength(40).IsRequired();
            b.Property(x => x.AppliesTo).HasMaxLength(20).IsRequired();
            b.Property(x => x.Zones).HasMaxLength(120);
            b.Property(x => x.Groups).HasMaxLength(500);
            b.Property(x => x.RequiresFlag).HasMaxLength(60);
            b.Property(x => x.Value).HasPrecision(18, 4);
            b.HasIndex(x => new { x.AgreementId, x.Type });
            b.HasOne<Payroll.CollectiveAgreement>().WithMany().HasForeignKey(x => x.AgreementId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EmployeeTimeTracking>(b =>
        {
            b.ToTable("TimeTrackings");
            b.HasKey(x => x.Id);
            b.Property(x => x.RegularHours).HasPrecision(6, 2);
            b.Property(x => x.Overtime50Hours).HasPrecision(6, 2);
            b.Property(x => x.Overtime100Hours).HasPrecision(6, 2);
            b.Property(x => x.NightHours).HasPrecision(6, 2);
            b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.Date });
        });

        modelBuilder.Entity<EppDelivery>(b =>
        {
            b.ToTable("EppDeliveries");
            b.HasKey(x => x.Id);
            b.Property(x => x.ItemName).HasMaxLength(200).IsRequired();
            b.Property(x => x.BrandModel).HasMaxLength(120);
            b.Property(x => x.CertificateNumber).HasMaxLength(60);
            b.Property(x => x.Notes).HasMaxLength(250);
            b.Property(x => x.FileStorageKey).HasMaxLength(300);
            b.Property(x => x.FileName).HasMaxLength(250);
            b.Property(x => x.FileContentType).HasMaxLength(100);
            b.HasIndex(x => new { x.TenantId, x.EmployeeId });
        });
    }

    public Task EnsureHrTablesAsync(CancellationToken ct = default) => EnsureHumanResourcesTablesAsync(ct);

    public Task EnsureHumanResourcesTablesAsync(CancellationToken ct = default) =>
        SchemaInitializationGate.RunOnceAsync(this, "hr", EnsureHumanResourcesTablesCoreAsync);

    /// <summary>Copia única de las credenciales de Flota al legajo. Se puede correr las veces que sea.</summary>
    private const string MoveFleetCredentialsSql = """
        -- Licencias, LINTI, carnets y aptos estaban en Flota: se copian al legajo una sola vez (MovedToHrAtUtc evita que
        -- vuelva uno borrado después). La tabla vieja no se toca: queda de respaldo y ya nadie la lee.
        DO $$
        BEGIN
            IF to_regclass('fleet."PersonCredentials"') IS NOT NULL THEN
                ALTER TABLE fleet."PersonCredentials" ADD COLUMN IF NOT EXISTS "FileStorageKey" character varying(300);
                ALTER TABLE fleet."PersonCredentials" ADD COLUMN IF NOT EXISTS "FileName" character varying(200);
                ALTER TABLE fleet."PersonCredentials" ADD COLUMN IF NOT EXISTS "FileContentType" character varying(100);
                ALTER TABLE fleet."PersonCredentials" ADD COLUMN IF NOT EXISTS "MovedToHrAtUtc" timestamp with time zone;
                INSERT INTO hr."EmployeeDocuments" ("Id", "TenantId", "EmployeeId", "DocumentType", "Category", "FileName", "IssueDate", "ExpiryDate",
                    "Status", "UploadedAtUtc", "FileStorageKey", "FileContentType", "Detail", "Number", "Issuer", "WarnDays")
                SELECT "Id", "TenantId", "EmployeeId",
                    CASE "Type" WHEN 0 THEN 'LicenciaConducir' WHEN 1 THEN 'Linti' WHEN 2 THEN 'CarnetAutoelevador' WHEN 3 THEN 'AptoMedico' ELSE 'Otro' END,
                    'Periodico', COALESCE("FileName", ''),
                    CASE WHEN "IssueDateUtc" >= '1900-01-01' THEN "IssueDateUtc" END, "ExpirationDateUtc",
                    'Presentado', "CreatedAtUtc", "FileStorageKey", "FileContentType", "Category", NULLIF("Number", ''), "Issuer", NULLIF("AlertDaysBefore", 30)
                FROM fleet."PersonCredentials" c WHERE "MovedToHrAtUtc" IS NULL
                    -- Una reemplazada que vencía después que la vigente era una carga corregida: no se copia, porque taparía a la correcta.
                    AND (c."IsActive" OR NOT EXISTS (SELECT 1 FROM fleet."PersonCredentials" a WHERE a."TenantId" = c."TenantId"
                        AND a."EmployeeId" = c."EmployeeId" AND a."Type" = c."Type" AND a."IsActive" AND a."ExpirationDateUtc" <= c."ExpirationDateUtc"))
                ON CONFLICT ("Id") DO NOTHING;
                UPDATE fleet."PersonCredentials" SET "MovedToHrAtUtc" = now() WHERE "MovedToHrAtUtc" IS NULL;
            END IF;
        END $$;
        """;

    private async Task EnsureHumanResourcesTablesCoreAsync(CancellationToken ct = default)
    {
        var sql = @"
            CREATE SCHEMA IF NOT EXISTS hr;

            CREATE TABLE IF NOT EXISTS hr.""Employees"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""FileNumber"" character varying(40) NOT NULL,
                ""FirstName"" character varying(120) NOT NULL,
                ""LastName"" character varying(120) NOT NULL,
                ""DocumentNumber"" character varying(30) NOT NULL,
                ""Cuil"" character varying(30) NOT NULL,
                ""BirthDate"" timestamp with time zone,
                ""Gender"" character varying(10) NOT NULL DEFAULT 'M',
                ""Nationality"" character varying(60) NOT NULL DEFAULT 'Argentina',
                ""CivilStatus"" character varying(40) NOT NULL DEFAULT 'Soltero',
                ""Address"" character varying(200) NOT NULL DEFAULT '',
                ""City"" character varying(100) NOT NULL DEFAULT 'San Lorenzo',
                ""Province"" character varying(80) NOT NULL DEFAULT 'SantaFe',
                ""PostalCode"" character varying(20) NOT NULL DEFAULT '2200',
                ""Phone"" character varying(50) NOT NULL DEFAULT '',
                ""Email"" character varying(120) NOT NULL DEFAULT '',
                ""EmergencyContactName"" character varying(120),
                ""EmergencyContactPhone"" character varying(50),
                ""HireDate"" timestamp with time zone NOT NULL,
                ""SeniorityRecognitionDate"" timestamp with time zone,
                ""TerminationDate"" timestamp with time zone,
                ""ContractType"" integer NOT NULL DEFAULT 0,
                ""JobTitle"" character varying(100) NOT NULL DEFAULT '',
                ""Department"" character varying(100) NOT NULL DEFAULT 'Técnica',
                ""CostCenter"" character varying(100) NOT NULL DEFAULT 'Operaciones',
                ""WorkplaceLocation"" character varying(120) NOT NULL DEFAULT 'Planta Principal',
                ""UnionCct"" character varying(120) NOT NULL DEFAULT 'Comercio 130/75',
                ""UnionCategory"" character varying(100) NOT NULL DEFAULT 'Administrativo A',
                ""HealthInsurance"" character varying(120) NOT NULL DEFAULT 'OSECAC',
                ""BaseSalary"" numeric(18,2) NOT NULL DEFAULT 0,
                ""HourlyRate"" numeric(18,2) NOT NULL DEFAULT 0,
                ""BankName"" character varying(100) NOT NULL DEFAULT 'Banco Nación',
                ""Cbu"" character varying(30) NOT NULL DEFAULT '',
                ""BankAlias"" character varying(50) NOT NULL DEFAULT '',
                ""Status"" integer NOT NULL DEFAULT 0,
                ""PhotoPath"" text,
                ""Notes"" text,
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );

            CREATE TABLE IF NOT EXISTS hr.""OrganizationPositions"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""Title"" character varying(160) NOT NULL,
                ""Department"" character varying(100) NOT NULL DEFAULT 'Operaciones',
                ""ReportsToPositionId"" uuid,
                ""AssignedEmployeeId"" uuid,
                ""Mission"" text NOT NULL DEFAULT '',
                ""Responsibilities"" text NOT NULL DEFAULT '',
                ""RequiredQualifications"" text NOT NULL DEFAULT '',
                ""Competencies"" text NOT NULL DEFAULT '',
                ""Kpis"" text NOT NULL DEFAULT '',
                ""Level"" integer NOT NULL DEFAULT 3,
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );

            CREATE TABLE IF NOT EXISTS hr.""EmployeeDocuments"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""EmployeeId"" uuid NOT NULL,
                ""DocumentType"" character varying(80) NOT NULL,
                ""Category"" character varying(40) NOT NULL DEFAULT 'Ingreso',
                ""FileName"" character varying(250) NOT NULL,
                ""FileUrl"" text,
                ""IssueDate"" timestamp with time zone,
                ""ExpiryDate"" timestamp with time zone,
                ""Status"" character varying(40) NOT NULL DEFAULT 'Presentado',
                ""Notes"" text,
                ""UploadedAtUtc"" timestamp with time zone NOT NULL,
                ""FileStorageKey"" character varying(300),
                ""FileContentType"" character varying(100),
                ""Detail"" character varying(40),
                ""Number"" character varying(60),
                ""Issuer"" character varying(120),
                ""WarnDays"" integer
            );

            CREATE TABLE IF NOT EXISTS hr.""ProcedureManuals"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""Code"" character varying(50) NOT NULL,
                ""Title"" character varying(200) NOT NULL,
                ""Area"" character varying(80) NOT NULL DEFAULT 'Metrología',
                ""Version"" character varying(30) NOT NULL DEFAULT 'v1.0',
                ""EffectiveDate"" timestamp with time zone NOT NULL,
                ""Status"" character varying(40) NOT NULL DEFAULT 'Vigente',
                ""Description"" text NOT NULL DEFAULT '',
                ""DocumentUrl"" text,
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );

            CREATE TABLE IF NOT EXISTS hr.""TimeTrackings"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""EmployeeId"" uuid NOT NULL REFERENCES hr.""Employees""(""Id"") ON DELETE CASCADE,
                ""Date"" timestamp with time zone NOT NULL,
                ""ClockInUtc"" timestamp with time zone,
                ""ClockOutUtc"" timestamp with time zone,
                ""RegularHours"" numeric(6,2) NOT NULL DEFAULT 8,
                ""Overtime50Hours"" numeric(6,2) NOT NULL DEFAULT 0,
                ""Overtime100Hours"" numeric(6,2) NOT NULL DEFAULT 0,
                ""NightHours"" numeric(6,2) NOT NULL DEFAULT 0,
                ""AbsenceReason"" character varying(120),
                ""Notes"" character varying(250),
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );

            CREATE TABLE IF NOT EXISTS hr.""EppDeliveries"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""EmployeeId"" uuid NOT NULL REFERENCES hr.""Employees""(""Id"") ON DELETE CASCADE,
                ""DeliveryDateUtc"" timestamp with time zone NOT NULL,
                ""ItemName"" character varying(200) NOT NULL,
                ""BrandModel"" character varying(120),
                ""CertificateNumber"" character varying(60),
                ""Quantity"" integer NOT NULL DEFAULT 1,
                ""Notes"" character varying(250),
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );
        ";

        await Database.ExecuteSqlRawAsync(sql, ct);
        await Database.ExecuteSqlRawAsync(@"
            CREATE TABLE IF NOT EXISTS hr.""CompanyDocuments"" (
                ""Id"" uuid PRIMARY KEY, ""TenantId"" uuid NOT NULL, ""Category"" character varying(30) NOT NULL, ""Title"" character varying(160) NOT NULL,
                ""Number"" character varying(80) NOT NULL, ""Issuer"" character varying(160), ""IssueDate"" timestamp with time zone,
                ""ExpirationDate"" timestamp with time zone, ""AlertDaysBefore"" integer NOT NULL DEFAULT 30, ""FileStorageKey"" character varying(300),
                ""FileName"" character varying(200), ""FileContentType"" character varying(100), ""IsActive"" boolean NOT NULL DEFAULT true,
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );
            ALTER TABLE hr.""CompanyDocuments"" ADD COLUMN IF NOT EXISTS ""Period"" timestamp with time zone;
            CREATE INDEX IF NOT EXISTS ""IX_CompanyDocuments_Tenant"" ON hr.""CompanyDocuments"" (""TenantId"");
            -- Plan 71, L2.3: qué documentación pide cada planta y qué se le mandó.
            CREATE TABLE IF NOT EXISTS hr.""PlantAccessSettings"" (
                ""TenantId"" uuid PRIMARY KEY,
                ""Basics"" text NOT NULL DEFAULT '',
                ""SenderAddress"" character varying(200)
            );
            CREATE TABLE IF NOT EXISTS hr.""PlantAccessRules"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""CustomerId"" uuid NOT NULL,
                ""CustomerName"" character varying(256) NOT NULL DEFAULT '',
                ""Mode"" character varying(20) NOT NULL,
                ""ContactName"" character varying(120),
                ""ContactEmails"" character varying(500),
                ""Extras"" text NOT NULL DEFAULT '',
                ""Notes"" character varying(1000),
                ""UpdatedBy"" character varying(140),
                ""UpdatedAtUtc"" timestamp with time zone NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ""UX_PlantAccessRules_Customer"" ON hr.""PlantAccessRules"" (""TenantId"", ""CustomerId"");
            CREATE TABLE IF NOT EXISTS hr.""PlantAccessDeliveries"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""ServiceOrderId"" uuid NOT NULL,
                ""CustomerId"" uuid NOT NULL,
                ""Mode"" character varying(20) NOT NULL,
                ""Recipients"" character varying(500),
                ""Subject"" character varying(300),
                ""Documents"" text NOT NULL DEFAULT '',
                ""EmployeeIds"" uuid[] NOT NULL DEFAULT ARRAY[]::uuid[],
                ""VehicleIds"" uuid[] NOT NULL DEFAULT ARRAY[]::uuid[],
                ""DoneBy"" character varying(140) NOT NULL DEFAULT '',
                ""DoneAtUtc"" timestamp with time zone NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ""IX_PlantAccessDeliveries_Order"" ON hr.""PlantAccessDeliveries"" (""TenantId"", ""ServiceOrderId"");
            CREATE TABLE IF NOT EXISTS hr.""Areas"" (
                ""Id"" uuid PRIMARY KEY, ""TenantId"" uuid NOT NULL, ""Name"" character varying(80) NOT NULL, ""SortOrder"" integer NOT NULL DEFAULT 0
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ""IX_Areas_Tenant_Name"" ON hr.""Areas"" (""TenantId"", ""Name"");
            ALTER TABLE hr.""ProcedureManuals"" ADD COLUMN IF NOT EXISTS ""FileStorageKey"" character varying(300);
            ALTER TABLE hr.""ProcedureManuals"" ADD COLUMN IF NOT EXISTS ""FileName"" character varying(200);
            ALTER TABLE hr.""ProcedureManuals"" ADD COLUMN IF NOT EXISTS ""FileContentType"" character varying(100);
            -- La documentación de la empresa estuvo unos días en Flota: se pasa a RRHH (con sus archivos) y se borra la tabla vieja.
            DO $$
            BEGIN
                IF to_regclass('fleet.""CompanyDocuments""') IS NOT NULL THEN
                    INSERT INTO hr.""CompanyDocuments"" (""Id"", ""TenantId"", ""Category"", ""Title"", ""Number"", ""Issuer"", ""IssueDate"", ""ExpirationDate"",
                        ""AlertDaysBefore"", ""FileStorageKey"", ""FileName"", ""FileContentType"", ""IsActive"", ""CreatedAtUtc"")
                    SELECT ""Id"", ""TenantId"", ""Category"",
                        CASE WHEN ""Title"" <> '' THEN ""Title"" ELSE CASE ""Category""
                            WHEN 'Art' THEN 'ART – certificado de cobertura' WHEN 'LifeInsurance' THEN 'Seguro de vida obligatorio'
                            WHEN 'Liability' THEN 'Seguro de responsabilidad civil' WHEN 'WorkProcedure' THEN 'Procedimiento de trabajo'
                            WHEN 'Training' THEN 'Capacitación' WHEN 'SafetyProgram' THEN 'Programa de seguridad / higiene' ELSE 'Otro' END END,
                        ""Number"", ""Issuer"", ""IssueDateUtc"", ""ExpirationDateUtc"", ""AlertDaysBefore"", ""FileStorageKey"", ""FileName"", ""FileContentType"",
                        ""IsActive"", ""CreatedAtUtc""
                    FROM fleet.""CompanyDocuments""
                    ON CONFLICT (""Id"") DO NOTHING;
                    DROP TABLE fleet.""CompanyDocuments"";
                END IF;
            END $$;
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""PersonId"" uuid;
            CREATE INDEX IF NOT EXISTS ""IX_Employees_PersonId"" ON hr.""Employees"" (""PersonId"");

            -- Plan 71, L1: legajo único (vinculación, puesto, catálogo de documentos y requisitos).
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""EngagementType"" character varying(20) NOT NULL DEFAULT 'Dependencia';
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""AlsoSelfEmployed"" boolean NOT NULL DEFAULT false;
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""PositionId"" uuid;
            ALTER TABLE hr.""EmployeeDocuments"" ADD COLUMN IF NOT EXISTS ""FileStorageKey"" character varying(300);
            ALTER TABLE hr.""EmployeeDocuments"" ADD COLUMN IF NOT EXISTS ""FileContentType"" character varying(100);
            ALTER TABLE hr.""EmployeeDocuments"" ADD COLUMN IF NOT EXISTS ""Detail"" character varying(40);
            ALTER TABLE hr.""EmployeeDocuments"" ADD COLUMN IF NOT EXISTS ""Number"" character varying(60);
            ALTER TABLE hr.""EmployeeDocuments"" ADD COLUMN IF NOT EXISTS ""Issuer"" character varying(120);
            ALTER TABLE hr.""EmployeeDocuments"" ADD COLUMN IF NOT EXISTS ""WarnDays"" integer;
            ALTER TABLE hr.""EmployeeDocuments"" ADD COLUMN IF NOT EXISTS ""Period"" date;
            ALTER TABLE hr.""EmployeeDocuments"" ADD COLUMN IF NOT EXISTS ""SecondFileStorageKey"" character varying(300),
                ADD COLUMN IF NOT EXISTS ""SecondFileName"" character varying(250), ADD COLUMN IF NOT EXISTS ""SecondFileContentType"" character varying(100),
                ADD COLUMN IF NOT EXISTS ""ExtraFileStorageKey"" character varying(300), ADD COLUMN IF NOT EXISTS ""ExtraFileName"" character varying(250),
                ADD COLUMN IF NOT EXISTS ""ExtraFileContentType"" character varying(100);
            -- Plan 71, L2.2: reposición y constancia firmada del EPP. La columna vieja nunca se llegó a usar.
            ALTER TABLE hr.""EppDeliveries"" ADD COLUMN IF NOT EXISTS ""ReplaceBy"" date;
            ALTER TABLE hr.""EppDeliveries"" ADD COLUMN IF NOT EXISTS ""FileStorageKey"" character varying(300);
            ALTER TABLE hr.""EppDeliveries"" ADD COLUMN IF NOT EXISTS ""FileName"" character varying(250);
            ALTER TABLE hr.""EppDeliveries"" ADD COLUMN IF NOT EXISTS ""FileContentType"" character varying(100);
            ALTER TABLE hr.""EppDeliveries"" DROP COLUMN IF EXISTS ""SignedReceiptProofUrl"";
            CREATE TABLE IF NOT EXISTS hr.""DocumentTypes"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""Code"" character varying(80) NOT NULL,
                ""Name"" character varying(160) NOT NULL,
                ""Description"" text,
                ""Category"" character varying(20) NOT NULL DEFAULT 'Ingreso',
                ""Expires"" boolean NOT NULL DEFAULT false,
                ""ValidityMonths"" integer,
                ""WarnDays"" integer NOT NULL DEFAULT 30,
                ""RequiresFile"" boolean NOT NULL DEFAULT true,
                ""RequiredForAll"" boolean NOT NULL DEFAULT false,
                ""AppliesTo"" character varying(20) NOT NULL DEFAULT 'Todos',
                ""IsActive"" boolean NOT NULL DEFAULT true,
                ""SortOrder"" integer NOT NULL DEFAULT 0
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ""UX_DocumentTypes_Tenant_Code"" ON hr.""DocumentTypes"" (""TenantId"", ""Code"");
            -- Plan 71, L2.1: documentos mensuales. El pago de autónomos o monotributo pasa a controlarse por mes, una sola vez:
            -- si después la empresa lo cambia, no se le pisa.
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'hr' AND table_name = 'DocumentTypes' AND column_name = 'MonthlyDueDay') THEN
                    ALTER TABLE hr.""DocumentTypes"" ADD COLUMN ""MonthlyDueDay"" integer;
                    UPDATE hr.""DocumentTypes"" SET ""MonthlyDueDay"" = 20, ""WarnDays"" = 10, ""ValidityMonths"" = NULL WHERE ""Code"" = 'AportesAutonomo';
                END IF;
            END $$;
            ALTER TABLE hr.""DocumentTypes"" ADD COLUMN IF NOT EXISTS ""MonthlyFrom"" date, ADD COLUMN IF NOT EXISTS ""FileLabel"" character varying(80),
                ADD COLUMN IF NOT EXISTS ""SecondFileLabel"" character varying(80);
            -- La LiNTI se eliminó (Decreto 196/2025): alcanza la licencia nacional profesional. Las cargadas quedan como historial.
            -- Al cambiarle el nombre corre una sola vez: si la empresa vuelve a activar el tipo, no se le pisa.
            UPDATE hr.""DocumentTypes"" SET ""IsActive"" = false, ""Name"" = 'LINTI (eliminada en 2025)' WHERE ""Code"" = 'Linti' AND ""Name"" = 'LINTI';
            CREATE TABLE IF NOT EXISTS hr.""PositionRequirements"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""PositionId"" uuid NOT NULL,
                ""DocumentTypeCode"" character varying(80) NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ""UX_PositionRequirements"" ON hr.""PositionRequirements"" (""TenantId"", ""PositionId"", ""DocumentTypeCode"");
            CREATE TABLE IF NOT EXISTS hr.""RequirementOverrides"" (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""EmployeeId"" uuid NOT NULL,
                ""DocumentTypeCode"" character varying(80) NOT NULL,
                ""Mode"" character varying(20) NOT NULL,
                ""Reason"" character varying(300),
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ""UX_RequirementOverrides"" ON hr.""RequirementOverrides"" (""TenantId"", ""EmployeeId"", ""DocumentTypeCode"");
            DO $$
            BEGIN
                -- Autónomos se paga a mes vencido; el monotributo, dentro del mes. Eran un solo documento: se separan una sola vez.
                -- El día y el nombre cambian solo si seguían los que venían puestos.
                IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'hr' AND table_name = 'DocumentTypes' AND column_name = 'MonthlyArrears') THEN
                    ALTER TABLE hr.""DocumentTypes"" ADD COLUMN ""MonthlyArrears"" boolean NOT NULL DEFAULT false;
                    UPDATE hr.""DocumentTypes"" SET ""MonthlyArrears"" = true, ""MonthlyDueDay"" = CASE WHEN ""MonthlyDueDay"" = 20 THEN 7 ELSE ""MonthlyDueDay"" END
                    WHERE ""Code"" = 'AportesAutonomo' AND ""MonthlyDueDay"" IS NOT NULL;
                    UPDATE hr.""DocumentTypes"" SET ""Name"" = 'Pago mensual de autónomos', ""Description"" = 'El comprobante del mes, que se paga al mes siguiente. Lo piden los socios que aportan y los contratados autónomos.'
                    WHERE ""Code"" = 'AportesAutonomo' AND ""Name"" = 'Pago mensual de autónomos o monotributo';
                    UPDATE hr.""EmployeeDocuments"" d SET ""DocumentType"" = 'PagoMonotributo' FROM hr.""Employees"" e
                    WHERE d.""DocumentType"" = 'AportesAutonomo' AND e.""Id"" = d.""EmployeeId"" AND e.""EngagementType"" = 'Contratado' AND NOT e.""AlsoSelfEmployed"";
                    UPDATE hr.""RequirementOverrides"" o SET ""DocumentTypeCode"" = 'PagoMonotributo' FROM hr.""Employees"" e
                    WHERE o.""DocumentTypeCode"" = 'AportesAutonomo' AND e.""Id"" = o.""EmployeeId"" AND e.""EngagementType"" = 'Contratado' AND NOT e.""AlsoSelfEmployed"";
                END IF;
            END $$;
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""IsUnionMember"" boolean NOT NULL DEFAULT false;
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""SocialSecuritySituation"" integer NOT NULL DEFAULT 1;
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""SocialSecurityCondition"" integer NOT NULL DEFAULT 1;
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""SocialSecurityActivity"" integer;
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""ContractModalityCode"" integer NOT NULL DEFAULT 8;
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""CasualtyCode"" integer NOT NULL DEFAULT 0;
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""LocalityCode"" character varying(20);
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""HealthInsuranceCode"" character varying(6);
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""HealthInsuranceAdherents"" integer NOT NULL DEFAULT 0;
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""HasSpouse"" boolean NOT NULL DEFAULT false;
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""ChildrenCount"" integer NOT NULL DEFAULT 0;
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""PartTime"" boolean NOT NULL DEFAULT false;
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""WeeklyHours"" numeric(5,2);

            CREATE TABLE IF NOT EXISTS hr.""PayrollEmployerSettings"" (
                ""Id"" uuid NOT NULL PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""IsMiPyme"" boolean NOT NULL DEFAULT true,
                ""IsCommerceOrServices"" boolean NOT NULL DEFAULT true,
                ""ActivityCode"" integer,
                ""ArtInsurer"" character varying(120),
                ""ArtContractNumber"" character varying(60),
                ""ArtVariablePercent"" numeric(9,4) NOT NULL DEFAULT 0,
                ""ArtFixedAmount"" numeric(18,2) NOT NULL DEFAULT 0,
                ""LifeInsurancePremium"" numeric(18,2) NOT NULL DEFAULT 0,
                ""FalId"" character varying(60),
                ""UpdatedAtUtc"" timestamp with time zone NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ""IX_PayrollEmployerSettings_Tenant"" ON hr.""PayrollEmployerSettings"" (""TenantId"");

            CREATE TABLE IF NOT EXISTS hr.""PayrollLegalParameters"" (
                ""Id"" uuid NOT NULL PRIMARY KEY,
                ""TenantId"" uuid,
                ""Key"" character varying(60) NOT NULL,
                ""ValidFrom"" timestamp with time zone NOT NULL,
                ""Value"" numeric(18,4) NOT NULL,
                ""Norm"" character varying(160) NOT NULL,
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ""IX_PayrollLegalParameters_Key"" ON hr.""PayrollLegalParameters"" (""TenantId"", ""Key"", ""ValidFrom"");

            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""AgreementId"" uuid;
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""AgreementCategoryId"" uuid;
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""AgreementZone"" character varying(20);
            ALTER TABLE hr.""Employees"" ADD COLUMN IF NOT EXISTS ""AgreementFlags"" character varying(300);

            CREATE TABLE IF NOT EXISTS hr.""CollectiveAgreements"" (
                ""Id"" uuid NOT NULL PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""Code"" character varying(30) NOT NULL,
                ""Name"" character varying(160) NOT NULL,
                ""Union"" character varying(120) NOT NULL DEFAULT '',
                ""HourDivisor"" numeric(9,2) NOT NULL DEFAULT 200,
                ""Zones"" character varying(120) NOT NULL DEFAULT '',
                ""Notes"" character varying(1000),
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ""IX_CollectiveAgreements_Tenant_Code"" ON hr.""CollectiveAgreements"" (""TenantId"", ""Code"");

            CREATE TABLE IF NOT EXISTS hr.""AgreementCategories"" (
                ""Id"" uuid NOT NULL PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""AgreementId"" uuid NOT NULL REFERENCES hr.""CollectiveAgreements""(""Id"") ON DELETE CASCADE,
                ""Group"" character varying(120) NOT NULL DEFAULT '',
                ""Name"" character varying(160) NOT NULL,
                ""SortOrder"" integer NOT NULL DEFAULT 0
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ""IX_AgreementCategories_Name"" ON hr.""AgreementCategories"" (""AgreementId"", ""Name"");

            CREATE TABLE IF NOT EXISTS hr.""AgreementScales"" (
                ""Id"" uuid NOT NULL PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""AgreementId"" uuid NOT NULL REFERENCES hr.""CollectiveAgreements""(""Id"") ON DELETE CASCADE,
                ""CategoryId"" uuid NOT NULL REFERENCES hr.""AgreementCategories""(""Id"") ON DELETE CASCADE,
                ""Zone"" character varying(20) NOT NULL DEFAULT '',
                ""ValidFrom"" timestamp with time zone NOT NULL,
                ""Basic"" numeric(18,2) NOT NULL,
                ""NonRemunerative"" numeric(18,2) NOT NULL DEFAULT 0,
                ""Source"" character varying(300) NOT NULL DEFAULT ''
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ""IX_AgreementScales_Key"" ON hr.""AgreementScales"" (""AgreementId"", ""CategoryId"", ""Zone"", ""ValidFrom"");

            CREATE TABLE IF NOT EXISTS hr.""AgreementRules"" (
                ""Id"" uuid NOT NULL PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""AgreementId"" uuid NOT NULL REFERENCES hr.""CollectiveAgreements""(""Id"") ON DELETE CASCADE,
                ""Type"" character varying(30) NOT NULL,
                ""Code"" character varying(20) NOT NULL,
                ""Name"" character varying(160) NOT NULL,
                ""Basis"" character varying(40) NOT NULL,
                ""Value"" numeric(18,4) NOT NULL,
                ""Remunerative"" boolean NOT NULL DEFAULT true,
                ""AppliesTo"" character varying(20) NOT NULL DEFAULT 'All',
                ""Zones"" character varying(120) NOT NULL DEFAULT '',
                ""Groups"" character varying(500) NOT NULL DEFAULT '',
                ""RequiresFlag"" character varying(60),
                ""SeniorityFromNextMonth"" boolean NOT NULL DEFAULT false,
                ""ValidFrom"" timestamp with time zone NOT NULL,
                ""ValidTo"" timestamp with time zone
            );
            CREATE INDEX IF NOT EXISTS ""IX_AgreementRules_Agreement"" ON hr.""AgreementRules"" (""AgreementId"", ""Type"");

            -- Liquidación anterior (inventaba sueldos), retirada en la nota 68: sus tablas se borran.
            DROP TABLE IF EXISTS hr.""PayrollSlipLines"";
            DROP TABLE IF EXISTS hr.""PayrollSlips"";
            DROP TABLE IF EXISTS hr.""PayrollPeriods"";
            DROP TABLE IF EXISTS hr.""PayrollConcepts"";

            CREATE TABLE IF NOT EXISTS hr.""PayrollRuns"" (
                ""Id"" uuid NOT NULL PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""Year"" integer NOT NULL,
                ""Month"" integer NOT NULL,
                ""Number"" integer NOT NULL DEFAULT 1,
                ""Kind"" character varying(20) NOT NULL,
                ""PaymentDate"" timestamp with time zone NOT NULL,
                ""Status"" character varying(20) NOT NULL,
                ""LastDepositPeriod"" character varying(7),
                ""LastDepositDate"" timestamp with time zone,
                ""LastDepositBank"" character varying(120),
                ""CalculatedAtUtc"" timestamp with time zone,
                ""ClosedAtUtc"" timestamp with time zone,
                ""ClosedBy"" character varying(160),
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ""IX_PayrollRuns_Period"" ON hr.""PayrollRuns"" (""TenantId"", ""Year"", ""Month"", ""Number"");

            CREATE TABLE IF NOT EXISTS hr.""PayrollNovelties"" (
                ""Id"" uuid NOT NULL PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""RunId"" uuid NOT NULL REFERENCES hr.""PayrollRuns""(""Id"") ON DELETE CASCADE,
                ""EmployeeId"" uuid NOT NULL,
                ""Kind"" character varying(40) NOT NULL,
                ""Quantity"" numeric(9,2) NOT NULL DEFAULT 0,
                ""Amount"" numeric(18,2) NOT NULL DEFAULT 0,
                ""Description"" character varying(200)
            );
            CREATE INDEX IF NOT EXISTS ""IX_PayrollNovelties_Run"" ON hr.""PayrollNovelties"" (""RunId"", ""EmployeeId"");

            CREATE TABLE IF NOT EXISTS hr.""Payslips"" (
                ""Id"" uuid NOT NULL PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""RunId"" uuid NOT NULL REFERENCES hr.""PayrollRuns""(""Id"") ON DELETE CASCADE,
                ""EmployeeId"" uuid NOT NULL,
                ""EmployeeName"" character varying(250) NOT NULL,
                ""Cuil"" character varying(30) NOT NULL DEFAULT '',
                ""FileNumber"" character varying(40) NOT NULL DEFAULT '',
                ""Agreement"" character varying(160) NOT NULL DEFAULT '',
                ""Category"" character varying(160) NOT NULL DEFAULT '',
                ""HireDate"" timestamp with time zone NOT NULL,
                ""AssignedSalary"" numeric(18,2) NOT NULL,
                ""DaysWorked"" numeric(5,2) NOT NULL,
                ""Remunerative"" numeric(18,2) NOT NULL,
                ""NonRemunerative"" numeric(18,2) NOT NULL,
                ""Deductions"" numeric(18,2) NOT NULL,
                ""Net"" numeric(18,2) NOT NULL,
                ""ContributionsBase"" numeric(18,2) NOT NULL,
                ""EmployeeContributionsBase"" numeric(18,2) NOT NULL,
                ""EmployeeSocialSecurity"" numeric(18,2) NOT NULL,
                ""UnionDeductions"" numeric(18,2) NOT NULL,
                ""Advances"" numeric(18,2) NOT NULL,
                ""Garnishments"" numeric(18,2) NOT NULL,
                ""OtherDeductions"" numeric(18,2) NOT NULL,
                ""EmployerSocialSecurity"" numeric(18,2) NOT NULL,
                ""Fal"" numeric(18,2) NOT NULL,
                ""EmployerHealth"" numeric(18,2) NOT NULL,
                ""Art"" numeric(18,2) NOT NULL,
                ""LifeInsurance"" numeric(18,2) NOT NULL,
                ""AgreementContributions"" numeric(18,2) NOT NULL,
                ""Warnings"" character varying(4000),
                ""ContentHash"" character varying(64),
                ""SignedAtUtc"" timestamp with time zone,
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ""IX_Payslips_Run_Employee"" ON hr.""Payslips"" (""RunId"", ""EmployeeId"");

            CREATE TABLE IF NOT EXISTS hr.""PayslipLines"" (
                ""Id"" uuid NOT NULL PRIMARY KEY,
                ""PayslipId"" uuid NOT NULL REFERENCES hr.""Payslips""(""Id"") ON DELETE CASCADE,
                ""Order"" integer NOT NULL,
                ""Code"" character varying(20) NOT NULL,
                ""Name"" character varying(200) NOT NULL,
                ""Kind"" character varying(20) NOT NULL,
                ""Quantity"" numeric(9,2) NOT NULL DEFAULT 0,
                ""Amount"" numeric(18,2) NOT NULL,
                ""Detail"" character varying(300)
            );

            CREATE TABLE IF NOT EXISTS hr.""VacationLeaves"" (
                ""Id"" uuid NOT NULL PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""EmployeeId"" uuid NOT NULL REFERENCES hr.""Employees""(""Id"") ON DELETE CASCADE,
                ""Year"" integer NOT NULL,
                ""StartDate"" timestamp with time zone NOT NULL,
                ""Days"" integer NOT NULL,
                ""Notes"" character varying(300),
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ""IX_VacationLeaves_Employee_Year"" ON hr.""VacationLeaves"" (""TenantId"", ""EmployeeId"", ""Year"");

            ALTER TABLE hr.""Payslips"" ADD COLUMN IF NOT EXISTS ""Detraction"" numeric(18,2) NOT NULL DEFAULT 0;
            ALTER TABLE hr.""CollectiveAgreements"" ADD COLUMN IF NOT EXISTS ""SeveranceCap"" numeric(18,2);
            ALTER TABLE hr.""CollectiveAgreements"" ADD COLUMN IF NOT EXISTS ""SeveranceCapSource"" character varying(300);
            ALTER TABLE hr.""PayrollRuns"" ADD COLUMN IF NOT EXISTS ""EmployeeId"" uuid;
            ALTER TABLE hr.""PayrollRuns"" ADD COLUMN IF NOT EXISTS ""TerminationCause"" character varying(40);
            ALTER TABLE hr.""PayrollRuns"" ADD COLUMN IF NOT EXISTS ""NoticeGiven"" boolean NOT NULL DEFAULT false;
            ALTER TABLE hr.""PayrollRuns"" ADD COLUMN IF NOT EXISTS ""AgreedAmount"" numeric(18,2) NOT NULL DEFAULT 0;
            ALTER TABLE hr.""PayrollRuns"" ADD COLUMN IF NOT EXISTS ""PriorBestSalary"" numeric(18,2) NOT NULL DEFAULT 0;
            CREATE TABLE IF NOT EXISTS hr.""PayrollConceptMappings"" (
                ""Id"" uuid NOT NULL PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""Code"" character varying(10) NOT NULL,
                ""ArcaCode"" character varying(6) NOT NULL,
                ""UpdatedAtUtc"" timestamp with time zone NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ""IX_PayrollConceptMappings_Code"" ON hr.""PayrollConceptMappings"" (""TenantId"", ""Code"");
        ", ct);
        // Después de ALTER TABLE: en staging EmployeeDocuments ya existía sin estas columnas.
        // Copiar antes del ALTER tiraba "column does not exist" y el bootstrap apagaba la API.
        await Database.ExecuteSqlRawAsync(MoveFleetCredentialsSql, ct);
        await Payroll.PayrollLegalSeed.EnsureAsync(this, ct);
    }
}

public static class HumanResourcesModule
{
    public static IServiceCollection AddHumanResourcesModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddTenantDbContext<HumanResourcesDbContext>(HumanResourcesDbContext.Schema);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<LealControl.BuildingBlocks.Notices.INoticeProvider, CompanyDocumentNotices>();
        services.AddSingleton<LealControl.BuildingBlocks.Notices.INoticeProvider, HrDocumentNotices>();
        services.AddSingleton<LealControl.BuildingBlocks.Notices.INoticeProvider, EppNotices>();
        services.AddSingleton<LealControl.BuildingBlocks.Notices.INoticeProvider, PlantAccessNotices>();
        services.AddScoped<LealControl.Modules.Accounting.Contracts.Posting.IAccountingDocumentSource, Payroll.PayrollAccountingSource>();

        return services;
    }

    /// <summary>Vinculación y puesto. Con puesto y sin cargo escrito, el cargo es el nombre del puesto.</summary>
    private static async Task<string?> ApplyPositionAsync(HumanResourcesDbContext db, Guid tenantId, Employee target, Employee body, CancellationToken ct)
    {
        target.EngagementType = Engagements.Normalize(body.EngagementType);
        target.AlsoSelfEmployed = body.AlsoSelfEmployed;
        target.PositionId = body.PositionId;
        if (body.PositionId is not { } positionId) return null;
        var title = await db.Positions.AsNoTracking().Where(p => p.Id == positionId && p.TenantId == tenantId).Select(p => p.Title).FirstOrDefaultAsync(ct);
        if (title is null) return "Ese puesto no existe.";
        if (string.IsNullOrWhiteSpace(target.JobTitle)) target.JobTitle = title;
        return null;
    }

    private static PersonData PersonDataOf(Employee e) =>
        new(e.FirstName, e.LastName, e.DocumentNumber, e.Cuil, e.Email, e.Phone);

    public static IEndpointRouteBuilder MapHumanResourcesModule(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/hr").WithTags("HumanResources");
        group.MapCompanyDocuments();
        group.MapHrAreas();
        group.MapPlantAccessPacket();
        group.MapPlantAccess();
        group.MapHrDossier();
        group.MapHrTrainings();
        group.MapEpp();

        // -------------------------------------------------------------
        // DASHBOARD SUMMARY
        // -------------------------------------------------------------
        group.MapGet("/dashboard-summary", async (HumanResourcesDbContext db, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var employees = await db.Employees.AsNoTracking().Where(x => x.TenantId == tenantId).ToListAsync(ct);
            var positions = await db.Positions.AsNoTracking().Where(x => x.TenantId == tenantId).ToListAsync(ct);
            var manuals = await db.ProcedureManuals.AsNoTracking().Where(x => x.TenantId == tenantId).ToListAsync(ct);

            var activeCount = employees.Count(x => x.Status == EmployeeStatus.Active);
            var leaveCount = employees.Count(x => x.Status == EmployeeStatus.Leave);
            var terminatedCount = employees.Count(x => x.Status == EmployeeStatus.Terminated);

            var depts = employees.Where(x => x.Status == EmployeeStatus.Active)
                .GroupBy(x => x.Department ?? "Sin Área")
                .Select(g => new { department = g.Key, count = g.Count() })
                .ToList();

            // Vencidos y por vencer del legajo de quienes siguen trabajando, calculados como en "Mis avisos".
            var current = employees.Where(x => x.Status != EmployeeStatus.Terminated).ToList();
            var snapshot = await HrDossier.LoadAsync(db, tenantId, current.Select(x => x.Id).ToList(), ct);
            var today = HrDossier.Today(clock);
            var due = HrDossier.Due(current, snapshot, today);

            return Results.Ok(new
            {
                totalEmployees = employees.Count,
                activeEmployees = activeCount,
                leaveEmployees = leaveCount,
                terminatedEmployees = terminatedCount,
                positionsCount = positions.Count,
                coveredPositions = positions.Count(p => p.AssignedEmployeeId.HasValue),
                manualsCount = manuals.Count,
                expiringDocsCount = due.Count(d => d.State is "Vencido" or "PorVencer"),
                due,
                departmentDistribution = depts
            });
        });

        // -------------------------------------------------------------
        // EMPLOYEES CRUD
        // -------------------------------------------------------------
        group.MapGet("/employees", async (string? search, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var id = tenant.TenantId.Value;
            var q = db.Employees.AsNoTracking().Where(x => x.TenantId == id);

            if (!string.IsNullOrWhiteSpace(search))
            {
                foreach (var token in SearchText.Parse(search))
                {
                    var text = token.Text;
                    var digits = token.HasDigits ? token.Digits : null;
                    q = q.Where(x => SearchText.Fold(x.FirstName).Contains(text)
                        || SearchText.Fold(x.LastName).Contains(text)
                        || SearchText.Fold(x.FileNumber).Contains(text)
                        || (digits != null && x.Cuil.Replace("-", "").Replace(" ", "").Contains(digits)));
                }
            }

            var items = await q.OrderBy(x => x.LastName).ThenBy(x => x.FirstName).ToListAsync(ct);
            return Results.Ok(items);
        });

        group.MapGet("/employees/{id:guid}", async (Guid id, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var emp = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            return emp is not null ? Results.Ok(emp) : Results.NotFound("Empleado no encontrado");
        });

        group.MapPost("/employees", async (Employee body, Guid? personId, HttpContext http, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            // Quien no ve sueldos no los define: quedan en cero para que los cargue quien sí puede.
            if (http.RequestServices.GetService<LealControl.BuildingBlocks.Security.ISensitiveDataAccess>()?.CanSeeSalaries == false)
            {
                body.BaseSalary = 0;
                body.HourlyRate = 0;
            }
            if (Payroll.EmployeeRules.Validate(body) is { } invalid) return Results.BadRequest(new { message = invalid });
            if (await ApplyPositionAsync(db, tenantId, body, body, ct) is { } badPosition) return Results.BadRequest(new { message = badPosition });
            body.Id = Guid.NewGuid();
            body.TenantId = tenantId;
            body.CreatedAtUtc = DateTime.UtcNow;
            if (!body.PartTime) body.WeeklyHours = null;
            body.AgreementFlags = Payroll.EmployeeRules.CleanFlags(body.AgreementFlags);
            if (await Payroll.EmployeeRules.ValidateAgreementAsync(db, tenantId, body, ct) is { } badAgreement)
                return Results.BadRequest(new { message = badAgreement });

            // La persona la busca o la crea el sistema. Solo se puede indicar una (?personId=, "Cargar legajo" desde la
            // persona) si no tiene un legajo vigente; la del cuerpo del pedido se ignora.
            body.PersonId = null;
            if (http.RequestServices.GetService<IPeople>() is { } people)
            {
                if (personId is { } chosen && !await people.CanBecomeEmployeeAsync(chosen, ct))
                    return Results.BadRequest(new { message = "Esa persona no existe o ya tiene un legajo vigente." });
                body.PersonId = await people.SaveFromEmployeeAsync(body.Id, personId, PersonDataOf(body), ct);
            }
            db.Employees.Add(body);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/hr/employees/{body.Id}", body);
        });

        group.MapPut("/employees/{id:guid}", async (Guid id, Employee body, HttpContext http, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var emp = await db.Employees.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (emp is null) return Results.NotFound("Empleado no encontrado");
            if (Payroll.EmployeeRules.Validate(body) is { } invalid) return Results.BadRequest(new { message = invalid });

            emp.FileNumber = body.FileNumber.Trim();
            emp.FirstName = body.FirstName.Trim();
            emp.LastName = body.LastName.Trim();
            emp.DocumentNumber = body.DocumentNumber.Trim();
            emp.Cuil = body.Cuil.Trim();
            emp.BirthDate = body.BirthDate;
            emp.Gender = body.Gender;
            emp.Nationality = body.Nationality;
            emp.CivilStatus = body.CivilStatus;
            emp.Address = body.Address;
            emp.City = body.City;
            emp.Province = body.Province;
            emp.PostalCode = body.PostalCode;
            emp.Phone = body.Phone;
            emp.Email = body.Email;
            emp.EmergencyContactName = body.EmergencyContactName;
            emp.EmergencyContactPhone = body.EmergencyContactPhone;
            emp.HireDate = body.HireDate;
            emp.SeniorityRecognitionDate = body.SeniorityRecognitionDate;
            emp.TerminationDate = body.TerminationDate;
            emp.ContractType = body.ContractType;
            emp.JobTitle = body.JobTitle;
            if (await ApplyPositionAsync(db, tenantId, emp, body, ct) is { } badPosition) return Results.BadRequest(new { message = badPosition });
            emp.Department = body.Department;
            emp.CostCenter = body.CostCenter;
            emp.WorkplaceLocation = body.WorkplaceLocation;
            emp.UnionCct = body.UnionCct;
            emp.UnionCategory = body.UnionCategory;
            emp.HealthInsurance = body.HealthInsurance;
            emp.IsUnionMember = body.IsUnionMember;
            emp.SocialSecuritySituation = body.SocialSecuritySituation;
            emp.SocialSecurityCondition = body.SocialSecurityCondition;
            emp.SocialSecurityActivity = body.SocialSecurityActivity;
            emp.ContractModalityCode = body.ContractModalityCode;
            emp.CasualtyCode = body.CasualtyCode;
            emp.LocalityCode = string.IsNullOrWhiteSpace(body.LocalityCode) ? null : body.LocalityCode.Trim();
            emp.HealthInsuranceCode = string.IsNullOrWhiteSpace(body.HealthInsuranceCode) ? null : body.HealthInsuranceCode.Trim();
            emp.HealthInsuranceAdherents = body.HealthInsuranceAdherents;
            emp.HasSpouse = body.HasSpouse;
            emp.ChildrenCount = body.ChildrenCount;
            emp.PartTime = body.PartTime;
            emp.WeeklyHours = body.PartTime ? body.WeeklyHours : null;
            emp.AgreementId = body.AgreementId;
            emp.AgreementCategoryId = body.AgreementId is null ? null : body.AgreementCategoryId;
            emp.AgreementZone = body.AgreementId is null ? null : body.AgreementZone;
            emp.AgreementFlags = Payroll.EmployeeRules.CleanFlags(body.AgreementFlags);
            if (await Payroll.EmployeeRules.ValidateAgreementAsync(db, tenantId, emp, ct) is { } badAgreement)
                return Results.BadRequest(new { message = badAgreement });
            // Quien no ve sueldos no los recibe en pantalla: se conserva el que había.
            var sensitive = http.RequestServices.GetService<LealControl.BuildingBlocks.Security.ISensitiveDataAccess>();
            if (sensitive?.CanSeeSalaries != false)
            {
                emp.BaseSalary = body.BaseSalary;
                emp.HourlyRate = body.HourlyRate;
            }
            emp.BankName = body.BankName;
            emp.Cbu = body.Cbu;
            emp.BankAlias = body.BankAlias;
            emp.Status = body.Status;
            emp.PhotoPath = body.PhotoPath;
            emp.Notes = body.Notes;

            await db.SaveChangesAsync(ct);
            // RRHH es dueño de los datos personales del empleado: se escriben en su persona (y en el nombre de su usuario).
            if (http.RequestServices.GetService<IPeople>() is { } people)
            {
                var personId = await people.SaveFromEmployeeAsync(emp.Id, emp.PersonId, PersonDataOf(emp), ct);
                if (emp.PersonId != personId)
                {
                    emp.PersonId = personId;
                    await db.SaveChangesAsync(ct);
                }
            }
            return Results.Ok(emp);
        });

        group.MapDelete("/employees/{id:guid}", async (Guid id, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var emp = await db.Employees.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (emp is null) return Results.NotFound();

            emp.Status = EmployeeStatus.Terminated;
            emp.TerminationDate = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // -------------------------------------------------------------
        // ORGANIZATIONAL POSITIONS & JOB DESCRIPTIONS
        // -------------------------------------------------------------
        group.MapGet("/positions", async (HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var positions = await db.Positions.AsNoTracking()
                .Where(x => x.TenantId == tenantId)
                .OrderBy(x => x.Level)
                .ThenBy(x => x.Department)
                .ThenBy(x => x.Title)
                .ToListAsync(ct);
            return Results.Ok(positions);
        });

        group.MapPost("/positions", async (OrganizationPosition body, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            body.Id = Guid.NewGuid();
            body.TenantId = tenantId;
            body.CreatedAtUtc = DateTime.UtcNow;

            db.Positions.Add(body);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/hr/positions/{body.Id}", body);
        });

        group.MapPut("/positions/{id:guid}", async (Guid id, OrganizationPosition body, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var pos = await db.Positions.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (pos is null) return Results.NotFound("Puesto no encontrado");

            pos.Title = body.Title.Trim();
            pos.Department = body.Department.Trim();
            pos.ReportsToPositionId = body.ReportsToPositionId;
            pos.AssignedEmployeeId = body.AssignedEmployeeId;
            pos.Mission = body.Mission ?? "";
            pos.Responsibilities = body.Responsibilities ?? "";
            pos.RequiredQualifications = body.RequiredQualifications ?? "";
            pos.Competencies = body.Competencies ?? "";
            pos.Kpis = body.Kpis ?? "";
            pos.Level = body.Level;

            await db.SaveChangesAsync(ct);
            return Results.Ok(pos);
        });

        group.MapDelete("/positions/{id:guid}", async (Guid id, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var pos = await db.Positions.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (pos is null) return Results.NotFound();

            db.Positions.Remove(pos);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // -------------------------------------------------------------
        // EMPLOYEE DIGITAL DOSSIER (LEGAJO DIGITAL DOCUMENTS)
        // -------------------------------------------------------------
        // Los documentos de una persona: el estado se calcula por fecha y el archivo va aparte (POST /documents/{id}/file).
        group.MapGet("/employees/{employeeId:guid}/documents", async (Guid employeeId, HumanResourcesDbContext db, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == employeeId && x.TenantId == tenantId, ct);
            if (e is null) return Results.NotFound(new { message = "Colaborador no encontrado." });
            var s = await HrDossier.LoadAsync(db, tenantId, [employeeId], ct);
            return Results.Ok(HrDossier.Build(e, s, HrDossier.Today(clock)).Documents);
        });

        group.MapPost("/employees/{employeeId:guid}/documents", async (Guid employeeId, EmployeeDocument body, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            if (!await db.Employees.AnyAsync(x => x.Id == employeeId && x.TenantId == tenantId, ct)) return Results.NotFound(new { message = "Colaborador no encontrado." });
            var type = (await HrDossier.CatalogAsync(db, tenantId, ct)).FirstOrDefault(t => string.Equals(t.Code, body.DocumentType?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (type is null) return Results.BadRequest(new { message = "Elegí el tipo de documento." });
            if ((HrDossier.ValidateDocument(body) ?? HrDossier.ResolvePeriod(body, type)) is { } invalid) return Results.BadRequest(new { message = invalid });
            // Lleva dos archivos que pueden llegar en momentos distintos: el del mismo mes se completa, no se duplica.
            if (type.SecondFileLabel is not null && body.Period is { } period
                && await db.EmployeeDocuments.Where(x => x.TenantId == tenantId && x.EmployeeId == employeeId && x.DocumentType == type.Code && x.Period == period)
                    .OrderBy(x => x.UploadedAtUtc).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct) is { } loaded)
                return Results.Ok(new { Id = loaded, Existing = true });
            var doc = new EmployeeDocument
            {
                Id = Guid.NewGuid(), TenantId = tenantId, EmployeeId = employeeId, DocumentType = type.Code, Category = type.Category,
                FileName = "", IssueDate = HrDossier.DateOnlyUtc(body.IssueDate), ExpiryDate = HrDossier.DateOnlyUtc(body.ExpiryDate), Notes = string.IsNullOrWhiteSpace(body.Notes) ? null : body.Notes.Trim(),
                UploadedAtUtc = DateTime.UtcNow, Period = body.Period
            };
            HrDossier.CopyDetails(body, doc);
            db.EmployeeDocuments.Add(doc);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/hr/documents/{doc.Id}", new { doc.Id, Existing = false });
        });

        group.MapPut("/documents/{id:guid}", async (Guid id, EmployeeDocument body, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var doc = await db.EmployeeDocuments.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (doc is null) return Results.NotFound(new { message = "Documento no encontrado." });
            var type = (await HrDossier.CatalogAsync(db, tenantId, ct)).FirstOrDefault(t => string.Equals(t.Code, doc.DocumentType, StringComparison.OrdinalIgnoreCase));
            if ((HrDossier.ValidateDocument(body) ?? HrDossier.ResolvePeriod(body, type)) is { } invalid) return Results.BadRequest(new { message = invalid });
            HrDossier.CopyDetails(body, doc);
            doc.Period = body.Period;
            doc.IssueDate = HrDossier.DateOnlyUtc(body.IssueDate);
            doc.ExpiryDate = HrDossier.DateOnlyUtc(body.ExpiryDate);
            doc.Notes = string.IsNullOrWhiteSpace(body.Notes) ? null : body.Notes.Trim();
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { doc.Id });
        });

        group.MapDelete("/documents/{id:guid}", async (Guid id, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var doc = await db.EmployeeDocuments.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (doc is null) return Results.NotFound();
            // El archivo no se borra: el historial guarda dónde está.
            db.EmployeeDocuments.Remove(doc);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // -------------------------------------------------------------
        // PROCEDURE MANUALS & STANDARD OPERATING PROCEDURES (SOP)
        // -------------------------------------------------------------
        group.MapGet("/manuals", async (string? area, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var q = db.ProcedureManuals.AsNoTracking().Where(x => x.TenantId == tenantId);
            if (!string.IsNullOrWhiteSpace(area) && area != "ALL")
            {
                q = q.Where(x => x.Area == area);
            }

            var manuals = await q.OrderBy(x => x.Area).ThenBy(x => x.Code).ToListAsync(ct);
            return Results.Ok(manuals);
        });

        group.MapPost("/manuals", async (ProcedureManual body, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            body.Id = Guid.NewGuid();
            body.TenantId = tenantId;
            body.CreatedAtUtc = DateTime.UtcNow;
            // El archivo solo se carga por su endpoint.
            (body.FileStorageKey, body.FileName, body.FileContentType) = (null, null, null);

            db.ProcedureManuals.Add(body);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/hr/manuals/{body.Id}", body);
        });

        group.MapPut("/manuals/{id:guid}", async (Guid id, ProcedureManual body, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var manual = await db.ProcedureManuals.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (manual is null) return Results.NotFound("Manual no encontrado");

            manual.Code = body.Code.Trim();
            manual.Title = body.Title.Trim();
            manual.Area = body.Area.Trim();
            manual.Version = body.Version.Trim();
            manual.EffectiveDate = body.EffectiveDate;
            manual.Status = body.Status.Trim();
            manual.Description = body.Description ?? "";
            manual.DocumentUrl = body.DocumentUrl;

            await db.SaveChangesAsync(ct);
            return Results.Ok(manual);
        });

        group.MapPost("/manuals/{id:guid}/file", async (Guid id, IFormFile? file, HumanResourcesDbContext db, ITenantContext tenant, LealControl.BuildingBlocks.Storage.IFileStorage storage, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var manual = await db.ProcedureManuals.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (manual is null) return Results.NotFound(new { detail = "Manual no encontrado." });
            if (file is null || file.Length == 0) return Results.BadRequest(new { detail = "Elegí un archivo." });
            if (file.Length > 25 * 1024 * 1024) return Results.BadRequest(new { detail = "El archivo supera los 25 MB." });
            var type = file.ContentType?.ToLowerInvariant() ?? "";
            string[] allowed = ["application/pdf", "image/jpeg", "image/png", "application/msword", "application/vnd.openxmlformats-officedocument.wordprocessingml.document"];
            if (!allowed.Contains(type)) return Results.BadRequest(new { detail = "Solo PDF, Word, JPG o PNG." });
            await using var stream = file.OpenReadStream();
            var stored = await storage.SaveAsync("hr", tenantId, file.FileName, type, stream, ct);
            (manual.FileStorageKey, manual.FileName, manual.FileContentType) = (stored.StorageKey, System.IO.Path.GetFileName(file.FileName), type);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { fileName = manual.FileName });
        }).DisableAntiforgery();

        group.MapGet("/manuals/{id:guid}/file", async (Guid id, HumanResourcesDbContext db, ITenantContext tenant, LealControl.BuildingBlocks.Storage.IFileStorage storage, CancellationToken ct) =>
        {
            var manual = await db.ProcedureManuals.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (manual?.FileStorageKey is null) return Results.NotFound(new { detail = "No tiene archivo cargado." });
            var content = await storage.OpenReadAsync(manual.FileStorageKey, ct);
            return content is null ? Results.NotFound(new { detail = "No se encontró el archivo." }) : Results.File(content.Stream, manual.FileContentType ?? content.ContentType, manual.FileName ?? content.FileName);
        });

        group.MapDelete("/manuals/{id:guid}", async (Guid id, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var manual = await db.ProcedureManuals.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (manual is null) return Results.NotFound();

            db.ProcedureManuals.Remove(manual);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // -------------------------------------------------------------
        // TIME TRACKING & CLOCK-IN
        // -------------------------------------------------------------
        group.MapGet("/time-tracking", async (DateTime? dateFrom, DateTime? dateTo, Guid? employeeId, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var q = db.TimeTrackings.AsNoTracking().Where(x => x.TenantId == tenantId);
            if (dateFrom.HasValue) q = q.Where(x => x.Date >= dateFrom.Value);
            if (dateTo.HasValue) q = q.Where(x => x.Date <= dateTo.Value);
            if (employeeId.HasValue) q = q.Where(x => x.EmployeeId == employeeId.Value);

            var list = await q.OrderByDescending(x => x.Date).ToListAsync(ct);
            return Results.Ok(list);
        });

        group.MapPost("/time-tracking", async (EmployeeTimeTracking body, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            body.Id = Guid.NewGuid();
            body.TenantId = tenantId;
            body.CreatedAtUtc = DateTime.UtcNow;

            db.TimeTrackings.Add(body);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/hr/time-tracking/{body.Id}", body);
        });

        Payroll.PayrollConfigurationEndpoints.MapPayrollConfigurationEndpoints(group);
        Payroll.AgreementEndpoints.MapAgreementEndpoints(group);
        Payroll.PayrollRunEndpoints.MapPayrollRunEndpoints(group);
        Payroll.VacationEndpoints.MapVacationEndpoints(group);
        Payroll.LsdEndpoints.MapLsdEndpoints(group);

        return endpoints;
    }
}
