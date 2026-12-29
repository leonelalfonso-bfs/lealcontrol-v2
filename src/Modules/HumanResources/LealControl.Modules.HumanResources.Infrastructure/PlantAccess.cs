using System.Globalization;
using LealControl.BuildingBlocks.Mail;
using LealControl.BuildingBlocks.Notices;
using LealControl.BuildingBlocks.Storage;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.BuildingBlocks.Time;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.HumanResources.Infrastructure;

// Plan 71, L2.3: ingresos a planta. Cada cliente define si no pide nada, si se le avisa por mail o si tiene portal propio.
// La orden de servicio de Flota dice quién va: de ahí sale la documentación. Nada se envía solo.

public static class PlantAccessModes
{
    public const string Nothing = "Nada";
    public const string Mail = "Mail";
    public const string Portal = "Portal";
    /// <summary>El cliente todavía no tiene nada configurado.</summary>
    public const string Undefined = "SinDefinir";
    public static readonly string[] All = [Nothing, Mail, Portal];
}

/// <summary>Lo que se manda siempre (claves separadas por coma) y desde qué casilla.</summary>
public sealed class PlantAccessSettings
{
    public Guid TenantId { get; set; }
    public string Basics { get; set; } = "";
    /// <summary>Vacía: la que empieza con rrhh@.</summary>
    public string? SenderAddress { get; set; }
}

public sealed class PlantAccessRule
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CustomerId { get; set; }
    public string CustomerName { get; set; } = "";
    public string Mode { get; set; } = PlantAccessModes.Mail;
    /// <summary>Contacto de ingresos: el único que recibe documentación del personal.</summary>
    public string? ContactName { get; set; }
    public string? ContactEmails { get; set; }
    /// <summary>Lo que esta planta pide además de lo básico.</summary>
    public string Extras { get; set; } = "";
    public string? Notes { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

/// <summary>Constancia de lo que se mandó (o se cargó en el portal), con quiénes iban.</summary>
public sealed class PlantAccessDelivery
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ServiceOrderId { get; set; }
    public Guid CustomerId { get; set; }
    public string Mode { get; set; } = "";
    public string? Recipients { get; set; }
    public string? Subject { get; set; }
    public string Documents { get; set; } = "";
    public Guid[] EmployeeIds { get; set; } = [];
    public Guid[] VehicleIds { get; set; } = [];
    public string DoneBy { get; set; } = "";
    public DateTime DoneAtUtc { get; set; }
}

public sealed record SavePlantAccessSettingsRequest(List<string>? Basics, string? SenderAddress);
public sealed record SavePlantAccessRuleRequest(string? Mode, string? ContactName, string? ContactEmails, List<string>? Extras, string? Notes);
public sealed record SendPlantAccessRequest(string? Subject, string? Body, List<PacketItemRef>? Items);
public sealed record PlantAccessOption(string Key, string Group, string Label);
/// <param name="Required">Lo pide esta planta (lo básico más lo suyo).</param>
/// <param name="ExpiresBefore">Vence antes de que termine el trabajo.</param>
public sealed record PlantAccessItem(string Source, Guid Id, Guid OwnerId, string OwnerType, string OwnerName, string Label, string? ExpirationDate, string State, bool HasFile, bool Required, bool ExpiresBefore);

public static class PlantAccess
{
    /// <summary>Lo básico de arranque: sin datos de salud; cada empresa agrega lo que haga falta.</summary>
    private static readonly string[] DefaultBasics = ["company:Art", "company:LifeInsurance", "person:DNI", "vehicle:1", "vehicle:2"];

    internal sealed record OrderRow(Guid Id, int Number, int Status, Guid? CustomerId, string CustomerName, string? Location, string Description,
        DateTime? StartUtc, DateTime? EndUtc, Guid[] EmployeeIds, Guid[] VehicleIds)
    {
        public string Code => $"OS-{Number:00000}";
        /// <summary>Pendiente, programada o en curso.</summary>
        public bool IsOpen => Status is 0 or 1 or 2;
    }

