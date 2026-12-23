using System.Linq;
using LealControl.BuildingBlocks.Persistence;
using System.Threading;
using System.Threading.Tasks;
using LealControl.Modules.Communications.Infrastructure.Domain;
using LealControl.Modules.Communications.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Communications.Infrastructure.Persistence;

public sealed class CommunicationsDbContext(DbContextOptions<CommunicationsDbContext> options) : DbContext(options)
{
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        DropAttachmentsOfRedactedMessages();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        DropAttachmentsOfRedactedMessages();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    // Un mensaje de una conversación descartada se guarda sin contenido: tampoco sus adjuntos,
    // los agregue quien los agregue (sincronización de correo o Meta).
    private void DropAttachmentsOfRedactedMessages()
    {
        var redacted = ChangeTracker.Entries<EmailMessage>()
            .Where(e => e.Entity.Redacted)
            .Select(e => e.Entity.Id)
            .ToHashSet();
        if (redacted.Count == 0) return;
        foreach (var entry in ChangeTracker.Entries<EmailAttachment>()
                     .Where(e => e.State == EntityState.Added && redacted.Contains(e.Entity.EmailMessageId))
                     .ToList())
            entry.State = EntityState.Detached;
    }

    public const string Schema = "communications";

    /// <summary>Casillas que no ve el usuario del pedido (MailboxVisibilityFilter). Vacío en los procesos automáticos.</summary>
    public Guid[] HiddenMailAccountIds { get; set; } = [];

