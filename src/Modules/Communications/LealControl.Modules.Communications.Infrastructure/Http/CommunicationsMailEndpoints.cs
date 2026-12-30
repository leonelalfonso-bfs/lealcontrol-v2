using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Communications.Infrastructure.Domain;
using LealControl.Modules.Communications.Infrastructure.Persistence;
using LealControl.Modules.Communications.Infrastructure.Services;
using MailKit.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using MimeKit;

namespace LealControl.Modules.Communications.Infrastructure.Http;

internal static class CommunicationsMailEndpoints
{
    public static RouteGroupBuilder MapCommunicationsMailEndpoints(this RouteGroupBuilder group)
    {
        // Para escribir: las casillas que el usuario ve. Para configurar (all=true): todas, si administra la empresa.
        group.MapGet("/accounts", async (bool? all, CommunicationsDbContext db, ITenantContext tenant, IMailboxAccess access, IConfiguration configuration, CancellationToken ct) => {
            var permissions = await access.ForCurrentUserAsync(ct);
            var everything = all == true && permissions.CanManage;
            var globalAutoSyncEnabled = configuration.GetValue<bool>("Communications:BackgroundSyncEnabled");
            return Results.Ok(await db.MailAccounts.AsNoTracking().Where(x => x.TenantId == tenant.TenantId.Value && (everything || !db.HiddenMailAccountIds.Contains(x.Id)))
                .OrderBy(x => x.DisplayName).Select(x => new {
                    x.Id, x.DisplayName, x.EmailAddress, Use = x.Use.ToString(),
                    Provider = x.Provider.ToString(), AuthMode = x.AuthMode.ToString(),
                    x.ImapHost, x.ImapPort, x.ImapUseSsl, x.SmtpHost, x.SmtpPort, x.SmtpUseSsl, x.Username,
                    x.IsActive, x.AutoSyncEnabled, GlobalAutoSyncEnabled = globalAutoSyncEnabled,
                    x.IsDefaultSender, x.LastSyncAtUtc, x.LastError, x.Signature, x.SignatureLogoUrl, x.IncomingFolders, x.SentFolder,
                    HasSecret = x.ProtectedSecret != "",
                    OAuthConnected = x.AuthMode == MailAuthMode.OAuth2 && x.OAuthConnectedAtUtc != null && x.ProtectedSecret != "",
                    x.OAuthConnectedAtUtc, x.ReaderUserIds, x.ReadersChangedBy, x.ReadersChangedAtUtc
                }).ToListAsync(ct));
        });

        // Para mandar un documento: la casilla que le corresponde (aunque el usuario no la lea) y las que lee, por si la cambia.
        group.MapGet("/accounts/for-document/{type}", async (string type, CommunicationsDbContext db, ITenantContext tenant, IMailboxAccess access, CancellationToken ct) =>
        {
            if (MailDocuments.Find(type) is not { } document) return Results.NotFound();
            var permissions = await access.ForCurrentUserAsync(ct);
            var sender = permissions.Sends(document) ? await DocumentSenders.ResolveAsync(db, tenant.TenantId.Value, document, ct) : null;
            var accounts = await db.MailAccounts.AsNoTracking()
                .Where(x => x.TenantId == tenant.TenantId.Value && x.IsActive && !db.HiddenMailAccountIds.Contains(x.Id)).OrderBy(x => x.DisplayName).ToListAsync(ct);
            if (sender is not null && accounts.All(a => a.Id != sender.Id)) accounts.Insert(0, sender);
            var suggested = sender ?? accounts.FirstOrDefault(a => a.IsDefaultSender) ?? accounts.FirstOrDefault(a => a.Use == MailUse.Commercial) ?? accounts.FirstOrDefault();
            return Results.Ok(new
            {
                SuggestedId = suggested?.Id,
                Accounts = accounts.Select(a => new { a.Id, a.DisplayName, a.EmailAddress, a.Signature, a.SignatureLogoUrl, CanRead = !db.HiddenMailAccountIds.Contains(a.Id) })
            });
        });

        // De qué casilla sale cada documento.
        group.MapGet("/accounts/document-senders", async (CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var chosen = await db.DocumentSenders.AsNoTracking().Where(s => s.TenantId == tenant.TenantId.Value).ToDictionaryAsync(s => s.DocumentType, s => s.MailAccountId, ct);
            var rows = new List<object>();
            foreach (var d in MailDocuments.All)
                rows.Add(new
                {
                    DocumentType = d.Type, d.Label, MailAccountId = chosen.TryGetValue(d.Type, out var id) ? id : (Guid?)null, DefaultUse = d.DefaultUse.ToString(),
                    Current = (await DocumentSenders.ResolveAsync(db, tenant.TenantId.Value, d, ct))?.EmailAddress
                });
            return Results.Ok(rows);
        }).AddEndpointFilter<ManageMailboxesFilter>();

        group.MapPut("/accounts/document-senders", async (SaveDocumentSender[] body, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var wanted = new Dictionary<string, Guid?>();
            foreach (var item in body)
            {
                if (MailDocuments.Find(item.DocumentType) is not { } document) return Results.BadRequest(new { detail = "Ese tipo de documento no existe." });
                wanted[document.Type] = item.MailAccountId;
            }
            var ids = wanted.Values.OfType<Guid>().Distinct().ToList();
            if (await db.MailAccounts.CountAsync(a => a.TenantId == tenantId && ids.Contains(a.Id), ct) != ids.Count)
                return Results.BadRequest(new { detail = "Una de las casillas elegidas no existe." });
            db.DocumentSenders.RemoveRange(await db.DocumentSenders.Where(s => s.TenantId == tenantId && wanted.Keys.Contains(s.DocumentType)).ToListAsync(ct));
            await db.SaveChangesAsync(ct);
            db.DocumentSenders.AddRange(wanted.Where(w => w.Value is not null).Select(w => DocumentSender.For(tenantId, w.Key, w.Value!.Value)));
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).AddEndpointFilter<ManageMailboxesFilter>();

        // Plazo para considerar un mail "sin atender" (horas hábiles), por empresa.
        group.MapGet("/settings", async (CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            await db.EnsureTablesCreatedAsync(ct);
            return Results.Ok(new { UnattendedAfterHours = await ConversationAttention.UnattendedAfterHoursAsync(db, tenant.TenantId.Value, ct) });
        });
        group.MapPut("/settings", async (CommunicationSettingsRequest body, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            if (body.UnattendedAfterHours is < 1 or > 240)
                return Results.BadRequest(new { detail = "El plazo va de 1 a 240 horas hábiles." });
            await db.EnsureTablesCreatedAsync(ct);
            var settings = await db.Settings.FirstOrDefaultAsync(x => x.TenantId == tenant.TenantId.Value, ct);
            if (settings is null)
            {
                settings = CommunicationSettings.For(tenant.TenantId.Value);
                db.Settings.Add(settings);
            }
            settings.SetUnattendedAfterHours(body.UnattendedAfterHours);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { settings.UnattendedAfterHours });
        });

        group.MapGet("/accounts/oauth/providers", (MailOAuthService oauth) =>
            Results.Ok(oauth.ListProviders()));

        group.MapGet("/accounts/{id:guid}/oauth/start", async (
            Guid id, string? provider, string? returnPath,
            CommunicationsDbContext db, ITenantContext tenant, MailOAuthService oauth, CancellationToken ct) =>
        {
            var account = await db.MailAccounts.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (account is null) return Results.NotFound();
            var resolvedProvider = string.IsNullOrWhiteSpace(provider)
                ? account.Provider == MailProvider.Gmail ? "Google"
                    : account.Provider == MailProvider.Microsoft ? "Microsoft"
                    : null
                : provider;
            if (resolvedProvider is null)
                return Results.BadRequest(new { detail = "Indicá el proveedor OAuth (Google o Microsoft)." });
            if (!oauth.IsConfigured(resolvedProvider))
                return Results.BadRequest(new { detail = $"OAuth de {resolvedProvider} no está configurado en el servidor." });
            try
            {
                var url = oauth.BuildAuthorizationUrl(
                    resolvedProvider,
                    account.Id,
                    tenant.TenantId.Value,
                    string.IsNullOrWhiteSpace(returnPath) ? MailOAuthService.DefaultReturnPath : returnPath!);
                return Results.Ok(new { authorizationUrl = url, provider = resolvedProvider });
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new { detail = ex.Message });
            }
        }).AddEndpointFilter<ManageMailboxesFilter>();

