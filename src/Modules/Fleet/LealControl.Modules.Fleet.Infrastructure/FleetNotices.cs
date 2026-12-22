using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LealControl.BuildingBlocks.Notices;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Fleet.Infrastructure;

/// <summary>Aviso: documentación de las unidades vencida, por vencer o sin cargar.</summary>
public sealed class FleetExpirationNotices : INoticeProvider
{
    public string Code => "fleet.expirations";
    public string Module => "fleet";
    public int MinimumLevel => 1;
    public NoticeSensitivity Sensitivity => NoticeSensitivity.None;
    public string Label => "Vencimientos de flota";
    public string Description => "VTV, seguro, RUTA, habilitaciones y demás documentación de las unidades: vencida, por vencer o sin cargar.";
    public bool DefaultOn => true;

    public async Task<IReadOnlyList<NoticeItem>> GetAsync(NoticeContext context, CancellationToken cancellationToken)
    {
        await using var db = new FleetDbContext(new DbContextOptionsBuilder<FleetDbContext>().UseNpgsql(context.ConnectionString).Options);
        var vehicles = await db.Vehicles.AsNoTracking()
            .Where(v => v.TenantId == context.TenantId && v.Status != VehicleStatus.Sold).ToListAsync(cancellationToken);
        if (vehicles.Count == 0) return [];
        var docs = await db.VehicleDocuments.AsNoTracking()
            .Where(d => d.TenantId == context.TenantId && d.IsActive).ToListAsync(cancellationToken);

        return FleetModule.Expirations(vehicles, docs, context.Today).Select(i => new NoticeItem(
            $"{i.VehicleLabel} — {FleetRules.DocumentLabel(i.DocumentType)}",
            i.State switch
            {
                ExpirationState.Missing => "Sin cargar",
                ExpirationState.Expired => $"Venció el {DateOnly.Parse(i.ExpirationDate!):dd/MM/yyyy} (hace {-(i.DaysRemaining ?? 0)} días)",
                _ => i.DaysRemaining == 0 ? "Vence hoy" : $"Vence el {DateOnly.Parse(i.ExpirationDate!):dd/MM/yyyy} (en {i.DaysRemaining} días)"
            } + (string.IsNullOrWhiteSpace(i.VehicleName) ? "" : $" · {i.VehicleName}"),
            $"/flota/vehiculos/{i.VehicleId}",
            i.State == ExpirationState.DueSoon ? NoticeSeverity.Warning : NoticeSeverity.Critical)).ToList();
    }
}

/// <summary>Aviso: licencias, LINTI, carnets y aptos de las personas de la flota.</summary>
public sealed class FleetPeopleNotices : INoticeProvider
{
    public string Code => "fleet.people-credentials";
    // Choferes y técnicos son personas: el aviso es de RRHH (el código se conserva por las preferencias guardadas).
    public string Module => "hr";
    public int MinimumLevel => 1;
    public NoticeSensitivity Sensitivity => NoticeSensitivity.None;
    public string Label => "Licencias y credenciales del personal";
    public string Description => "Licencias de conducir, LINTI, carnets de autoelevadorista y aptos médicos vencidos, por vencer o sin cargar.";
    public bool DefaultOn => true;

    public async Task<IReadOnlyList<NoticeItem>> GetAsync(NoticeContext context, CancellationToken cancellationToken)
    {
        await using var db = new FleetDbContext(new DbContextOptionsBuilder<FleetDbContext>().UseNpgsql(context.ConnectionString).Options);
        var members = await db.Members.AsNoTracking().Where(m => m.TenantId == context.TenantId).ToListAsync(cancellationToken);
        if (members.Count == 0) return [];
        var creds = await db.PersonCredentials.AsNoTracking()
            .Where(c => c.TenantId == context.TenantId && c.IsActive).ToListAsync(cancellationToken);
        var employees = await FleetPeople.EmployeesAsync(db, context.TenantId, cancellationToken);
        return FleetPeople.Expirations(members, creds, employees, context.Today).Select(i => new NoticeItem(
            $"{i.FullName} — {FleetRules.CredentialLabel(i.Type)}",
            i.State switch
            {
                ExpirationState.Missing => "Sin cargar",
                ExpirationState.Expired => $"Venció el {DateOnly.Parse(i.ExpirationDate!):dd/MM/yyyy} (hace {-(i.DaysRemaining ?? 0)} días)",
                _ => i.DaysRemaining == 0 ? "Vence hoy" : $"Vence el {DateOnly.Parse(i.ExpirationDate!):dd/MM/yyyy} (en {i.DaysRemaining} días)"
            },
            $"/rrhh/choferes-tecnicos/{i.MemberId}",
            i.State == ExpirationState.DueSoon ? NoticeSeverity.Warning : NoticeSeverity.Critical)).ToList();
    }
}

/// <summary>Aviso: services del plan de mantenimiento vencidos o por vencer (por km, horas o fecha).</summary>
public sealed class FleetServiceNotices : INoticeProvider
{
    public string Code => "fleet.services";
    public string Module => "fleet";
    public int MinimumLevel => 1;
    public NoticeSensitivity Sensitivity => NoticeSensitivity.None;
    public string Label => "Services de flota";
    public string Description => "Services del plan de mantenimiento vencidos o próximos, por kilómetros, horas o fecha.";
    public bool DefaultOn => true;

    public async Task<IReadOnlyList<NoticeItem>> GetAsync(NoticeContext context, CancellationToken cancellationToken)
    {
        await using var db = new FleetDbContext(new DbContextOptionsBuilder<FleetDbContext>().UseNpgsql(context.ConnectionString).Options);
        var items = await FleetMaintenance.ServicesDueAsync(db, context.TenantId, context.Today, cancellationToken);
        return items.Select(i => new NoticeItem(
            $"{i.VehicleLabel} — {i.Title}",
            (i.State == ExpirationState.Expired ? "Service vencido: " : "Service próximo: ") + i.DueText
                + (string.IsNullOrWhiteSpace(i.VehicleName) ? "" : $" · {i.VehicleName}"),
            $"/flota/vehiculos/{i.VehicleId}",
            i.State == ExpirationState.DueSoon ? NoticeSeverity.Warning : NoticeSeverity.Critical)).ToList();
    }
}

/// <summary>Aviso: órdenes de servicio de los próximos días con una persona o unidad vencida, en taller u ocupada.</summary>
public sealed class FleetServiceOrderNotices : INoticeProvider
{
    public string Code => "fleet.service-orders";
    public string Module => "fleet";
    public int MinimumLevel => 1;
    public NoticeSensitivity Sensitivity => NoticeSensitivity.None;
    public string Label => "Órdenes de servicio con problemas";
    public string Description => "Órdenes programadas de los próximos 15 días con alguien o algo vencido, en taller u ocupado en ese horario.";
    public bool DefaultOn => true;

    public async Task<IReadOnlyList<NoticeItem>> GetAsync(NoticeContext context, CancellationToken cancellationToken)
    {
        await using var db = new FleetDbContext(new DbContextOptionsBuilder<FleetDbContext>().UseNpgsql(context.ConnectionString).Options);
        var items = await FleetServiceOrders.UpcomingProblemsAsync(db, context.TenantId, context.Today, cancellationToken);
        return items.Select(i => new NoticeItem(
            $"{FleetServiceOrders.Code(i.Order.Number)} — {i.Order.CustomerName}",
            string.Join(" · ", i.Problems),
            $"/flota/ordenes/{i.Order.Id}",
            NoticeSeverity.Critical)).ToList();
    }
}
