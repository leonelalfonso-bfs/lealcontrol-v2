using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LealControl.BuildingBlocks.Mail;
using LealControl.BuildingBlocks.Notices;
using LealControl.BuildingBlocks.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>Plan 71, L2.3: qué pide cada planta y el envío de la documentación desde rrhh@. El correo es de prueba: no sale nada.</summary>
public sealed class PlantAccessApiTests : IAsyncLifetime
{
    private sealed class FakeMail : IOutgoingMail
    {
        public List<MailToSend> Sent { get; } = [];
        public List<MailSender> Senders { get; } = [new(Guid.NewGuid(), "Ventas", "ventas@empresa.test"), new(Guid.NewGuid(), "RRHH", "rrhh@empresa.test")];
        public string? Error { get; set; }
        public Task<IReadOnlyList<MailSender>> SendersAsync(Guid tenantId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<MailSender>>(Senders);
        public Task<string?> SendAsync(MailToSend mail, CancellationToken cancellationToken)
        {
            if (Error is null) Sent.Add(mail);
            return Task.FromResult(Error);
        }
    }

    private readonly CrmWebApplicationFactory _factory = new();
    private readonly FakeMail _mail = new();
    private WebApplicationFactory<Program> _app = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await _factory.InitializeAsync();
        _app = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IOutgoingMail>();
            s.AddSingleton<IOutgoingMail>(_mail);
        }));
        _client = _app.CreateClient();
        using var identity = _factory.CreateAuthenticatedClient();
        _client.DefaultRequestHeaders.Authorization = identity.DefaultRequestHeaders.Authorization;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
        await _factory.DisposeAsync();
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    private async Task<Guid> Create(string url, object body) => (await Json(await _client.PostAsJsonAsync(url, body))).GetProperty("id").GetGuid();
    private Task<JsonElement> Get(string url) => _client.GetAsync(url).ContinueWith(t => Json(t.Result)).Unwrap();

    private async Task Upload(string url, string text)
    {
        var content = new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.4 " + text));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        await Json(await _client.PostAsync(url, new MultipartFormDataContent { { content, "file", $"{text}.pdf" } }));
    }

    private async Task<Guid> PersonAsync(string first, string last, string cuil, string engagement = "Dependencia")
    {
        var id = await Create("/api/v1/hr/employees", new { firstName = first, lastName = last, documentNumber = cuil[2..10], cuil, hireDate = "2020-01-01T00:00:00Z", engagementType = engagement });
        await Json(await _client.PostAsJsonAsync("/api/v1/fleet/people", new { employeeId = id, isTechnician = true }));
        return id;
    }

    private async Task<Guid> DocumentAsync(Guid employee, string type, string? expiry = null)
    {
        var id = await Create($"/api/v1/hr/employees/{employee}/documents", new { documentType = type, issueDate = "2026-01-10", expiryDate = expiry });
        await Upload($"/api/v1/hr/documents/{id}/file", type);
        return id;
    }

    private Task<Guid> CustomerAsync() => Create("/api/v1/crm/customers", new
    {
        legalName = "Molinos del Sur SA", documentType = "Cuit", documentNumber = "20123456786", taxCondition = "ResponsableInscripto", iibbRegime = "Local", isCustomer = true, isSupplier = false
    });

    private static object OrderBody(Guid customer, params Guid[] people) => new
    {
        customerId = customer, noOrderReason = "Courtesy", description = "Calibración", location = "Planta Sur", start = "2026-10-08T08:00:00-03:00", end = "2026-10-12T18:00:00-03:00", employeeIds = people
    };

    private async Task<List<NoticeItem>> NoticesAsync() => [.. await _app.Services.GetServices<INoticeProvider>().Single(p => p.Code == "hr.plant-access")
        .GetAsync(new NoticeContext(CrmWebApplicationFactory.DemoTenantId, _factory.DatabaseConnectionString, new DateOnly(2026, 10, 2)), CancellationToken.None)];

    private static object[] Items(JsonElement order, bool onlyRequired = true) => [.. order.GetProperty("items").EnumerateArray()
        .Where(i => i.GetProperty("hasFile").GetBoolean() && (!onlyRequired || i.GetProperty("required").GetBoolean()))
        .Select(i => new { source = i.GetProperty("source").GetString(), id = i.GetProperty("id").GetGuid() })];

    [Fact]
    public async Task Mail_goes_from_hr_to_the_access_contact_only_with_what_the_plant_asks()
    {
        var customer = await CustomerAsync();
        var juan = await PersonAsync("Juan", "Gómez", "20301112220");
        var marta = await PersonAsync("Marta", "Ríos", "27301112284", "Contratado");
        var art = await Create("/api/v1/hr/company-documents", new { category = "Art", title = "ART", expirationDate = "2027-12-31", alertDaysBefore = 30 });
        await Upload($"/api/v1/hr/company-documents/{art}/file", "ART");
        await DocumentAsync(juan, "DNI");
        await DocumentAsync(juan, "DatosBancarios");
        await DocumentAsync(juan, "AntecedentesPenales", "2026-10-10");
        await DocumentAsync(marta, "DNI");
        var orderId = await Create("/api/v1/sales/service-orders", OrderBody(customer, juan, marta));
        var url = $"/api/v1/hr/plant-access/orders/{orderId}";
        var rule = $"/api/v1/hr/plant-access/rules/{customer}";

        // Sin definir: se ve en la lista, pero no avisa ni deja mandar.
        Assert.Equal("SinDefinir", Assert.Single((await Get("/api/v1/hr/plant-access/orders")).EnumerateArray()).GetProperty("mode").GetString());
        Assert.Empty(await NoticesAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync($"{url}/send", new { subject = "a", body = "b", items = Array.Empty<object>() })).StatusCode);

        // El aviso por mail necesita a quién; y la planta pide antecedentes además de lo básico.
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PutAsJsonAsync(rule, new { mode = "Mail" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PutAsJsonAsync(rule, new { mode = "Mail", contactEmails = "no-es-mail" })).StatusCode);
        await Json(await _client.PutAsJsonAsync(rule, new { mode = "Mail", contactName = "Portería", contactEmails = "ingresos@molinos.test", extras = new[] { "person:AntecedentesPenales", "inventada" } }));
        Assert.Contains("Falta mandar la documentación", Assert.Single(await NoticesAsync()).Detail);

        var order = await Get(url);
        Assert.Equal("rrhh@empresa.test", order.GetProperty("sender").GetString());
        var items = order.GetProperty("items").EnumerateArray().ToDictionary(i => $"{i.GetProperty("ownerName").GetString()}: {i.GetProperty("label").GetString()}", i => i);
        Assert.True(items["Empresa: ART"].GetProperty("required").GetBoolean());
        Assert.True(items["Gómez, Juan: DNI (frente y dorso)"].GetProperty("required").GetBoolean());
        Assert.False(items["Gómez, Juan: Constancia de CBU (cuenta sueldo)"].GetProperty("required").GetBoolean());
        // Hoy está vigente, pero vence con el trabajo empezado.
        Assert.True(items["Gómez, Juan: Certificado de antecedentes penales"].GetProperty("expiresBefore").GetBoolean());
        var missing = order.GetProperty("missing").EnumerateArray().Select(m => m.GetString()).ToList();
        Assert.Contains("Ríos, Marta: Seguro de accidentes personales", missing);
        Assert.DoesNotContain("Gómez, Juan: Seguro de accidentes personales", missing);
        Assert.Contains("Ríos, Marta: Certificado de antecedentes penales", missing);
        Assert.Contains("Empresa: Seguro de vida obligatorio", missing);

        // Un documento de alguien que no va en esta orden no se puede colar.
        var other = await PersonAsync("Eva", "Sol", "27301112233");
        var foreign = await DocumentAsync(other, "DNI");
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync($"{url}/send", new { subject = "a", body = "b", items = new[] { new { source = "HrDocument", id = foreign } } })).StatusCode);

        // Si el correo falla no queda como mandado.
        var send = new { subject = order.GetProperty("subject").GetString(), body = order.GetProperty("body").GetString(), items = Items(order) };
        _mail.Error = "La casilla rechazó la contraseña.";
        Assert.Contains("rechazó", await (await _client.PostAsJsonAsync($"{url}/send", send)).Content.ReadAsStringAsync());
        Assert.Single(await NoticesAsync());
        _mail.Error = null;
        await Json(await _client.PostAsJsonAsync($"{url}/send", send));

        var mail = Assert.Single(_mail.Sent);
        Assert.Equal(_mail.Senders[1].Id, mail.SenderId);
        Assert.Equal(["ingresos@molinos.test"], mail.To);
        Assert.Contains("Gómez, Juan - DNI 30111222", mail.Text);
        using var zip = new ZipArchive(new MemoryStream(Assert.Single(mail.Files).Content));
        Assert.Contains(zip.Entries, e => e.FullName.StartsWith("Empresa/ART"));
        Assert.DoesNotContain(zip.Entries, e => e.FullName.Contains("CBU"));

        var done = await Get(url);
        Assert.False(done.GetProperty("pending").GetBoolean());
        Assert.Equal("ingresos@molinos.test", Assert.Single(done.GetProperty("deliveries").EnumerateArray()).GetProperty("recipients").GetString());
        Assert.Empty(await NoticesAsync());

        // Se suma alguien después: vuelve a avisar.
        await Json(await _client.PutAsJsonAsync($"/api/v1/sales/service-orders/{orderId}", OrderBody(customer, juan, marta, other)));
        Assert.Contains("Se sumó alguien", Assert.Single(await NoticesAsync()).Detail);

        // Sin la casilla rrhh@ no sale desde otra.
        _mail.Senders.RemoveAt(1);
        Assert.Contains("rrhh@", await (await _client.PostAsJsonAsync($"{url}/send", send)).Content.ReadAsStringAsync());
        Assert.Single(_mail.Sent);
    }

    [Fact]
    public async Task Monthly_documents_keep_only_the_last_month_and_their_file_needs_the_salary_permission()
    {
        const string url = "/api/v1/hr/company-documents";
        object Doc(string category, string? period, string? issuer = null, string? title = null) => new { category, period, issuer, title, alertDaysBefore = 30 };
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(url, Doc("F931", null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(url, Doc("UnionDues", "2026-11"))).StatusCode);
        await Create(url, Doc("F931", "2026-10"));
        await Create(url, Doc("UnionDues", "2026-10", "UECARA"));
        await Create(url, Doc("UnionDues", "2026-10", "Otro gremio"));
        var union = await Create(url, Doc("UnionDues", "2026-11", "uecara"));
        await Create(url, Doc("F931", "2026-11"));
        await Create(url, Doc("F931", "2026-11", title: "pago"));
        await Create(url, Doc("F931", "2026-09")); // Uno atrasado no reemplaza al último.
        async Task<List<string?>> Titles(string query = "") => [.. (await Get(url + query)).EnumerateArray().Select(d => d.GetProperty("title").GetString()).Order(StringComparer.Ordinal)];
        Assert.Equal(["F.931 11/2026", "F.931 11/2026 – pago", "Sindicato Otro gremio 10/2026", "Sindicato uecara 11/2026"], await Titles());
        Assert.Equal(7, (await Titles("?history=true")).Count);

        await Upload($"{url}/{union}/file", "UECARA");
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync($"{url}/{union}/file")).StatusCode);
        using var restricted = _app.WithWebHostBuilder(b => b.ConfigureServices(s => { s.RemoveAll<ISensitiveDataAccess>(); s.AddSingleton<ISensitiveDataAccess>(new NoSalaries()); })).CreateClient();
        restricted.DefaultRequestHeaders.Authorization = _client.DefaultRequestHeaders.Authorization;
        Assert.Equal(HttpStatusCode.Forbidden, (await restricted.GetAsync($"{url}/{union}/file")).StatusCode);
        Assert.Contains("UnionDues", await _client.GetStringAsync("/api/v1/hr/plant-packet/preview?company=true"));
        Assert.DoesNotContain("UnionDues", await restricted.GetStringAsync("/api/v1/hr/plant-packet/preview?company=true"));
        using var zip = new ZipArchive(await (await restricted.PostAsJsonAsync("/api/v1/hr/plant-packet", new { items = new[] { new { source = "CompanyDocument", id = union } } })).Content.ReadAsStreamAsync());
        Assert.Equal("Indice.txt", Assert.Single(zip.Entries).FullName);
    }

    private sealed class NoSalaries : ISensitiveDataAccess
    {
        public bool CanSeeAmounts => true;
        public bool CanSeeCosts => true;
        public bool CanSeeSalaries => false;
    }

    [Fact]
    public async Task Portal_is_only_marked_as_done_and_plants_that_ask_nothing_do_not_notice()
    {
        var customer = await CustomerAsync();
        var juan = await PersonAsync("Juan", "Gómez", "20301112220");
        var orderId = await Create("/api/v1/sales/service-orders", OrderBody(customer, juan));
        var url = $"/api/v1/hr/plant-access/orders/{orderId}";
        await Json(await _client.PutAsJsonAsync($"/api/v1/hr/plant-access/rules/{customer}", new { mode = "Nada" }));
        Assert.Empty(await NoticesAsync());

        await Json(await _client.PutAsJsonAsync($"/api/v1/hr/plant-access/rules/{customer}", new { mode = "Portal", notes = "Certronic" }));
        Assert.Contains("portal", Assert.Single(await NoticesAsync()).Detail);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync($"{url}/send", new { subject = "a", body = "b" })).StatusCode);
        await Json(await _client.PostAsync($"{url}/portal-done", null));
        Assert.Empty(await NoticesAsync());
        Assert.Empty(_mail.Sent);

        // Con el correo real y ninguna casilla cargada, no hay desde dónde mandar.
        using (var real = _factory.CreateAuthenticatedClient())
            Assert.Equal(JsonValueKind.Null, (await Json(await real.GetAsync("/api/v1/hr/plant-access/config"))).GetProperty("sender").ValueKind);

        // Lo básico lo define la empresa.
        await Json(await _client.PutAsJsonAsync("/api/v1/hr/plant-access/settings", new { basics = new[] { "person:AptoMedico", "inventada" } }));
        var config = await Get("/api/v1/hr/plant-access/config");
        Assert.Equal(["person:AptoMedico"], config.GetProperty("basics").EnumerateArray().Select(b => b.GetString()));
        Assert.Equal(["Gómez, Juan: Apto médico"], (await Get(url)).GetProperty("missing").EnumerateArray().Select(m => m.GetString()));
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PutAsJsonAsync("/api/v1/hr/plant-access/settings", new { senderAddress = "otra@empresa.test" })).StatusCode);
    }
}