        group.MapGet("/accounts/oauth/callback", async (
            string? code, string? state, string? error, string? error_description,
            MailOAuthService oauth, ITenantConnectionProvider connections, CancellationToken ct) =>
        {
            string Fail(string message)
            {
                var path = "/configuracion/correo";
                try
                {
                    if (!string.IsNullOrWhiteSpace(state))
                        path = oauth.DecodeState(state).ReturnPath;
                }
                catch { /* keep default */ }
                return oauth.ResolveFrontendReturnUrl(path, "oauth=error&detail=" + Uri.EscapeDataString(message));
            }

            if (!string.IsNullOrWhiteSpace(error))
                return Results.Redirect(Fail(error_description ?? error));
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state))
                return Results.Redirect(Fail("Faltó el código de autorización OAuth."));

            MailOAuthService.OAuthState oauthState;
            try { oauthState = oauth.DecodeState(state); }
            catch (InvalidOperationException ex) { return Results.Redirect(Fail(ex.Message)); }

            try
            {
                var tokens = await oauth.ExchangeCodeAsync(oauthState.Provider, code, ct);
                var connectionString = await connections.GetConnectionStringAsync(new TenantId(oauthState.TenantId), ct);
                var options = new DbContextOptionsBuilder<CommunicationsDbContext>().UseNpgsql(connectionString).Options;
                await using var db = new CommunicationsDbContext(options);
                var account = await db.MailAccounts.FirstOrDefaultAsync(
                    x => x.Id == oauthState.AccountId && x.TenantId == oauthState.TenantId, ct);
                if (account is null)
                    return Results.Redirect(Fail("No se encontró la cuenta de correo para completar OAuth."));

                account.ConnectOAuth(
                    oauth.ProtectAccessToken(tokens.AccessToken),
                    oauth.ProtectRefreshToken(tokens.RefreshToken),
                    tokens.ExpiresAtUtc,
                    DateTime.UtcNow);
                await db.SaveChangesAsync(ct);
                return Results.Redirect(oauth.ResolveFrontendReturnUrl(
                    oauthState.ReturnPath,
                    "oauth=connected&accountId=" + account.Id.ToString("N")));
            }
            catch (Exception ex)
            {
                return Results.Redirect(Fail(ex.Message));
            }
        }).AllowAnonymous();

        group.MapPost("/accounts/{id:guid}/oauth/disconnect", async (
            Guid id, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var account = await db.MailAccounts.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (account is null) return Results.NotFound();
            account.DisconnectOAuth(DateTime.UtcNow);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { id = account.Id, oauthConnected = false });
        }).AddEndpointFilter<ManageMailboxesFilter>();

        group.MapPost("/accounts", async (SaveMailAccountRequest request, CommunicationsDbContext db, ITenantContext tenant, IMailboxAccess access, MailSecretProtector protector, CancellationToken ct) => {
            if (request.Readers is { ByArea: false } readers && readers.UserIds is not { Length: > 0 })
                return Results.BadRequest(new { detail = "Elegí al menos una persona que lea la casilla, o dejala según el área." });
            var normalizedEmail = request.Settings.EmailAddress.Trim().ToLowerInvariant();
            var account = request.Id.HasValue
                ? await db.MailAccounts.FirstOrDefaultAsync(x => x.Id == request.Id && x.TenantId == tenant.TenantId.Value, ct)
                : null;
            account ??= await db.MailAccounts.FirstOrDefaultAsync(
                x => x.TenantId == tenant.TenantId.Value && x.EmailAddress.ToLower() == normalizedEmail, ct);
            var protectedSecret = string.IsNullOrWhiteSpace(request.Secret) ? null : protector.Protect(request.Secret);
            var oauthPending = request.Settings.AuthMode == MailAuthMode.OAuth2;
            if (account is null)
            {
                if (protectedSecret is null && !oauthPending)
                    return Results.BadRequest(new { detail = "Ingresá una contraseña, contraseña de aplicación o token." });
                account = MailAccount.Create(tenant.TenantId.Value, request.Settings, protectedSecret ?? string.Empty, DateTime.UtcNow);
                db.Add(account);
            }
            else
            {
                var previousUse = account.Use;
                account.Update(request.Settings, protectedSecret, DateTime.UtcNow);
                // Pasa a ser reservada: sus conversaciones van con ella, aunque también tuvieran mails de otra casilla.
                if (account.Use != previousUse && account.Use != MailUse.Commercial)
                    foreach (var conversation in await db.Conversations.IgnoreQueryFilters().Where(c => c.TenantId == account.TenantId && c.MailAccountId != account.Id
                        && db.EmailMessages.Any(m => m.ConversationId == c.Id && m.MailAccountId == account.Id && m.ChannelType == CommunicationChannelHelper.Email)).ToListAsync(ct))
                        conversation.SetMailAccount(account.Id);
            }
            if (request.Readers is { } choice)
                account.SetReaders(choice.ByArea ? null : choice.UserIds, (await access.ForCurrentUserAsync(ct)).UserName, DateTime.UtcNow);
            try { await db.SaveChangesAsync(ct); return Results.Ok(new { account.Id }); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
            {
                return Results.Conflict(new { detail = "Ya existe una cuenta con ese email. Usá Editar para actualizar sus credenciales." });
            }
        }).AddEndpointFilter<ManageMailboxesFilter>();

        group.MapPut("/accounts/{id:guid}/auto-sync", async (Guid id, SetMailAutoSyncRequest request, CommunicationsDbContext db, ITenantContext tenant, IConfiguration configuration, CancellationToken ct) => {
            if (configuration.GetValue<bool>("Communications:BackgroundSyncEnabled"))
                return Results.Conflict(new { detail = "La recepción automática está controlada por la configuración global del servidor." });
            var account = await db.MailAccounts.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (account is null) return Results.NotFound();
            if (request.Enabled && (!account.IsActive || string.IsNullOrWhiteSpace(account.ProtectedSecret)))
                return Results.BadRequest(new { detail = "La cuenta debe estar activa y tener credenciales para recibir correo automáticamente." });
            account.SetAutoSyncEnabled(request.Enabled, DateTime.UtcNow);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { account.Id, account.AutoSyncEnabled });
        }).AddEndpointFilter<ManageMailboxesFilter>();

        group.MapPost("/accounts/{id:guid}/test", async (Guid id, CommunicationsDbContext db, ITenantContext tenant, MailTransportService transport, MailOAuthService oauth, CancellationToken ct) => {
            var account = await db.MailAccounts.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (account is null) return Results.NotFound();
            try
            {
                await oauth.EnsureFreshAccessTokenAsync(account, ct);
                await db.SaveChangesAsync(ct);
                await transport.TestAsync(account, ct);
                account.RecordError(string.Empty, DateTime.UtcNow);
                await db.SaveChangesAsync(ct);
                return Results.Ok(new { connected = true });
            }
            catch (Exception ex) { var detail = CommunicationsEndpointHelpers.FriendlyMailError(account, ex); account.RecordError(detail, DateTime.UtcNow); await db.SaveChangesAsync(ct); return Results.BadRequest(new { detail }); }
        }).AddEndpointFilter<ManageMailboxesFilter>();

        group.MapPost("/accounts/{id:guid}/send", async (Guid id, SendEmailRequest request, CommunicationsDbContext db, ITenantContext tenant, MailTransportService transport, MailOAuthService oauth, ConversationService conversationService, IMailboxAccess access, CancellationToken ct) => {
            var account = await db.MailAccounts.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value && x.IsActive, ct);
            if (account is null) return Results.NotFound();
            var permissions = await access.ForCurrentUserAsync(ct);
            if (db.HiddenMailAccountIds.Contains(account.Id))
            {
                // Desde una casilla que no lee solo puede mandar el documento que sale de ahí, nunca seguir una conversación.
                if (MailDocuments.Find(request.RelatedEntityType) is not { } document || request.RelatedEntityId is null || !string.IsNullOrWhiteSpace(request.InReplyTo)
                    || !permissions.Sends(document) || (await DocumentSenders.ResolveAsync(db, tenant.TenantId.Value, document, ct))?.Id != account.Id)
                    return Results.NotFound();
                // Para registrar el envío en la conversación de esa casilla.
                db.HiddenMailAccountIds = [];
            }
            MimeMessage mime;
            try
            {
                await oauth.EnsureFreshAccessTokenAsync(account, ct);
                await db.SaveChangesAsync(ct);
                mime = await transport.SendAsync(account, request, ct);
            }
            catch (Exception ex) { return Results.BadRequest(new { detail = CommunicationsEndpointHelpers.FriendlyMailError(account, ex) }); }
            var cleanPreview = !string.IsNullOrWhiteSpace(request.TextBody) ? request.TextBody.Trim() : CommunicationsEndpointHelpers.StripHtml(request.HtmlBody ?? "");
            if (cleanPreview.Length > 500) cleanPreview = cleanPreview[..500];
            var stored = EmailMessage.Create(tenant.TenantId.Value, account.Id, mime.MessageId ?? $"sent-{Guid.NewGuid():N}", mime.InReplyTo, MailUses.ThreadKey(account.Use, MailTransportService.ThreadKey(mime)), EmailDirection.Outgoing, mime.Subject ?? request.Subject, account.EmailAddress, string.Join(",", request.To), cleanPreview, DateTime.UtcNow, request.RelatedEntityType, request.RelatedEntityId, request.HtmlBody, CommunicationChannelHelper.Email);
            stored.SetSentBy(permissions.UserId, permissions.UserName);
            await CommunicationsEndpointHelpers.AttachMessageToConversationAsync(db, conversationService, stored, ct: ct);
            db.Add(stored);
            foreach (var attachment in request.Attachments ?? Array.Empty<OutgoingEmailAttachment>())
            {
                if (string.IsNullOrWhiteSpace(attachment.ContentBase64) || string.IsNullOrWhiteSpace(attachment.FileName)) continue;
                byte[] bytes;
                try { bytes = Convert.FromBase64String(attachment.ContentBase64); }
                catch (FormatException) { continue; }
                db.EmailAttachments.Add(EmailAttachment.Create(
                    tenant.TenantId.Value,
                    stored.Id,
                    attachment.FileName.Trim(),
                    string.IsNullOrWhiteSpace(attachment.ContentType) ? "application/octet-stream" : attachment.ContentType,
                    bytes.Length,
                    bytes));
            }
            if (stored.ConversationId.HasValue && request.RelatedEntityId.HasValue && !string.IsNullOrWhiteSpace(request.RelatedEntityType))
            {
                var conversation = await db.Conversations.FirstOrDefaultAsync(x => x.Id == stored.ConversationId.Value && x.TenantId == tenant.TenantId.Value, ct);
                if (conversation is not null)
                {
                    var entityType = request.RelatedEntityType.Trim();
                    if (entityType.Equals("Quote", StringComparison.OrdinalIgnoreCase))
                        conversation.LinkDocument(request.RelatedEntityId, null, null);
                    else if (entityType.Equals("Order", StringComparison.OrdinalIgnoreCase))
                        conversation.LinkDocument(null, request.RelatedEntityId, null);
                    else if (entityType.Equals("Invoice", StringComparison.OrdinalIgnoreCase))
                        conversation.LinkDocument(null, null, request.RelatedEntityId);
                    else if (entityType.Equals("Customer", StringComparison.OrdinalIgnoreCase))
                        conversation.LinkCustomer(request.RelatedEntityId.Value);
                    else if (entityType.Equals("Lead", StringComparison.OrdinalIgnoreCase))
                        conversation.LinkLead(request.RelatedEntityId.Value);
                }
            }
            await db.SaveChangesAsync(ct);
            // Después de guardarlo en la bandeja: así, al leer la carpeta Enviados, se reconoce y no se duplica.
            var sentCopyProblem = await transport.SaveToSentAsync(account, mime, ct);
            if (sentCopyProblem is not null)
            {
                account.RecordError(sentCopyProblem, DateTime.UtcNow);
                await db.SaveChangesAsync(ct);
            }
            return Results.Ok(new { stored.Id, mime.MessageId, sentCopyProblem });
        });

        group.MapPost("/accounts/{id:guid}/sync", async (Guid id, CommunicationsDbContext db, ITenantContext tenant, MailSyncService mailSync, MailOAuthService oauth, ConversationService conversationService, CancellationToken ct) => {
            var account = await db.MailAccounts.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value && x.IsActive, ct);
            if (account is null || db.HiddenMailAccountIds.Contains(account.Id)) return Results.NotFound();
            // Recibir es de la casilla, no del usuario: sin esto no encontraría conversaciones que él no ve.
            db.HiddenMailAccountIds = [];
            try
            {
                await oauth.EnsureFreshAccessTokenAsync(account, ct);
                await db.SaveChangesAsync(ct);
                var added = await mailSync.SyncAccountAsync(db, conversationService, account, ct);
                return Results.Ok(new { received = added });
            }
            catch (Exception ex)
            {
                var detail = CommunicationsEndpointHelpers.FriendlyMailError(account, ex);
                account.RecordError(detail, DateTime.UtcNow);
                await db.SaveChangesAsync(ct);
                return Results.BadRequest(new { detail });
            }
        });

        group.MapGet("/messages", async (string? entityType, Guid? entityId, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var query = db.EmailMessages.AsNoTracking().Where(x => x.TenantId == tenant.TenantId.Value && !x.Redacted);
            if (!string.IsNullOrWhiteSpace(entityType)) query = query.Where(x => x.RelatedEntityType == entityType);
            if (entityId.HasValue) query = query.Where(x => x.RelatedEntityId == entityId);

            var msgs = await query.Include(x => x.Attachments).OrderByDescending(x => x.OccurredAtUtc).Take(200).ToListAsync(ct);
            return Results.Ok(msgs.Select(CommunicationsEndpointHelpers.MapMessageDto).ToList());
        });

        // Envíos de un documento: quién, cuándo, a quién y desde dónde. Lo ve quien ve el documento, aunque no lea esa casilla.
        group.MapGet("/messages/deliveries", async (string entityType, Guid entityId, CommunicationsDbContext db, ITenantContext tenant, IMailboxAccess access, CancellationToken ct) =>
        {
            if (MailDocuments.Find(entityType) is not { } document || !(await access.ForCurrentUserAsync(ct)).Sees(document)) return Results.NotFound();
            return Results.Ok(await db.EmailMessages.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant.TenantId.Value && x.RelatedEntityType == document.Type && x.RelatedEntityId == entityId
                    && x.Direction == EmailDirection.Outgoing && x.ChannelType == CommunicationChannelHelper.Email && !x.Redacted)
                .OrderByDescending(x => x.OccurredAtUtc).Take(50)
                .Select(x => new { x.Id, x.OccurredAtUtc, x.FromAddress, x.ToAddresses, x.SentByName }).ToListAsync(ct));
        });

        group.MapGet("/messages/{messageId:guid}/attachments/{attachmentId:guid}/download", async (Guid messageId, Guid attachmentId, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var att = await db.EmailAttachments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == attachmentId && x.EmailMessageId == messageId && x.TenantId == tenant.TenantId.Value, ct);
            if (att is null || !await db.EmailMessages.AnyAsync(x => x.Id == messageId, ct)) return Results.NotFound();
            return Results.File(att.Data, att.ContentType, att.FileName);
        });

        group.MapDelete("/messages/{id:guid}", async (Guid id, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var message = await db.EmailMessages.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (message is null) return Results.NotFound();
            db.Remove(message); await db.SaveChangesAsync(ct); return Results.NoContent();
        });

        group.MapGet("/conversations", async (string? channel, string? folder, string? search, Guid? customerId, Guid? assignedTo, string? status, Guid? opportunityId, Guid? mailAccountId, HttpContext http, CommunicationsDbContext db, ITenantContext tenant, ConversationService conversationService, CancellationToken ct) => {
            var tenantId = tenant.TenantId.Value;
            if (tenantId == Guid.Empty) return Results.Unauthorized();

            try
            {
                await conversationService.BackfillTenantAsync(db, tenantId, ct);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Communications] Error en backfill: {ex.Message}");
            }

            // Sin atender: horas hábiles configuradas sin respuesta nuestra (ConversationAttention).
            var slaCutoff = await ConversationAttention.CutoffForTenantAsync(db, tenantId, ct);
            var withoutDeadline = await ConversationAttention.MailboxesWithoutDeadlineAsync(db, tenantId, ct);
            var query = db.Conversations.AsNoTracking().Where(x => x.TenantId == tenantId);
            if (!string.IsNullOrWhiteSpace(channel) && !channel.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x => x.ChannelType == channel);
            }

            if (customerId.HasValue) query = query.Where(x => x.RelatedCustomerId == customerId);
            if (mailAccountId.HasValue) query = query.Where(x => x.MailAccountId == mailAccountId);
            if (opportunityId.HasValue) query = query.Where(x => x.RelatedOpportunityId == opportunityId);
            // Las descartadas no se listan salvo que se pidan explícitamente.
            if (!string.Equals(status, Conversation.DiscardedStatus, StringComparison.OrdinalIgnoreCase))
                query = query.Where(x => x.Status != Conversation.DiscardedStatus);
            if (assignedTo.HasValue) query = query.Where(x => x.AssignedToUserId == assignedTo);
            if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
                query = query.Where(x => x.Status == status);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                query = query.Where(x =>
                    x.ParticipantName.ToLower().Contains(term) ||
                    x.ParticipantId.ToLower().Contains(term) ||
                    (x.ParticipantEmail != null && x.ParticipantEmail.ToLower().Contains(term)) ||
                    (x.ParticipantPhone != null && x.ParticipantPhone.Contains(term)) ||
                    (x.LastMessagePreview != null && x.LastMessagePreview.ToLower().Contains(term)) ||
                    db.ConversationTags.Any(t => t.TenantId == tenantId && t.ConversationId == x.Id && t.NormalizedName.Contains(term)));
            }

            if (string.Equals(folder, "Mine", StringComparison.OrdinalIgnoreCase))
            {
                var userId = CommunicationsEndpointHelpers.GetAuthenticatedUserId(http);
                if (userId is null) return Results.Unauthorized();
                query = query.Where(c => c.AssignedToUserId == userId);
            }
            else if (string.Equals(folder, "Incoming", StringComparison.OrdinalIgnoreCase))
                query = query.Where(c => db.EmailMessages.Any(m => m.ConversationId == c.Id && m.Direction == EmailDirection.Incoming));
            else if (string.Equals(folder, "Outgoing", StringComparison.OrdinalIgnoreCase))
                query = query.Where(c => db.EmailMessages.Any(m => m.ConversationId == c.Id && m.Direction == EmailDirection.Outgoing));
            else if (string.Equals(folder, "Unassigned", StringComparison.OrdinalIgnoreCase))
                query = query.Where(c => c.AssignedToUserId == null);
            else if (string.Equals(folder, "Unlinked", StringComparison.OrdinalIgnoreCase))
                query = query.Where(c => c.RelatedCustomerId == null && c.RelatedLeadId == null);
            else if (string.Equals(folder, "NeedsResponse", StringComparison.OrdinalIgnoreCase))
                query = ConversationAttention.Unattended(query, slaCutoff, withoutDeadline);

            var conversations = await query
                .OrderByDescending(x => x.LastMessageAtUtc)
                .Take(200)
                .ToListAsync(ct);

            if (conversations.Count == 0)
            {
                return Results.Ok(Array.Empty<object>());
            }

            var conversationIds = conversations.Select(x => x.Id).ToList();
            var messageFlags = await db.EmailMessages.AsNoTracking()
                .Where(m => m.ConversationId != null && conversationIds.Contains(m.ConversationId.Value))
                .GroupBy(m => m.ConversationId!.Value)
                .Select(g => new
                {
                    ConversationId = g.Key,
                    HasIncoming = g.Any(m => m.Direction == EmailDirection.Incoming),
                    HasOutgoing = g.Any(m => m.Direction == EmailDirection.Outgoing)
                })
                .ToListAsync(ct);

            var flagsById = messageFlags.ToDictionary(x => x.ConversationId);
            var tags = await db.ConversationTags.AsNoTracking()
                .Where(x => x.TenantId == tenantId && conversationIds.Contains(x.ConversationId))
                .Select(x => new { x.ConversationId, x.Name })
                .ToListAsync(ct);
            var tagsById = tags.GroupBy(x => x.ConversationId)
                .ToDictionary(x => x.Key, x => x.Select(tag => tag.Name).OrderBy(name => name).ToArray());

            var result = conversations.Select(x =>
            {
                flagsById.TryGetValue(x.Id, out var flags);
                return new
                {
                    x.Id,
                    x.ChannelType,
                    x.MailAccountId,
                    x.ThreadKey,
                    x.ParticipantId,
                    x.ParticipantName,
                    x.ParticipantEmail,
                    x.ParticipantPhone,
                    x.LastMessagePreview,
                    x.LastMessageAtUtc,
                    x.UnreadCount,
                    x.RelatedLeadId,
                    x.RelatedCustomerId,
                    x.RelatedQuoteId,
                    x.RelatedOrderId,
                    x.RelatedInvoiceId,
                    x.RelatedOpportunityId,
                    x.Status,
                    x.AssignedToUserId,
                    x.SuggestionDismissed,
                    x.LastIncomingAtUtc,
                    x.AiCategory,
                    x.AiUrgency,
                    x.AiSummary,
                    Tags = tagsById.TryGetValue(x.Id, out var conversationTags) ? conversationTags : Array.Empty<string>(),
                    NeedsResponse = (x.MailAccountId == null || !withoutDeadline.Contains(x.MailAccountId.Value)) && x.LastIncomingAtUtc != null && x.LastIncomingAtUtc <= slaCutoff && (x.LastOutgoingAtUtc == null || x.LastOutgoingAtUtc < x.LastIncomingAtUtc) && x.Status != "resolved" && x.Status != "archived",
                    HasIncoming = flags?.HasIncoming ?? false,
                    HasOutgoing = flags?.HasOutgoing ?? false
                };
            }).ToList();

            return Results.Ok(result);
        });

        group.MapGet("/conversations/{id:guid}/messages", async (Guid id, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var tenantId = tenant.TenantId.Value;
            if (tenantId == Guid.Empty) return Results.Unauthorized();

            var conversation = await db.Conversations.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (conversation is null) return Results.NotFound();

            conversation.MarkRead();
            await db.SaveChangesAsync(ct);

            var msgs = await db.EmailMessages.AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.ConversationId == id && !x.Redacted)
                .Include(x => x.Attachments)
                .OrderBy(x => x.OccurredAtUtc)
                .ToListAsync(ct);

            return Results.Ok(msgs.Select(CommunicationsEndpointHelpers.MapMessageDto).ToList());
        });

        group.MapGet("/conversations/{id:guid}/notes", async (Guid id, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var tenantId = tenant.TenantId.Value;
            if (tenantId == Guid.Empty) return Results.Unauthorized();
            if (!await db.Conversations.AnyAsync(x => x.Id == id && x.TenantId == tenantId, ct)) return Results.NotFound();
            var notes = await db.ConversationNotes.AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.ConversationId == id)
                .OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id)
                .Select(x => new { x.Id, x.Body, x.AuthorUserId, x.CreatedAtUtc })
                .ToListAsync(ct);
            return Results.Ok(notes);
        });

        group.MapPost("/conversations/{id:guid}/notes", async (Guid id, AddConversationNoteRequest request, HttpContext http, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var tenantId = tenant.TenantId.Value;
            if (tenantId == Guid.Empty) return Results.Unauthorized();
            var authorUserId = CommunicationsEndpointHelpers.GetAuthenticatedUserId(http);
            if (authorUserId is null) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(request.Body) || request.Body.Trim().Length > 4000)
                return Results.BadRequest(new { detail = "La nota debe tener entre 1 y 4000 caracteres." });
            if (!await db.Conversations.AnyAsync(x => x.Id == id && x.TenantId == tenantId, ct)) return Results.NotFound();
            var note = ConversationNote.Create(tenantId, id, authorUserId.Value, request.Body);
            db.ConversationNotes.Add(note);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { note.Id, note.Body, note.AuthorUserId, note.CreatedAtUtc });
        });

        group.MapGet("/conversations/{id:guid}/tags", async (Guid id, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var tenantId = tenant.TenantId.Value;
            if (tenantId == Guid.Empty) return Results.Unauthorized();
            if (!await db.Conversations.AnyAsync(x => x.Id == id && x.TenantId == tenantId, ct)) return Results.NotFound();
            var tags = await db.ConversationTags.AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.ConversationId == id)
                .OrderBy(x => x.Name)
                .Select(x => new { x.Id, x.Name })
                .ToListAsync(ct);
            return Results.Ok(tags);
        });

        group.MapPost("/conversations/{id:guid}/tags", async (Guid id, AddConversationTagRequest request, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var tenantId = tenant.TenantId.Value;
            if (tenantId == Guid.Empty) return Results.Unauthorized();
            if (request.Name is null || ConversationTagService.Normalize(request.Name).Length is < 1 or > 32)
                return Results.BadRequest(new { detail = "La etiqueta debe tener entre 1 y 32 caracteres." });
            if (!await db.Conversations.AnyAsync(x => x.Id == id && x.TenantId == tenantId, ct)) return Results.NotFound();
            var tag = await ConversationTagService.AddAsync(db, tenantId, id, request.Name, ct);
            return Results.Ok(new { tag.Id, tag.Name });
        });

        group.MapDelete("/conversations/{id:guid}/tags/{tagId:guid}", async (Guid id, Guid tagId, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var tenantId = tenant.TenantId.Value;
            if (tenantId == Guid.Empty) return Results.Unauthorized();
            if (!await db.Conversations.AnyAsync(x => x.Id == id && x.TenantId == tenantId, ct)) return Results.NotFound();
            var tag = await db.ConversationTags.FirstOrDefaultAsync(x =>
                x.Id == tagId && x.ConversationId == id && x.TenantId == tenantId, ct);
            if (tag is null) return Results.NotFound();
            db.ConversationTags.Remove(tag);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapPost("/conversations/{id:guid}/link", async (Guid id, LinkConversationRequest request, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var tenantId = tenant.TenantId.Value;
            if (tenantId == Guid.Empty) return Results.Unauthorized();

            var conversation = await db.Conversations.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (conversation is null) return Results.NotFound();

            if (request.LeadId.HasValue) conversation.LinkLead(request.LeadId.Value);
            if (request.CustomerId.HasValue) conversation.LinkCustomer(request.CustomerId.Value);
            if (request.QuoteId.HasValue || request.OrderId.HasValue || request.InvoiceId.HasValue)
                conversation.LinkDocument(request.QuoteId, request.OrderId, request.InvoiceId);
            if (request.OpportunityId.HasValue) conversation.LinkOpportunity(request.OpportunityId.Value);
            await db.SaveChangesAsync(ct);

            return Results.Ok(new
            {
                success = true,
                relatedLeadId = conversation.RelatedLeadId,
                relatedCustomerId = conversation.RelatedCustomerId,
                relatedQuoteId = conversation.RelatedQuoteId,
                relatedOrderId = conversation.RelatedOrderId,
                relatedInvoiceId = conversation.RelatedInvoiceId,
                relatedOpportunityId = conversation.RelatedOpportunityId
            });
        });

        // Descartar: sale de la bandeja (no del teléfono) y se borra el contenido. Quedan solo
        // las marcas de cada mensaje para que la sincronización no los vuelva a traer.
        group.MapPost("/conversations/{id:guid}/discard", async (Guid id, DiscardConversationRequest? request, HttpContext http, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var tenantId = tenant.TenantId.Value;
            if (tenantId == Guid.Empty) return Results.Unauthorized();
            var actor = CommunicationsEndpointHelpers.GetAuthenticatedUserId(http) ?? Guid.Empty;

            var discarded = await ConversationWorkflowService.DiscardAsync(db, tenantId, id, actor, request?.IgnoreContact == true, ct);
            if (discarded is null) return Results.NotFound();
            return Results.Ok(new { success = true, discardedMessages = discarded });
        });

        group.MapGet("/conversations/{id:guid}/activities", async (Guid id, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var tenantId = tenant.TenantId.Value;
            if (tenantId == Guid.Empty) return Results.Unauthorized();
            if (!await db.Conversations.AnyAsync(x => x.Id == id && x.TenantId == tenantId, ct)) return Results.NotFound();
            var activities = await db.ConversationActivities.AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.ConversationId == id)
                .OrderBy(x => x.OccurredAtUtc).ThenBy(x => x.Id)
                .Select(x => new { x.Id, x.ActorUserId, x.Kind, x.PreviousValue, x.CurrentValue, x.OccurredAtUtc })
                .ToListAsync(ct);
            return Results.Ok(activities);
        });

        group.MapPost("/conversations/{id:guid}/assign", async (Guid id, AssignConversationRequest request, HttpContext http, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var tenantId = tenant.TenantId.Value;
            if (tenantId == Guid.Empty) return Results.Unauthorized();
            var actorUserId = CommunicationsEndpointHelpers.GetAuthenticatedUserId(http);
            if (actorUserId is null) return Results.Unauthorized();
            var conversation = await ConversationWorkflowService.AssignAsync(db, tenantId, id, actorUserId.Value, request.UserId, ct);
            if (conversation is null) return Results.NotFound();
            return Results.Ok(new { success = true, assignedToUserId = conversation.AssignedToUserId });
        });

        group.MapPost("/conversations/{id:guid}/status", async (Guid id, UpdateConversationStatusRequest request, HttpContext http, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var tenantId = tenant.TenantId.Value;
            if (tenantId == Guid.Empty) return Results.Unauthorized();
            var actorUserId = CommunicationsEndpointHelpers.GetAuthenticatedUserId(http);
            if (actorUserId is null) return Results.Unauthorized();
            var status = request.Status?.Trim().ToLowerInvariant();
            if (status is not ("open" or "pending" or "resolved" or "archived"))
                return Results.BadRequest(new { detail = "Estado de conversación inválido." });
            var conversation = await ConversationWorkflowService.SetStatusAsync(db, tenantId, id, actorUserId.Value, status, ct);
            if (conversation is null) return Results.NotFound();
            return Results.Ok(new { success = true, status = conversation.Status });
        });

        group.MapPost("/conversations/{id:guid}/dismiss-suggestion", async (Guid id, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var conversation = await db.Conversations.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (conversation is null) return Results.NotFound();
            conversation.DismissSuggestion();
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { success = true });
        });

        group.MapGet("/conversations/{id:guid}/suggested-matches", async (Guid id, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var tenantId = tenant.TenantId.Value;
            var conversation = await db.Conversations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (conversation is null) return Results.NotFound();

            var phone = conversation.ParticipantPhone ?? "";
            var email = (conversation.ParticipantEmail ?? "").Trim().ToLowerInvariant();
            var domain = ExtractCorporateDomainForSuggestions(email);
            var companyHint = ExtractCompanyHint(conversation.ParticipantName);

            if (string.IsNullOrWhiteSpace(phone) && string.IsNullOrWhiteSpace(email) && string.IsNullOrWhiteSpace(companyHint))
                return Results.Ok(Array.Empty<object>());

            var matches = await db.Database.SqlQueryRaw<CustomerMatchRow>(
                """
                SELECT DISTINCT c."Id", c."LegalName", c."TradeName", c.email AS "Email", c.phone AS "Phone", c.whatsapp AS "WhatsApp"
                FROM crm.customers c
                LEFT JOIN crm.customer_contacts cc ON cc.customer_id = c."Id"
                WHERE c."TenantId" = {0} AND c."IsCustomer" = true AND c.deleted_at_utc IS NULL
                AND (
                    ({1} <> '' AND (
                        c.phone = {1} OR c.whatsapp = {1}
                        OR (LENGTH({1}) >= 8 AND (c.phone LIKE '%' || RIGHT({1}, 8) OR c.whatsapp LIKE '%' || RIGHT({1}, 8)))
                        OR cc.phone = {1} OR cc.whatsapp = {1}
                    ))
                    OR ({2} <> '' AND (LOWER(c.email) = {2} OR LOWER(cc.email) = {2}))
                    OR ({3} <> '' AND (LOWER(c.email) LIKE '%@' || {3} OR LOWER(cc.email) LIKE '%@' || {3}))
                    OR ({4} <> '' AND (LOWER(c."LegalName") LIKE '%' || {4} || '%' OR LOWER(COALESCE(c."TradeName", '')) LIKE '%' || {4} || '%'))
                )
                LIMIT 5
                """,
                tenantId, phone, email, domain ?? "", companyHint ?? "").ToListAsync(ct);

            return Results.Ok(matches);
        });

        group.MapGet("/notifications/summary", async (CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var tenantId = tenant.TenantId.Value;
            if (tenantId == Guid.Empty) return Results.Unauthorized();

            // Sin atender: horas hábiles configuradas sin respuesta nuestra (ConversationAttention).
            var slaCutoff = await ConversationAttention.CutoffForTenantAsync(db, tenantId, ct);
            var withoutDeadline = await ConversationAttention.MailboxesWithoutDeadlineAsync(db, tenantId, ct);
            var unreadTotal = await db.Conversations.Where(x => x.TenantId == tenantId && x.Status != Conversation.DiscardedStatus).SumAsync(x => x.UnreadCount, ct);
            var needsResponseCount = await ConversationAttention.Unattended(db.Conversations.Where(x => x.TenantId == tenantId), slaCutoff, withoutDeadline).CountAsync(ct);

            var recent = await db.Conversations.AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.Status != Conversation.DiscardedStatus && (x.UnreadCount > 0 ||
                    ((x.MailAccountId == null || !withoutDeadline.Contains(x.MailAccountId.Value)) && x.LastIncomingAtUtc != null && x.LastIncomingAtUtc <= slaCutoff && (x.LastOutgoingAtUtc == null || x.LastOutgoingAtUtc < x.LastIncomingAtUtc) && x.Status != "resolved" && x.Status != "archived")))
                .OrderByDescending(x => x.LastMessageAtUtc)
                .Take(8)
                .Select(x => new {
                    x.Id,
                    x.ParticipantName,
                    x.ParticipantId,
                    x.ChannelType,
                    x.LastMessagePreview,
                    x.UnreadCount,
                    x.LastMessageAtUtc,
                    NeedsResponse = (x.MailAccountId == null || !withoutDeadline.Contains(x.MailAccountId.Value)) && x.LastIncomingAtUtc != null && x.LastIncomingAtUtc <= slaCutoff && (x.LastOutgoingAtUtc == null || x.LastOutgoingAtUtc < x.LastIncomingAtUtc) && x.Status != "resolved" && x.Status != "archived"
                })
                .ToListAsync(ct);

            return Results.Ok(new { unreadTotal, needsResponseCount, recent });
        });

        group.MapGet("/templates", async (CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) =>
            Results.Ok(await db.ReplyTemplates.AsNoTracking().Where(x => x.TenantId == tenant.TenantId.Value).OrderBy(x => x.Name).ToListAsync(ct)));

        group.MapPost("/templates", async (SaveReplyTemplateRequest request, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Body))
                return Results.BadRequest(new { detail = "Nombre y contenido son obligatorios." });

            MessageReplyTemplate template;
            if (request.Id.HasValue)
            {
                var existing = await db.ReplyTemplates.FirstOrDefaultAsync(x => x.Id == request.Id && x.TenantId == tenant.TenantId.Value, ct);
                if (existing is null) return Results.NotFound();
                existing.Update(request.Name, request.Body, request.ChannelType);
                await db.SaveChangesAsync(ct);
                return Results.Ok(new { existing.Id });
            }

            template = MessageReplyTemplate.Create(tenant.TenantId.Value, request.Name, request.Body, request.ChannelType);
            db.ReplyTemplates.Add(template);

            await db.SaveChangesAsync(ct);
            return Results.Ok(new { template.Id });
        });

        group.MapDelete("/templates/{id:guid}", async (Guid id, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var template = await db.ReplyTemplates.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId.Value, ct);
            if (template is null) return Results.NotFound();
            db.ReplyTemplates.Remove(template);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapPost("/media/upload", async (HttpRequest request, CommunicationsDbContext db, ITenantContext tenant, IConfiguration configuration, CancellationToken ct) => {
            if (!request.HasFormContentType) return Results.BadRequest(new { detail = "Se requiere multipart/form-data." });
            var form = await request.ReadFormAsync(ct);
            var file = form.Files.FirstOrDefault();
            if (file is null || file.Length == 0) return Results.BadRequest(new { detail = "Archivo vacío." });

            using var ms = new MemoryStream();
            await file.CopyToAsync(ms, ct);
            var stored = StoredMedia.Create(tenant.TenantId.Value, file.FileName, file.ContentType ?? "application/octet-stream", ms.ToArray());
            db.StoredMedia.Add(stored);
            await db.SaveChangesAsync(ct);
            var secret = configuration["Jwt:Secret"] ?? configuration["JWT_SECRET"] ?? Environment.GetEnvironmentVariable("JWT_SECRET") ?? "";
            var access = MediaAccessTokens.Create(stored.Id, secret, TimeSpan.FromHours(12));
            return Results.Ok(new { mediaId = stored.Id, publicUrl = $"/api/communications/public/media/{stored.Id}?token={access}" });
        }).DisableAntiforgery();

        group.MapPost("/conversations/{id:guid}/mark-read", async (Guid id, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var tenantId = tenant.TenantId.Value;
            if (tenantId == Guid.Empty) return Results.Unauthorized();

            var conversation = await db.Conversations.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (conversation is null) return Results.NotFound();

            conversation.MarkRead();
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { success = true });
        });

        group.MapDelete("/conversations/{id:guid}", async (Guid id, CommunicationsDbContext db, ITenantContext tenant, CancellationToken ct) => {
            var tenantId = tenant.TenantId.Value;
            if (tenantId == Guid.Empty) return Results.Unauthorized();

            var conversation = await db.Conversations.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (conversation is null) return Results.NotFound();

            var messages = await db.EmailMessages.Where(x => x.TenantId == tenantId && x.ConversationId == id).ToListAsync(ct);
            db.EmailMessages.RemoveRange(messages);
            db.Conversations.Remove(conversation);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        return group;
    }

    private static string? ExtractCorporateDomainForSuggestions(string email) =>
        PublicEmailDomains.ExtractCorporateDomain(email);

    private static string? ExtractCompanyHint(string? participantName)
    {
        if (string.IsNullOrWhiteSpace(participantName)) return null;
        var raw = participantName.Contains('·')
            ? participantName.Split('·').Last().Trim()
            : participantName.Trim();
        if (raw.Length < 4 || raw.Contains('@')) return null;
        return raw.ToLowerInvariant();
    }
}
