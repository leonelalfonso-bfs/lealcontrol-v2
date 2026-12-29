using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LealControl.BuildingBlocks.Notices;
using LealControl.BuildingBlocks.Storage;
using LealControl.BuildingBlocks.Tenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.HumanResources.Infrastructure;

// Plan 71, etapa L1: legajo único. Qué documentos se piden (catálogo + puesto + vinculación + agregados y eximiciones
// por persona) y en qué estado está cada uno. El estado se calcula por fecha: nunca se carga a mano.

public static class Engagements
{
    /// <summary>En relación de dependencia: cobra sueldo por el sistema.</summary>
    public const string Employee = "Dependencia";
    /// <summary>Monotributista o autónomo que presta servicios: no entra en sueldos ni en el Libro de Sueldos.</summary>
    public const string Contractor = "Contratado";

    public static string Normalize(string? value) =>
        string.Equals(value?.Trim(), Contractor, StringComparison.OrdinalIgnoreCase) ? Contractor : Employee;
}

public static class DocumentCategories
{
    public const string Hiring = "Ingreso";
    public const string Periodic = "Periodico";
    public const string Leaving = "Egreso";
    /// <summary>Curso con certificado y vigencia. El programa anual (qué se dicta) es de Calidad, PG06-R01.</summary>
    public const string Training = "Capacitacion";

    public static string Normalize(string? value) => value?.Trim() switch
    {
        var v when string.Equals(v, Leaving, StringComparison.OrdinalIgnoreCase) => Leaving,
        var v when string.Equals(v, Periodic, StringComparison.OrdinalIgnoreCase) || string.Equals(v, "Periódico", StringComparison.OrdinalIgnoreCase) => Periodic,
        var v when string.Equals(v, Training, StringComparison.OrdinalIgnoreCase) || string.Equals(v, "Capacitación", StringComparison.OrdinalIgnoreCase) => Training,
        _ => Hiring
    };
}

/// <summary>A quién se le pide un tipo de documento según su vinculación.</summary>
public static class AppliesTo
{
    public const string All = "Todos";
    public const string Employees = "Dependencia";
    public const string Contractors = "Contratado";

    public static string Normalize(string? value) => value?.Trim() switch
    {
        var v when string.Equals(v, Employees, StringComparison.OrdinalIgnoreCase) => Employees,
        var v when string.Equals(v, Contractors, StringComparison.OrdinalIgnoreCase) => Contractors,
        _ => All
    };

    public static bool Matches(string appliesTo, string engagement) =>
        appliesTo == All || appliesTo == engagement;
}

/// <summary>Tipo de documento del legajo, por empresa.</summary>
public sealed class HrDocumentType
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    /// <summary>Clave estable: es la que guardan los documentos (`EmployeeDocument.DocumentType`).</summary>
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string Category { get; set; } = DocumentCategories.Hiring;
    public bool Expires { get; set; }
    /// <summary>Si vence y no se carga la fecha, se calcula desde la emisión.</summary>
    public int? ValidityMonths { get; set; }
    public int WarnDays { get; set; } = 30;
    /// <summary>Se presenta todos los meses, hasta este día; vacío, no es mensual.</summary>
    public int? MonthlyDueDay { get; set; }
    /// <summary>A mes vencido: el día límite cae en el mes siguiente al que se presenta.</summary>
    public bool MonthlyArrears { get; set; }
    /// <summary>Primer mes que se pide (día 1); vacío, no hay mínimo.</summary>
    public DateOnly? MonthlyFrom { get; set; }
    /// <summary>Nombre del archivo, en los que llevan dos.</summary>
    public string? FileLabel { get; set; }
    /// <summary>Si tiene nombre, el documento lleva un segundo archivo y sin él está incompleto.</summary>
    public string? SecondFileLabel { get; set; }
    public bool RequiresFile { get; set; } = true;
    /// <summary>Se le pide a todos (los de ingreso, a los activos; los de egreso, a los dados de baja).</summary>
    public bool RequiredForAll { get; set; }
    public string AppliesTo { get; set; } = Infrastructure.AppliesTo.All;
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}

/// <summary>Documento que pide un puesto.</summary>
public sealed class PositionRequirement
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid PositionId { get; set; }
    public string DocumentTypeCode { get; set; } = "";
}

public static class OverrideModes
{
    public const string Add = "Agregar";
    public const string Exempt = "Eximir";
}

