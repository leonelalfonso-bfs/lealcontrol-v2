using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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

// Plan 71, L2.2: entrega de elementos de protección y ropa de trabajo, con su reposición y la constancia firmada.

public sealed class EppDelivery
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid EmployeeId { get; set; }
    public DateTime DeliveryDateUtc { get; set; }
    public string ItemName { get; set; } = "";
    public string? BrandModel { get; set; }
    public string? CertificateNumber { get; set; } // N° Certificado IRAM / Sello
    public int Quantity { get; set; } = 1;
    /// <summary>Cuándo hay que reponerlo; vacío, no se avisa.</summary>
    public DateOnly? ReplaceBy { get; set; }
    public string? Notes { get; set; }
    public string? FileStorageKey { get; set; }
    public string? FileName { get; set; }
    public string? FileContentType { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed record SaveEppRequest(string? ItemName, string? BrandModel, string? CertificateNumber, int Quantity, DateOnly? DeliveryDate, DateOnly? ReplaceBy, string? Notes);

/// <param name="State">"Reemplazado" (hay una entrega posterior de lo mismo), "Entregado" (sin reposición), "Vigente", "PorVencer" o "Vencido".</param>
public sealed record EppView(
    Guid Id, string ItemName, string? BrandModel, string? CertificateNumber, int Quantity, DateOnly DeliveryDate, DateOnly? ReplaceBy,
    string State, string? Notes, string? FileName);

public static class Epp
{
    public const int WarnDays = 30;

    private static string KeyOf(EppDelivery d) => d.ItemName.Trim().ToUpperInvariant();

    /// <summary>La última entrega de cada elemento a cada persona: es la que cuenta para reponer.</summary>
    public static IEnumerable<EppDelivery> Latest(IEnumerable<EppDelivery> deliveries) =>
        deliveries.GroupBy(d => (d.EmployeeId, KeyOf(d))).Select(g => g.OrderByDescending(d => d.DeliveryDateUtc).ThenByDescending(d => d.CreatedAtUtc).First());

    public static string StateOf(EppDelivery d, DateOnly today) =>
        d.ReplaceBy is not { } by ? "Entregado" : by < today ? "Vencido" : by.DayNumber - today.DayNumber <= WarnDays ? "PorVencer" : "Vigente";

    private static string? Apply(EppDelivery d, SaveEppRequest req)
    {
        static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        var name = Clean(req.ItemName);
        if (name is null) return "Poné qué elemento se entregó.";
        if (req.DeliveryDate is not { } date) return "Poné la fecha de entrega.";
        if (req.Quantity is < 1 or > 1000) return "La cantidad va de 1 a 1000.";
        if (req.ReplaceBy is { } by && by <= date) return "La reposición tiene que ser posterior a la entrega.";
        if (name.Length > 200 || Clean(req.BrandModel)?.Length > 120 || Clean(req.CertificateNumber)?.Length > 60 || Clean(req.Notes)?.Length > 250)
            return "Alguno de los textos es demasiado largo.";
        (d.ItemName, d.BrandModel, d.CertificateNumber, d.Notes) = (name, Clean(req.BrandModel), Clean(req.CertificateNumber), Clean(req.Notes));
        (d.Quantity, d.ReplaceBy, d.DeliveryDateUtc) = (req.Quantity, req.ReplaceBy, date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        return null;
    }

    public static void MapEpp(this RouteGroupBuilder group)
    {
        group.MapGet("/employees/{employeeId:guid}/epp", async (Guid employeeId, HumanResourcesDbContext db, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var items = await db.EppDeliveries.AsNoTracking().Where(x => x.TenantId == tenantId && x.EmployeeId == employeeId)
                .OrderByDescending(x => x.DeliveryDateUtc).ThenByDescending(x => x.CreatedAtUtc).ToListAsync(ct);
            var latest = Latest(items).Select(x => x.Id).ToHashSet();
            var today = HrDossier.Today(clock);
            return Results.Ok(items.Select(d => new EppView(d.Id, d.ItemName, d.BrandModel, d.CertificateNumber, d.Quantity, DateOnly.FromDateTime(d.DeliveryDateUtc),
                d.ReplaceBy, latest.Contains(d.Id) ? StateOf(d, today) : "Reemplazado", d.Notes, d.FileStorageKey is null ? null : d.FileName ?? "Constancia")));
        });

        // Lo que ya se entregó alguna vez: para no volver a escribirlo y proponer la misma duración.
        group.MapGet("/epp-items", async (HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var all = await db.EppDeliveries.AsNoTracking().Where(x => x.TenantId == tenant.TenantId.Value).ToListAsync(ct);
            return Results.Ok(all.GroupBy(KeyOf).Select(g => g.OrderByDescending(d => d.DeliveryDateUtc).ThenByDescending(d => d.CreatedAtUtc).First())
                .OrderBy(d => d.ItemName).Select(d => new
                {
                    d.ItemName, d.BrandModel, d.CertificateNumber,
                    months = d.ReplaceBy is { } by ? (int?)Math.Max(1, (int)Math.Round((by.DayNumber - DateOnly.FromDateTime(d.DeliveryDateUtc).DayNumber) / 30.44)) : null
                }));
        });

        group.MapPost("/employees/{employeeId:guid}/epp", async (Guid employeeId, SaveEppRequest req, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            if (!await db.Employees.AnyAsync(x => x.Id == employeeId && x.TenantId == tenantId, ct)) return Results.NotFound(new { message = "Colaborador no encontrado." });
            var d = new EppDelivery { Id = Guid.NewGuid(), TenantId = tenantId, EmployeeId = employeeId, CreatedAtUtc = DateTime.UtcNow };
            if (Apply(d, req) is { } invalid) return Results.BadRequest(new { message = invalid });
            db.EppDeliveries.Add(d);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/hr/epp/{d.Id}", new { d.Id });
        });

        group.MapPut("/epp/{id:guid}", async (Guid id, SaveEppRequest req, HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var d = await db.EppDeliveries.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (d is null) return Results.NotFound(new { message = "Entrega no encontrada." });
            if (Apply(d, req) is { } invalid) return Results.BadRequest(new { message = invalid });
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { d.Id });
        });

        group.MapDelete("/epp/{id:guid}", async (Guid id, HumanResourcesDbContext db, ITenantContext tenant, IFileStorage storage, CancellationToken ct) =>
        {
            var d = await db.EppDeliveries.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (d is null) return Results.NotFound(new { message = "Entrega no encontrada." });
            db.EppDeliveries.Remove(d);
            await db.SaveChangesAsync(ct);
            if (d.FileStorageKey is { } key) await storage.DeleteAsync(key, ct);
            return Results.NoContent();
        });

        // Constancia firmada por el trabajador.
        group.MapPost("/epp/{id:guid}/file", async (Guid id, IFormFile? file, HumanResourcesDbContext db, ITenantContext tenant, IFileStorage storage, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var d = await db.EppDeliveries.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (d is null) return Results.NotFound(new { message = "Entrega no encontrada." });
            if (HrDossier.InvalidFile(file) is { } invalid) return Results.BadRequest(new { message = invalid });
            var type = file!.ContentType.ToLowerInvariant();
            await using var stream = file.OpenReadStream();
            var previous = d.FileStorageKey;
            d.FileStorageKey = (await storage.SaveAsync("hr", tenantId, file.FileName, type, stream, ct)).StorageKey;
            (d.FileName, d.FileContentType) = (System.IO.Path.GetFileName(file.FileName), type);
            await db.SaveChangesAsync(ct);
            if (previous is not null) await storage.DeleteAsync(previous, ct);
            return Results.Ok(new { d.FileName });
        }).DisableAntiforgery();

        group.MapGet("/epp/{id:guid}/file", async (Guid id, HumanResourcesDbContext db, ITenantContext tenant, IFileStorage storage, CancellationToken ct) =>
        {
            var d = await db.EppDeliveries.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            var content = d?.FileStorageKey is { } key ? await storage.OpenReadAsync(key, ct) : null;
            return content is null ? Results.NotFound(new { message = "No tiene constancia cargada." })
                : Results.File(content.Stream, d!.FileContentType ?? content.ContentType, d.FileName);
        });
    }
}

/// <summary>Aviso: elementos de protección para reponer, de quienes siguen trabajando.</summary>
public sealed class EppNotices(TimeProvider clock) : INoticeProvider
{
    public string Code => "hr.epp-replacement";
    public string Module => "hr";
    public int MinimumLevel => 1;
    public NoticeSensitivity Sensitivity => NoticeSensitivity.None;
    public string Label => "Reposición de EPP";
    public string Description => "Elementos de protección y ropa de trabajo que hay que reponer dentro de 30 días o que ya pasaron su fecha.";
    public bool DefaultOn => true;

    public async Task<IReadOnlyList<NoticeItem>> GetAsync(NoticeContext context, CancellationToken cancellationToken)
    {
        await using var db = new HumanResourcesDbContext(new DbContextOptionsBuilder<HumanResourcesDbContext>().UseNpgsql(context.ConnectionString).Options);
        var names = await db.Employees.AsNoTracking().Where(e => e.TenantId == context.TenantId && e.Status != EmployeeStatus.Terminated)
            .ToDictionaryAsync(e => e.Id, e => $"{e.LastName}, {e.FirstName}", cancellationToken);
        var deliveries = await db.EppDeliveries.AsNoTracking().Where(d => d.TenantId == context.TenantId).ToListAsync(cancellationToken);
        var today = context.Today == default ? HrDossier.Today(clock) : context.Today;
        var due = Epp.Latest(deliveries).Where(d => names.ContainsKey(d.EmployeeId) && Epp.StateOf(d, today) is "Vencido" or "PorVencer").OrderBy(d => d.ReplaceBy).ToList();
        var items = due.Take(30).Select(d =>
        {
            var late = d.ReplaceBy!.Value < today;
            return new NoticeItem($"{names[d.EmployeeId].Trim(' ', ',')} — {d.ItemName}",
                $"{(late ? "Había que reponerlo" : "Reponer")} el {d.ReplaceBy.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}",
                $"/rrhh/empleados/{d.EmployeeId}?tab=epp", late ? NoticeSeverity.Critical : NoticeSeverity.Warning);
        }).ToList();
        if (due.Count > 30) items.Add(new NoticeItem($"Y {due.Count - 30} más", null, "/rrhh/empleados", NoticeSeverity.Info));
        return items;
    }
}
