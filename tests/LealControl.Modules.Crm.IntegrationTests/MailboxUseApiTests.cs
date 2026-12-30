using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LealControl.Api.Ai;
using LealControl.Api.Security;
using LealControl.BuildingBlocks.Persistence;
using LealControl.Modules.Communications.Infrastructure.Domain;
using LealControl.Modules.Communications.Infrastructure.Persistence;
using LealControl.Modules.Crm.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>Uso de cada casilla: quién la ve, quién la configura y qué puede leer la IA.</summary>
public sealed class MailboxUseApiTests : IAsyncLifetime
{
    private static readonly Guid Tenant = CrmWebApplicationFactory.DemoTenantId;
    private readonly CrmWebApplicationFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private CommunicationsDbContext Db() =>
        new(new DbContextOptionsBuilder<CommunicationsDbContext>().UseNpgsql(_factory.DatabaseConnectionString).Options);

    private static MailAccount Box(string address) => MailAccount.Create(Tenant, new MailAccountSettings(address, address, MailProvider.Custom, MailAuthMode.Password,
        "imap.invalid", 993, true, "smtp.invalid", 587, true, null, true, false), "secreto", DateTime.UtcNow);

    private static (Conversation Conversation, EmailMessage Message, EmailAttachment File) Mail(MailAccount box, string from, DateTime at)
    {
        var conversation = Conversation.Create(Tenant, "email", Guid.NewGuid().ToString("N"), from, from, from, null, "Texto de " + from, at, EmailDirection.Incoming);
        conversation.SetMailAccount(box.Id);
        var message = EmailMessage.Create(Tenant, box.Id, Guid.NewGuid().ToString("N"), null, conversation.ThreadKey, EmailDirection.Incoming, "Asunto", from, box.EmailAddress, "Texto", at);
        message.SetConversationId(conversation.Id);
        return (conversation, message, EmailAttachment.Create(Tenant, message.Id, "nota.pdf", "application/pdf", 3, [1, 2, 3]));
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private async Task<HttpClient> UserAsync(HttpClient admin, string profile)
    {
        var profiles = await Json(await admin.GetAsync("/api/v1/company/permission-profiles"));
        var profileId = profiles.EnumerateArray().Single(p => p.TryGetProperty("systemKey", out var k) && k.GetString() == profile).GetProperty("id").GetGuid();
        var email = profile + "@ejemplo.com";
        var user = await Json(await admin.PostAsJsonAsync("/api/v1/company/users", new { fullName = profile, email, role = "Comercial", password = "Clave-1234", profileId }));
        return _factory.CreateClientForUser(user.GetProperty("id").GetGuid(), email, allowedModulesJson: "[\"communications\"]");
    }

    [Fact]
    public async Task Each_mailbox_is_seen_only_by_its_area_and_configured_by_administrators()
    {
        using (var scope = _factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<LealControl.Api.SuperAdmin.ICommunicationsInboxSettings>().SetEnabledAsync(true);
        using var admin = _factory.CreateAuthenticatedClient();
        using var sales = await UserAsync(admin, "sales");
        using var hr = await UserAsync(admin, "hr");
        using var purchases = await UserAsync(admin, "purchases");

        MailAccount ventas = Box("ventas@ejemplo.com"), rrhh = Box("rrhh@ejemplo.com"), adm = Box("admin@ejemplo.com"), gerencia = Box("gerencia@ejemplo.com");
        var at = DateTime.UtcNow.AddDays(-20);
        var commercial = Mail(ventas, "cliente@ejemplo.com", at);
        var personal = Mail(rrhh, "persona@ejemplo.com", at);
        var invoice = Mail(adm, "proveedor@ejemplo.com", at);
        var board = Mail(gerencia, "socio@ejemplo.com", at);
        await using (var db = Db())
        {
            db.MailAccounts.AddRange(ventas, rrhh, adm, gerencia);
            foreach (var m in new[] { commercial, personal, invoice, board }) { db.Add(m.Conversation); db.Add(m.Message); db.Add(m.File); }
            await db.SaveChangesAsync();
        }

        static async Task<string[]> Names(HttpClient client, string url, string field) =>
            [.. (await Json(await client.GetAsync(url))).EnumerateArray().Select(x => x.GetProperty(field).GetString()!).Order()];
        const string conversations = "/api/v1/communications/conversations", messages = "/api/v1/communications/messages", accounts = "/api/v1/communications/accounts";
        Assert.Equal(["cliente@ejemplo.com"], await Names(sales, conversations, "participantName"));
        Assert.Equal(["cliente@ejemplo.com"], await Names(sales, messages, "fromAddress")); // la ficha del cliente
        Assert.Equal(["ventas@ejemplo.com"], await Names(sales, accounts, "emailAddress"));
        Assert.Equal(["ventas@ejemplo.com"], await Names(sales, accounts + "?all=true", "emailAddress"));
        Assert.Equal(["persona@ejemplo.com"], await Names(hr, conversations, "participantName"));
        Assert.Equal(["proveedor@ejemplo.com"], await Names(purchases, conversations, "participantName"));
        Assert.Equal(4, (await Names(admin, accounts + "?all=true", "emailAddress")).Length);
        Assert.Equal(["persona@ejemplo.com"], await Names(hr, $"{conversations}?mailAccountId={rrhh.Id}", "participantName"));

        // Con la dirección exacta tampoco: ni leer, ni bajar, ni cambiar, ni escribir desde ahí.
        var c = $"{conversations}/{personal.Conversation.Id}";
        var file = $"{messages}/{personal.Message.Id}/attachments/{personal.File.Id}/download";
        foreach (var url in new[] { c + "/messages", c + "/notes", c + "/tags", c + "/activities", c + "/suggested-matches", file })
            Assert.Equal(HttpStatusCode.NotFound, (await sales.GetAsync(url)).StatusCode);
        foreach (var (url, body) in new (string, object)[]
        {
            (c + "/notes", new { body = "hola" }), (c + "/tags", new { name = "hola" }), (c + "/link", new { }), (c + "/discard", new { }), (c + "/mark-read", new { }),
            (c + "/status", new { status = "resolved" }), (c + "/assign", new { userId = (Guid?)null }), (c + "/dismiss-suggestion", new { }),
            ($"{accounts}/{rrhh.Id}/send", new { to = new[] { "x@ejemplo.com" }, subject = "x", htmlBody = "x" }), ($"{accounts}/{rrhh.Id}/sync", new { })
        })
            Assert.True((await sales.PostAsJsonAsync(url, body)).StatusCode == HttpStatusCode.NotFound, url);
        Assert.Equal(HttpStatusCode.NotFound, (await sales.DeleteWithReasonAsync(c)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await sales.DeleteWithReasonAsync($"{messages}/{personal.Message.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await hr.GetAsync(file)).StatusCode);

        // Contadores: solo lo que ve; y las facturas que llegan a administración no figuran "sin responder".
        var summary = await Json(await purchases.GetAsync("/api/v1/communications/notifications/summary"));
        Assert.Equal(1, summary.GetProperty("unreadTotal").GetInt32());
        Assert.Equal(0, summary.GetProperty("needsResponseCount").GetInt32());
        Assert.Equal(1, (await Json(await sales.GetAsync("/api/v1/communications/notifications/summary"))).GetProperty("needsResponseCount").GetInt32());

        // Configurar casillas es de quien administra: antes podía cualquiera.
        object Save(string? use) => new { id = rrhh.Id, secret = (string?)null, settings = new { displayName = "RRHH", emailAddress = "rrhh@ejemplo.com", provider = "Custom", authMode = "Password",
            imapHost = "imap.invalid", imapPort = 993, imapUseSsl = true, smtpHost = "smtp.invalid", smtpPort = 587, smtpUseSsl = true, isActive = true, isDefaultSender = false, use } };
        foreach (var client in new[] { sales, hr })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(accounts, Save("Commercial"))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"{accounts}/{rrhh.Id}/auto-sync", new { enabled = true })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"{accounts}/{rrhh.Id}/test", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"{accounts}/{rrhh.Id}/oauth/disconnect", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"{accounts}/{rrhh.Id}/oauth/start")).StatusCode);
        }
        await Json(await admin.PostAsJsonAsync(accounts, Save(null))); // sin uso en el pedido, queda el que tenía
        Assert.Equal(["cliente@ejemplo.com"], await Names(sales, conversations, "participantName"));
        await Json(await admin.PostAsJsonAsync(accounts, Save("Service")));
        Assert.Equal(["cliente@ejemplo.com", "persona@ejemplo.com"], await Names(sales, conversations, "participantName"));
    }

