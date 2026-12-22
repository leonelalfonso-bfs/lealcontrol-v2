using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LealControl.BuildingBlocks.Notices;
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

        // Socio empleado que aporta como autónomo: se le pide el pago mensual (vigencia 1 mes desde la emisión).
        var partner = await EmployeeAsync(client, "Pedro", "Leal", "20301112301", new { alsoSelfEmployed = true });
        await DocumentAsync(client, partner, "AportesAutonomo", issue: "2026-09-05");
        var partnerReqs = await RequirementsAsync(client, partner);
        Assert.Equal("Vinculación", partnerReqs["AportesAutonomo"].GetProperty("source").GetString());
        Assert.Equal("PorVencer", State(partnerReqs, "AportesAutonomo"));
        Assert.Contains("AltaTemprana", partnerReqs.Keys);

        // Contratado: sin alta temprana ni cuenta sueldo; con pago mensual, seguro y contrato.
        var contractor = await EmployeeAsync(client, "Marta", "Ríos", "27301112284", new { engagementType = "Contratado" });
        var contractorReqs = await RequirementsAsync(client, contractor);
        Assert.DoesNotContain("AltaTemprana", contractorReqs.Keys);
        Assert.DoesNotContain("DatosBancarios", contractorReqs.Keys);
        Assert.Contains("AportesAutonomo", contractorReqs.Keys);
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
    }
}