    private static string[] Split(string? s) => (s ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    internal static string[] Emails(string? s) => (s ?? "").Split([',', ';', ' ', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string User(HttpContext http) => http.User.FindFirst("name")?.Value ?? http.User.FindFirst("email")?.Value ?? "Usuario";
    private static IResult Bad(string message) => Results.BadRequest(new { message });

    internal static async Task<List<OrderRow>> OrdersAsync(HumanResourcesDbContext db, Guid tenantId, Guid? id, CancellationToken ct)
    {
        if (!await PlantAccessPacket.ExistsAsync(db, "fleet.\"ServiceOrders\"", ct)) return [];
        return await db.Database.SqlQuery<OrderRow>($"""
            SELECT "Id", "Number", "Status", "CustomerId", "CustomerName", "Location", "Description", "StartUtc", "EndUtc", "EmployeeIds", "VehicleIds"
            FROM fleet."ServiceOrders"
            WHERE "TenantId" = {tenantId} AND (({id}::uuid IS NULL AND "Status" IN (0, 1, 2)) OR "Id" = {id}::uuid)
            """).ToListAsync(ct);
    }

    /// <summary>Falta mandarla: nunca se mandó, o después se sumó alguien o una unidad.</summary>
    internal static bool IsPending(OrderRow o, string mode, IEnumerable<PlantAccessDelivery> deliveries)
    {
        if (mode is not (PlantAccessModes.Mail or PlantAccessModes.Portal) || !o.IsOpen || o.EmployeeIds.Length + o.VehicleIds.Length == 0) return false;
        var last = deliveries.OrderByDescending(d => d.DoneAtUtc).FirstOrDefault();
        return last is null || o.EmployeeIds.Except(last.EmployeeIds).Any() || o.VehicleIds.Except(last.VehicleIds).Any();
    }

    private static async Task<string[]> BasicsAsync(HumanResourcesDbContext db, Guid tenantId, CancellationToken ct) =>
        await db.PlantAccessSettings.AsNoTracking().FirstOrDefaultAsync(x => x.TenantId == tenantId, ct) is { } s ? Split(s.Basics) : DefaultBasics;

    private static async Task<List<PlantAccessOption>> OptionsAsync(HumanResourcesDbContext db, Guid tenantId, CancellationToken ct) =>
    [
        .. CompanyDocuments.Categories.Select(c => new PlantAccessOption($"company:{c.Key}", "Empresa", c.Value)),
        .. (await HrDossier.CatalogAsync(db, tenantId, ct)).Where(t => t.IsActive && t.Category != DocumentCategories.Leaving).Select(t => new PlantAccessOption($"person:{t.Code}", "Cada persona", t.Name)),
        .. new[] { 0, 1, 2, 3, 4, 7, 8 }.Select(t => new PlantAccessOption($"vehicle:{t}", "Cada unidad", PlantAccessPacket.VehicleDocLabel(t)))
    ];

    /// <summary>Solo la casilla elegida o rrhh@: nunca otra, para que la documentación del personal no salga de ventas.</summary>
    private static async Task<MailSender?> SenderAsync(HumanResourcesDbContext db, IOutgoingMail mail, Guid tenantId, CancellationToken ct)
    {
        var chosen = (await db.PlantAccessSettings.AsNoTracking().FirstOrDefaultAsync(x => x.TenantId == tenantId, ct))?.SenderAddress;
        return (await mail.SendersAsync(tenantId, ct)).FirstOrDefault(s => chosen is null
            ? s.Address.StartsWith("rrhh@", StringComparison.OrdinalIgnoreCase) : string.Equals(s.Address, chosen, StringComparison.OrdinalIgnoreCase));
    }

    private sealed record VehicleName(Guid Id, string Name);

    private sealed record Prepared(OrderRow Order, PlantAccessRule? Rule, List<PlantAccessPacket.Entry> Entries, Dictionary<Guid, Employee> Employees,
        List<PlantAccessItem> Items, List<string> Missing, string Subject, string Body);

    private static async Task<Prepared?> PrepareAsync(HumanResourcesDbContext db, Guid tenantId, Guid orderId, DateOnly today, CancellationToken ct)
    {
        if ((await OrdersAsync(db, tenantId, orderId, ct)).FirstOrDefault() is not { } o) return null;
        var rule = await db.PlantAccessRules.AsNoTracking().FirstOrDefaultAsync(r => r.TenantId == tenantId && r.CustomerId == o.CustomerId, ct);
        var wanted = (await BasicsAsync(db, tenantId, ct)).Concat(Split(rule?.Extras)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var options = await OptionsAsync(db, tenantId, ct);
        var types = (await HrDossier.CatalogAsync(db, tenantId, ct)).ToDictionary(t => $"person:{t.Code}", StringComparer.OrdinalIgnoreCase);
        var (entries, employees) = await PlantAccessPacket.EntriesAsync(db, tenantId, o.EmployeeIds, o.VehicleIds, true, today, ct);
        List<VehicleName> vehicles = o.VehicleIds.Length == 0 ? [] : await db.Database.SqlQuery<VehicleName>($"""
            SELECT "Id", trim("Plate" || ' ' || "Brand" || ' ' || "Model") AS "Name" FROM fleet."Vehicles" WHERE "TenantId" = {tenantId} AND "Id" = ANY({o.VehicleIds})
            """).ToListAsync(ct);

        // Al contratado no lo cubre la ART de la empresa: en su lugar va su seguro de accidentes.
        // Autónomos y monotributo son el mismo pedido de la planta: a cada uno el que paga.
        string[] payments = [$"person:{HrDossier.SelfEmployedPayment}", $"person:{HrDossier.MonotributoPayment}"];
        bool Asked(string key, Employee? person) => person is null ? wanted.Contains(key)
            : payments.Contains(key, StringComparer.OrdinalIgnoreCase) ? payments.Any(wanted.Contains) && string.Equals(key, $"person:{HrDossier.PaymentOf(person)}", StringComparison.OrdinalIgnoreCase)
            : types.TryGetValue(key, out var t) && AppliesTo.Matches(t.AppliesTo, Engagements.Normalize(person.EngagementType))
              && (wanted.Contains(key) || (key == $"person:{HrDossier.AccidentInsurance}" && wanted.Contains("company:Art")));

        var workEnd = o.EndUtc is { } end ? ArgentinaTime.Today(new DateTimeOffset(DateTime.SpecifyKind(end, DateTimeKind.Utc))) : today;
        var items = entries.Select(e =>
        {
            var i = e.Item;
            var expires = i.ExpirationDate is { } x && DateOnly.Parse(x, CultureInfo.InvariantCulture) < workEnd;
            return new PlantAccessItem(i.Source, i.Id, i.OwnerId, i.OwnerType, i.OwnerName, i.Label, i.ExpirationDate, i.State, i.HasFile,
                Asked(i.Key, i.OwnerType == "Person" ? employees.GetValueOrDefault(i.OwnerId) : null), expires);
        }).ToList();

        var present = entries.Select(e => (e.Item.OwnerId, Key: e.Item.Key.ToLowerInvariant())).ToHashSet();
        var missing = new List<string>();
        void Check(Guid owner, string name, string group, Employee? person)
        {
            foreach (var option in options.Where(p => p.Group == group && Asked(p.Key, person) && !present.Contains((owner, p.Key.ToLowerInvariant()))))
                missing.Add($"{name}: {option.Label}");
        }
        Check(Guid.Empty, "Empresa", "Empresa", null);
        foreach (var e in employees.Values.OrderBy(e => e.LastName)) Check(e.Id, $"{e.LastName}, {e.FirstName}".Trim(' ', ','), "Cada persona", e);
        foreach (var v in vehicles) Check(v.Id, v.Name, "Cada unidad", null);

        var day = o.StartUtc is { } start ? ArgentinaTime.Today(new DateTimeOffset(DateTime.SpecifyKind(start, DateTimeKind.Utc))).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : null;
        var body = new List<string>
        {
            rule?.ContactName is { } contact ? $"Hola {contact}:" : "Buenos días:", "",
            $"Les informamos quiénes van a ingresar {(day is null ? "(fecha a coordinar)" : $"el {day}")}{(o.Location is null ? "" : $" en {o.Location}")}.", $"Trabajo: {o.Description}", ""
        };
        if (employees.Count > 0) body.AddRange(["Personal:", .. employees.Values.OrderBy(e => e.LastName).Select(e => $"- {e.LastName}, {e.FirstName} - DNI {e.DocumentNumber}"), ""]);
        if (vehicles.Count > 0) body.AddRange(["Vehículos:", .. vehicles.Select(v => $"- {v.Name}"), ""]);
        body.AddRange(["Adjuntamos la documentación. Si necesitan algo más, respondan a este correo.", "", "Saludos."]);
        return new(o, rule, entries, employees, items, missing, $"Ingreso a planta{(day is null ? "" : $" {day}")} - {o.Code}", string.Join("\n", body));
    }

    public static void MapPlantAccess(this RouteGroupBuilder root)
    {
        var group = root.MapGroup("/plant-access");

        group.MapGet("/config", async (HumanResourcesDbContext db, ITenantContext tenant, IOutgoingMail mail, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var rules = await db.PlantAccessRules.AsNoTracking().Where(r => r.TenantId == tenantId).OrderBy(r => r.CustomerName).ToListAsync(ct);
            return Results.Ok(new
            {
                options = await OptionsAsync(db, tenantId, ct),
                basics = await BasicsAsync(db, tenantId, ct),
                sender = (await SenderAsync(db, mail, tenantId, ct))?.Address,
                senders = (await mail.SendersAsync(tenantId, ct)).Select(s => s.Address),
                rules = rules.Select(r => new { r.CustomerId, r.CustomerName, r.Mode, r.ContactName, r.ContactEmails, extras = Split(r.Extras), r.Notes, r.UpdatedBy, r.UpdatedAtUtc })
            });
        });

        group.MapPut("/settings", async (SavePlantAccessSettingsRequest req, HumanResourcesDbContext db, ITenantContext tenant, IOutgoingMail mail, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var known = (await OptionsAsync(db, tenantId, ct)).Select(o => o.Key).ToHashSet();
            var sender = Clean(req.SenderAddress);
            if (sender is not null && (await mail.SendersAsync(tenantId, ct)).All(s => !string.Equals(s.Address, sender, StringComparison.OrdinalIgnoreCase))) return Bad("Esa casilla no está configurada.");
            var settings = await db.PlantAccessSettings.FirstOrDefaultAsync(x => x.TenantId == tenantId, ct);
            if (settings is null) db.PlantAccessSettings.Add(settings = new PlantAccessSettings { TenantId = tenantId });
            settings.Basics = string.Join(',', (req.Basics ?? []).Where(known.Contains).Distinct());
            settings.SenderAddress = sender;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapPut("/rules/{customerId:guid}", async (Guid customerId, SavePlantAccessRuleRequest req, HttpContext http, HumanResourcesDbContext db, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            if (!PlantAccessModes.All.Contains(req.Mode)) return Bad("Elegí cómo es el ingreso a esta planta.");
            var emails = Emails(req.ContactEmails);
            if (emails.FirstOrDefault(e => !System.Net.Mail.MailAddress.TryCreate(e, out _)) is { } wrong) return Bad($"“{wrong}” no es un mail válido.");
            if (req.Mode == PlantAccessModes.Mail && emails.Length == 0) return Bad("Cargá el mail del contacto de ingresos: es el único que recibe la documentación.");
            if (string.Join(", ", emails).Length > 500 || Clean(req.ContactName)?.Length > 120 || Clean(req.Notes)?.Length > 1000) return Bad("Alguno de los textos es demasiado largo.");
            var name = await db.Database.SqlQuery<string>($"""
                SELECT COALESCE(NULLIF("TradeName", ''), "LegalName") AS "Value" FROM crm.customers WHERE "TenantId" = {tenantId} AND "Id" = {customerId} AND deleted_at_utc IS NULL
                """).FirstOrDefaultAsync(ct);
            if (name is null) return Results.NotFound(new { message = "El cliente no existe." });
            var known = (await OptionsAsync(db, tenantId, ct)).Select(o => o.Key).ToHashSet();
            var rule = await db.PlantAccessRules.FirstOrDefaultAsync(r => r.TenantId == tenantId && r.CustomerId == customerId, ct);
            if (rule is null) db.PlantAccessRules.Add(rule = new PlantAccessRule { Id = Guid.NewGuid(), TenantId = tenantId, CustomerId = customerId });
            (rule.CustomerName, rule.Mode, rule.ContactName) = (name.Length > 256 ? name[..256] : name, req.Mode!, Clean(req.ContactName));
            (rule.ContactEmails, rule.Notes) = (emails.Length == 0 ? null : string.Join(", ", emails), Clean(req.Notes));
            rule.Extras = string.Join(',', (req.Extras ?? []).Where(known.Contains).Distinct());
            (rule.UpdatedBy, rule.UpdatedAtUtc) = (User(http), clock.GetUtcNow().UtcDateTime);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Órdenes abiertas con gente o unidades asignadas, y cómo está la documentación de cada una.
        group.MapGet("/orders", async (HumanResourcesDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var orders = (await OrdersAsync(db, tenantId, null, ct)).Where(o => o.EmployeeIds.Length + o.VehicleIds.Length > 0).ToList();
            var ids = orders.Select(o => o.Id).ToList();
            var rules = await db.PlantAccessRules.AsNoTracking().Where(r => r.TenantId == tenantId).ToDictionaryAsync(r => r.CustomerId, ct);
            var deliveries = (await db.PlantAccessDeliveries.AsNoTracking().Where(d => d.TenantId == tenantId && ids.Contains(d.ServiceOrderId)).ToListAsync(ct)).ToLookup(d => d.ServiceOrderId);
            return Results.Ok(orders.OrderBy(o => o.StartUtc ?? DateTime.MaxValue).Select(o =>
            {
                var mode = o.CustomerId is { } c && rules.TryGetValue(c, out var r) ? r.Mode : PlantAccessModes.Undefined;
                return new
                {
                    o.Id, o.Code, o.CustomerId, o.CustomerName, start = o.StartUtc, people = o.EmployeeIds.Length, vehicles = o.VehicleIds.Length, mode,
                    pending = IsPending(o, mode, deliveries[o.Id]), lastDoneAtUtc = deliveries[o.Id].Select(d => (DateTime?)d.DoneAtUtc).Max()
                };
            }));
        });

        group.MapGet("/orders/{orderId:guid}", async (Guid orderId, HumanResourcesDbContext db, ITenantContext tenant, IOutgoingMail mail, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            if (await PrepareAsync(db, tenantId, orderId, ArgentinaTime.Today(clock.GetUtcNow()), ct) is not { } p) return Results.NotFound(new { message = "Orden no encontrada." });
            var deliveries = await db.PlantAccessDeliveries.AsNoTracking().Where(d => d.TenantId == tenantId && d.ServiceOrderId == orderId).OrderByDescending(d => d.DoneAtUtc).ToListAsync(ct);
            var mode = p.Rule?.Mode ?? PlantAccessModes.Undefined;
            return Results.Ok(new
            {
                p.Order.Id, p.Order.Code, p.Order.CustomerId, p.Order.CustomerName, start = p.Order.StartUtc, end = p.Order.EndUtc, p.Order.EmployeeIds, p.Order.VehicleIds, isOpen = p.Order.IsOpen,
                mode, p.Rule?.ContactName, p.Rule?.ContactEmails, p.Rule?.Notes, sender = (await SenderAsync(db, mail, tenantId, ct))?.Address,
                pending = IsPending(p.Order, mode, deliveries), p.Items, p.Missing, p.Subject, p.Body,
                deliveries = deliveries.Select(d => new { d.Id, d.Mode, d.Recipients, d.Subject, documents = d.Documents.Split('\n', StringSplitOptions.RemoveEmptyEntries), d.DoneBy, d.DoneAtUtc })
            });
        });

        // Lo manda una persona después de revisarlo; el destinatario sale siempre de la ficha de la planta.
        group.MapPost("/orders/{orderId:guid}/send", async (Guid orderId, SendPlantAccessRequest req, HttpContext http, HumanResourcesDbContext db, ITenantContext tenant, IOutgoingMail mail, IFileStorage storage, TimeProvider clock, CancellationToken ct) =>
        {
            var tenantId = tenant.TenantId.Value;
            var today = ArgentinaTime.Today(clock.GetUtcNow());
            if (await PrepareAsync(db, tenantId, orderId, today, ct) is not { } p) return Results.NotFound(new { message = "Orden no encontrada." });
            if (!p.Order.IsOpen) return Bad("La orden ya está terminada o cancelada.");
            if (p.Rule is not { Mode: PlantAccessModes.Mail } rule) return Bad("Este cliente no está configurado para avisarle por mail.");
            var to = Emails(rule.ContactEmails);
            if (to.Length == 0) return Bad("El cliente no tiene contacto de ingresos.");
            if (Clean(req.Subject) is not { Length: <= 300 } subject || Clean(req.Body) is not { Length: <= 20000 } body) return Bad("Completá el asunto y el mensaje.");
            if (await SenderAsync(db, mail, tenantId, ct) is not { } sender) return Bad("Falta configurar la casilla rrhh@ en Configuración → Comunicaciones.");

            var chosen = p.Entries.Where(e => (req.Items ?? []).Any(i => i.Source == e.Item.Source && i.Id == e.Item.Id)).ToList();
            if (chosen.Count != (req.Items ?? []).Distinct().Count()) return Bad("Alguno de los documentos ya no corresponde a esta orden: actualizá la página.");
            if (chosen.FirstOrDefault(e => !PlantAccessPacket.MayOpen(e, http)) is { } hidden) return Bad($"{hidden.Item.OwnerName}: “{hidden.Item.Label}” muestra sueldos: lo manda quien tiene permiso para verlos.");
            if (chosen.FirstOrDefault(e => !e.Item.HasFile) is { } empty) return Bad($"{empty.Item.OwnerName}: “{empty.Item.Label}” no tiene archivo.");
            MailFile[] files = [];
            if (chosen.Count > 0)
            {
                using var zip = await PlantAccessPacket.ZipAsync(chosen, p.Employees, storage, today, ct);
                files = [new MailFile(PlantAccessPacket.ZipName(today), "application/zip", zip.ToArray())];
            }
            if (await mail.SendAsync(new MailToSend(tenantId, sender.Id, to, subject, body, files, "Customer", rule.CustomerId), ct) is { } error) return Bad(error);
            await RecordAsync(db, p, rule, string.Join(", ", to), subject, chosen.Select(e => $"{e.Item.OwnerName}: {e.Item.Label}"), http, clock);
            return Results.NoContent();
        });

        group.MapPost("/orders/{orderId:guid}/portal-done", async (Guid orderId, HttpContext http, HumanResourcesDbContext db, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            if (await PrepareAsync(db, tenant.TenantId.Value, orderId, ArgentinaTime.Today(clock.GetUtcNow()), ct) is not { } p) return Results.NotFound(new { message = "Orden no encontrada." });
            if (!p.Order.IsOpen) return Bad("La orden ya está terminada o cancelada.");
            if (p.Rule is not { Mode: PlantAccessModes.Portal } rule) return Bad("Este cliente no está configurado con portal propio.");
            await RecordAsync(db, p, rule, null, null, [], http, clock);
            return Results.NoContent();
        });
    }

    private static async Task RecordAsync(HumanResourcesDbContext db, Prepared p, PlantAccessRule rule, string? to, string? subject, IEnumerable<string> documents, HttpContext http, TimeProvider clock)
    {
        db.PlantAccessDeliveries.Add(new PlantAccessDelivery
        {
            Id = Guid.NewGuid(), TenantId = rule.TenantId, ServiceOrderId = p.Order.Id, CustomerId = rule.CustomerId, Mode = rule.Mode, Recipients = to, Subject = subject,
            Documents = string.Join('\n', documents), EmployeeIds = p.Order.EmployeeIds, VehicleIds = p.Order.VehicleIds, DoneBy = User(http), DoneAtUtc = clock.GetUtcNow().UtcDateTime
        });
        // El mail ya salió: se registra aunque el navegador haya cortado.
        await db.SaveChangesAsync(CancellationToken.None);
    }
}

/// <summary>Aviso: órdenes de los próximos días a las que les falta mandar la documentación de ingreso.</summary>
public sealed class PlantAccessNotices : INoticeProvider
{
    public string Code => "hr.plant-access";
    public string Module => "hr";
    public int MinimumLevel => 1;
    public NoticeSensitivity Sensitivity => NoticeSensitivity.None;
    public string Label => "Ingresos a planta sin avisar";
    public string Description => "Órdenes de servicio de los próximos 15 días a las que les falta mandar la documentación al cliente o cargarla en su portal, también si después se sumó alguien.";
    public bool DefaultOn => true;

    public async Task<IReadOnlyList<NoticeItem>> GetAsync(NoticeContext context, CancellationToken cancellationToken)
    {
        await using var db = new HumanResourcesDbContext(new DbContextOptionsBuilder<HumanResourcesDbContext>().UseNpgsql(context.ConnectionString).Options);
        var rules = await db.PlantAccessRules.AsNoTracking().Where(r => r.TenantId == context.TenantId && r.Mode != PlantAccessModes.Nothing).ToDictionaryAsync(r => r.CustomerId, cancellationToken);
        if (rules.Count == 0) return [];
        var orders = (await PlantAccess.OrdersAsync(db, context.TenantId, null, cancellationToken)).Where(o => o.CustomerId is { } c && rules.ContainsKey(c)).ToList();
        var ids = orders.Select(o => o.Id).ToList();
        var deliveries = (await db.PlantAccessDeliveries.AsNoTracking().Where(d => d.TenantId == context.TenantId && ids.Contains(d.ServiceOrderId)).ToListAsync(cancellationToken)).ToLookup(d => d.ServiceOrderId);
        return orders.Where(o => o.StartUtc is not null && PlantAccess.IsPending(o, rules[o.CustomerId!.Value].Mode, deliveries[o.Id]))
            .Select(o => (Order: o, Day: ArgentinaTime.Today(new DateTimeOffset(DateTime.SpecifyKind(o.StartUtc!.Value, DateTimeKind.Utc)))))
            .Where(x => x.Day >= context.Today && x.Day.DayNumber - context.Today.DayNumber <= 15).OrderBy(x => x.Day)
            .Select(x => new NoticeItem($"{x.Order.Code} — {x.Order.CustomerName}",
                $"{(deliveries[x.Order.Id].Any() ? "Se sumó alguien después de avisar" : rules[x.Order.CustomerId!.Value].Mode == PlantAccessModes.Portal ? "Falta cargar la documentación en el portal" : "Falta mandar la documentación")}: ingresan el {x.Day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}",
                $"/rrhh/ingresos-planta/{x.Order.Id}", x.Day.DayNumber - context.Today.DayNumber <= 2 ? NoticeSeverity.Critical : NoticeSeverity.Warning)).ToList();
    }
}