    public DbSet<MailAccount> MailAccounts => Set<MailAccount>();
    public DbSet<EmailMessage> EmailMessages => Set<EmailMessage>();
    public DbSet<EmailAttachment> EmailAttachments => Set<EmailAttachment>();
    public DbSet<MetaChannelConnection> MetaConnections => Set<MetaChannelConnection>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ConversationNote> ConversationNotes => Set<ConversationNote>();
    public DbSet<ConversationTag> ConversationTags => Set<ConversationTag>();
    public DbSet<ConversationActivity> ConversationActivities => Set<ConversationActivity>();
    public DbSet<MessageReplyTemplate> ReplyTemplates => Set<MessageReplyTemplate>();
    public DbSet<StoredMedia> StoredMedia => Set<StoredMedia>();
    public DbSet<DocumentSender> DocumentSenders => Set<DocumentSender>();
    public DbSet<CommunicationSettings> Settings => Set<CommunicationSettings>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<MetaChannelConnection>(b => {
            b.ToTable("meta_channel_connections"); b.HasKey(x => x.Id);
            b.Property(x => x.ChannelType).HasMaxLength(50);
            b.Property(x => x.PageId).HasMaxLength(100);
            b.Property(x => x.PageName).HasMaxLength(200);
            b.Property(x => x.InstagramAccountId).HasMaxLength(100);
            b.Property(x => x.InstagramUsername).HasMaxLength(200);
            b.Property(x => x.PageAccessToken).HasColumnType("text");
            b.Property(x => x.VerifyToken).HasMaxLength(100);
            b.Property(x => x.LastError).HasMaxLength(2000);
            b.HasIndex(x => new { x.TenantId, x.ChannelType }).IsUnique();
        });
        modelBuilder.Entity<MailAccount>(b => {
            b.ToTable("mail_accounts"); b.HasKey(x => x.Id);
            b.Property(x => x.Use).HasConversion<string>().HasMaxLength(30);
            b.Property(x => x.Provider).HasConversion<string>(); b.Property(x => x.AuthMode).HasConversion<string>();
            b.Property(x => x.DisplayName).HasMaxLength(160); b.Property(x => x.EmailAddress).HasMaxLength(320);
            b.Property(x => x.ProtectedSecret).HasColumnType("text");
            b.Property(x => x.ProtectedRefreshToken).HasColumnType("text");
            b.Property(x => x.Signature).HasColumnType("text");
            b.Property(x => x.SignatureLogoUrl).HasColumnType("text");
            b.Property(x => x.AutoSyncEnabled).HasDefaultValue(false);
            b.Property(x => x.IncomingFolders).HasMaxLength(500).HasDefaultValue(MailAccount.DefaultIncomingFolder);
            b.Property(x => x.SentFolder).HasMaxLength(200);
            b.Property(x => x.ReadersChangedBy).HasMaxLength(200);
            b.Ignore(x => x.IncomingFolderList);
            b.HasIndex(x => new { x.TenantId, x.EmailAddress }).IsUnique();
        });
        modelBuilder.Entity<DocumentSender>(b => {
            b.ToTable("document_senders"); b.HasKey(x => new { x.TenantId, x.DocumentType });
            b.Property(x => x.DocumentType).HasMaxLength(40);
        });
        modelBuilder.Entity<CommunicationSettings>(b => {
            b.ToTable("settings"); b.HasKey(x => x.TenantId);
        });
        modelBuilder.Entity<EmailMessage>(b => {
            b.ToTable("email_messages"); b.HasKey(x => x.Id);
            b.Property(x => x.Direction).HasConversion<string>(); b.Property(x => x.BodyPreview).HasMaxLength(2000);
            b.Property(x => x.BodyHtml).HasColumnType("text");
            b.Property(x => x.ChannelType).HasMaxLength(50).HasDefaultValue("email");
            b.Property(x => x.Redacted).HasDefaultValue(false);
            b.Property(x => x.SentByName).HasMaxLength(200);
            // El mismo mail puede llegar a casillas de distinto uso: cada una guarda el suyo.
            b.HasIndex(x => new { x.TenantId, x.MailAccountId, x.InternetMessageId }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.InternetMessageId }).HasDatabaseName("IX_email_messages_TenantId_MessageId");
            b.HasQueryFilter(x => x.ChannelType != CommunicationChannelHelper.Email || !HiddenMailAccountIds.Contains(x.MailAccountId));
            b.HasIndex(x => new { x.TenantId, x.ThreadKey });
            b.HasIndex(x => new { x.TenantId, x.ConversationId });
            b.HasMany(x => x.Attachments).WithOne().HasForeignKey(x => x.EmailMessageId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Conversation>(b => {
            b.ToTable("conversations"); b.HasKey(x => x.Id);
            b.HasQueryFilter(x => x.MailAccountId == null || !HiddenMailAccountIds.Contains(x.MailAccountId.Value));
            b.Property(x => x.ChannelType).HasMaxLength(50).IsRequired();
            b.Property(x => x.ThreadKey).HasMaxLength(120).IsRequired();
            b.Property(x => x.ParticipantId).HasMaxLength(320).IsRequired();
            b.Property(x => x.ParticipantName).HasMaxLength(320).IsRequired();
            b.Property(x => x.ParticipantEmail).HasMaxLength(320);
            b.Property(x => x.ParticipantPhone).HasMaxLength(50);
            b.Property(x => x.LastMessagePreview).HasMaxLength(500);
            b.HasIndex(x => new { x.TenantId, x.ThreadKey }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.LastMessageAtUtc });
            b.HasIndex(x => new { x.TenantId, x.ChannelType });
            b.Property(x => x.Status).HasMaxLength(20).HasDefaultValue("open");
            b.Property(x => x.AssignedToUserId);
            b.Property(x => x.SuggestionDismissed).HasDefaultValue(false);
            b.Property(x => x.LastIncomingAtUtc);
            b.Property(x => x.LastOutgoingAtUtc);
            b.Property(x => x.AiCategory).HasMaxLength(40);
            b.Property(x => x.AiUrgency);
            b.Property(x => x.AiSummary).HasMaxLength(300);
            b.Property(x => x.AiReadAtUtc);
            b.Property(x => x.RelatedOpportunityId);
            b.Property(x => x.IgnoreParticipant).HasDefaultValue(false);
            b.HasIndex(x => new { x.TenantId, x.RelatedOpportunityId });
        });
        modelBuilder.Entity<ConversationNote>(b => {
            b.ToTable("conversation_notes"); b.HasKey(x => x.Id);
            b.Property(x => x.Body).HasMaxLength(4000).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.ConversationId, x.CreatedAtUtc });
            b.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ConversationTag>(b => {
            b.ToTable("conversation_tags"); b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(32).IsRequired();
            b.Property(x => x.NormalizedName).HasMaxLength(32).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.ConversationId, x.NormalizedName }).IsUnique();
            b.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ConversationActivity>(b => {
            b.ToTable("conversation_activities"); b.HasKey(x => x.Id);
            b.Property(x => x.Kind).HasMaxLength(20).IsRequired();
            b.Property(x => x.PreviousValue).HasMaxLength(100);
            b.Property(x => x.CurrentValue).HasMaxLength(100);
            b.HasIndex(x => new { x.TenantId, x.ConversationId, x.OccurredAtUtc });
            b.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<MessageReplyTemplate>(b => {
            b.ToTable("message_reply_templates"); b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(120).IsRequired();
            b.Property(x => x.Body).HasColumnType("text").IsRequired();
            b.Property(x => x.ChannelType).HasMaxLength(50);
            b.HasIndex(x => new { x.TenantId, x.Name });
        });
        modelBuilder.Entity<StoredMedia>(b => {
            b.ToTable("stored_media"); b.HasKey(x => x.Id);
            b.Property(x => x.FileName).HasMaxLength(300).IsRequired();
            b.Property(x => x.ContentType).HasMaxLength(150).IsRequired();
            b.Property(x => x.Data).HasColumnType("bytea").IsRequired();
            b.HasIndex(x => new { x.TenantId, x.CreatedAtUtc });
        });
        modelBuilder.Entity<EmailAttachment>(b => {
            b.ToTable("email_attachments"); b.HasKey(x => x.Id);
            b.Property(x => x.FileName).HasMaxLength(300).IsRequired();
            b.Property(x => x.ContentType).HasMaxLength(150).IsRequired();
            b.Property(x => x.ContentId).HasMaxLength(200);
            b.Property(x => x.Data).HasColumnType("bytea").IsRequired();
            b.HasIndex(x => new { x.TenantId, x.EmailMessageId });
        });
    }

    public Task EnsureTablesCreatedAsync(CancellationToken cancellationToken = default) =>
        SchemaInitializationGate.RunOnceAsync(this, "communications", EnsureTablesCreatedCoreAsync);

    private async Task EnsureTablesCreatedCoreAsync(CancellationToken cancellationToken = default)
    {
        var sql = @"
            CREATE SCHEMA IF NOT EXISTS communications;

            CREATE TABLE IF NOT EXISTS communications.mail_accounts (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""Provider"" character varying(50) NOT NULL,
                ""AuthMode"" character varying(50) NOT NULL,
                ""DisplayName"" character varying(160) NOT NULL,
                ""EmailAddress"" character varying(320) NOT NULL,
                ""ImapHost"" character varying(200) NOT NULL,
                ""ImapPort"" integer NOT NULL,
                ""ImapUseSsl"" boolean NOT NULL,
                ""SmtpHost"" character varying(200) NOT NULL,
                ""SmtpPort"" integer NOT NULL,
                ""SmtpUseSsl"" boolean NOT NULL,
                ""Username"" character varying(200) NOT NULL,
                ""ProtectedSecret"" text NOT NULL,
                ""IsActive"" boolean NOT NULL DEFAULT true,
                ""AutoSyncEnabled"" boolean NOT NULL DEFAULT false,
                ""IsDefaultSender"" boolean NOT NULL DEFAULT false,
                ""LastSyncAtUtc"" timestamp with time zone,
                ""LastError"" character varying(1000),
                ""CreatedAtUtc"" timestamp with time zone NOT NULL,
                ""UpdatedAtUtc"" timestamp with time zone NOT NULL
            );

            ALTER TABLE communications.mail_accounts ADD COLUMN IF NOT EXISTS ""AutoSyncEnabled"" boolean NOT NULL DEFAULT false;
            ALTER TABLE communications.mail_accounts ADD COLUMN IF NOT EXISTS ""Signature"" text;
            ALTER TABLE communications.mail_accounts ADD COLUMN IF NOT EXISTS ""SignatureLogoUrl"" text;
            ALTER TABLE communications.mail_accounts ADD COLUMN IF NOT EXISTS ""ProtectedRefreshToken"" text;
            ALTER TABLE communications.mail_accounts ADD COLUMN IF NOT EXISTS ""OAuthAccessTokenExpiresAtUtc"" timestamp with time zone;
            ALTER TABLE communications.mail_accounts ADD COLUMN IF NOT EXISTS ""OAuthConnectedAtUtc"" timestamp with time zone;

            CREATE TABLE IF NOT EXISTS communications.email_messages (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""MailAccountId"" uuid NOT NULL,
                ""InternetMessageId"" character varying(250) NOT NULL,
                ""InReplyTo"" character varying(250),
                ""ThreadKey"" character varying(100) NOT NULL,
                ""Direction"" character varying(50) NOT NULL,
                ""Subject"" character varying(500) NOT NULL,
                ""FromAddress"" character varying(320) NOT NULL,
                ""ToAddresses"" text NOT NULL,
                ""BodyPreview"" character varying(2000) NOT NULL,
                ""BodyHtml"" text,
                ""OccurredAtUtc"" timestamp with time zone NOT NULL,
                ""RelatedEntityType"" character varying(100),
                ""RelatedEntityId"" uuid,
                ""ChannelType"" character varying(50) NOT NULL DEFAULT 'email'
            );

            CREATE TABLE IF NOT EXISTS communications.email_attachments (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""EmailMessageId"" uuid NOT NULL REFERENCES communications.email_messages(""Id"") ON DELETE CASCADE,
                ""FileName"" character varying(300) NOT NULL,
                ""ContentType"" character varying(150) NOT NULL,
                ""SizeBytes"" bigint NOT NULL,
                ""ContentId"" character varying(200),
                ""IsInline"" boolean NOT NULL DEFAULT false,
                ""Data"" bytea NOT NULL
            );

            CREATE TABLE IF NOT EXISTS communications.meta_channel_connections (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""ChannelType"" character varying(50) NOT NULL,
                ""PageId"" character varying(100),
                ""PageName"" character varying(200),
                ""InstagramAccountId"" character varying(100),
                ""InstagramUsername"" character varying(200),
                ""PageAccessToken"" text,
                ""VerifyToken"" character varying(100) NOT NULL,
                ""IsConnected"" boolean NOT NULL DEFAULT false,
                ""ConnectedAtUtc"" timestamp with time zone,
                ""LastSyncAtUtc"" timestamp with time zone,
                ""LastError"" character varying(2000),
                ""UpdatedAtUtc"" timestamp with time zone NOT NULL
            );

            CREATE UNIQUE INDEX IF NOT EXISTS ""IX_meta_channel_connections_TenantId_ChannelType"" ON communications.meta_channel_connections (""TenantId"", ""ChannelType"");
            CREATE INDEX IF NOT EXISTS ""IX_email_attachments_EmailMessageId"" ON communications.email_attachments (""EmailMessageId"");

            ALTER TABLE communications.email_messages ADD COLUMN IF NOT EXISTS ""ChannelType"" character varying(50) NOT NULL DEFAULT 'email';
            ALTER TABLE communications.meta_channel_connections ADD COLUMN IF NOT EXISTS ""LastSyncAtUtc"" timestamp with time zone;
            ALTER TABLE communications.meta_channel_connections ADD COLUMN IF NOT EXISTS ""LastError"" character varying(2000);

            UPDATE communications.email_messages SET ""ThreadKey"" = REPLACE(""ThreadKey"", 'meta_ig_', 'ig_') WHERE ""ThreadKey"" LIKE 'meta_ig_%';
            UPDATE communications.email_messages SET ""ThreadKey"" = REPLACE(""ThreadKey"", 'meta_fb_', 'fb_') WHERE ""ThreadKey"" LIKE 'meta_fb_%';
            UPDATE communications.email_messages SET ""ChannelType"" = 'instagram' WHERE ""ChannelType"" = 'email' AND (""ThreadKey"" LIKE 'ig_%' OR ""InternetMessageId"" LIKE 'meta_ig_%');
            UPDATE communications.email_messages SET ""ChannelType"" = 'facebook' WHERE ""ChannelType"" = 'email' AND (""ThreadKey"" LIKE 'fb_%' OR ""InternetMessageId"" LIKE 'meta_fb_%');

            CREATE TABLE IF NOT EXISTS communications.conversations (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""ChannelType"" character varying(50) NOT NULL,
                ""ThreadKey"" character varying(120) NOT NULL,
                ""ParticipantId"" character varying(320) NOT NULL,
                ""ParticipantName"" character varying(320) NOT NULL,
                ""ParticipantEmail"" character varying(320),
                ""ParticipantPhone"" character varying(50),
                ""LastMessagePreview"" character varying(500),
                ""LastMessageAtUtc"" timestamp with time zone NOT NULL,
                ""UnreadCount"" integer NOT NULL DEFAULT 0,
                ""RelatedLeadId"" uuid,
                ""RelatedCustomerId"" uuid,
                ""CreatedAtUtc"" timestamp with time zone NOT NULL,
                ""UpdatedAtUtc"" timestamp with time zone NOT NULL
            );

            ALTER TABLE communications.email_messages ADD COLUMN IF NOT EXISTS ""ConversationId"" uuid;

            CREATE UNIQUE INDEX IF NOT EXISTS ""IX_conversations_TenantId_ThreadKey"" ON communications.conversations (""TenantId"", ""ThreadKey"");
            CREATE INDEX IF NOT EXISTS ""IX_conversations_TenantId_LastMessageAtUtc"" ON communications.conversations (""TenantId"", ""LastMessageAtUtc"");
            CREATE INDEX IF NOT EXISTS ""IX_email_messages_TenantId_ConversationId"" ON communications.email_messages (""TenantId"", ""ConversationId"");

            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""Status"" character varying(20) NOT NULL DEFAULT 'open';
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""AssignedToUserId"" uuid;
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""SuggestionDismissed"" boolean NOT NULL DEFAULT false;
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""LastIncomingAtUtc"" timestamp with time zone;
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""LastOutgoingAtUtc"" timestamp with time zone;
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""AiCategory"" character varying(40);
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""AiUrgency"" integer;
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""AiSummary"" character varying(300);
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""AiLastTrace"" text;
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""AiMissingInfo"" text;
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""AiQuoteDeadlineUtc"" timestamp with time zone;
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""AiPurchaseConfirmationJson"" text;
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""AiReadAtUtc"" timestamp with time zone;
            ALTER TABLE communications.mail_accounts ADD COLUMN IF NOT EXISTS ""IncomingFolders"" character varying(500) NOT NULL DEFAULT 'INBOX';
            ALTER TABLE communications.mail_accounts ADD COLUMN IF NOT EXISTS ""SentFolder"" character varying(200);
            CREATE TABLE IF NOT EXISTS communications.settings (
                ""TenantId"" uuid PRIMARY KEY,
                ""UnattendedAfterHours"" integer NOT NULL DEFAULT 24,
                ""UpdatedAtUtc"" timestamp with time zone NOT NULL
            );
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""RelatedQuoteId"" uuid;
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""RelatedOrderId"" uuid;
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""RelatedInvoiceId"" uuid;
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""RelatedOpportunityId"" uuid;
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""IgnoreParticipant"" boolean NOT NULL DEFAULT false;
            CREATE INDEX IF NOT EXISTS ""IX_conversations_TenantId_RelatedOpportunityId"" ON communications.conversations (""TenantId"", ""RelatedOpportunityId"");
            ALTER TABLE communications.email_messages ADD COLUMN IF NOT EXISTS ""Redacted"" boolean NOT NULL DEFAULT false;

            CREATE TABLE IF NOT EXISTS communications.conversation_notes (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""ConversationId"" uuid NOT NULL REFERENCES communications.conversations(""Id"") ON DELETE CASCADE,
                ""AuthorUserId"" uuid NOT NULL,
                ""Body"" character varying(4000) NOT NULL,
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ""IX_conversation_notes_TenantId_ConversationId_CreatedAtUtc""
                ON communications.conversation_notes (""TenantId"", ""ConversationId"", ""CreatedAtUtc"");

            CREATE TABLE IF NOT EXISTS communications.conversation_tags (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""ConversationId"" uuid NOT NULL REFERENCES communications.conversations(""Id"") ON DELETE CASCADE,
                ""Name"" character varying(32) NOT NULL,
                ""NormalizedName"" character varying(32) NOT NULL,
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ""IX_conversation_tags_TenantId_ConversationId_NormalizedName""
                ON communications.conversation_tags (""TenantId"", ""ConversationId"", ""NormalizedName"");

            CREATE TABLE IF NOT EXISTS communications.conversation_activities (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""ConversationId"" uuid NOT NULL REFERENCES communications.conversations(""Id"") ON DELETE CASCADE,
                ""ActorUserId"" uuid NOT NULL,
                ""Kind"" character varying(20) NOT NULL,
                ""PreviousValue"" character varying(100),
                ""CurrentValue"" character varying(100),
                ""OccurredAtUtc"" timestamp with time zone NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ""IX_conversation_activities_TenantId_ConversationId_OccurredAtUtc""
                ON communications.conversation_activities (""TenantId"", ""ConversationId"", ""OccurredAtUtc"");

            CREATE TABLE IF NOT EXISTS communications.message_reply_templates (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""Name"" character varying(120) NOT NULL,
                ""Body"" text NOT NULL,
                ""ChannelType"" character varying(50),
                ""CreatedAtUtc"" timestamp with time zone NOT NULL,
                ""UpdatedAtUtc"" timestamp with time zone NOT NULL
            );

            CREATE TABLE IF NOT EXISTS communications.stored_media (
                ""Id"" uuid PRIMARY KEY,
                ""TenantId"" uuid NOT NULL,
                ""FileName"" character varying(300) NOT NULL,
                ""ContentType"" character varying(150) NOT NULL,
                ""Data"" bytea NOT NULL,
                ""CreatedAtUtc"" timestamp with time zone NOT NULL
            );

            -- WhatsApp por Evolution API se dio de baja (13/10/2026): sin líneas ni historial.
            -- Los mensajes de WhatsApp usaban la tabla de correos con hilos wa_; sus adjuntos,
            -- notas, etiquetas y actividad se borran en cascada.
            DROP TABLE IF EXISTS communications.whatsapp_connections;
            DELETE FROM communications.email_messages
            WHERE ""ChannelType"" = 'whatsapp' OR ""ThreadKey"" LIKE 'wa\_%' OR ""InternetMessageId"" LIKE 'wa\_%'
               OR ""ConversationId"" IN (SELECT ""Id"" FROM communications.conversations WHERE ""ChannelType"" = 'whatsapp');
            DELETE FROM communications.conversations WHERE ""ChannelType"" = 'whatsapp' OR ""ThreadKey"" LIKE 'wa\_%';
            UPDATE communications.message_reply_templates SET ""ChannelType"" = NULL WHERE ""ChannelType"" = 'whatsapp';

            UPDATE communications.conversations c
            SET ""LastIncomingAtUtc"" = sub.max_ts
            FROM (
                SELECT ""ConversationId"", MAX(""OccurredAtUtc"") AS max_ts
                FROM communications.email_messages
                WHERE ""Direction"" = 'Incoming' AND ""ConversationId"" IS NOT NULL
                GROUP BY ""ConversationId""
            ) sub
            WHERE c.""Id"" = sub.""ConversationId"" AND c.""LastIncomingAtUtc"" IS NULL;

            UPDATE communications.conversations c
            SET ""LastOutgoingAtUtc"" = sub.max_ts
            FROM (
                SELECT ""ConversationId"", MAX(""OccurredAtUtc"") AS max_ts
                FROM communications.email_messages
                WHERE ""Direction"" = 'Outgoing' AND ""ConversationId"" IS NOT NULL
                GROUP BY ""ConversationId""
            ) sub
            WHERE c.""Id"" = sub.""ConversationId"" AND c.""LastOutgoingAtUtc"" IS NULL;

            -- Uso de cada casilla (plan 70, 2.1). Las que ya estaban toman el suyo por la dirección; después se cambia en la configuración.
            ALTER TABLE communications.mail_accounts ADD COLUMN IF NOT EXISTS ""Use"" character varying(30);
            UPDATE communications.mail_accounts SET ""Use"" = CASE split_part(lower(""EmailAddress""), '@', 1)
                WHEN 'servicios' THEN 'Service' WHEN 'servicio' THEN 'Service'
                WHEN 'admin' THEN 'Administration' WHEN 'administracion' THEN 'Administration'
                WHEN 'metrologia' THEN 'Metrology' WHEN 'rrhh' THEN 'HumanResources' WHEN 'gerencia' THEN 'Management'
                ELSE 'Commercial' END
            WHERE ""Use"" IS NULL;
            ALTER TABLE communications.mail_accounts ALTER COLUMN ""Use"" SET NOT NULL;

            -- La casilla de cada conversación. Si ya mezclaba varias, queda en la que no es comercial (la más reservada).
            ALTER TABLE communications.conversations ADD COLUMN IF NOT EXISTS ""MailAccountId"" uuid;
            UPDATE communications.conversations c SET ""MailAccountId"" = m.""MailAccountId""
            FROM (
                SELECT DISTINCT ON (e.""ConversationId"") e.""ConversationId"", e.""MailAccountId""
                FROM communications.email_messages e
                JOIN communications.mail_accounts a ON a.""Id"" = e.""MailAccountId""
                JOIN communications.conversations p ON p.""Id"" = e.""ConversationId"" AND p.""MailAccountId"" IS NULL AND p.""ChannelType"" = 'email'
                ORDER BY e.""ConversationId"", (a.""Use"" = 'Commercial'), e.""OccurredAtUtc"" DESC
            ) m
            WHERE c.""Id"" = m.""ConversationId"" AND c.""MailAccountId"" IS NULL;

            -- Lectores elegidos por casilla (null = según el área), casilla de salida por documento y quién mandó cada mail.
            ALTER TABLE communications.mail_accounts ADD COLUMN IF NOT EXISTS ""ReaderUserIds"" uuid[];
            ALTER TABLE communications.mail_accounts ADD COLUMN IF NOT EXISTS ""ReadersChangedBy"" character varying(200);
            ALTER TABLE communications.mail_accounts ADD COLUMN IF NOT EXISTS ""ReadersChangedAtUtc"" timestamp with time zone;
            CREATE TABLE IF NOT EXISTS communications.document_senders (
                ""TenantId"" uuid NOT NULL,
                ""DocumentType"" character varying(40) NOT NULL,
                ""MailAccountId"" uuid NOT NULL REFERENCES communications.mail_accounts (""Id"") ON DELETE CASCADE,
                PRIMARY KEY (""TenantId"", ""DocumentType"")
            );
            ALTER TABLE communications.email_messages ADD COLUMN IF NOT EXISTS ""SentByUserId"" uuid;
            ALTER TABLE communications.email_messages ADD COLUMN IF NOT EXISTS ""SentByName"" character varying(200);
            CREATE INDEX IF NOT EXISTS ""IX_email_messages_TenantId_RelatedEntityId"" ON communications.email_messages (""TenantId"", ""RelatedEntityId"");

            -- El mismo mail en dos casillas de distinto uso se guarda en las dos.
            DROP INDEX IF EXISTS communications.""IX_email_messages_TenantId_InternetMessageId"";
            CREATE INDEX IF NOT EXISTS ""IX_email_messages_TenantId_MessageId"" ON communications.email_messages (""TenantId"", ""InternetMessageId"");
            DO $$ BEGIN
                IF NOT EXISTS (SELECT 1 FROM communications.email_messages GROUP BY ""TenantId"", ""MailAccountId"", ""InternetMessageId"" HAVING count(*) > 1) THEN
                    CREATE UNIQUE INDEX IF NOT EXISTS ""IX_email_messages_TenantId_MailAccountId_InternetMessageId""
                        ON communications.email_messages (""TenantId"", ""MailAccountId"", ""InternetMessageId"");
                END IF;
            END $$;
        ";

        await Database.ExecuteSqlRawAsync(sql, cancellationToken);
    }
}
