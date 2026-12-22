using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using LealControl.BuildingBlocks.Storage;
using LealControl.BuildingBlocks.Tenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.HumanResources.Infrastructure;

// Plan 71, L2.2: capacitaciones. Cada curso es un tipo del catálogo y cada certificado, un documento del legajo: se exige por
// puesto, vence y avisa igual que los demás. Acá solo está la vista por curso y la carga de varias personas juntas.

public sealed record TrainingType(string Code, string Name, int? ValidityMonths, bool RequiresFile);

/// <summary><paramref name="State"/> vacío: no se le pide y no lo hizo.</summary>
public sealed record TrainingCell(string Code, bool Required, string? State, DateOnly? Expiry, Guid? DocumentId, bool HasFile);

public sealed record TrainingRow(Guid EmployeeId, string Name, string? PositionTitle, IReadOnlyList<TrainingCell> Cells);

public static class HrTrainings
{
    public static void MapHrTrainings(this RouteGroupBuilder group)
    {
        group.MapGet("/trainings", async (HumanResourcesDbContext db, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var employees = await db.Employees.AsNoTracking().Where(x => x.TenantId == tenantId && x.Status != EmployeeStatus.Terminated)
                .OrderBy(x => x.LastName).ThenBy(x => x.FirstName).ToListAsync(ct);
            var s = await HrDossier.LoadAsync(db, tenantId, employees.Select(x => x.Id).ToList(), ct);
            var today = HrDossier.Today(clock);
            var types = s.Types.Values.Where(t => t.IsActive && t.Category == DocumentCategories.Training).OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToList();
            var rows = employees.Select(e =>
            {
                var required = HrDossier.RequiredCodes(e, s).Select(r => r.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var cells = types.Select(t =>
                {
                    var (doc, state, expiry) = HrDossier.Current(s.Documents[e.Id].Where(d => string.Equals(d.DocumentType, t.Code, StringComparison.OrdinalIgnoreCase)), t, today);
                    var asked = required.Contains(t.Code);
                    return new TrainingCell(t.Code, asked, doc is not null || asked ? HrDossier.StateName(doc is null ? DossierState.Missing : state) : null,
                        expiry, doc?.Id, !string.IsNullOrEmpty(doc?.FileStorageKey) || !string.IsNullOrEmpty(doc?.FileUrl));
                }).ToList();
                return new TrainingRow(e.Id, $"{e.LastName}, {e.FirstName}".Trim(' ', ','),
                    e.PositionId is { } p ? s.PositionTitles.GetValueOrDefault(p) : null, cells);
            });
            return Results.Ok(new { types = types.Select(t => new TrainingType(t.Code, t.Name, t.ValidityMonths, t.RequiresFile)), rows });
        });

        // Una capacitación con todos los que asistieron: un documento por persona y un solo archivo.
        group.MapPost("/trainings", async ([FromForm] string? code, [FromForm] DateOnly? date, [FromForm] DateOnly? expiryDate, [FromForm] string? issuer,
            [FromForm] string? notes, [FromForm] string? employeeIds, IFormFile? file,
            HumanResourcesDbContext db, ITenantContext tenant, IFileStorage storage, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            IResult Bad(string message) => Results.BadRequest(new { message });
            var type = (await HrDossier.CatalogAsync(db, tenantId, ct)).FirstOrDefault(t => t.IsActive && t.Category == DocumentCategories.Training && string.Equals(t.Code, code?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (type is null) return Bad("Elegí la capacitación.");
            if (date is null) return Bad("Poné la fecha en que se hizo.");
            if (type is { Expires: true, ValidityMonths: null } && expiryDate is null) return Bad("Poné hasta cuándo vale.");
            var ids = (employeeIds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => Guid.TryParse(x, out var id) ? id : Guid.Empty).Distinct().ToList();
            if (ids.Count == 0) return Bad("Elegí quiénes asistieron.");
            if (await db.Employees.CountAsync(e => e.TenantId == tenantId && ids.Contains(e.Id), ct) != ids.Count) return Bad("Alguna de las personas no existe.");
            if ((file is not null || type.RequiresFile) && HrDossier.InvalidFile(file) is { } invalid) return Bad(invalid);

            var docs = ids.Select(id =>
            {
                var doc = new EmployeeDocument
                {
                    Id = Guid.NewGuid(), TenantId = tenantId, EmployeeId = id, DocumentType = type.Code, Category = type.Category,
                    IssueDate = date.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), ExpiryDate = expiryDate?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                    Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(), UploadedAtUtc = DateTime.UtcNow
                };
                HrDossier.CopyDetails(new EmployeeDocument { Issuer = issuer }, doc);
                return doc;
            }).ToList();
            if (HrDossier.ValidateDocument(docs[0]) is { } wrong) return Bad(wrong);

            string? key = null;
            if (file is not null)
            {
                var contentType = file.ContentType.ToLowerInvariant();
                await using var stream = file.OpenReadStream();
                key = (await storage.SaveAsync("hr", tenantId, file.FileName, contentType, stream, ct)).StorageKey;
                foreach (var doc in docs) (doc.FileStorageKey, doc.FileName, doc.FileContentType) = (key, System.IO.Path.GetFileName(file.FileName), contentType);
            }
            db.EmployeeDocuments.AddRange(docs);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch
            {
                if (key is not null) await storage.DeleteAsync(key, CancellationToken.None);
                throw;
            }
            return Results.Ok(new { count = docs.Count });
        }).DisableAntiforgery();
    }
}
