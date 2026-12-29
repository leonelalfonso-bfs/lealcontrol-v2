using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LealControl.BuildingBlocks.Notices;
using LealControl.BuildingBlocks.Persistence;
using LealControl.Modules.HumanResources.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>
/// Plan 71, etapa L1: legajo único. Qué se pide (catálogo, puesto, vinculación, agregados y eximiciones) y en qué estado está
/// cada documento, calculado por fecha (el reloj de prueba está en el 2/10/2026).
/// </summary>
public sealed class HrDossierApiTests : IAsyncLifetime
{
    private readonly CrmWebApplicationFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        if (body.Length == 0) return default;
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.Clone();
    }

    private static MultipartFormDataContent Pdf(string name, string text)
    {
        var content = new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.4 " + text));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        return new MultipartFormDataContent { { content, "file", name } };
    }

    private static async Task<Guid> EmployeeAsync(HttpClient client, string first, string last, string cuil, object? extra = null)
    {
        var body = new JsonObject
        {
            ["firstName"] = first, ["lastName"] = last, ["documentNumber"] = cuil.Substring(2, 8), ["cuil"] = cuil, ["hireDate"] = "2020-01-01T00:00:00Z"
        };
        if (extra is not null)
            foreach (var (key, value) in JsonSerializer.SerializeToNode(extra)!.AsObject()) body[key] = value?.DeepClone();
        return (await Json(await client.PostAsJsonAsync("/api/v1/hr/employees", body))).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> DocumentAsync(HttpClient client, Guid employee, string type, string? issue = null, string? expiry = null, bool file = true)
    {
        var id = (await Json(await client.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/documents", new { documentType = type, issueDate = issue, expiryDate = expiry }))).GetProperty("id").GetGuid();
        if (file) await Json(await client.PostAsync($"/api/v1/hr/documents/{id}/file", Pdf($"{type}.pdf", type)));
        return id;
    }

    private static async Task<Dictionary<string, JsonElement>> RequirementsAsync(HttpClient client, Guid employee) =>
        (await Json(await client.GetAsync($"/api/v1/hr/employees/{employee}/dossier"))).GetProperty("requirements").EnumerateArray()
            .ToDictionary(r => r.GetProperty("code").GetString()!, r => r);

    private static string State(Dictionary<string, JsonElement> reqs, string code) => reqs[code].GetProperty("state").GetString()!;

    [Fact]
    public async Task What_is_asked_comes_from_everyone_the_position_and_the_person_and_its_state_comes_from_the_date()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var types = (await Json(await client.GetAsync("/api/v1/hr/document-types"))).EnumerateArray().ToList();
        Assert.Contains(types, t => t.GetProperty("code").GetString() == "AntecedentesPenales" && t.GetProperty("expires").GetBoolean());
        // Pedir el catálogo dos veces no lo duplica.
        Assert.Equal(types.Count, (await Json(await client.GetAsync("/api/v1/hr/document-types"))).GetArrayLength());

        var position = (await Json(await client.PostAsJsonAsync("/api/v1/hr/positions", new { title = "Técnico de campo", department = "Técnica" }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/v1/hr/positions/{position}/requirements", new { codes = new[] { "NoExiste" } })).StatusCode);
        await Json(await client.PutAsJsonAsync($"/api/v1/hr/positions/{position}/requirements", new { codes = new[] { "LicenciaConducir", "AntecedentesPenales" } }));

        var tech = await EmployeeAsync(client, "Luis", "Paz", "20301112344", new { positionId = position, jobTitle = "" });
        Assert.Equal("Técnico de campo", (await Json(await client.GetAsync($"/api/v1/hr/employees/{tech}"))).GetProperty("jobTitle").GetString());
        var noPosition = await EmployeeAsync(client, "Eva", "Sol", "27301112233");

        var reqs = await RequirementsAsync(client, tech);
        Assert.Equal("Puesto", reqs["LicenciaConducir"].GetProperty("source").GetString());
        Assert.Equal("Todos", reqs["DNI"].GetProperty("source").GetString());
        Assert.All(reqs.Values, r => Assert.Equal("Falta", r.GetProperty("state").GetString()));
        Assert.DoesNotContain("LicenciaConducir", (await RequirementsAsync(client, noPosition)).Keys);
        Assert.DoesNotContain("ReciboLiquidacionFinal", reqs.Keys);

        // DNI no vence; la licencia vence con la fecha cargada; antecedentes se calcula: emisión + 6 meses.
        await DocumentAsync(client, tech, "DNI");
        await DocumentAsync(client, tech, "LicenciaConducir", expiry: "2026-10-20");
        await DocumentAsync(client, tech, "AntecedentesPenales", issue: "2026-01-15");
        reqs = await RequirementsAsync(client, tech);
        Assert.Equal("Vigente", State(reqs, "DNI"));
        Assert.Equal("PorVencer", State(reqs, "LicenciaConducir"));
        Assert.Equal(18, reqs["LicenciaConducir"].GetProperty("daysRemaining").GetInt32());
        Assert.Equal("Vencido", State(reqs, "AntecedentesPenales"));
        Assert.Equal("2026-07-14", reqs["AntecedentesPenales"].GetProperty("expiryDate").GetString());

        // Renovar: el documento nuevo manda y el viejo queda como historial.
        await DocumentAsync(client, tech, "AntecedentesPenales", issue: "2026-09-30");
        var dossier = await Json(await client.GetAsync($"/api/v1/hr/employees/{tech}/dossier"));
        Assert.Equal("Vigente", State(await RequirementsAsync(client, tech), "AntecedentesPenales"));
        Assert.Equal(2, dossier.GetProperty("documents").EnumerateArray().Count(d => d.GetProperty("documentType").GetString() == "AntecedentesPenales"));
        // Sin archivo no cuenta como presentado.
        await DocumentAsync(client, tech, "CUIL", file: false);
        Assert.Equal("Falta", State(await RequirementsAsync(client, tech), "CUIL"));

        // Cambiar los requisitos del puesto alcanza a todos los que lo tienen.
        var other = await EmployeeAsync(client, "Ana", "Gil", "27301112217", new { positionId = position });
        await Json(await client.PutAsJsonAsync($"/api/v1/hr/positions/{position}/requirements", new { codes = new[] { "Ieric" } }));
        foreach (var e in new[] { tech, other })
        {
            var r = await RequirementsAsync(client, e);
            Assert.Contains("Ieric", r.Keys);
            Assert.DoesNotContain("LicenciaConducir", r.Keys);
        }
    }

    [Fact]
    public async Task A_person_can_be_exempted_with_a_reason_or_asked_for_more_and_engagement_changes_what_is_asked()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var employee = await EmployeeAsync(client, "Raúl", "Sosa", "20301112298");
        Assert.Contains("CV", (await RequirementsAsync(client, employee)).Keys);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/requirement-overrides", new { code = "CV", mode = "Eximir" })).StatusCode);
        var exemption = (await Json(await client.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/requirement-overrides", new { code = "CV", mode = "Eximir", reason = "Socio fundador" }))).GetProperty("id").GetGuid();
        await Json(await client.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/requirement-overrides", new { code = "Ieric", mode = "Agregar", reason = "Lo pide la obra" }));
        var reqs = await RequirementsAsync(client, employee);
        Assert.DoesNotContain("CV", reqs.Keys);
        Assert.Equal("Agregado", reqs["Ieric"].GetProperty("source").GetString());
        await Json(await client.DeleteAsync($"/api/v1/hr/requirement-overrides/{exemption}"));
        Assert.Contains("CV", (await RequirementsAsync(client, employee)).Keys);

        // Socio empleado que aporta como autónomo: se le pide el pago, a mes vencido. Con septiembre presentado (pagado en octubre), está al día hasta el 7/11.
        var partner = await EmployeeAsync(client, "Pedro", "Leal", "20301112301", new { alsoSelfEmployed = true });
        await DocumentAsync(client, partner, "AportesAutonomo", issue: "2026-10-01");
        var partnerReqs = await RequirementsAsync(client, partner);
        Assert.Equal("Vinculación", partnerReqs["AportesAutonomo"].GetProperty("source").GetString());
        Assert.Equal("Vigente", State(partnerReqs, "AportesAutonomo"));
        Assert.Equal("2026-11-07", partnerReqs["AportesAutonomo"].GetProperty("expiryDate").GetString());
        Assert.Equal("2026-10-01", partnerReqs["AportesAutonomo"].GetProperty("period").GetString());
        Assert.DoesNotContain("PagoMonotributo", partnerReqs.Keys);
        Assert.Contains("AltaTemprana", partnerReqs.Keys);

        // Contratado: sin alta temprana ni cuenta sueldo; con pago mensual, seguro y contrato.
        var contractor = await EmployeeAsync(client, "Marta", "Ríos", "27301112284", new { engagementType = "Contratado" });
        var contractorReqs = await RequirementsAsync(client, contractor);
        Assert.DoesNotContain("AltaTemprana", contractorReqs.Keys);
        Assert.DoesNotContain("DatosBancarios", contractorReqs.Keys);
        Assert.Contains("PagoMonotributo", contractorReqs.Keys);
        Assert.DoesNotContain("AportesAutonomo", contractorReqs.Keys);
        var selfEmployed = await RequirementsAsync(client, await EmployeeAsync(client, "Nora", "Gil", "27301112268", new { engagementType = "Contratado", alsoSelfEmployed = true }));
        Assert.Contains("AportesAutonomo", selfEmployed.Keys);
        Assert.DoesNotContain("PagoMonotributo", selfEmployed.Keys);
        Assert.Contains("SeguroAccidentes", contractorReqs.Keys);
        Assert.Contains("ContratoServicios", contractorReqs.Keys);

        // Dado de baja: se le piden los de egreso.
        var current = JsonNode.Parse(await client.GetStringAsync($"/api/v1/hr/employees/{employee}"))!.AsObject();
        current["status"] = "Terminated";
        current["terminationDate"] = "2026-09-30T00:00:00Z";
        await Json(await client.PutAsJsonAsync($"/api/v1/hr/employees/{employee}", current));
        var leaving = await RequirementsAsync(client, employee);
        Assert.Contains("CertificadoArt80", leaving.Keys);
        Assert.DoesNotContain("DNI", leaving.Keys);

        var summary = (await Json(await client.GetAsync("/api/v1/hr/dossier-summary"))).EnumerateArray().ToList();
        Assert.DoesNotContain(summary, s => s.GetProperty("employeeId").GetGuid() == employee);
        Assert.Contains(summary, s => s.GetProperty("employeeId").GetGuid() == contractor && s.GetProperty("missing").GetInt32() > 0);
    }

    private async Task<List<NoticeItem>> NoticesAsync(DateOnly today) =>
        [.. await _factory.Services.GetServices<INoticeProvider>().Single(p => p.Code == "hr.documents-expiring")
            .GetAsync(new NoticeContext(CrmWebApplicationFactory.DemoTenantId, _factory.DatabaseConnectionString, today), CancellationToken.None)];

    [Fact]
    public async Task Contractor_monthly_payment_is_controlled_by_month_and_what_is_missing_reaches_my_notices()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var contractor = await EmployeeAsync(client, "Marta", "Ríos", "27301112284", new { engagementType = "Contratado", hireDate = "2026-07-10T00:00:00Z" });
        await EmployeeAsync(client, "Eva", "Sol", "27301112233");

        // Nunca cargó nada: avisa el pago del mes y el seguro (no tiene ART).
        var never = await NoticesAsync(new DateOnly(2026, 10, 2));
        Assert.Contains(never, n => n.Title.Contains("Pago mensual") && n.Detail == "Falta el comprobante de octubre de 2026" && n.Severity == NoticeSeverity.Warning);
        Assert.Contains(never, n => n.Title.Contains("Seguro de accidentes") && n.Severity == NoticeSeverity.Critical);

        // El comprobante es de un mes: sin mes ni fecha no se acepta. Agosto se pagó en septiembre y vale para agosto.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/v1/hr/employees/{contractor}/documents", new { documentType = "PagoMonotributo" })).StatusCode);
        async Task Pay(string period, string issue)
        {
            var id = (await Json(await client.PostAsJsonAsync($"/api/v1/hr/employees/{contractor}/documents", new { documentType = "PagoMonotributo", period, issueDate = issue }))).GetProperty("id").GetGuid();
            await Json(await client.PostAsync($"/api/v1/hr/documents/{id}/file", Pdf("pago.pdf", "pago")));
        }
        await Pay("2026-08-01", "2026-09-03");
        await Pay("2026-09-15", "2026-09-18");
        await DocumentAsync(client, contractor, "SeguroAccidentes", issue: "2026-08-01");

        var row = Assert.Single((await Json(await client.GetAsync("/api/v1/hr/monthly-control?months=5"))).EnumerateArray());
        Assert.Equal(contractor, row.GetProperty("employeeId").GetGuid());
        Assert.Equal(["2026-06-01 NoCorresponde", "2026-07-01 Falta", "2026-08-01 Presentado", "2026-09-01 Presentado", "2026-10-01 Pendiente"],
            row.GetProperty("months").EnumerateArray().Select(m => $"{m.GetProperty("month").GetString()} {m.GetProperty("state").GetString()}"));
        Assert.Equal("Vigente", row.GetProperty("insurance").GetProperty("state").GetString());

        // Al día hasta el 20 de octubre; avisa 10 días antes y después queda vencido.
        Assert.Empty(await NoticesAsync(new DateOnly(2026, 10, 2)));
        Assert.Equal("Falta el comprobante de octubre de 2026: hasta el 20/10/2026", Assert.Single(await NoticesAsync(new DateOnly(2026, 10, 12))).Detail);
        var late = Assert.Single(await NoticesAsync(new DateOnly(2026, 10, 21)));
        Assert.Equal(NoticeSeverity.Critical, late.Severity);
    }

    [Fact]
    public async Task Self_employed_payment_is_due_the_month_after_and_the_paid_month_is_not_expired()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var partner = await EmployeeAsync(client, "Pedro", "Leal", "20301112301", new { alsoSelfEmployed = true, hireDate = "2026-08-01T00:00:00Z" });
        var august = (await Json(await client.PostAsJsonAsync($"/api/v1/hr/employees/{partner}/documents", new { documentType = "AportesAutonomo", period = "2026-08-01", issueDate = "2026-09-04" }))).GetProperty("id").GetGuid();
        await Json(await client.PostAsync($"/api/v1/hr/documents/{august}/file", Pdf("pago.pdf", "pago")));

        // Agosto se pagó en septiembre: está presentado. Lo que sigue es septiembre, hasta el 7 de octubre.
        var req = (await RequirementsAsync(client, partner))["AportesAutonomo"];
        Assert.Equal(("PorVencer", "2026-09-01", "2026-10-07"), (req.GetProperty("state").GetString(), req.GetProperty("period").GetString(), req.GetProperty("expiryDate").GetString()));
        var doc = Assert.Single((await Json(await client.GetAsync($"/api/v1/hr/employees/{partner}/documents"))).EnumerateArray());
        Assert.Equal("Vigente", doc.GetProperty("state").GetString());
        var row = Assert.Single((await Json(await client.GetAsync("/api/v1/hr/monthly-control?months=4"))).EnumerateArray());
        Assert.Equal(["NoCorresponde", "Presentado", "Pendiente", "Pendiente"], row.GetProperty("months").EnumerateArray().Select(m => m.GetProperty("state").GetString()!));
        Assert.Equal("Falta el comprobante de septiembre de 2026: era hasta el 07/10/2026", Assert.Single(await NoticesAsync(new DateOnly(2026, 10, 8)), n => n.Title.Contains("autónomos")).Detail);
    }

    [Fact]
    public async Task Salary_receipt_takes_two_files_at_different_times_and_only_who_sees_salaries_opens_them()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var type = JsonNode.Parse(await client.GetStringAsync("/api/v1/hr/document-types"))!.AsArray().Single(t => (string)t!["code"]! == "ReciboSueldo")!.AsObject();
        Assert.Equal((15, true), ((int)type["monthlyDueDay"]!, (bool)type["monthlyArrears"]!));
        var luis = await EmployeeAsync(client, "Luis", "Paz", "20301112344");
        await EmployeeAsync(client, "Marta", "Ríos", "27301112284", new { engagementType = "Contratado" });
        // Todavía no empezó a pedirse.
        Assert.DoesNotContain("ReciboSueldo", (await RequirementsAsync(client, luis)).Keys);
        type["monthlyFrom"] = "2026-08-01";
        await Json(await client.PutAsJsonAsync($"/api/v1/hr/document-types/{(string)type["id"]!}", type));

        async Task<JsonElement> Row() => Assert.Single((await Json(await client.GetAsync("/api/v1/hr/monthly-control?months=4&receipts=true"))).EnumerateArray());
        async Task<string[]> Months() => [.. (await Row()).GetProperty("months").EnumerateArray().Select(m => m.GetProperty("state").GetString()!)];
        Assert.Equal(luis, (await Row()).GetProperty("employeeId").GetGuid());
        Assert.Equal(["NoCorresponde", "Falta", "Pendiente", "Pendiente"], await Months());
        var req = (await RequirementsAsync(client, luis))["ReciboSueldo"];
        Assert.Equal(("Vencido", "2026-08-01"), (req.GetProperty("state").GetString(), req.GetProperty("period").GetString()));

        // Primero el recibo firmado; la acreditación llega después y completa el mismo mes.
        async Task<Guid> Month(string period) => (await Json(await client.PostAsJsonAsync($"/api/v1/hr/employees/{luis}/documents", new { documentType = "ReciboSueldo", period }))).GetProperty("id").GetGuid();
        var august = await Month("2026-08-01");
        await Json(await client.PostAsync($"/api/v1/hr/documents/{august}/file", Pdf("recibo.pdf", "recibo")));
        req = (await RequirementsAsync(client, luis))["ReciboSueldo"];
        Assert.Equal(("SinArchivo", "comprobante de acreditación"), (req.GetProperty("state").GetString(), req.GetProperty("missingFile").GetString()));
        Assert.Equal(["NoCorresponde", "SinArchivo", "Pendiente", "Pendiente"], await Months());
        Assert.Contains(await NoticesAsync(new DateOnly(2026, 10, 2)), n => n.Detail == "agosto de 2026: falta comprobante de acreditación" && n.Severity == NoticeSeverity.Critical);

        Assert.Equal(august, await Month("2026-08-01"));
        await Json(await client.PostAsync($"/api/v1/hr/documents/{august}/file?slot=second", Pdf("banco.pdf", "banco")));
        await Json(await client.PostAsync($"/api/v1/hr/documents/{august}/file?slot=extra", Pdf("aguinaldo.pdf", "aguinaldo")));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/api/v1/hr/documents/{august}/file?slot=otro", Pdf("x.pdf", "x"))).StatusCode);
        Assert.Equal(["NoCorresponde", "Presentado", "Pendiente", "Pendiente"], await Months());
        req = (await RequirementsAsync(client, luis))["ReciboSueldo"];
        Assert.Equal(("Vigente", "2026-09-01", "2026-10-15"), (req.GetProperty("state").GetString(), req.GetProperty("period").GetString(), req.GetProperty("expiryDate").GetString()));
        foreach (var (slot, text) in new[] { ("", "recibo"), ("?slot=second", "banco"), ("?slot=extra", "aguinaldo") })
            Assert.Equal($"%PDF-1.4 {text}", await client.GetStringAsync($"/api/v1/hr/documents/{august}/file{slot}"));

        // Quien maneja legajos sin permiso para ver sueldos carga, pero no abre los archivos ni los manda a una planta.
        var profile = (await Json(await client.PostAsJsonAsync("/api/v1/company/permission-profiles", new { name = "Legajos", matrix = new Dictionary<string, string> { ["hr"] = "Edit" }, seeAmounts = true, seeCosts = false, seeSalaries = false }))).GetProperty("id").GetGuid();
        var user = (await Json(await client.PostAsJsonAsync("/api/v1/company/users", new { fullName = "Legajos", email = "legajos@example.com", role = "Comercial", password = "Clave-1234", profileId = profile }))).GetProperty("id").GetGuid();
        using var clerk = _factory.CreateClientForUser(user, "legajos@example.com");
        foreach (var slot in new[] { "", "?slot=second", "?slot=extra" })
            Assert.Equal(HttpStatusCode.Forbidden, (await clerk.GetAsync($"/api/v1/hr/documents/{august}/file{slot}")).StatusCode);
        var preview = $"/api/v1/hr/plant-packet/preview?employeeIds={luis}";
        Assert.DoesNotContain("Recibo de sueldo", await clerk.GetStringAsync(preview));
        Assert.Contains("comprobante de acreditación", await client.GetStringAsync(preview));
    }

    [Fact]
    public async Task Training_is_registered_for_several_people_with_one_file_and_is_asked_by_position()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var position = (await Json(await client.PostAsJsonAsync("/api/v1/hr/positions", new { title = "Técnico de campo", department = "Técnica" }))).GetProperty("id").GetGuid();
        await Json(await client.PutAsJsonAsync($"/api/v1/hr/positions/{position}/requirements", new { codes = new[] { "ManejoDefensivo" } }));
        var luis = await EmployeeAsync(client, "Luis", "Paz", "20301112344", new { positionId = position });
        var eva = await EmployeeAsync(client, "Eva", "Sol", "27301112233");

        async Task<Dictionary<Guid, Dictionary<string, JsonElement>>> Grid() =>
            (await Json(await client.GetAsync("/api/v1/hr/trainings"))).GetProperty("rows").EnumerateArray().ToDictionary(r => r.GetProperty("employeeId").GetGuid(),
                r => r.GetProperty("cells").EnumerateArray().ToDictionary(c => c.GetProperty("code").GetString()!, c => c));
        var before = await Grid();
        Assert.Equal("Falta", before[luis]["ManejoDefensivo"].GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Null, before[eva]["ManejoDefensivo"].GetProperty("state").ValueKind);

        MultipartFormDataContent Form(string people, bool file = true)
        {
            var form = file ? Pdf("asistencia.pdf", "firmas") : new MultipartFormDataContent();
            foreach (var (name, value) in new[] { ("code", "ManejoDefensivo"), ("date", "2026-09-10"), ("employeeIds", people) }) form.Add(new StringContent(value), name);
            return form;
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/v1/hr/trainings", Form(""))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/v1/hr/trainings", Form($"{luis}", file: false))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/v1/hr/trainings", Form($"{luis},{Guid.NewGuid()}"))).StatusCode);
        Assert.Equal(2, (await Json(await client.PostAsync("/api/v1/hr/trainings", Form($"{luis},{eva}")))).GetProperty("count").GetInt32());

        var after = await Grid();
        Assert.Equal("Vigente", after[eva]["ManejoDefensivo"].GetProperty("state").GetString());
        Assert.Equal("2027-09-09", after[luis]["ManejoDefensivo"].GetProperty("expiry").GetString());
        Assert.Equal("Vigente", State(await RequirementsAsync(client, luis), "ManejoDefensivo"));

        // El archivo es uno solo: borrar el de una persona no deja sin certificado a la otra.
        await Json(await client.DeleteWithReasonAsync($"/api/v1/hr/documents/{after[luis]["ManejoDefensivo"].GetProperty("documentId").GetGuid()}"));
        Assert.Equal("%PDF-1.4 firmas", await (await client.GetAsync($"/api/v1/hr/documents/{after[eva]["ManejoDefensivo"].GetProperty("documentId").GetGuid()}/file")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Epp_is_delivered_with_its_signed_receipt_and_its_replacement_is_noticed()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var luis = await EmployeeAsync(client, "Luis", "Paz", "20301112344");
        async Task<Guid> Deliver(string item, string date, string? replaceBy) =>
            (await Json(await client.PostAsJsonAsync($"/api/v1/hr/employees/{luis}/epp", new { itemName = item, quantity = 1, deliveryDate = date, replaceBy }))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/v1/hr/employees/{luis}/epp", new { itemName = "Casco", quantity = 1, deliveryDate = "2026-09-01", replaceBy = "2026-08-01" })).StatusCode);

        var shoes = await Deliver("Calzado de seguridad", "2025-09-01", "2026-09-01");
        await Deliver("Casco", "2026-01-10", "2026-10-20");
        await Deliver("Remera", "2026-01-10", null);
        await Json(await client.PostAsync($"/api/v1/hr/epp/{shoes}/file", Pdf("constancia.pdf", "firmada")));
        Assert.Equal("%PDF-1.4 firmada", await (await client.GetAsync($"/api/v1/hr/epp/{shoes}/file")).Content.ReadAsStringAsync());

        async Task<Dictionary<string, string>> States() => (await Json(await client.GetAsync($"/api/v1/hr/employees/{luis}/epp"))).EnumerateArray()
            .ToDictionary(e => $"{e.GetProperty("itemName").GetString()} {e.GetProperty("deliveryDate").GetString()}", e => e.GetProperty("state").GetString()!);
        var states = await States();
        Assert.Equal("Vencido", states["Calzado de seguridad 2025-09-01"]);
        Assert.Equal("PorVencer", states["Casco 2026-01-10"]);
        Assert.Equal("Entregado", states["Remera 2026-01-10"]);

        async Task<List<NoticeItem>> Notices() => [.. await _factory.Services.GetServices<INoticeProvider>().Single(p => p.Code == "hr.epp-replacement")
            .GetAsync(new NoticeContext(CrmWebApplicationFactory.DemoTenantId, _factory.DatabaseConnectionString, new DateOnly(2026, 10, 2)), CancellationToken.None)];
        Assert.Equal(["Paz, Luis — Calzado de seguridad", "Paz, Luis — Casco"], (await Notices()).Select(n => n.Title));

        // Entregar otro igual cierra la reposición; el anterior queda como historial y el próximo propone la misma duración.
        await Deliver("calzado de seguridad", "2026-10-01", "2027-10-01");
        Assert.Equal("Reemplazado", (await States())["Calzado de seguridad 2025-09-01"]);
        Assert.Equal("Paz, Luis — Casco", Assert.Single(await Notices()).Title);
        var known = (await Json(await client.GetAsync("/api/v1/hr/epp-items"))).EnumerateArray().Single(i => i.GetProperty("itemName").GetString() == "calzado de seguridad");
        Assert.Equal(12, known.GetProperty("months").GetInt32());
        await Json(await client.DeleteWithReasonAsync($"/api/v1/hr/epp/{shoes}"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/hr/epp/{shoes}/file")).StatusCode);
    }

    [Fact]
    public async Task Upgrade_makes_the_monthly_payment_monthly_once_and_respects_later_changes()
    {
        using var client = _factory.CreateAuthenticatedClient();
        await Json(await client.GetAsync("/api/v1/hr/document-types"));
        async Task<object?> Sql(string sql)
        {
            await using var db = new NpgsqlConnection(_factory.DatabaseConnectionString);
            await db.OpenAsync();
            await using var command = new NpgsqlCommand(sql, db);
            return await command.ExecuteScalarAsync();
        }
        async Task Ensure()
        {
            // Como un arranque nuevo: en el mismo proceso el esquema se prepara una sola vez.
            SchemaInitializationGate.ForgetDatabase(new NpgsqlConnectionStringBuilder(_factory.DatabaseConnectionString).Database!);
            using var scope = _factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<HumanResourcesDbContext>().EnsureHumanResourcesTablesAsync();
        }
        const string dueDay = """SELECT "MonthlyDueDay" FROM hr."DocumentTypes" WHERE "Code" = 'AportesAutonomo'""";

        // La base de producción todavía no tiene las columnas nuevas.
        var contractor = await EmployeeAsync(client, "Marta", "Ríos", "27301112284", new { engagementType = "Contratado" });
        var partner = await EmployeeAsync(client, "Pedro", "Leal", "20301112301", new { alsoSelfEmployed = true });
        foreach (var person in new[] { contractor, partner }) await DocumentAsync(client, person, "AportesAutonomo", issue: "2026-09-05");
        await Sql("""ALTER TABLE hr."DocumentTypes" DROP COLUMN "MonthlyDueDay", DROP COLUMN "MonthlyArrears"; ALTER TABLE hr."EmployeeDocuments" DROP COLUMN "Period"; ALTER TABLE hr."EppDeliveries" DROP COLUMN "ReplaceBy", DROP COLUMN "FileStorageKey", DROP COLUMN "FileName", DROP COLUMN "FileContentType", ADD COLUMN "SignedReceiptProofUrl" text; UPDATE hr."DocumentTypes" SET "ValidityMonths" = 1, "WarnDays" = 30 WHERE "Code" = 'AportesAutonomo';""");
        await Ensure();
        Assert.Equal(7, await Sql(dueDay));
        Assert.Equal(true, await Sql("""SELECT "MonthlyArrears" FROM hr."DocumentTypes" WHERE "Code" = 'AportesAutonomo'"""));
        // Eran un solo documento: el del contratado pasa a monotributo y el del socio sigue en autónomos.
        Assert.Equal("PagoMonotributo", await Sql($"""SELECT "DocumentType" FROM hr."EmployeeDocuments" WHERE "EmployeeId" = '{contractor}'"""));
        Assert.Equal("AportesAutonomo", await Sql($"""SELECT "DocumentType" FROM hr."EmployeeDocuments" WHERE "EmployeeId" = '{partner}'"""));
        Assert.Equal(4L, await Sql("""SELECT count(*) FROM information_schema.columns WHERE table_name = 'EppDeliveries' AND column_name IN ('ReplaceBy', 'FileStorageKey', 'FileName', 'FileContentType', 'SignedReceiptProofUrl')"""));
        await Sql("""UPDATE hr."DocumentTypes" SET "MonthlyDueDay" = 10 WHERE "Code" = 'AportesAutonomo'""");
        await Ensure();
        Assert.Equal(10, await Sql(dueDay));
    }

    [Fact]
    public async Task Expired_and_expiring_documents_reach_my_notices_and_old_files_still_open()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var employee = await EmployeeAsync(client, "Juan", "Gómez", "20301112220");
        await Json(await client.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/requirement-overrides", new { code = "LicenciaConducir", mode = "Agregar" }));
        await DocumentAsync(client, employee, "LicenciaConducir", expiry: "2026-09-01");

        var provider = _factory.Services.GetServices<INoticeProvider>().Single(p => p.Code == "hr.documents-expiring");
        var items = await provider.GetAsync(new NoticeContext(CrmWebApplicationFactory.DemoTenantId, _factory.DatabaseConnectionString, new DateOnly(2026, 10, 2)), CancellationToken.None);
        var item = Assert.Single(items);
        Assert.Equal("Gómez, Juan — Licencia de conducir", item.Title);
        Assert.Contains("Venció el 01/09/2026", item.Detail);
        Assert.Equal(NoticeSeverity.Critical, item.Severity);

        // Un documento cargado antes de este cambio (archivo dentro de la fila) se sigue pudiendo abrir.
        var legacy = Guid.NewGuid();
        await using (var db = new NpgsqlConnection(_factory.DatabaseConnectionString))
        {
            await db.OpenAsync();
            await using var insert = new NpgsqlCommand("""
                INSERT INTO hr."EmployeeDocuments" ("Id", "TenantId", "EmployeeId", "DocumentType", "Category", "FileName", "FileUrl", "Status", "UploadedAtUtc")
                VALUES (@id, @tenant, @employee, 'DNI', 'Ingreso', 'dni.pdf', @url, 'Presentado', now())
                """, db);
            insert.Parameters.AddWithValue("id", legacy);
            insert.Parameters.AddWithValue("tenant", CrmWebApplicationFactory.DemoTenantId);
            insert.Parameters.AddWithValue("employee", employee);
            insert.Parameters.AddWithValue("url", "data:application/pdf;base64," + Convert.ToBase64String(Encoding.ASCII.GetBytes("%PDF-1.4 VIEJO")));
            await insert.ExecuteNonQueryAsync();
        }
        Assert.Equal("%PDF-1.4 VIEJO", await (await client.GetAsync($"/api/v1/hr/documents/{legacy}/file")).Content.ReadAsStringAsync());
        Assert.Equal("Vigente", State(await RequirementsAsync(client, employee), "DNI"));

        // El estado mandado a mano se ignora, y el tablero cuenta los vencidos calculados.
        var summary = await Json(await client.GetAsync("/api/v1/hr/dashboard-summary"));
        Assert.Equal(1, summary.GetProperty("expiringDocsCount").GetInt32());

        // Y dice cuál es: primero lo vencido. Lo cargado con vencimiento cuenta aunque nadie lo pida.
        await DocumentAsync(client, employee, "AptoMedico", expiry: "2026-10-12");
        summary = await Json(await client.GetAsync("/api/v1/hr/dashboard-summary"));
        Assert.Equal(2, summary.GetProperty("expiringDocsCount").GetInt32());
        var due = summary.GetProperty("due").EnumerateArray().ToList();
        Assert.Equal(("Gómez, Juan", "Licencia de conducir", "Vencido", -31),
            (due[0].GetProperty("employeeName").GetString()!, due[0].GetProperty("name").GetString()!, due[0].GetProperty("state").GetString()!, due[0].GetProperty("daysRemaining").GetInt32()));
        var medical = Assert.Single(due, d => d.GetProperty("state").GetString() == "PorVencer");
        Assert.Equal(("AptoMedico", "2026-10-12"), (medical.GetProperty("code").GetString()!, medical.GetProperty("expiryDate").GetString()!));
        // El CV falta, pero no es de los que vencen; el DNI está vigente y no figura.
        Assert.False(due.Single(d => d.GetProperty("code").GetString() == "CV").GetProperty("expires").GetBoolean());
        Assert.DoesNotContain(due, d => d.GetProperty("code").GetString() == "DNI");
    }
}