/// <summary>Requisito agregado o eximido para una persona, con motivo.</summary>
public sealed class RequirementOverride
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid EmployeeId { get; set; }
    public string DocumentTypeCode { get; set; } = "";
    public string Mode { get; set; } = OverrideModes.Add;
    public string? Reason { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public enum DossierState { Missing, Expired, DueSoon, NoDate, NoFile, Valid }

public sealed record DossierDocumentView(
    Guid Id, string DocumentType, string TypeName, string Category, string FileName, bool HasFile,
    DateTime? IssueDate, DateTime? ExpiryDate, string? EffectiveExpiry, string State, int? DaysRemaining, string? Notes, DateTime UploadedAtUtc,
    string? Detail, string? Number, string? Issuer, int? WarnDays, DateOnly? Period, string? SecondFileName, string? ExtraFileName, string? MissingFile);

/// <summary>Un mes en el control mensual: "Presentado", "SinArchivo", "Falta", "Pendiente" (todavía en plazo) o "NoCorresponde" (antes del ingreso).</summary>
public sealed record MonthlyCell(DateOnly Month, string State, Guid? DocumentId, bool HasFile, string? MissingFile);

public sealed record MonthlyControlRow(
    Guid EmployeeId, string Name, string Engagement, string Code, string TypeName, IReadOnlyList<MonthlyCell> Months, DossierRequirementView? Insurance);

public sealed record DossierRequirementView(
    string Code, string Name, string Category, string Source, string State, Guid? DocumentId, string? ExpiryDate, int? DaysRemaining,
    DateOnly? Period = null, string? MissingFile = null);

public sealed record DossierExemptionView(Guid Id, string Code, string Name, string? Reason);

public sealed record DossierOverrideView(Guid Id, string Code, string Name, string Mode, string? Reason);

public sealed record DossierView(
    Guid EmployeeId, string Engagement, bool AlsoSelfEmployed, Guid? PositionId, string? PositionTitle,
    int Completion, int Required, int Missing, int Expired, int DueSoon,
    IReadOnlyList<DossierRequirementView> Requirements, IReadOnlyList<DossierOverrideView> Overrides, IReadOnlyList<DossierDocumentView> Documents);

public sealed record DossierSummaryView(Guid EmployeeId, int Completion, int Required, int Missing, int Expired, int DueSoon);

/// <summary>Un renglón del cuadro de vencimientos. Expires: si es de los que vencen (los otros solo pueden faltar).</summary>
public sealed record DossierDueView(
    Guid EmployeeId, string EmployeeName, string Code, string Name, bool Expires, bool Monthly, string State, string? ExpiryDate, int? DaysRemaining);

public sealed record SaveDocumentTypeRequest(
    string? Name, string? Description, string? Category, bool Expires, int? ValidityMonths, int? WarnDays,
    bool RequiresFile, bool RequiredForAll, string? AppliesTo, bool? IsActive, int? MonthlyDueDay = null,
    bool MonthlyArrears = false, DateOnly? MonthlyFrom = null, string? SecondFileLabel = null);

public sealed record SavePositionRequirementsRequest(IReadOnlyList<string>? Codes);

public sealed record SaveOverrideRequest(string? Code, string? Mode, string? Reason);

public static class HrDossier
{
    /// <summary>Pago de autónomos, a mes vencido: lo piden los socios que también aportan y los contratados que son autónomos.</summary>
    public const string SelfEmployedPayment = "AportesAutonomo";
    /// <summary>Pago del monotributo, dentro del mismo mes: lo piden los contratados que no son autónomos.</summary>
    public const string MonotributoPayment = "PagoMonotributo";
    /// <summary>Recibo firmado y acreditación del mes. Muestra el sueldo: los archivos los abre quien puede verlo.</summary>
    public const string SalaryReceipt = "ReciboSueldo";
    public const string AccidentInsurance = "SeguroAccidentes";
    // Los piden los roles de RRHH → Choferes y técnicos. Flota lee estos códigos (FleetPeople.CredentialsAsync).
    public const string DrivingLicense = "LicenciaConducir";
    public const string ForkliftCard = "CarnetAutoelevador";

    private sealed record Seed(string Code, string Name, string Category, bool Expires, int? ValidityMonths, bool RequiredForAll, string AppliesTo, string Description,
        int? MonthlyDueDay = null, int WarnDays = 30, bool Arrears = false, string? FileLabel = null, string? SecondFileLabel = null, bool FromNow = false);

    /// <summary>Catálogo inicial. Los tipos que ya existían conservan su código para que los documentos cargados sigan en su lugar.</summary>
    private static readonly Seed[] Defaults =
    [
        new("CV", "CV actualizado", DocumentCategories.Hiring, false, null, true, Infrastructure.AppliesTo.All, "Currículum con experiencia y referencias."),
        new("DNI", "DNI (frente y dorso)", DocumentCategories.Hiring, false, null, true, Infrastructure.AppliesTo.All, "Copia legible del documento."),
        new("CUIL", "Constancia de CUIL", DocumentCategories.Hiring, false, null, true, Infrastructure.AppliesTo.Employees, "Constancia de ANSES o ARCA."),
        new("AltaTemprana", "Alta temprana (ARCA)", DocumentCategories.Hiring, false, null, true, Infrastructure.AppliesTo.Employees, "Constancia del alta en Mi Simplificación."),
        new("Preocupacional", "Examen preocupacional (apto)", DocumentCategories.Hiring, false, null, true, Infrastructure.AppliesTo.Employees, "Apto médico de ingreso."),
        new("CargasFamilia", "Cargas de familia", DocumentCategories.Hiring, false, null, true, Infrastructure.AppliesTo.Employees, "Declaración jurada para asignaciones y deducciones."),
        new("DomicilioReal", "Declaración jurada de domicilio", DocumentCategories.Hiring, false, null, true, Infrastructure.AppliesTo.All, "Con una factura de servicio."),
        new("TituloEstudios", "Título o certificado de estudios", DocumentCategories.Hiring, false, null, false, Infrastructure.AppliesTo.All, "Secundario, técnico o universitario."),
        new("DatosBancarios", "Constancia de CBU (cuenta sueldo)", DocumentCategories.Hiring, false, null, true, Infrastructure.AppliesTo.Employees, "Para acreditar el sueldo."),
        new("ContratoServicios", "Contrato de locación de servicios", DocumentCategories.Hiring, false, null, true, Infrastructure.AppliesTo.Contractors, "Firmado por las dos partes."),
        new("ConstanciaInscripcion", "Constancia de inscripción (ARCA)", DocumentCategories.Hiring, false, null, true, Infrastructure.AppliesTo.Contractors, "Monotributo o autónomos."),
        new("PeriodicoArt", "Examen médico periódico", DocumentCategories.Periodic, true, 12, false, Infrastructure.AppliesTo.Employees, "El que indica la ART para el puesto."),
        new(DrivingLicense, "Licencia de conducir", DocumentCategories.Periodic, true, null, false, Infrastructure.AppliesTo.All, "Con su categoría y la fecha de vencimiento. Para transporte de cargas, la nacional profesional."),
        new(ForkliftCard, "Carnet de autoelevadorista", DocumentCategories.Periodic, true, null, false, Infrastructure.AppliesTo.All, "Se le pide a quien opera autoelevador."),
        new("AptoMedico", "Apto médico", DocumentCategories.Periodic, true, null, false, Infrastructure.AppliesTo.All, "Aptitud para la tarea, con su vencimiento."),
        new("AntecedentesPenales", "Certificado de antecedentes penales", DocumentCategories.Periodic, true, 6, false, Infrastructure.AppliesTo.All, "Algunas plantas lo piden con menos antigüedad: ajustá la vigencia."),
        new("Ieric", "Credencial IERIC", DocumentCategories.Periodic, true, 12, false, Infrastructure.AppliesTo.All, "Para trabajos en obras de construcción."),
        new(SelfEmployedPayment, "Pago mensual de autónomos", DocumentCategories.Periodic, true, null, false, Infrastructure.AppliesTo.All, "El comprobante del mes, que se paga al mes siguiente. Lo piden los socios que aportan y los contratados autónomos.", MonthlyDueDay: 7, WarnDays: 10, Arrears: true),
        new(MonotributoPayment, "Pago mensual del monotributo", DocumentCategories.Periodic, true, null, false, Infrastructure.AppliesTo.All, "El comprobante del mes, que se paga hasta el 20 del mismo mes. Lo piden los contratados.", MonthlyDueDay: 20, WarnDays: 10),
        new(SalaryReceipt, "Recibo de sueldo y acreditación", DocumentCategories.Periodic, true, null, true, Infrastructure.AppliesTo.Employees, "El recibo firmado por el colaborador, escaneado, y el comprobante de la acreditación en el banco.",
            MonthlyDueDay: 15, WarnDays: 10, Arrears: true, FileLabel: "Recibo firmado", SecondFileLabel: "Comprobante de acreditación", FromNow: true),
        new(AccidentInsurance, "Seguro de accidentes personales", DocumentCategories.Periodic, true, 12, true, Infrastructure.AppliesTo.Contractors, "Póliza vigente con la empresa como beneficiaria."),
        new("ReciboLiquidacionFinal", "Recibo de liquidación final firmado", DocumentCategories.Leaving, false, null, true, Infrastructure.AppliesTo.Employees, "Firmado por el colaborador."),
        new("CertificadoArt80", "Certificado de trabajo (art. 80 LCT)", DocumentCategories.Leaving, false, null, true, Infrastructure.AppliesTo.Employees, "Certificado de trabajo y constancia de aportes."),
        new("CertificadoAfip57", "Certificación de servicios y remuneraciones (PS 6.2)", DocumentCategories.Leaving, false, null, true, Infrastructure.AppliesTo.Employees, "Formulario de ARCA/ANSES."),
        new("TelegramaRenunciaDespido", "Telegrama de renuncia o carta documento", DocumentCategories.Leaving, false, null, false, Infrastructure.AppliesTo.All, "Constancia de la desvinculación."),
        new("Otro", "Otro documento", DocumentCategories.Hiring, false, null, false, Infrastructure.AppliesTo.All, "Lo que no entra en otro tipo."),
        new("CapacitacionHys", "Capacitación en higiene y seguridad", DocumentCategories.Training, true, 12, false, Infrastructure.AppliesTo.All, "La anual. Certificado o planilla de asistencia firmada."),
        new("ManejoDefensivo", "Manejo defensivo", DocumentCategories.Training, true, 12, false, Infrastructure.AppliesTo.All, "Algunas plantas lo piden para entrar con vehículo: ajustá la vigencia al certificado.")
    ];

    public static string StateName(DossierState state) => state switch
    {
        DossierState.Missing => "Falta",
        DossierState.Expired => "Vencido",
        DossierState.DueSoon => "PorVencer",
        DossierState.NoDate => "SinFecha",
        DossierState.NoFile => "SinArchivo",
        _ => "Vigente"
    };

    /// <summary>Crea los tipos que falten (por código) sin tocar los que la empresa ya editó.</summary>
    public static async Task<List<HrDocumentType>> CatalogAsync(HumanResourcesDbContext db, Guid tenantId, CancellationToken ct)
    {
        var types = await db.DocumentTypes.Where(t => t.TenantId == tenantId).ToListAsync(ct);
        var existing = types.Select(t => t.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = Defaults.Select((s, i) => (s, i)).Where(x => !existing.Contains(x.s.Code)).ToList();
        if (missing.Count > 0)
        {
            foreach (var (s, i) in missing)
            {
                var type = new HrDocumentType
                {
                    Id = Guid.NewGuid(), TenantId = tenantId, Code = s.Code, Name = s.Name, Description = s.Description, Category = s.Category,
                    Expires = s.Expires, ValidityMonths = s.ValidityMonths, RequiredForAll = s.RequiredForAll, AppliesTo = s.AppliesTo, SortOrder = (i + 1) * 10,
                    MonthlyDueDay = s.MonthlyDueDay, WarnDays = s.WarnDays, MonthlyArrears = s.Arrears, FileLabel = s.FileLabel, SecondFileLabel = s.SecondFileLabel,
                    // Desde que se empieza a usar: los meses anteriores se pueden cargar, pero no figuran como faltantes.
                    MonthlyFrom = !s.FromNow ? null : existing.Count > 0 ? new DateOnly(2026, 12, 1) : MonthOf(DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3)))
                };
                db.DocumentTypes.Add(type);
                types.Add(type);
            }
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Otro pedido los creó al mismo tiempo (índice único por código): se leen de nuevo.
                db.ChangeTracker.Clear();
                types = await db.DocumentTypes.Where(t => t.TenantId == tenantId).ToListAsync(ct);
            }
        }
        return types.OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToList();
    }

    private static DateOnly MonthOf(DateOnly d) => new(d.Year, d.Month, 1);

    /// <summary>Hasta cuándo se puede presentar un mes.</summary>
    public static DateOnly DueOf(HrDocumentType type, DateOnly month) => month.AddMonths(type.MonthlyArrears ? 1 : 0).AddDays(type.MonthlyDueDay!.Value - 1);

    /// <summary>El mes que hay que presentar en ese vencimiento.</summary>
    public static DateOnly MonthDue(HrDocumentType type, DateOnly due) => MonthOf(due).AddMonths(type.MonthlyArrears ? -1 : 0);

    /// <summary>El primer mes que se le pide a la persona, si está definido: el del tipo o el de su ingreso, el que sea posterior.</summary>
    private static DateOnly? FirstMonth(HrDocumentType type, Employee e, DateOnly today)
    {
        var hired = MonthOf(DateOnly.FromDateTime(e.HireDate));
        if (type.MonthlyFrom is { } from) return from > hired ? from : hired;
        // Al que entra este mes, a mes vencido, todavía no se le debe nada.
        return type.MonthlyArrears && hired >= MonthOf(today) ? hired : null;
    }

    /// <summary>Mes que cubre un documento mensual: el elegido o, si no, el de la emisión (el anterior, si es a mes vencido).</summary>
    private static DateOnly? PeriodOf(EmployeeDocument doc, HrDocumentType? type) =>
        doc.Period is { } p ? MonthOf(p) : doc.IssueDate is { } issue ? MonthOf(DateOnly.FromDateTime(issue)).AddMonths(type is { MonthlyArrears: true } ? -1 : 0) : null;

    /// <summary>Completa el mes de un documento mensual (y lo quita de los que no lo son); devuelve el motivo si falta.</summary>
    public static string? ResolvePeriod(EmployeeDocument body, HrDocumentType? type)
    {
        body.Period = type?.MonthlyDueDay is null ? null : PeriodOf(body, type);
        return type?.MonthlyDueDay is not null && body.Period is null ? "Elegí de qué mes es el comprobante." : null;
    }

    /// <summary>
    /// Vencimiento real: la fecha cargada o, si el tipo vence y no la tiene, la emisión más la vigencia. El de un mensual cubre
    /// hasta el día límite del mes siguiente, que es cuando pasa a faltar el próximo.
    /// </summary>
    public static DateOnly? EffectiveExpiry(EmployeeDocument doc, HrDocumentType? type)
    {
        if (type?.MonthlyDueDay is not null && PeriodOf(doc, type) is { } period) return DueOf(type, period.AddMonths(1));
        if (doc.ExpiryDate is { } exp) return DateOnly.FromDateTime(exp);
        if (type is { Expires: true, ValidityMonths: { } months } && doc.IssueDate is { } issue)
            return DateOnly.FromDateTime(issue).AddMonths(months).AddDays(-1);
        return null;
    }

    public static bool HasFile(EmployeeDocument doc) => !string.IsNullOrEmpty(doc.FileStorageKey) || !string.IsNullOrEmpty(doc.FileUrl);

    public static bool IsPresent(EmployeeDocument doc, HrDocumentType? type) =>
        type is { RequiresFile: false } || (HasFile(doc) && (type?.SecondFileLabel is null || doc.SecondFileStorageKey is not null));

    /// <summary>De los que llevan dos archivos, cuál falta (o los dos).</summary>
    public static string? MissingFile(EmployeeDocument doc, HrDocumentType? type) =>
        type?.SecondFileLabel is not { } second || IsPresent(doc, type) ? null
            : string.Join(" y ", new[] { HasFile(doc) ? null : type.FileLabel ?? "Archivo", doc.SecondFileStorageKey is null ? second : null }.Where(x => x is not null)).ToLowerInvariant();

    public static DossierState StateOf(EmployeeDocument doc, HrDocumentType? type, DateOnly today)
    {
        var present = IsPresent(doc, type);
        var expiry = EffectiveExpiry(doc, type);
        if (expiry is null && !present) return DossierState.Missing;
        if (expiry is null) return type?.Expires == true ? DossierState.NoDate : DossierState.Valid;
        if (expiry.Value < today) return DossierState.Expired;
        return expiry.Value.DayNumber - today.DayNumber <= (doc.WarnDays ?? type?.WarnDays ?? 30) ? DossierState.DueSoon
            : present ? DossierState.Valid : DossierState.NoFile;
    }

    // Uno sin fecha no tapa a uno vencido; entre los que siguen vigentes manda el vencimiento más lejano (igual que en Flota).
    private static int Rank(DossierState s) => s switch
    {
        DossierState.Missing => 0, DossierState.NoDate => 1, DossierState.Expired => 2, _ => 3
    };

    /// <summary>El documento que rige entre los de un mismo tipo; los demás son historial.</summary>
    public static (EmployeeDocument? Doc, DossierState State, DateOnly? Expiry) Current(IEnumerable<EmployeeDocument> sameType, HrDocumentType? type, DateOnly today) =>
        sameType.Select(d => (Doc: (EmployeeDocument?)d, State: StateOf(d, type, today), Expiry: EffectiveExpiry(d, type)))
            .OrderByDescending(x => Rank(x.State)).ThenByDescending(x => x.Expiry ?? DateOnly.MaxValue).ThenByDescending(x => x.Doc!.UploadedAtUtc)
            .FirstOrDefault();

    public static string? ValidateDocument(EmployeeDocument body)
    {
        if (body.IssueDate is { } issue && body.ExpiryDate is { } expiry && issue.Date > expiry.Date) return "La emisión no puede ser posterior al vencimiento.";
        if (body.WarnDays is < 0 or > 365) return "Los días de aviso van de 0 a 365.";
        if (body.Detail?.Trim().Length > 40 || body.Number?.Trim().Length > 60 || body.Issuer?.Trim().Length > 120) return "Categoría, número o emisor demasiado largos.";
        return null;
    }

    public static void CopyDetails(EmployeeDocument from, EmployeeDocument to)
    {
        static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        to.Detail = to.DocumentType == DrivingLicense ? Clean(from.Detail)?.ToUpperInvariant() : Clean(from.Detail);
        (to.Number, to.Issuer, to.WarnDays) = (Clean(from.Number), Clean(from.Issuer), from.WarnDays);
    }

    private sealed record RoleRow(Guid EmployeeId, bool IsDriver, bool IsCargoDriver, bool IsForkliftOperator);

    /// <summary>Documentos que pide el rol de cada persona (chofer, chofer de cargas, autoelevadorista). Los roles están en la tabla de Flota.</summary>
    private static async Task<ILookup<Guid, string>> RoleCodesAsync(HumanResourcesDbContext db, Guid tenantId, CancellationToken ct)
    {
        if (!await db.Database.SqlQuery<bool>($"""SELECT to_regclass('fleet."Members"') IS NOT NULL AS "Value" """).SingleAsync(ct))
            return Array.Empty<(Guid, string)>().ToLookup(x => x.Item1, x => x.Item2);
        var rows = await db.Database.SqlQuery<RoleRow>($"""
            SELECT "EmployeeId", "IsDriver", "IsCargoDriver", "IsForkliftOperator" FROM fleet."Members" WHERE "TenantId" = {tenantId}
            """).ToListAsync(ct);
        return rows.SelectMany(r => new[]
        {
            (r.EmployeeId, Code: r.IsDriver || r.IsCargoDriver ? DrivingLicense : null),
            (r.EmployeeId, Code: r.IsForkliftOperator ? ForkliftCard : null)
        }).Where(x => x.Code is not null).ToLookup(x => x.EmployeeId, x => x.Code!);
    }

    /// <summary>Todo lo que hace falta para calcular legajos de varias personas con una sola lectura.</summary>
    public sealed class Snapshot
    {
        public required Dictionary<string, HrDocumentType> Types { get; init; }
        public required ILookup<Guid, string> PositionRequirements { get; init; }
        public required ILookup<Guid, RequirementOverride> Overrides { get; init; }
        public required ILookup<Guid, EmployeeDocument> Documents { get; init; }
        public required Dictionary<Guid, string> PositionTitles { get; init; }
        public required ILookup<Guid, string> RoleCodes { get; init; }
    }

    public static async Task<Snapshot> LoadAsync(HumanResourcesDbContext db, Guid tenantId, IReadOnlyCollection<Guid> employeeIds, CancellationToken ct)
    {
        var types = await CatalogAsync(db, tenantId, ct);
        var reqs = await db.PositionRequirements.AsNoTracking().Where(r => r.TenantId == tenantId).ToListAsync(ct);
        var overrides = await db.RequirementOverrides.AsNoTracking().Where(o => o.TenantId == tenantId && employeeIds.Contains(o.EmployeeId)).ToListAsync(ct);
        var docs = await db.EmployeeDocuments.AsNoTracking().Where(d => d.TenantId == tenantId && employeeIds.Contains(d.EmployeeId)).ToListAsync(ct);
        var positions = await db.Positions.AsNoTracking().Where(p => p.TenantId == tenantId).Select(p => new { p.Id, p.Title }).ToListAsync(ct);
        return new Snapshot
        {
            Types = types.GroupBy(t => t.Code, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase),
            PositionRequirements = reqs.ToLookup(r => r.PositionId, r => r.DocumentTypeCode),
            Overrides = overrides.ToLookup(o => o.EmployeeId),
            Documents = docs.ToLookup(d => d.EmployeeId),
            PositionTitles = positions.ToDictionary(p => p.Id, p => p.Title),
            RoleCodes = await RoleCodesAsync(db, tenantId, ct)
        };
    }

    /// <summary>Qué aporte mensual paga por su cuenta, si paga alguno.</summary>
    public static string? PaymentOf(Employee e) =>
        e.AlsoSelfEmployed ? SelfEmployedPayment : Engagements.Normalize(e.EngagementType) == Engagements.Contractor ? MonotributoPayment : null;

    /// <summary>Qué se le pide a la persona y de dónde sale cada pedido.</summary>
    public static List<(string Code, string Source)> RequiredCodes(Employee e, Snapshot s)
    {
        var engagement = Engagements.Normalize(e.EngagementType);
        var leaving = e.Status == EmployeeStatus.Terminated;
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Add(string code, string source)
        {
            if (!s.Types.TryGetValue(code, out var t) || !t.IsActive || !Infrastructure.AppliesTo.Matches(t.AppliesTo, engagement)) return;
            // Al que se fue se le piden los de egreso; al que está, todos los demás.
            if (leaving != (t.Category == DocumentCategories.Leaving)) return;
            result.TryAdd(t.Code, source);
        }
        foreach (var t in s.Types.Values.Where(t => t.RequiredForAll)) Add(t.Code, "Todos");
        if (e.PositionId is { } positionId)
            foreach (var code in s.PositionRequirements[positionId]) Add(code, "Puesto");
        if (PaymentOf(e) is { } payment) Add(payment, "Vinculación");
        foreach (var o in s.Overrides[e.Id].Where(o => o.Mode == OverrideModes.Add))
        {
            // Lo agregado a mano se pide aunque el tipo sea de otra vinculación o categoría.
            if (s.Types.TryGetValue(o.DocumentTypeCode, out var t) && t.IsActive) result.TryAdd(t.Code, "Agregado");
        }
        foreach (var o in s.Overrides[e.Id].Where(o => o.Mode == OverrideModes.Exempt)) result.Remove(o.DocumentTypeCode);
        // Lo que pide el rol no se exime: sin eso Flota no deja asignar a la persona. Se saca quitándole el rol.
        if (!leaving)
            foreach (var code in s.RoleCodes[e.Id].Where(s.Types.ContainsKey)) result[s.Types[code].Code] = "Rol";
        return result.Select(kv => (kv.Key, kv.Value)).ToList();
    }

    public static DossierView Build(Employee e, Snapshot s, DateOnly today)
    {
        var docs = s.Documents[e.Id].ToList();
        HrDocumentType? TypeOf(string code) => s.Types.TryGetValue(code, out var t) ? t : null;
        var requirements = new List<DossierRequirementView>();
        foreach (var (code, source) in RequiredCodes(e, s))
        {
            var type = s.Types[code];
            // El mejor documento de ese tipo: el vigente con el vencimiento más lejano; los anteriores quedan como historial.
            var best = Current(docs.Where(d => string.Equals(d.DocumentType, code, StringComparison.OrdinalIgnoreCase)), type, today);
            var (state, expiry) = (best.Doc is null ? DossierState.Missing : best.State, best.Expiry);
            DateOnly? period = null;
            if (type.MonthlyDueDay is not null)
            {
                var first = FirstMonth(type, e, today);
                if (first > MonthOf(today)) continue; // Todavía no empezó a pedirse.
                // Nada cargado, o solo meses anteriores al primero que se pide: cuenta el plazo de ese primero.
                if (first is { } f && DueOf(type, f) is var due && (expiry is null || expiry < due))
                {
                    expiry = due;
                    state = due < today ? DossierState.Expired : due.DayNumber - today.DayNumber <= type.WarnDays ? DossierState.DueSoon : DossierState.Valid;
                }
                period = state == DossierState.NoFile ? PeriodOf(best.Doc!, type) : expiry is { } d ? MonthDue(type, d) : MonthOf(today).AddMonths(type.MonthlyArrears ? -1 : 0);
            }
            requirements.Add(new(code, type.Name, type.Category, source, StateName(state), best.Doc?.Id,
                expiry?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                expiry is { } x ? x.DayNumber - today.DayNumber : null, period, state == DossierState.NoFile ? MissingFile(best.Doc!, type) : null));
        }
        var order = s.Types.Values.Select((t, i) => (t.Code, i)).ToDictionary(x => x.Code, x => x.i, StringComparer.OrdinalIgnoreCase);
        requirements = requirements.OrderBy(r => order.GetValueOrDefault(r.Code, int.MaxValue)).ToList();
        var missing = requirements.Count(r => r.State is "Falta" or "SinArchivo");
        var expired = requirements.Count(r => r.State == "Vencido");
        var dueSoon = requirements.Count(r => r.State == "PorVencer");
        var ok = requirements.Count - missing - expired;
        var completion = requirements.Count == 0 ? 100 : (int)Math.Floor(100m * ok / requirements.Count);

        var documents = docs.Select(d =>
            {
                var type = TypeOf(d.DocumentType);
                // El comprobante de un mes no vence: lo que vence es el plazo para presentar el siguiente (ver Requirements).
                var monthly = type?.MonthlyDueDay is not null;
                var expiry = monthly ? null : EffectiveExpiry(d, type);
                var state = monthly ? IsPresent(d, type) ? DossierState.Valid : DossierState.NoFile : StateOf(d, type, today);
                return new DossierDocumentView(d.Id, d.DocumentType, type?.Name ?? d.DocumentType, type?.Category ?? DocumentCategories.Normalize(d.Category),
                    d.FileName, HasFile(d), d.IssueDate, d.ExpiryDate,
                    expiry?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StateName(state),
                    expiry is { } x ? x.DayNumber - today.DayNumber : null, d.Notes, d.UploadedAtUtc, d.Detail, d.Number, d.Issuer, d.WarnDays, monthly ? PeriodOf(d, type) : null,
                    d.SecondFileName, d.ExtraFileName, MissingFile(d, type));
            })
            .OrderBy(d => order.GetValueOrDefault(d.DocumentType, int.MaxValue)).ThenByDescending(d => d.UploadedAtUtc).ToList();
        var overrides = s.Overrides[e.Id].Select(o => new DossierOverrideView(o.Id, o.DocumentTypeCode, TypeOf(o.DocumentTypeCode)?.Name ?? o.DocumentTypeCode, o.Mode, o.Reason)).ToList();
        string? positionTitle = e.PositionId is { } p && s.PositionTitles.TryGetValue(p, out var title) ? title : null;
        return new DossierView(e.Id, Engagements.Normalize(e.EngagementType), e.AlsoSelfEmployed, e.PositionId, positionTitle,
            completion, requirements.Count, missing, expired, dueSoon, requirements, overrides, documents);
    }

    /// <summary>Los que nadie le pide pero están cargados con vencimiento (un apto, otra credencial), salvo si se lo eximió.</summary>
    public static List<(string Code, string Name, DossierState State, DateOnly? Expiry)> NotAsked(DossierView dossier, Snapshot s, DateOnly today)
    {
        var asked = dossier.Requirements.Select(r => r.Code).Concat(dossier.Overrides.Where(o => o.Mode == OverrideModes.Exempt).Select(o => o.Code)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return s.Documents[dossier.EmployeeId].Where(d => d.ExpiryDate is not null && !asked.Contains(d.DocumentType) && s.Types.TryGetValue(d.DocumentType, out var t) && t.IsActive && t.Category != DocumentCategories.Leaving)
            .GroupBy(d => (d.DocumentType, Detail: d.DocumentType == "Otro" ? d.Detail ?? d.Notes : null))
            .Select(g => (Type: s.Types[g.Key.DocumentType], g.Key.Detail, Current: Current(g, s.Types[g.Key.DocumentType], today)))
            .Select(x => (x.Type.Code, x.Detail is null ? x.Type.Name : $"{x.Type.Name} ({x.Detail})", x.Current.State, x.Current.Expiry)).ToList();
    }

    /// <summary>Todo lo que hay que atender de los legajos: lo vencido, lo que falta y lo que está por vencer, en ese orden.</summary>
    public static List<DossierDueView> Due(IEnumerable<Employee> employees, Snapshot s, DateOnly today)
    {
        var rows = new List<DossierDueView>();
        foreach (var e in employees)
        {
            var name = $"{e.LastName}, {e.FirstName}".Trim(' ', ',');
            var dossier = Build(e, s, today);
            rows.AddRange(dossier.Requirements.Select(r => new DossierDueView(e.Id, name, r.Code, r.Name,
                s.Types[r.Code].Expires || s.Types[r.Code].MonthlyDueDay is not null || r.Source == "Rol", s.Types[r.Code].MonthlyDueDay is not null, r.State, r.ExpiryDate, r.DaysRemaining)));
            rows.AddRange(NotAsked(dossier, s, today).Select(x => new DossierDueView(e.Id, name, x.Code, x.Name, true, false, StateName(x.State),
                x.Expiry?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), x.Expiry is { } d ? d.DayNumber - today.DayNumber : null)));
        }
        static int Order(string state) => state switch { "Vencido" => 0, "Falta" => 1, "SinFecha" => 2, "PorVencer" => 3, _ => 4 };
        return rows.Where(r => r.State != "Vigente")
            .OrderBy(r => Order(r.State)).ThenBy(r => r.ExpiryDate, StringComparer.Ordinal).ThenBy(r => r.EmployeeName, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Name).ToList();
    }

    /// <summary>Los últimos meses de cada persona a la que se le pide un documento mensual (contratados y socios autónomos).</summary>
    public static List<MonthlyControlRow> MonthlyControl(IEnumerable<Employee> employees, Snapshot s, DateOnly today, int months, bool receipts)
    {
        var current = MonthOf(today);
        var range = Enumerable.Range(0, months).Select(i => current.AddMonths(i - months + 1)).ToList();
        var rows = new List<MonthlyControlRow>();
        foreach (var e in employees)
        {
            var requirements = Build(e, s, today).Requirements;
            var hired = MonthOf(DateOnly.FromDateTime(e.HireDate));
            foreach (var r in requirements)
            {
                var type = s.Types[r.Code];
                if (type.MonthlyDueDay is null || (r.Code == SalaryReceipt) != receipts) continue;
                var first = type.MonthlyFrom is { } from && from > hired ? from : hired;
                var byMonth = s.Documents[e.Id].Where(d => string.Equals(d.DocumentType, r.Code, StringComparison.OrdinalIgnoreCase)).ToLookup(d => PeriodOf(d, type));
                var cells = range.Select(month =>
                {
                    var doc = byMonth[month].OrderByDescending(d => IsPresent(d, type)).ThenByDescending(d => d.UploadedAtUtc).FirstOrDefault();
                    var state = doc is not null ? IsPresent(doc, type) ? "Presentado" : "SinArchivo"
                        : month < first ? "NoCorresponde"
                        : today <= DueOf(type, month) ? "Pendiente" : "Falta";
                    return new MonthlyCell(month, state, doc?.Id, doc is not null && HasFile(doc), doc is null ? null : MissingFile(doc, type));
                }).ToList();
                rows.Add(new(e.Id, $"{e.LastName}, {e.FirstName}".Trim(' ', ','), Engagements.Normalize(e.EngagementType), r.Code, type.Name, cells,
                    requirements.FirstOrDefault(x => x.Code == AccidentInsurance)));
            }
        }
        return rows.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.TypeName).ToList();
    }

    /// <summary>Emisión y vencimiento son días: se guardan a las 0 h UTC ("2026-10-20" llega sin zona).</summary>
    public static DateTime? DateOnlyUtc(DateTime? value) => value is { } d ? DateTime.SpecifyKind(d.Date, DateTimeKind.Utc) : null;

    public static DateOnly Today(TimeProvider clock) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), ArgentinaZone).DateTime);

    private static readonly TimeZoneInfo ArgentinaZone = FindZone();
    private static TimeZoneInfo FindZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.CreateCustomTimeZone("ART", TimeSpan.FromHours(-3), "ART", "ART"); }
    }

    private static string CodeFrom(string name)
    {
        var normalized = name.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        var upper = true;
        foreach (var c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) { sb.Append(upper ? char.ToUpperInvariant(c) : c); upper = false; }
            else upper = true;
        }
        var code = sb.ToString();
        return code.Length > 60 ? code[..60] : code.Length == 0 ? "Documento" : code;
    }

    /// <summary>Motivo por el que un archivo no se acepta, o null.</summary>
    public static string? InvalidFile(IFormFile? file) =>
        file is null || file.Length == 0 ? "Elegí un archivo."
        : file.Length > 20 * 1024 * 1024 ? "El archivo supera los 20 MB."
        : !AllowedFileTypes.Contains(file.ContentType?.ToLowerInvariant() ?? "") ? "Solo PDF, imágenes (JPG, PNG) o Word."
        : null;

    private static readonly string[] AllowedFileTypes =
        ["application/pdf", "image/jpeg", "image/png", "image/webp", "application/msword", "application/vnd.openxmlformats-officedocument.wordprocessingml.document"];

    public static void MapHrDossier(this RouteGroupBuilder group)
    {
        // Catálogo de tipos de documento.
        group.MapGet("/document-types", async (HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
            Results.Ok(await CatalogAsync(db, tenant.TenantId.Value, ct)));

        group.MapPost("/document-types", async (SaveDocumentTypeRequest req, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            if (string.IsNullOrWhiteSpace(req.Name)) return Results.BadRequest(new { message = "Poné el nombre del documento." });
            var types = await CatalogAsync(db, tenantId, ct);
            var baseCode = CodeFrom(req.Name);
            var code = baseCode;
            for (var n = 2; types.Any(t => string.Equals(t.Code, code, StringComparison.OrdinalIgnoreCase)); n++) code = $"{baseCode}{n}";
            var type = new HrDocumentType { Id = Guid.NewGuid(), TenantId = tenantId, Code = code, SortOrder = (types.Count == 0 ? 0 : types.Max(t => t.SortOrder)) + 10 };
            if (Apply(type, req) is { } invalid) return Results.BadRequest(new { message = invalid });
            db.DocumentTypes.Add(type);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/hr/document-types/{type.Id}", type);
        });

        group.MapPut("/document-types/{id:guid}", async (Guid id, SaveDocumentTypeRequest req, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var type = await db.DocumentTypes.FirstOrDefaultAsync(t => t.Id == id && t.TenantId == tenant.TenantId.Value, ct);
            if (type is null) return Results.NotFound(new { message = "Ese tipo de documento no existe." });
            if (Apply(type, req) is { } invalid) return Results.BadRequest(new { message = invalid });
            await db.SaveChangesAsync(ct);
            return Results.Ok(type);
        });

        // Requisitos del puesto.
        group.MapGet("/positions/{id:guid}/requirements", async (Guid id, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var codes = await db.PositionRequirements.AsNoTracking().Where(r => r.TenantId == tenantId && r.PositionId == id)
                .Select(r => r.DocumentTypeCode).ToListAsync(ct);
            return Results.Ok(codes);
        });

        group.MapPut("/positions/{id:guid}/requirements", async (Guid id, SavePositionRequirementsRequest req, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            if (!await db.Positions.AnyAsync(p => p.Id == id && p.TenantId == tenantId, ct)) return Results.NotFound(new { message = "Ese puesto no existe." });
            var types = await CatalogAsync(db, tenantId, ct);
            var known = types.ToDictionary(t => t.Code, StringComparer.OrdinalIgnoreCase);
            var wanted = (req.Codes ?? []).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (wanted.FirstOrDefault(c => !known.ContainsKey(c)) is { } unknown) return Results.BadRequest(new { message = $"No existe el tipo de documento \"{unknown}\"." });
            await db.PositionRequirements.Where(r => r.TenantId == tenantId && r.PositionId == id).ExecuteDeleteAsync(ct);
            db.PositionRequirements.AddRange(wanted.Select(c => new PositionRequirement { Id = Guid.NewGuid(), TenantId = tenantId, PositionId = id, DocumentTypeCode = known[c].Code }));
            await db.SaveChangesAsync(ct);
            return Results.Ok(wanted.Select(c => known[c].Code));
        });

        // Legajo de una persona y resumen de todos.
        group.MapGet("/employees/{id:guid}/dossier", async (Guid id, HumanResourcesDbContext db, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (e is null) return Results.NotFound(new { message = "Colaborador no encontrado." });
            var s = await LoadAsync(db, tenantId, [id], ct);
            return Results.Ok(Build(e, s, Today(clock)));
        });

        group.MapGet("/dossier-summary", async (HumanResourcesDbContext db, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var employees = await db.Employees.AsNoTracking().Where(x => x.TenantId == tenantId && x.Status != EmployeeStatus.Terminated).ToListAsync(ct);
            var s = await LoadAsync(db, tenantId, employees.Select(x => x.Id).ToList(), ct);
            var today = Today(clock);
            return Results.Ok(employees.Select(e => Build(e, s, today))
                .Select(d => new DossierSummaryView(d.EmployeeId, d.Completion, d.Required, d.Missing, d.Expired, d.DueSoon)));
        });

        // Contratados y autónomos: qué meses presentaron. Con receipts, los recibos de sueldo de los demás.
        group.MapGet("/monthly-control", async (int? months, bool? receipts, HumanResourcesDbContext db, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var employees = await db.Employees.AsNoTracking().Where(x => x.TenantId == tenantId && x.Status != EmployeeStatus.Terminated).ToListAsync(ct);
            var s = await LoadAsync(db, tenantId, employees.Select(x => x.Id).ToList(), ct);
            return Results.Ok(MonthlyControl(employees, s, Today(clock), Math.Clamp(months ?? 6, 1, 24), receipts == true));
        });

        // Agregar o eximir un requisito para una persona.
        group.MapPost("/employees/{id:guid}/requirement-overrides", async (Guid id, SaveOverrideRequest req, HumanResourcesDbContext db, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            if (!await db.Employees.AnyAsync(x => x.Id == id && x.TenantId == tenantId, ct)) return Results.NotFound(new { message = "Colaborador no encontrado." });
            var types = await CatalogAsync(db, tenantId, ct);
            var type = types.FirstOrDefault(t => string.Equals(t.Code, req.Code?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (type is null) return Results.BadRequest(new { message = "Elegí un tipo de documento." });
            var mode = string.Equals(req.Mode, OverrideModes.Exempt, StringComparison.OrdinalIgnoreCase) ? OverrideModes.Exempt : OverrideModes.Add;
            if (mode == OverrideModes.Exempt && (await RoleCodesAsync(db, tenantId, ct))[id].Contains(type.Code))
                return Results.BadRequest(new { message = $"{type.Name}: lo pide su rol. Si no le corresponde, sacale el rol en RRHH → Choferes, técnicos y licencias." });
            var reason = string.IsNullOrWhiteSpace(req.Reason) ? null : req.Reason.Trim();
            if (mode == OverrideModes.Exempt && reason is null) return Results.BadRequest(new { message = "Para eximir un requisito, escribí el motivo." });
            if (reason is { Length: > 300 }) reason = reason[..300];
            // Una sola marca por tipo: la nueva reemplaza a la anterior.
            await db.RequirementOverrides.Where(o => o.TenantId == tenantId && o.EmployeeId == id && o.DocumentTypeCode == type.Code).ExecuteDeleteAsync(ct);
            var o = new RequirementOverride { Id = Guid.NewGuid(), TenantId = tenantId, EmployeeId = id, DocumentTypeCode = type.Code, Mode = mode, Reason = reason, CreatedAtUtc = clock.GetUtcNow().UtcDateTime };
            db.RequirementOverrides.Add(o);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new DossierOverrideView(o.Id, o.DocumentTypeCode, type.Name, o.Mode, o.Reason));
        });

        group.MapDelete("/requirement-overrides/{id:guid}", async (Guid id, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var deleted = await db.RequirementOverrides.Where(o => o.Id == id && o.TenantId == tenant.TenantId.Value).ExecuteDeleteAsync(ct);
            return deleted == 0 ? Results.NotFound() : Results.NoContent();
        });

        // Archivos del legajo: al almacenamiento de archivos, no a la base. slot: vacío, "second" o "extra".
        group.MapPost("/documents/{id:guid}/file", async (Guid id, string? slot, IFormFile? file, HumanResourcesDbContext db, ITenantContext tenant, IFileStorage storage, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var doc = await db.EmployeeDocuments.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (doc is null) return Results.NotFound(new { message = "Documento no encontrado." });
            if (InvalidFile(file) is { } invalid) return Results.BadRequest(new { message = invalid });
            if (slot is not (null or "" or "second" or "extra")) return Results.BadRequest(new { message = "Ese lugar para el archivo no existe." });
            var type = file!.ContentType.ToLowerInvariant();
            await using var stream = file.OpenReadStream();
            var stored = await storage.SaveAsync("hr", tenantId, file.FileName, type, stream, ct);
            var name = System.IO.Path.GetFileName(file.FileName);
            if (slot == "second") (doc.SecondFileStorageKey, doc.SecondFileContentType, doc.SecondFileName) = (stored.StorageKey, type, name);
            else if (slot == "extra") (doc.ExtraFileStorageKey, doc.ExtraFileContentType, doc.ExtraFileName) = (stored.StorageKey, type, name);
            else (doc.FileStorageKey, doc.FileContentType, doc.FileName, doc.FileUrl) = (stored.StorageKey, type, name, null);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { fileName = name });
        }).DisableAntiforgery();

        group.MapGet("/documents/{id:guid}/file", async (Guid id, string? slot, HttpContext http, HumanResourcesDbContext db, ITenantContext tenant, IFileStorage storage, CancellationToken ct) =>
        {
            var doc = await db.EmployeeDocuments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (doc is null) return Results.NotFound(new { message = "Documento no encontrado." });
            if (doc.DocumentType == SalaryReceipt && !CompanyDocuments.SeesSalaries(http))
                return Results.Json(new { message = "Este archivo muestra el sueldo: lo abre quien tiene permiso para verlo." }, statusCode: 403);
            var (storageKey, contentTypeOfFile, fileName) = slot switch
            {
                "second" => (doc.SecondFileStorageKey, doc.SecondFileContentType, doc.SecondFileName),
                "extra" => (doc.ExtraFileStorageKey, doc.ExtraFileContentType, doc.ExtraFileName),
                _ => (doc.FileStorageKey, doc.FileContentType, doc.FileName)
            };
            if (storageKey is { } key)
            {
                var content = await storage.OpenReadAsync(key, ct);
                return content is null ? Results.NotFound(new { message = "No se encontró el archivo." })
                    : Results.File(content.Stream, contentTypeOfFile ?? content.ContentType, fileName);
            }
            if (slot is "second" or "extra") return Results.NotFound(new { message = "No tiene archivo cargado." });
            // Documentos cargados antes: el archivo está dentro de la fila.
            if (doc.FileUrl is { } url && url.StartsWith("data:", StringComparison.Ordinal) && url.IndexOf(',') is var comma and > 0)
            {
                var header = url[5..comma];
                var contentType = header.Split(';')[0];
                try
                {
                    var bytes = header.EndsWith(";base64", StringComparison.Ordinal) ? Convert.FromBase64String(url[(comma + 1)..]) : Encoding.UTF8.GetBytes(Uri.UnescapeDataString(url[(comma + 1)..]));
                    return Results.File(bytes, string.IsNullOrEmpty(contentType) ? "application/octet-stream" : contentType, doc.FileName);
                }
                catch (FormatException)
                {
                    return Results.NotFound(new { message = "El archivo guardado está dañado." });
                }
            }
            return Results.NotFound(new { message = "No tiene archivo cargado." });
        });

        group.MapDelete("/documents/{id:guid}/file", async (Guid id, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var doc = await db.EmployeeDocuments.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (doc is null) return Results.NotFound();
            // El archivo no se borra: el historial guarda dónde está.
            (doc.FileStorageKey, doc.FileContentType, doc.FileUrl, doc.FileName) = (null, null, null, "");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    private static string? Apply(HrDocumentType type, SaveDocumentTypeRequest req)
    {
        var name = req.Name?.Trim();
        if (string.IsNullOrEmpty(name)) return "Poné el nombre del documento.";
        if (req.ValidityMonths is < 1 or > 120) return "La vigencia va de 1 a 120 meses.";
        if (req.MonthlyDueDay is < 1 or > 28) return "El día límite de cada mes va del 1 al 28.";
        if (req.SecondFileLabel?.Trim().Length > 80) return "El nombre del segundo archivo va hasta 80 letras.";
        if (req.WarnDays is < 0 or > 365) return "El aviso va de 0 a 365 días antes.";
        type.Name = name.Length > 160 ? name[..160] : name;
        type.Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description.Trim();
        type.Category = DocumentCategories.Normalize(req.Category);
        type.MonthlyDueDay = req.MonthlyDueDay;
        type.Expires = req.Expires || req.MonthlyDueDay is not null;
        type.ValidityMonths = type.Expires && req.MonthlyDueDay is null ? req.ValidityMonths : null;
        type.MonthlyArrears = req.MonthlyDueDay is not null && req.MonthlyArrears;
        type.MonthlyFrom = req.MonthlyDueDay is not null && req.MonthlyFrom is { } from ? MonthOf(from) : null;
        type.SecondFileLabel = string.IsNullOrWhiteSpace(req.SecondFileLabel) ? null : req.SecondFileLabel.Trim();
        type.WarnDays = req.WarnDays ?? 30;
        type.RequiresFile = req.RequiresFile;
        type.RequiredForAll = req.RequiredForAll;
        type.AppliesTo = Infrastructure.AppliesTo.Normalize(req.AppliesTo);
        type.IsActive = req.IsActive ?? true;
        return null;
    }
}

/// <summary>Aviso: documentos del legajo vencidos o por vencer de quienes siguen trabajando.</summary>
public sealed class HrDocumentNotices(TimeProvider clock) : INoticeProvider
{
    public string Code => "hr.documents-expiring";
    public string Module => "hr";
    public int MinimumLevel => 1;
    public NoticeSensitivity Sensitivity => NoticeSensitivity.None;
    public string Label => "Vencimientos del legajo";
    public string Description => "Documentos del legajo vencidos o por vencer (licencias, carnets, aptos, exámenes, seguros…), las licencias que le faltan a un chofer o autoelevadorista, el pago del mes o el seguro que le falta a un contratado, y los recibos de sueldo firmados.";
    public bool DefaultOn => true;

    private static string MonthName(DateOnly d) => d.ToString("MMMM 'de' yyyy", CultureInfo.GetCultureInfo("es-AR"));

    public async Task<IReadOnlyList<NoticeItem>> GetAsync(NoticeContext context, CancellationToken cancellationToken)
    {
        await using var db = new HumanResourcesDbContext(new DbContextOptionsBuilder<HumanResourcesDbContext>().UseNpgsql(context.ConnectionString).Options);
        var employees = await db.Employees.AsNoTracking()
            .Where(e => e.TenantId == context.TenantId && e.Status != EmployeeStatus.Terminated).ToListAsync(cancellationToken);
        if (employees.Count == 0) return [];
        var s = await HrDossier.LoadAsync(db, context.TenantId, employees.Select(e => e.Id).ToList(), cancellationToken);
        var today = context.Today == default ? HrDossier.Today(clock) : context.Today;
        var items = new List<(NoticeItem Item, int Days)>();
        foreach (var e in employees)
        {
            var name = $"{e.LastName}, {e.FirstName}".Trim(' ', ',');
            var dossier = HrDossier.Build(e, s, today);
            var link = $"/rrhh/empleados/{e.Id}?tab=documents";
            foreach (var r in dossier.Requirements.Where(r => r.Source == "Rol" && r.State is "Falta" or "SinFecha"))
                items.Add((new NoticeItem($"{name} — {r.Name}", r.State == "Falta" ? "Sin cargar: lo pide su rol" : "Falta la fecha de vencimiento", link, NoticeSeverity.Critical), 0));
            // El que nunca se cargó no tiene fecha: sin esto, un contratado nuevo sin pago ni seguro no avisaría.
            foreach (var r in dossier.Requirements.Where(r => r.State == "Falta"))
            {
                if (r.Period is { } owed)
                {
                    var due = HrDossier.DueOf(s.Types[r.Code], owed);
                    items.Add((new NoticeItem($"{name} — {r.Name}", $"Falta el comprobante de {MonthName(owed)}", link,
                        today > due ? NoticeSeverity.Critical : NoticeSeverity.Warning), Math.Min(0, due.DayNumber - today.DayNumber)));
                }
                else if (r.Code == HrDossier.AccidentInsurance)
                    items.Add((new NoticeItem($"{name} — {r.Name}", "Sin cargar: el contratado no tiene ART", link, NoticeSeverity.Critical), 0));
            }
            // Llegó uno de los dos archivos del mes (el recibo o la acreditación): avisa cuando se acerca el plazo.
            foreach (var r in dossier.Requirements.Where(r => r.State == "SinArchivo" && r.MissingFile is not null && r.Period is not null))
            {
                var due = HrDossier.DueOf(s.Types[r.Code], r.Period!.Value);
                var left = due.DayNumber - today.DayNumber;
                if (left <= s.Types[r.Code].WarnDays)
                    items.Add((new NoticeItem($"{name} — {r.Name}", $"{MonthName(r.Period.Value)}: falta {r.MissingFile}", link, left < 0 ? NoticeSeverity.Critical : NoticeSeverity.Warning), left));
            }
            var extra = HrDossier.NotAsked(dossier, s, today).Select(x => (x.Name, State: HrDossier.StateName(x.State), x.Expiry, Period: (DateOnly?)null));
            var dated = dossier.Requirements.Select(r => (r.Name, r.State, Expiry: r.ExpiryDate is { } x ? DateOnly.ParseExact(x, "yyyy-MM-dd", CultureInfo.InvariantCulture) : (DateOnly?)null,
                r.Period));
            foreach (var r in dated.Concat(extra).Where(r => r.State is "Vencido" or "PorVencer" && r.Expiry is not null))
            {
                var days = r.Expiry!.Value.DayNumber - today.DayNumber;
                var date = r.Expiry.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                var detail = r.Period is { } month ? r.State == "Vencido" ? $"Falta el comprobante de {MonthName(month)}: era hasta el {date}" : $"Falta el comprobante de {MonthName(month)}: hasta el {date}"
                    : r.State == "Vencido" ? $"Venció el {date} (hace {-days} días)" : days == 0 ? "Vence hoy" : $"Vence el {date} (en {days} días)";
                items.Add((new NoticeItem($"{name} — {r.Name}", detail, link,
                    r.State == "Vencido" ? NoticeSeverity.Critical : NoticeSeverity.Warning), days));
            }
        }
        var ordered = items.OrderBy(x => x.Days).Select(x => x.Item).ToList();
        return ordered.Count <= 30 ? ordered : [.. ordered.Take(30), new NoticeItem($"Y {ordered.Count - 30} más", null, "/rrhh/empleados", NoticeSeverity.Info)];
    }
}
