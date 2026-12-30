using System.Net;
using LealControl.BuildingBlocks.Mail;
using LealControl.Modules.Communications.Infrastructure.Domain;
using LealControl.Modules.Communications.Infrastructure.Http;
using LealControl.Modules.Communications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace LealControl.Modules.Communications.Infrastructure.Services;

internal sealed class OutgoingMail(CommunicationsDbContext db, MailTransportService transport, MailOAuthService oauth,
    ConversationService conversations, ILogger<OutgoingMail> logger) : IOutgoingMail
{
    public async Task<IReadOnlyList<MailSender>> SendersAsync(Guid tenantId, CancellationToken cancellationToken) =>
        await db.MailAccounts.AsNoTracking().Where(x => x.TenantId == tenantId && x.IsActive && x.ProtectedSecret != "")
            .OrderBy(x => x.EmailAddress).Select(x => new MailSender(x.Id, x.DisplayName, x.EmailAddress)).ToListAsync(cancellationToken);

    public async Task<string?> SendAsync(MailToSend mail, CancellationToken cancellationToken)
    {
        var account = await db.MailAccounts.FirstOrDefaultAsync(x => x.Id == mail.SenderId && x.TenantId == mail.TenantId && x.IsActive, cancellationToken);
        if (account is null) return "La casilla desde la que se envía no existe o está desactivada.";
        var html = Html(mail.Text, account.Signature, account.SignatureLogoUrl);
        MimeMessage mime;
        try
        {
            await oauth.EnsureFreshAccessTokenAsync(account, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            mime = await transport.SendAsync(account, new SendEmailRequest([.. mail.To], mail.Subject, html,
                string.IsNullOrWhiteSpace(account.Signature) ? mail.Text : $"{mail.Text}\n\n--\n{account.Signature}", mail.RelatedEntityType, mail.RelatedEntityId, null,
                [.. mail.Files.Select(f => new OutgoingEmailAttachment(f.FileName, f.ContentType, Convert.ToBase64String(f.Content)))]), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return CommunicationsEndpointHelpers.FriendlyMailError(account, ex);
        }

        // Ya salió: si no se puede guardar en la bandeja no se informa como error, para que no se mande dos veces.
        try
        {
            var note = mail.Files.Count == 0 ? "" : $"<p><em>Adjuntos enviados: {WebUtility.HtmlEncode(string.Join(", ", mail.Files.Select(f => f.FileName)))}. No se guardan en la bandeja.</em></p>";
            var stored = EmailMessage.Create(mail.TenantId, account.Id, mime.MessageId ?? $"sent-{Guid.NewGuid():N}", mime.InReplyTo, MailUses.ThreadKey(account.Use, MailTransportService.ThreadKey(mime)),
                EmailDirection.Outgoing, mail.Subject, account.EmailAddress, string.Join(",", mail.To), mail.Text.Length > 500 ? mail.Text[..500] : mail.Text,
                DateTime.UtcNow, mail.RelatedEntityType, mail.RelatedEntityId, html + note, CommunicationChannelHelper.Email);
            await CommunicationsEndpointHelpers.AttachMessageToConversationAsync(db, conversations, stored, ct: CancellationToken.None);
            db.Add(stored);
            await db.SaveChangesAsync(CancellationToken.None);
            if (await transport.SaveToSentAsync(account, mime, CancellationToken.None) is { } problem)
            {
                account.RecordError(problem, DateTime.UtcNow);
                await db.SaveChangesAsync(CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "El correo {MessageId} se envió pero no se pudo guardar en la bandeja.", mime.MessageId);
        }
        return null;
    }

    private static string Html(string text, string? signature, string? logo)
    {
        static string Lines(string s) => WebUtility.HtmlEncode(s.Trim()).Replace("\r\n", "\n").Replace("\n", "<br/>");
        var html = $"<div style=\"font-family:Arial,Helvetica,sans-serif;font-size:14px;color:#0f172a;\">{Lines(text)}";
        if (!string.IsNullOrWhiteSpace(signature)) html += $"<br/><br/>--<br/>{Lines(signature)}";
        if (logo is not null && (logo.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) || logo.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            html += $"<br/><img src=\"{WebUtility.HtmlEncode(logo)}\" alt=\"Logo\" style=\"max-height:58px;max-width:160px;\" />";
        return html + "</div>";
    }
}
