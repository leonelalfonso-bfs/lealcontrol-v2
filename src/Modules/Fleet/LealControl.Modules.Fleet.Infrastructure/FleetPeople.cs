using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LealControl.BuildingBlocks.Tenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Fleet.Infrastructure;

/// <summary>Empleado de RRHH (solo lo que Flota necesita mostrar).</summary>
public sealed record FleetEmployee(Guid Id, string FileNumber, string FirstName, string LastName, string DocumentNumber, string JobTitle, int Status)
{
    public string FullName => $"{LastName}, {FirstName}".Trim(' ', ',');
    public bool IsActive => Status == 0;
}

public sealed record SaveFleetMemberRequest(Guid EmployeeId, bool IsDriver, bool IsCargoDriver, bool IsForkliftOperator, bool IsTechnician, string? Notes = null);

public sealed record FleetMemberView(
    Guid Id, Guid EmployeeId, string FullName, string FileNumber, string DocumentNumber, string JobTitle, bool EmployeeActive,
    bool IsDriver, bool IsCargoDriver, bool IsForkliftOperator, bool IsTechnician, string? Notes,
    int ExpiredCount, int DueSoonCount, int MissingCount, string? NextExpirationDate);

public sealed record PersonExpirationItem(
    Guid MemberId, Guid EmployeeId, string FullName, CredentialType Type, Guid? CredentialId, string? ExpirationDate, int? DaysRemaining,
    ExpirationState State);

/// <summary>Personas de la flota (choferes, autoelevadoristas, técnicos): roles, y sus licencias leídas del legajo.</summary>
public static class FleetPeople
{
    /// <summary>Empleados de RRHH leídos de su tabla (Flota no los duplica). Vacío si la empresa no tiene RRHH.</summary>
    public static async Task<Dictionary<Guid, FleetEmployee>> EmployeesAsync(FleetDbContext db, Guid tenantId, CancellationToken ct)
    {
        var exists = await db.Database.SqlQuery<bool>($"""SELECT to_regclass('hr."Employees"') IS NOT NULL AS "Value" """).SingleAsync(ct);
        if (!exists) return [];
        var rows = await db.Database.SqlQuery<FleetEmployee>($"""
            SELECT "Id", COALESCE("FileNumber", '') AS "FileNumber", COALESCE("FirstName", '') AS "FirstName",
                   COALESCE("LastName", '') AS "LastName", COALESCE("DocumentNumber", '') AS "DocumentNumber",
                   COALESCE("JobTitle", '') AS "JobTitle", "Status"
            FROM hr."Employees" WHERE "TenantId" = {tenantId}
            """).ToListAsync(ct);
        return rows.ToDictionary(e => e.Id);
    }

