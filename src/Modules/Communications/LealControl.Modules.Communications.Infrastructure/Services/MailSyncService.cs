using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LealControl.Modules.Communications.Infrastructure.Domain;
using LealControl.Modules.Communications.Infrastructure.Http;
using LealControl.Modules.Communications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using MimeKit;

namespace LealControl.Modules.Communications.Infrastructure.Services;

public sealed class MailSyncService
{
    private readonly MailTransportService _transport;

    public MailSyncService(MailTransportService transport) => _transport = transport;

    public async Task<int> SyncAccountAsync(
        CommunicationsDbContext db,
        ConversationService conversationService,
        MailAccount account,
        CancellationToken ct = default)
    {
        var messages = await _transport.ReceiveRecentAsync(account, account.LastSyncAtUtc, ct);

        var now = DateTime.UtcNow;
        // En orden cronológico, de todas las carpetas juntas: cada respuesta encuentra ya cargado el mail que cita.
        var ordered = messages
            .Select(m => (m.Message, m.Outgoing, At: MailThreading.OccurredAtUtc(m.Message.Date, m.ServerDate, now)))
            .OrderBy(m => m.At)
            .ToList();

        // Las casillas del mismo uso comparten hilos y no repiten un mail; las de otro uso van aparte.
        var sameUse = await db.MailAccounts.Where(x => x.TenantId == account.TenantId && x.Use == account.Use).Select(x => x.Id).ToListAsync(ct);

        var added = 0;
        foreach (var (mime, outgoing, occurredAtUtc) in ordered)
        {
            var messageId = mime.MessageId ?? $"generated-{Guid.NewGuid():N}";
            if (await db.EmailMessages.AnyAsync(x => x.TenantId == account.TenantId && x.InternetMessageId == messageId && sameUse.Contains(x.MailAccountId), ct))
                continue;

            var cleanPreview = MailSyncHelper.ExtractCleanPreview(mime);
            var htmlBody = MailSyncHelper.ExtractProcessedHtml(mime);
            var contact = outgoing
                ? mime.To.Mailboxes.FirstOrDefault()?.Address ?? ""
                : mime.From.Mailboxes.FirstOrDefault()?.Address ?? "";
            var threadKey = await MailThreading.ResolveThreadKeyAsync(db, account.TenantId, account.Use, sameUse, mime, contact, occurredAtUtc, ct);
            var related = await db.EmailMessages.AsNoTracking()
                .Where(x => x.TenantId == account.TenantId && x.ThreadKey == threadKey && x.RelatedEntityId != null)
                .OrderByDescending(x => x.OccurredAtUtc)
                .Select(x => new { x.RelatedEntityType, x.RelatedEntityId })
                .FirstOrDefaultAsync(ct);

            var email = EmailMessage.Create(
                account.TenantId,
                account.Id,
                messageId,
                mime.InReplyTo,
                threadKey,
                outgoing ? EmailDirection.Outgoing : EmailDirection.Incoming,
                mime.Subject ?? "(sin asunto)",
                mime.From.Mailboxes.FirstOrDefault()?.Address ?? (outgoing ? account.EmailAddress : ""),
                string.Join(",", mime.To.Mailboxes.Select(x => x.Address)),
                cleanPreview,
                occurredAtUtc,
                related?.RelatedEntityType,
                related?.RelatedEntityId,
                htmlBody,
                CommunicationChannelHelper.Email);

            await CommunicationsEndpointHelpers.AttachMessageToConversationAsync(db, conversationService, email, ct: ct);
            db.EmailMessages.Add(email);

            foreach (var part in mime.Attachments)
            {
                if (part is MimePart mimePart && mimePart.Content is not null)
                {
                    using var ms = new MemoryStream();
                    await mimePart.Content.DecodeToAsync(ms, ct);
                    var bytes = ms.ToArray();
                    var isInline = mimePart.ContentDisposition?.Disposition.Equals("inline", StringComparison.OrdinalIgnoreCase) == true;
                    var fileName = mimePart.FileName ?? mimePart.ContentDisposition?.FileName ?? "adjunto";
                    var contentType = mimePart.ContentType?.MimeType ?? "application/octet-stream";
                    db.EmailAttachments.Add(EmailAttachment.Create(account.TenantId, email.Id, fileName, contentType, bytes.Length, bytes, mimePart.ContentId, isInline));
                }
            }

            added++;
        }

        account.RecordSync(DateTime.UtcNow);
        await db.SaveChangesAsync(ct);
        return added;
    }
}

internal static class MailSyncHelper
{
    public static string ExtractCleanPreview(MimeMessage mime)
    {
        if (!string.IsNullOrWhiteSpace(mime.TextBody))
        {
            var clean = mime.TextBody.Trim();
            return clean.Length > 400 ? clean[..400] : clean;
        }

        if (!string.IsNullOrWhiteSpace(mime.HtmlBody))
        {
            var stripped = StripHtml(mime.HtmlBody);
            return stripped.Length > 400 ? stripped[..400] : stripped;
        }

        return "(Sin contenido)";
    }

    public static string? ExtractProcessedHtml(MimeMessage mime) =>
        string.IsNullOrWhiteSpace(mime.HtmlBody) ? null : mime.HtmlBody;

    private static string StripHtml(string html) =>
        System.Text.RegularExpressions.Regex.Replace(html, "<[^>]+>", " ").Trim();
}