    private sealed class CountingAi : IAiClient
    {
        public readonly List<string> Read = [];
        public Task<AiCompletion> CompleteJsonAsync(string apiKey, string model, string system, string user,
            IReadOnlyDictionary<string, JsonElement> schema, int maxTokens, CancellationToken ct, bool deeper = false, bool webSearch = false)
        {
            Read.Add(user);
            return Task.FromResult(new AiCompletion(JsonSerializer.Serialize(new { category = "spam", urgency = 1, summary = "x", is_new_business = false, opportunity_title = "", company = "",
                contact_name = "", position = "", cuit = "", phone = "", email = "", location = "", product = "" }), 10, 10, "end_turn"));
        }
    }

    [Fact]
    public async Task The_ai_reads_only_commercial_mailboxes()
    {
        using (var scope = _factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<LealControl.Api.SuperAdmin.ICommunicationsInboxSettings>().SetEnabledAsync(true);
        using var inbox = _factory.CreateClientForUser(Guid.NewGuid(), "it@lealcontrol.com", "Admin", "[\"communications\"]");
        Assert.True((await inbox.PutAsJsonAsync("/api/v1/communications/ai/settings", new { apiKey = "sk-ant-prueba-1234", monthlyBudgetUsd = 10m, mailReadingEnabled = true, autoOpportunities = false, businessDescription = "" })).IsSuccessStatusCode);
        var now = _factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        MailAccount[] boxes = [Box("ventas@ejemplo.com"), Box("rrhh@ejemplo.com"), Box("admin@ejemplo.com"), Box("servicios@ejemplo.com"), Box("metrologia@ejemplo.com"), Box("gerencia@ejemplo.com")];
        var mails = boxes.Select(b => Mail(b, "a-" + b.EmailAddress, now.AddMinutes(-10))).ToList();
        await using (var db = Db())
        {
            db.AddRange(boxes);
            foreach (var m in mails) { db.Add(m.Conversation); db.Add(m.Message); }
            await db.SaveChangesAsync();
        }

        var ai = new CountingAi();
        var reader = new AiMailReader(ai, _factory.Services.GetRequiredService<AiKeyProtector>(), NullLogger<AiMailReader>.Instance);
        Assert.Equal(1, await reader.ReadPendingAsync(_factory.DatabaseConnectionString, Tenant, now, default));
        Assert.Contains("a-ventas@ejemplo.com", Assert.Single(ai.Read));
        // Tampoco a pedido, con el botón.
        Assert.False((await reader.ReanalyzeConversationAsync(_factory.DatabaseConnectionString, Tenant, mails[1].Conversation.Id, now, default)).Ok);
        Assert.Single(ai.Read);
        Assert.Equal(HttpStatusCode.NotFound, (await inbox.GetAsync($"/api/v1/communications/conversations/{mails[1].Conversation.Id}/commercial-check")).StatusCode);
    }

    [Fact]
    public async Task An_existing_database_takes_the_use_from_the_address_and_keeps_later_changes()
    {
        MailAccount ventas = Box("ventas@ejemplo.com"), rrhh = Box("rrhh@ejemplo.com");
        var plain = Mail(ventas, "cliente@ejemplo.com", DateTime.UtcNow.AddDays(-2));
        var mixed = Mail(rrhh, "persona@ejemplo.com", DateTime.UtcNow.AddDays(-2));
        var alsoSales = EmailMessage.Create(Tenant, ventas.Id, "otro", null, mixed.Conversation.ThreadKey, EmailDirection.Incoming, "Asunto", "persona@ejemplo.com", "ventas@ejemplo.com", "Texto", DateTime.UtcNow);
        alsoSales.SetConversationId(mixed.Conversation.Id);
        async Task Sql(string sql)
        {
            await using var db = new NpgsqlConnection(_factory.DatabaseConnectionString);
            await db.OpenAsync();
            await using var command = new NpgsqlCommand(sql, db);
            await command.ExecuteNonQueryAsync();
        }
        async Task StartUp()
        {
            SchemaInitializationGate.ForgetDatabase(new NpgsqlConnectionStringBuilder(_factory.DatabaseConnectionString).Database!);
            await using var db = Db();
            await db.EnsureTablesCreatedAsync();
        }
        await using (var db = Db())
        {
            await db.EnsureTablesCreatedAsync();
            db.AddRange(ventas, rrhh, plain.Conversation, plain.Message, mixed.Conversation, mixed.Message, alsoSales);
            await db.SaveChangesAsync();
        }
        // Como está hoy en producción.
        await Sql("""
            ALTER TABLE communications.mail_accounts DROP COLUMN "Use", DROP COLUMN "ReaderUserIds", DROP COLUMN "ReadersChangedBy", DROP COLUMN "ReadersChangedAtUtc";
            ALTER TABLE communications.email_messages DROP COLUMN "SentByUserId", DROP COLUMN "SentByName";
            DROP TABLE communications.document_senders;
            ALTER TABLE communications.conversations DROP COLUMN "MailAccountId";
            DROP INDEX communications."IX_email_messages_TenantId_MailAccountId_InternetMessageId";
            CREATE UNIQUE INDEX "IX_email_messages_TenantId_InternetMessageId" ON communications.email_messages ("TenantId", "InternetMessageId");
            """);
        await StartUp();
        await using (var db = Db())
        {
            Assert.Equal(MailUse.Commercial, (await db.MailAccounts.SingleAsync(a => a.Id == ventas.Id)).Use);
            Assert.Equal(MailUse.HumanResources, (await db.MailAccounts.SingleAsync(a => a.Id == rrhh.Id)).Use);
            Assert.Equal(ventas.Id, (await db.Conversations.SingleAsync(c => c.Id == plain.Conversation.Id)).MailAccountId);
            Assert.Equal(rrhh.Id, (await db.Conversations.SingleAsync(c => c.Id == mixed.Conversation.Id)).MailAccountId); // la reservada
            // El mismo mail ya puede estar en las dos casillas, pero no dos veces en una.
            db.Add(EmailMessage.Create(Tenant, rrhh.Id, "otro", null, "HumanResources:x", EmailDirection.Incoming, "Asunto", "a", "b", "", DateTime.UtcNow));
            await db.SaveChangesAsync();
            db.Add(EmailMessage.Create(Tenant, rrhh.Id, "otro", null, "HumanResources:x", EmailDirection.Incoming, "Asunto", "a", "b", "", DateTime.UtcNow));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        await Sql("""UPDATE communications.mail_accounts SET "Use" = 'Management' WHERE "EmailAddress" = 'ventas@ejemplo.com'""");
        await StartUp();
        await using (var db = Db()) Assert.Equal(MailUse.Management, (await db.MailAccounts.SingleAsync(a => a.Id == ventas.Id)).Use);
    }

    [Theory]
    [InlineData("sales", MailUse.Commercial, MailUse.Service)]
    [InlineData("quality", MailUse.Metrology)]
    [InlineData("finance", MailUse.Administration)]
    [InlineData("hr", MailUse.HumanResources)]
    [InlineData("administration", MailUse.Management)]
    [InlineData("communications")]
    public void An_area_reads_only_its_mailboxes_until_people_are_chosen(string module, params MailUse[] expected)
    {
        var user = Guid.NewGuid();
        var access = HttpMailboxAccess.For(new UserPermissions(new Dictionary<string, PermissionLevel> { [module] = PermissionLevel.View }, SensitivePermissions.None, false), user, "x");
        Assert.True(expected.ToHashSet().SetEquals(Enum.GetValues<MailUse>().Where(u => access.Reads(u, null))));
        Assert.All(Enum.GetValues<MailUse>(), u => Assert.True(access.Reads(u, [user]))); // elegido, sin importar el módulo
        Assert.All(Enum.GetValues<MailUse>(), u => Assert.False(access.Reads(u, [Guid.NewGuid()])));
        Assert.False(access.CanManage); // con "ver" no alcanza
        // Dado de baja: aunque siga en la lista, no lee.
        Assert.False(HttpMailboxAccess.For(new UserPermissions(new Dictionary<string, PermissionLevel>(), SensitivePermissions.None, false), user, "x").Reads(MailUse.Commercial, [user]));
    }

    private static object SaveBox(MailAccount box, object? readers) => new
    {
        id = box.Id, secret = (string?)null, readers,
        settings = new { displayName = box.DisplayName, emailAddress = box.EmailAddress, provider = "Custom", authMode = "Password", imapHost = "imap.invalid", imapPort = 993, imapUseSsl = true,
            smtpHost = "smtp.invalid", smtpPort = 587, smtpUseSsl = true, isActive = true, isDefaultSender = false }
    };

    [Fact]
    public async Task Readers_are_chosen_by_person_and_documents_leave_from_their_area()
    {
        using (var scope = _factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<LealControl.Api.SuperAdmin.ICommunicationsInboxSettings>().SetEnabledAsync(true);
        using var admin = _factory.CreateAuthenticatedClient();
        using var office = await UserAsync(admin, "administration"); // tiene Ventas (factura) y Finanzas
        using var sales = await UserAsync(admin, "sales");
        using var hr = await UserAsync(admin, "hr");
        var users = await Json(await admin.GetAsync("/api/v1/company/users"));
        Guid Id(string profile) => users.EnumerateArray().Single(u => u.GetProperty("email").GetString() == profile + "@ejemplo.com").GetProperty("id").GetGuid();

        MailAccount ventas = Box("ventas@ejemplo.com"), adm = Box("admin@ejemplo.com"), rrhh = Box("rrhh@ejemplo.com");
        var commercial = Mail(ventas, "cliente@ejemplo.com", DateTime.UtcNow.AddDays(-20));
        Guid invoice = Guid.NewGuid(), customer = Guid.NewGuid();
        var sent = EmailMessage.Create(Tenant, adm.Id, "enviado", null, "Administration:x", EmailDirection.Outgoing, "Factura", adm.EmailAddress, "cliente@ejemplo.com", "Texto reservado", DateTime.UtcNow, "Invoice", invoice);
        sent.SetSentBy(Id("sales"), "Persona de ventas");
        await using (var db = Db()) { db.AddRange(ventas, adm, rrhh, commercial.Conversation, commercial.Message, sent); await db.SaveChangesAsync(); }

        const string accounts = "/api/v1/communications/accounts", conversations = "/api/v1/communications/conversations";
        async Task<int> Seen(HttpClient client) => (await Json(await client.GetAsync($"{conversations}?mailAccountId={ventas.Id}"))).GetArrayLength();
        async Task<bool> Notice(HttpClient client) => (await (await client.GetAsync("/api/v1/notices/mine")).Content.ReadAsStringAsync()).Contains("Sin responder: cliente@ejemplo.com");

        // Según el área, administración lee ventas@ porque tiene Ventas. Eligiendo personas, deja de leerla y sigue facturando.
        Assert.Equal((1, 1, 0), (await Seen(office), await Seen(sales), await Seen(hr)));
        Assert.True(await Notice(office));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(accounts, SaveBox(ventas, new { byArea = false, userIds = Array.Empty<Guid>() }))).StatusCode);
        await Json(await admin.PostAsJsonAsync(accounts, SaveBox(ventas, new { byArea = false, userIds = new[] { Id("sales"), Id("hr") } })));
        Assert.Equal((0, 1, 1), (await Seen(office), await Seen(sales), await Seen(hr)));
        Assert.False(await Notice(office));
        Assert.True(await Notice(sales));
        var thread = $"{conversations}/{commercial.Conversation.Id}";
        Assert.Equal(HttpStatusCode.OK, (await sales.GetAsync(thread + "/commercial-check")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await office.GetAsync(thread + "/commercial-check")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await office.PostAsJsonAsync(thread + "/ai-draft", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await office.PostAsJsonAsync(thread + "/ai-reanalyze", new { })).StatusCode);
        // Quien administra también queda afuera si no se eligió.
        Assert.DoesNotContain("cliente@ejemplo.com", (await Json(await admin.GetAsync("/api/v1/communications/messages"))).EnumerateArray().Select(m => m.GetProperty("fromAddress").GetString()));
        await Json(await admin.PostAsJsonAsync(accounts, SaveBox(ventas, null))); // guardar otra cosa no toca los lectores
        Assert.Equal(0, await Seen(office));
        var saved = (await Json(await admin.GetAsync(accounts + "?all=true"))).EnumerateArray().Single(a => a.GetProperty("id").GetGuid() == ventas.Id);
        Assert.Equal(2, saved.GetProperty("readerUserIds").GetArrayLength());
        Assert.NotEqual(JsonValueKind.Null, saved.GetProperty("readersChangedAtUtc").ValueKind);

        // Ventas no lee admin@, pero la factura sale de ahí; el estado de cuenta no, porque no tiene Finanzas.
        async Task<(string? Suggested, string[] All, bool CanRead)> From(HttpClient client, string type)
        {
            var r = await Json(await client.GetAsync($"{accounts}/for-document/{type}"));
            var all = r.GetProperty("accounts").EnumerateArray().ToList();
            var chosen = all.FirstOrDefault(a => a.GetProperty("id").GetString() == r.GetProperty("suggestedId").GetString());
            return (chosen.ValueKind == JsonValueKind.Undefined ? null : chosen.GetProperty("emailAddress").GetString(), [.. all.Select(a => a.GetProperty("emailAddress").GetString()!).Order()],
                chosen.ValueKind != JsonValueKind.Undefined && chosen.GetProperty("canRead").GetBoolean());
        }
        var invoiceFrom = await From(sales, "Invoice");
        Assert.Equal(("admin@ejemplo.com", false), (invoiceFrom.Suggested, invoiceFrom.CanRead));
        Assert.Equal(["admin@ejemplo.com", "ventas@ejemplo.com"], invoiceFrom.All);
        Assert.Equal(("ventas@ejemplo.com", true), ((await From(sales, "Remito")).Suggested, (await From(sales, "Remito")).CanRead));
        Assert.Equal(["ventas@ejemplo.com"], (await From(sales, "AccountStatement")).All);
        Assert.Equal("admin@ejemplo.com", (await From(office, "AccountStatement")).Suggested);
        Assert.Equal("admin@ejemplo.com", (await From(office, "PaymentOrder")).Suggested);
        Assert.Equal(["ventas@ejemplo.com"], (await From(sales, "PaymentOrder")).All);
        Assert.Equal(HttpStatusCode.NotFound, (await sales.GetAsync($"{accounts}/for-document/Cualquiera")).StatusCode);

        // El servidor de correo no existe: 400 es que pasó el control y falló el envío; 404, que no lo dejó.
        async Task<HttpStatusCode> Send(HttpClient client, MailAccount box, string? type, Guid? id, string? inReplyTo = null) =>
            (await client.PostAsJsonAsync($"{accounts}/{box.Id}/send", new { to = new[] { "x@ejemplo.com" }, subject = "x", htmlBody = "x", relatedEntityType = type, relatedEntityId = id, inReplyTo })).StatusCode;
        Assert.Equal(HttpStatusCode.BadRequest, await Send(sales, adm, "Invoice", invoice));
        Assert.Equal(HttpStatusCode.NotFound, await Send(sales, adm, "Invoice", invoice, "<otro@ejemplo.com>"));
        Assert.Equal(HttpStatusCode.NotFound, await Send(sales, adm, "Invoice", null));
        Assert.Equal(HttpStatusCode.NotFound, await Send(sales, adm, "Quote", invoice));
        Assert.Equal(HttpStatusCode.NotFound, await Send(sales, adm, "Customer", customer));
        Assert.Equal(HttpStatusCode.NotFound, await Send(sales, adm, "AccountStatement", customer));
        Assert.Equal(HttpStatusCode.NotFound, await Send(sales, rrhh, "Invoice", invoice));
        Assert.Equal(HttpStatusCode.NotFound, await Send(hr, adm, "Invoice", invoice));

        // El rastro lo ve quien ve la factura, sin el texto del mail; RRHH no.
        var deliveries = $"/api/v1/communications/messages/deliveries?entityType=Invoice&entityId={invoice}";
        var delivery = Assert.Single((await Json(await sales.GetAsync(deliveries))).EnumerateArray());
        Assert.Equal(("admin@ejemplo.com", "Persona de ventas"), (delivery.GetProperty("fromAddress").GetString(), delivery.GetProperty("sentByName").GetString()));
        Assert.DoesNotContain("reservado", delivery.GetRawText());
        Assert.Equal(HttpStatusCode.NotFound, (await hr.GetAsync(deliveries)).StatusCode);
        Assert.Empty((await Json(await sales.GetAsync($"/api/v1/communications/messages?entityType=Invoice&entityId={invoice}"))).EnumerateArray());

        // Cambiar la casilla de un documento es de quien administra.
        var remitos = new[] { new { documentType = "Remito", mailAccountId = (Guid?)adm.Id } };
        Assert.Equal(HttpStatusCode.Forbidden, (await sales.PutAsJsonAsync(accounts + "/document-senders", remitos)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await sales.GetAsync(accounts + "/document-senders")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync(accounts + "/document-senders", remitos)).StatusCode);
        Assert.Equal("admin@ejemplo.com", (await From(sales, "Remito")).Suggested);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(accounts + "/document-senders", new[] { new { documentType = "Remito", mailAccountId = Guid.NewGuid() } })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync(accounts + "/document-senders", new[] { new { documentType = "Remito", mailAccountId = (Guid?)null } })).StatusCode);
        Assert.Equal("ventas@ejemplo.com", (await From(sales, "Remito")).Suggested);
        Assert.Equal(7, (await Json(await admin.GetAsync(accounts + "/document-senders"))).GetArrayLength());
    }
}
