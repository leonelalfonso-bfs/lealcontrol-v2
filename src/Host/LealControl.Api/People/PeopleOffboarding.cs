using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LealControl.BuildingBlocks.Notices;
using LealControl.BuildingBlocks.People;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Crm.Application.Settings;
using LealControl.Modules.Crm.Infrastructure.Persistence;
using LealControl.Modules.HumanResources.Infrastructure;
using LealControl.Modules.Metrology.Infrastructure;
using LealControl.Modules.Quality.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LealControl.Api.People;

/// <summary>Plan 70, PR 1.3: bajas y borrado seguro de usuarios.</summary>
public sealed class UserRecords(HumanResourcesDbContext hr, CrmDbContext crm, QualityDbContext quality, MetrologyDbContext metrology, ITenantContext tenant) : IUserRecords
{
    public async Task<string?> WhyKeepAsync(Guid userId, CancellationToken ct)
    {
        var tenantId = tenant.TenantId.Value;
        var personId = await crm.TenantUsers.AsNoTracking().Where(u => u.Id == userId).Select(u => u.PersonId).FirstOrDefaultAsync(ct);
        if (personId is not null && await hr.Employees.AnyAsync(e => e.PersonId == personId, ct))
            return "Es colaborador (tiene legajo en RRHH): desactivá su usuario en lugar de eliminarlo, así se conserva su historial.";

        var records = new List<string>();
        if (await Safe(() => quality.PersonnelAuthorizations.AnyAsync(x => x.TenantId == tenant.TenantId && (x.UserId == userId || x.AuthorizedByUserId == userId), ct)))
            records.Add("autorizaciones de personal de Calidad");
        if (await Safe(() => quality.CompetenceReviews.AnyAsync(x => x.TenantId == tenant.TenantId && x.UserId == userId, ct)))
            records.Add("evaluaciones de competencia de Calidad");
        if (await Safe(() => quality.RoleAssignments.AnyAsync(x => x.TenantId == tenant.TenantId && x.UserId == userId, ct)))
            records.Add("roles del sistema de gestión de Calidad");
        if (await Safe(() => quality.ConfidentialityCommitments.AnyAsync(x => x.TenantId == tenant.TenantId && x.PersonUserId == userId, ct)))
            records.Add("compromisos de confidencialidad");
        if (await Safe(() => quality.DistributionAcks.AnyAsync(x => x.TenantId == tenant.TenantId && x.UserId == userId, ct)))
            records.Add("tomas de conocimiento de documentos");
        if (await Safe(() => metrology.Signatories.AnyAsync(x => x.TenantId == tenantId && x.UserId == userId, ct)))
            records.Add("firmas de certificados de Metrología");
        return records.Count == 0 ? null
            : $"Figura en {string.Join(", ", records)}: son registros que tienen que seguir mostrando quién fue. Desactivá su usuario en lugar de eliminarlo.";
    }

    /// <summary>Una empresa sin Calidad o Metrología puede no tener esas tablas: no hay registros.</summary>
    private static async Task<bool> Safe(Func<Task<bool>> query)
    {
        try { return await query(); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable) { return false; }
    }
}

/// <summary>Aviso para quien administra usuarios: colaboradores dados de baja que siguen pudiendo entrar.</summary>
public sealed class TerminatedWithAccessNotices : INoticeProvider
{
    public string Code => "hr.terminated-with-access";
    public string Module => "administration";
    public int MinimumLevel => 4;
    public NoticeSensitivity Sensitivity => NoticeSensitivity.None;
    public string Label => "Dados de baja con acceso al sistema";
    public string Description => "Colaboradores dados de baja en RRHH cuyo usuario sigue activo.";
    public bool DefaultOn => true;
    public int Priority => 5;

    public async Task<IReadOnlyList<NoticeItem>> GetAsync(NoticeContext context, CancellationToken cancellationToken)
    {
        await using var db = new NpgsqlConnection(context.ConnectionString);
        await db.OpenAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand("""
            SELECT u."Email", trim(p."FirstName" || ' ' || p."LastName"), max(e."TerminationDate"), p."Id"
              FROM public.tenant_users u
              JOIN public.people p ON p."Id" = u."PersonId"
              JOIN hr."Employees" e ON e."PersonId" = p."Id"
             WHERE u."TenantId" = @tenant AND u."IsActive" = true
               AND NOT EXISTS (SELECT 1 FROM hr."Employees" x WHERE x."PersonId" = p."Id" AND x."Status" <> 2)
             GROUP BY u."Email", p."FirstName", p."LastName", p."Id"
             ORDER BY 2
            """, db);
        cmd.Parameters.AddWithValue("tenant", context.TenantId);
        var items = new List<NoticeItem>();
        try
        {
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var since = reader.IsDBNull(2) ? "" : $"Baja el {reader.GetDateTime(2):dd/MM/yyyy}. ";
                items.Add(new NoticeItem($"{reader.GetString(1)} — sigue entrando como {reader.GetString(0)}",
                    $"{since}Si ya no trabaja con ustedes, desactivá su usuario.", "/configuracion/personas", NoticeSeverity.Warning));
            }
        }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.UndefinedColumn)
        {
            return [];
        }
        return items;
    }
}

public static class PeopleOffboardingEndpoints
{
    /// <summary>Desactivar el acceso de una persona (por ejemplo, al darla de baja). Respeta la regla del último administrador.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/people/{id:guid}/deactivate-access", async (Guid id, CrmDbContext crm, ISender sender, ITenantContext tenant, CancellationToken ct) =>
        {
            var user = await crm.TenantUsers.AsNoTracking().FirstOrDefaultAsync(u => u.PersonId == id && u.TenantId == tenant.TenantId, ct);
            if (user is null) return Results.NotFound(new { message = "Esa persona no tiene usuario." });
            if (!user.IsActive) return Results.NoContent();
            var result = await sender.Send(new UpdateTenantUserCommand(user.Id, user.FullName, user.Role, false), ct);
            return result.IsSuccess ? Results.NoContent() : Results.Conflict(new { message = result.Error.Message });
        }).RequireAuthorization("RequireAdmin");
    }
}