    // Códigos del catálogo de RRHH (HrDossier). "Otro" no entra: no habilita ni frena un trabajo.
    private static readonly Dictionary<string, CredentialType> HrCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["LicenciaConducir"] = CredentialType.DrivingLicense, ["Linti"] = CredentialType.Linti,
        ["CarnetAutoelevador"] = CredentialType.ForkliftOperator, ["AptoMedico"] = CredentialType.MedicalFitness
    };

    private sealed record CredentialRow(Guid Id, Guid EmployeeId, string DocumentType, DateOnly Expiration, int WarnDays);

    /// <summary>
    /// Credenciales leídas del legajo de RRHH: de cada tipo, la de vencimiento más lejano (la cargada o emisión + vigencia del
    /// tipo). Sin fecha de vencimiento no cuenta.
    /// </summary>
    public static async Task<List<PersonCredential>> CredentialsAsync(FleetDbContext db, Guid tenantId, CancellationToken ct)
    {
        var exists = await db.Database.SqlQuery<bool>($"""SELECT to_regclass('hr."DocumentTypes"') IS NOT NULL AS "Value" """).SingleAsync(ct);
        if (!exists) return [];
        var codes = HrCodes.Keys.ToArray();
        var rows = await db.Database.SqlQuery<CredentialRow>($"""
            SELECT DISTINCT ON (d."EmployeeId", d."DocumentType") d."Id", d."EmployeeId", d."DocumentType", x."Expiration",
                   COALESCE(d."WarnDays", t."WarnDays", 30) AS "WarnDays"
            FROM hr."EmployeeDocuments" d
            LEFT JOIN hr."DocumentTypes" t ON t."TenantId" = d."TenantId" AND t."Code" = d."DocumentType"
            CROSS JOIN LATERAL (SELECT COALESCE((d."ExpiryDate" AT TIME ZONE 'UTC')::date,
                CASE WHEN t."Expires" THEN ((d."IssueDate" AT TIME ZONE 'UTC')::date + make_interval(months => t."ValidityMonths"))::date - 1 END) AS "Expiration") x
            WHERE d."TenantId" = {tenantId} AND d."DocumentType" = ANY({codes}) AND x."Expiration" IS NOT NULL
            ORDER BY d."EmployeeId", d."DocumentType", x."Expiration" DESC, d."UploadedAtUtc" DESC
            """).ToListAsync(ct);
        return rows.Select(r => new PersonCredential(r.Id, r.EmployeeId, HrCodes[r.DocumentType], r.Expiration, r.WarnDays)).ToList();
    }

    /// <summary>Vencidas, por vencer y faltantes de cada persona (solo empleados activos).</summary>
    public static List<PersonExpirationItem> Expirations(IEnumerable<FleetMember> members, IEnumerable<PersonCredential> active,
        IReadOnlyDictionary<Guid, FleetEmployee> employees, DateOnly today)
    {
        var byEmployee = active.GroupBy(c => c.EmployeeId).ToDictionary(g => g.Key, g => g.ToList());
        var items = new List<PersonExpirationItem>();
        foreach (var m in members)
        {
            if (!employees.TryGetValue(m.EmployeeId, out var employee) || !employee.IsActive) continue;
            var creds = byEmployee.TryGetValue(m.EmployeeId, out var list) ? list : [];
            foreach (var c in creds)
            {
                var (state, days) = FleetRules.Evaluate(c.Expiration, c.AlertDaysBefore, today);
                if (state != ExpirationState.Ok)
                    items.Add(new PersonExpirationItem(m.Id, m.EmployeeId, employee.FullName, c.Type, c.Id, c.Expiration.ToString("yyyy-MM-dd"), days, state));
            }
            foreach (var required in FleetRules.RequiredCredentials(m).Where(t => creds.All(c => c.Type != t)))
                items.Add(new PersonExpirationItem(m.Id, m.EmployeeId, employee.FullName, required, null, null, null, ExpirationState.Missing));
        }
        return items
            .OrderBy(i => i.State switch { ExpirationState.Expired => 0, ExpirationState.Missing => 1, _ => 2 })
            .ThenBy(i => i.DaysRemaining ?? int.MinValue)
            .ThenBy(i => i.FullName)
            .ToList();
    }

    private static FleetMemberView ToView(FleetMember m, FleetEmployee? e, List<PersonExpirationItem> problems, IEnumerable<PersonCredential> creds, DateOnly today)
    {
        var mine = problems.Where(p => p.MemberId == m.Id).ToList();
        var next = creds.Where(c => c.EmployeeId == m.EmployeeId)
            .Select(c => c.Expiration).Where(d => d >= today).OrderBy(d => d)
            .Select(d => (DateOnly?)d).FirstOrDefault();
        return new FleetMemberView(m.Id, m.EmployeeId, e?.FullName ?? "(empleado no encontrado en RRHH)", e?.FileNumber ?? "",
            e?.DocumentNumber ?? "", e?.JobTitle ?? "", e?.IsActive ?? false, m.IsDriver, m.IsCargoDriver, m.IsForkliftOperator,
            m.IsTechnician, m.Notes, mine.Count(p => p.State == ExpirationState.Expired), mine.Count(p => p.State == ExpirationState.DueSoon),
            mine.Count(p => p.State == ExpirationState.Missing), next?.ToString("yyyy-MM-dd"));
    }

    private static IResult Problem(string message) => Results.BadRequest(new { detail = message });

    public static void MapFleetPeople(this RouteGroupBuilder group)
    {
        group.MapGet("/people", async (FleetDbContext db, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var members = await db.Members.AsNoTracking().Where(m => m.TenantId == tenantId).ToListAsync(ct);
            var creds = await CredentialsAsync(db, tenantId, ct);
            var employees = await EmployeesAsync(db, tenantId, ct);
            var today = FleetRules.TodayInArgentina(clock.GetUtcNow());
            var problems = Expirations(members, creds, employees, today);
            return Results.Ok(members
                .Select(m => ToView(m, employees.GetValueOrDefault(m.EmployeeId), problems, creds, today))
                .OrderBy(v => !v.EmployeeActive).ThenBy(v => v.FullName));
        });

        // Empleados activos de RRHH que todavía no están en la flota (para sumarlos).
        group.MapGet("/people/available", async (FleetDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var inFleet = await db.Members.AsNoTracking().Where(m => m.TenantId == tenantId).Select(m => m.EmployeeId).ToListAsync(ct);
            var employees = await EmployeesAsync(db, tenantId, ct);
            return Results.Ok(employees.Values.Where(e => e.IsActive && !inFleet.Contains(e.Id))
                .OrderBy(e => e.FullName).Select(e => new { e.Id, e.FullName, e.FileNumber, e.DocumentNumber, e.JobTitle }));
        });

        group.MapGet("/people/{id:guid}", async (Guid id, FleetDbContext db, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var m = await db.Members.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (m is null) return Results.NotFound(new { detail = "Persona no encontrada en la flota." });
            var creds = (await CredentialsAsync(db, tenantId, ct)).Where(c => c.EmployeeId == m.EmployeeId).ToList();
            var employees = await EmployeesAsync(db, tenantId, ct);
            var today = FleetRules.TodayInArgentina(clock.GetUtcNow());
            return Results.Ok(ToView(m, employees.GetValueOrDefault(m.EmployeeId), Expirations([m], creds, employees, today), creds, today));
        });

        group.MapPost("/people", async (SaveFleetMemberRequest req, FleetDbContext db, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            if (!(req.IsDriver || req.IsCargoDriver || req.IsForkliftOperator || req.IsTechnician))
                return Problem("Elegí al menos un rol: chofer, chofer de cargas, autoelevadorista o técnico.");
            var employees = await EmployeesAsync(db, tenantId, ct);
            if (!employees.TryGetValue(req.EmployeeId, out var employee)) return Problem("El empleado no existe en RRHH.");
            if (!employee.IsActive) return Problem("El empleado no está activo en RRHH.");
            if (await db.Members.AnyAsync(m => m.TenantId == tenantId && m.EmployeeId == req.EmployeeId, ct))
                return Problem($"{employee.FullName} ya está en la flota.");
            var member = new FleetMember
            {
                Id = Guid.NewGuid(), TenantId = tenantId, EmployeeId = req.EmployeeId, IsDriver = req.IsDriver || req.IsCargoDriver,
                IsCargoDriver = req.IsCargoDriver, IsForkliftOperator = req.IsForkliftOperator, IsTechnician = req.IsTechnician,
                Notes = string.IsNullOrWhiteSpace(req.Notes) ? null : req.Notes.Trim(), CreatedAtUtc = clock.GetUtcNow().UtcDateTime
            };
            db.Members.Add(member);
            await db.SaveChangesAsync(ct);
            var today = FleetRules.TodayInArgentina(clock.GetUtcNow());
            var creds = (await CredentialsAsync(db, tenantId, ct)).Where(c => c.EmployeeId == member.EmployeeId).ToList();
            return Results.Created($"/api/v1/fleet/people/{member.Id}", ToView(member, employee, Expirations([member], creds, employees, today), creds, today));
        });

        group.MapPut("/people/{id:guid}", async (Guid id, SaveFleetMemberRequest req, FleetDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var m = await db.Members.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (m is null) return Results.NotFound(new { detail = "Persona no encontrada en la flota." });
            if (!(req.IsDriver || req.IsCargoDriver || req.IsForkliftOperator || req.IsTechnician))
                return Problem("Elegí al menos un rol: chofer, chofer de cargas, autoelevadorista o técnico.");
            m.IsDriver = req.IsDriver || req.IsCargoDriver;
            m.IsCargoDriver = req.IsCargoDriver;
            m.IsForkliftOperator = req.IsForkliftOperator;
            m.IsTechnician = req.IsTechnician;
            m.Notes = string.IsNullOrWhiteSpace(req.Notes) ? null : req.Notes.Trim();
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Sacarla de la flota: sus licencias siguen en su legajo.
        group.MapDelete("/people/{id:guid}", async (Guid id, FleetDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var m = await db.Members.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (m is null) return Results.NoContent();
            db.Members.Remove(m);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapGet("/people/expirations", async (FleetDbContext db, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var members = await db.Members.AsNoTracking().Where(m => m.TenantId == tenantId).ToListAsync(ct);
            var creds = await CredentialsAsync(db, tenantId, ct);
            var items = Expirations(members, creds, await EmployeesAsync(db, tenantId, ct), FleetRules.TodayInArgentina(clock.GetUtcNow()));
            return Results.Ok(new
            {
                expired = items.Count(i => i.State == ExpirationState.Expired),
                dueSoon = items.Count(i => i.State == ExpirationState.DueSoon),
                missing = items.Count(i => i.State == ExpirationState.Missing),
                items
            });
        });
    }
}
