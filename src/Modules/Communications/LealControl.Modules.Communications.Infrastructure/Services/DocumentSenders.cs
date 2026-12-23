using LealControl.Modules.Communications.Infrastructure.Domain;
using LealControl.Modules.Communications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Communications.Infrastructure.Services;

internal static class DocumentSenders
{
    /// <summary>
    /// La casilla de la que sale el documento: la elegida o la del área, si está activa y conectada. Null si no hay ninguna.
    /// </summary>
    public static async Task<MailAccount?> ResolveAsync(CommunicationsDbContext db, Guid tenantId, MailDocument document, CancellationToken ct)
    {
        var usable = db.MailAccounts.AsNoTracking().Where(a => a.TenantId == tenantId && a.IsActive && a.ProtectedSecret != "");
        var chosen = await db.DocumentSenders.AsNoTracking().Where(s => s.TenantId == tenantId && s.DocumentType == document.Type)
            .Select(s => (Guid?)s.MailAccountId).FirstOrDefaultAsync(ct);
        return (chosen is { } id ? await usable.FirstOrDefaultAsync(a => a.Id == id, ct) : null)
            ?? await usable.Where(a => a.Use == document.DefaultUse).OrderByDescending(a => a.IsDefaultSender).ThenBy(a => a.EmailAddress).FirstOrDefaultAsync(ct);
    }
}
