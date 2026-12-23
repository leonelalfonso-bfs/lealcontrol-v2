using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LealControl.BuildingBlocks.Persistence;
using LealControl.Modules.HumanResources.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>Flota 2a: personas de RRHH en la flota, con credenciales obligatorias según su rol. Reloj: 2/10/2026.</summary>
public sealed class FleetPeopleApiTests : IAsyncLifetime
{
    private readonly CrmWebApplicationFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.Clone();
    }

    private static async Task<Guid> EmployeeAsync(HttpClient client, string first, string last) =>
        (await Json(await client.PostAsJsonAsync("/api/v1/hr/employees", new
        {
            firstName = first, lastName = last, documentNumber = "30111222", cuil = "20301112220", hireDate = "2020-01-01T00:00:00Z"
        }))).GetProperty("id").GetGuid();

    [Fact]
    public async Task Cargo_driver_needs_only_the_license_and_renewals_work_like_vehicle_documents()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var juan = await EmployeeAsync(client, "Juan", "Gómez");
        var ana = await EmployeeAsync(client, "Ana", "Ruiz");

        var available = await Json(await client.GetAsync("/api/v1/fleet/people/available"));
        Assert.Equal(2, available.GetArrayLength());

        using (var noRole = await client.PostAsJsonAsync("/api/v1/fleet/people", new { employeeId = juan }))
            Assert.Equal(HttpStatusCode.BadRequest, noRole.StatusCode);
        var member = await Json(await client.PostAsJsonAsync("/api/v1/fleet/people", new { employeeId = juan, isCargoDriver = true }));
        Assert.True(member.GetProperty("isDriver").GetBoolean()); // chofer de cargas también es chofer
        Assert.Equal(1, member.GetProperty("missingCount").GetInt32()); // la licencia; la LiNTI ya no existe
        using (var duplicate = await client.PostAsJsonAsync("/api/v1/fleet/people", new { employeeId = juan, isDriver = true }))
            Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Equal(1, (await Json(await client.GetAsync("/api/v1/fleet/people/available"))).GetArrayLength());

        var id = member.GetProperty("id").GetGuid();
        // Se cargan en el legajo; Flota las lee de ahí.
        var documents = $"/api/v1/hr/employees/{juan}/documents";
        await Json(await client.PostAsJsonAsync(documents, new { documentType = "LicenciaConducir", detail = "e1", number = "123", expiryDate = "2026-10-10" }));
        await Json(await client.PostAsJsonAsync(documents, new { documentType = "AptoMedico", expiryDate = "2026-09-30" }));
        // Uno sin fecha no tapa al vencido.
        await Json(await client.PostAsJsonAsync(documents, new { documentType = "AptoMedico" }));
        var license = (await Json(await client.GetAsync(documents))).EnumerateArray().Single(d => d.GetProperty("documentType").GetString() == "LicenciaConducir");
        Assert.Equal("E1", license.GetProperty("detail").GetString());
        Assert.Equal("PorVencer", license.GetProperty("state").GetString());

        var panel = await Json(await client.GetAsync("/api/v1/fleet/people/expirations"));
        Assert.Equal(1, panel.GetProperty("expired").GetInt32());
        Assert.Equal(1, panel.GetProperty("dueSoon").GetInt32());
        Assert.Equal(0, panel.GetProperty("missing").GetInt32());

        // Renovar la licencia y borrar la renovación cargada por error.
        var renewed = await Json(await client.PostAsJsonAsync(documents, new { documentType = "LicenciaConducir", detail = "E1", expiryDate = "2031-10-10" }));
        Assert.Equal(0, (await Json(await client.GetAsync("/api/v1/fleet/people/expirations"))).GetProperty("dueSoon").GetInt32());
        // Tiene la fecha pero no el PDF: Flota la toma, el legajo pide el archivo.
        Assert.Equal("SinArchivo", await StateAsync(client, juan, "LicenciaConducir"));
        using (var deleted = await client.DeleteWithReasonAsync($"/api/v1/hr/documents/{renewed.GetProperty("id").GetGuid()}"))
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(1, (await Json(await client.GetAsync("/api/v1/fleet/people/expirations"))).GetProperty("dueSoon").GetInt32());

        // Autoelevadorista: le falta el carnet. Y el aviso personal lo muestra.
        await Json(await client.PostAsJsonAsync("/api/v1/fleet/people", new { employeeId = ana, isForkliftOperator = true }));
        var groups = (await Json(await client.GetAsync("/api/v1/notices/mine"))).GetProperty("groups").EnumerateArray().ToList();
        var people = groups.Single(g => g.GetProperty("code").GetString() == "hr.documents-expiring");
        Assert.Contains(people.GetProperty("items").EnumerateArray(), i => i.GetProperty("title").GetString() == "Ruiz, Ana — Carnet de autoelevadorista");
        Assert.Contains(people.GetProperty("items").EnumerateArray(), i => i.GetProperty("title").GetString() == "Gómez, Juan — Apto médico");

        // Lo que pide el rol no se exime: se quita el rol y deja de pedirse.
        using (var exempt = await client.PostAsJsonAsync($"/api/v1/hr/employees/{juan}/requirement-overrides", new { code = "LicenciaConducir", mode = "Eximir", reason = "No hace cargas" }))
            Assert.Equal(HttpStatusCode.BadRequest, exempt.StatusCode);
        using (var role = await client.PutAsJsonAsync($"/api/v1/fleet/people/{id}", new { employeeId = juan, isDriver = true }))
            Assert.Equal(HttpStatusCode.NoContent, role.StatusCode);
        Assert.Equal("PorVencer", await StateAsync(client, juan, "LicenciaConducir"));
    }

    private static async Task<string?> StateAsync(HttpClient client, Guid employee, string code)
    {
        var row = (await Json(await client.GetAsync($"/api/v1/hr/employees/{employee}/dossier"))).GetProperty("requirements").EnumerateArray()
            .FirstOrDefault(r => r.GetProperty("code").GetString() == code);
        return row.ValueKind == JsonValueKind.Undefined ? null : row.GetProperty("state").GetString();
    }

    [Fact]
    public async Task Old_fleet_credentials_are_copied_once_to_the_file_without_losing_dates_or_scans()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var juan = await EmployeeAsync(client, "Juan", "Gómez");
        await Json(await client.PostAsJsonAsync("/api/v1/fleet/people", new { employeeId = juan, isDriver = true }));
        await using var db = new NpgsqlConnection(_factory.DatabaseConnectionString);
        await db.OpenAsync();
        async Task Run(string sql)
        {
            await using var cmd = new NpgsqlCommand(sql, db);
            await cmd.ExecuteNonQueryAsync();
        }
        // Lo mismo que hace el arranque sobre una base que ya existe.
        async Task StartUpAsync()
        {
            SchemaInitializationGate.ForgetDatabase(db.Database);
            using var scope = _factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<HumanResourcesDbContext>().EnsureHumanResourcesTablesAsync();
        }
        // El legajo como estaba antes de esta versión.
        await Run("""ALTER TABLE hr."EmployeeDocuments" DROP COLUMN "Detail", DROP COLUMN "Number", DROP COLUMN "Issuer", DROP COLUMN "WarnDays";""");
        // La tabla como quedó en una empresa que ya usaba Flota: vigente con escaneo, su renovación anterior, una carga corregida y otra credencial.
        await Run("""
            CREATE TABLE fleet."PersonCredentials" ("Id" uuid PRIMARY KEY, "TenantId" uuid NOT NULL, "EmployeeId" uuid NOT NULL, "Type" integer NOT NULL,
                "Category" character varying(40), "Number" character varying(60) NOT NULL DEFAULT '', "Issuer" character varying(120),
                "IssueDateUtc" timestamptz NOT NULL, "ExpirationDateUtc" timestamptz NOT NULL, "AlertDaysBefore" integer NOT NULL DEFAULT 30,
                "IsActive" boolean NOT NULL DEFAULT true, "CreatedAtUtc" timestamptz NOT NULL,
                "FileStorageKey" character varying(300), "FileName" character varying(200), "FileContentType" character varying(100));
            """);
        await Run($"""
            INSERT INTO fleet."PersonCredentials" VALUES
                (gen_random_uuid(), '{CrmWebApplicationFactory.DemoTenantId}', '{juan}', 0, 'B1', '777', 'Municipio', '2024-03-01 12:00Z', '2027-01-10 12:00Z', 120, true, now(), 'k/lic.pdf', 'lic.pdf', 'application/pdf'),
                (gen_random_uuid(), '{CrmWebApplicationFactory.DemoTenantId}', '{juan}', 0, 'B1', '', NULL, '0001-01-01 00:00Z', '2024-01-10 12:00Z', 30, false, now(), NULL, NULL, NULL),
                (gen_random_uuid(), '{CrmWebApplicationFactory.DemoTenantId}', '{juan}', 0, 'B1', '', NULL, '0001-01-01 00:00Z', '2072-01-10 12:00Z', 30, false, now(), NULL, NULL, NULL),
                (gen_random_uuid(), '{CrmWebApplicationFactory.DemoTenantId}', '{juan}', 4, 'Altura', '', NULL, '0001-01-01 00:00Z', '2028-01-10 12:00Z', 30, true, now(), NULL, NULL, NULL);
            """);
        await StartUpAsync();

        var documents = $"/api/v1/hr/employees/{juan}/documents";
        var docs = (await Json(await client.GetAsync(documents))).EnumerateArray().ToList();
        Assert.Equal(3, docs.Count);
        var license = docs.Single(d => d.GetProperty("number").GetString() == "777");
        Assert.Equal("2027-01-10", license.GetProperty("effectiveExpiry").GetString());
        Assert.True(license.GetProperty("hasFile").GetBoolean());
        Assert.Equal(120, license.GetProperty("warnDays").GetInt32());
        Assert.Equal("PorVencer", license.GetProperty("state").GetString()); // 100 días: avisa con 120
        var panel = await Json(await client.GetAsync("/api/v1/fleet/people/expirations"));
        Assert.Equal("2027-01-10", Assert.Single(panel.GetProperty("items").EnumerateArray()).GetProperty("expirationDate").GetString());

        // Correrla de nuevo no duplica ni revive uno borrado en el legajo; la tabla vieja queda entera.
        var other = docs.Single(d => d.GetProperty("documentType").GetString() == "Otro").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteWithReasonAsync($"/api/v1/hr/documents/{other}")).StatusCode);
        await StartUpAsync();
        Assert.Equal(2, (await Json(await client.GetAsync(documents))).GetArrayLength());
        await using var count = new NpgsqlCommand("""SELECT count(*) FROM fleet."PersonCredentials" WHERE "MovedToHrAtUtc" IS NOT NULL""", db);
        Assert.Equal(4L, await count.ExecuteScalarAsync());
    }

    [Fact]
    public async Task An_old_linti_no_longer_blocks_or_warns_and_stays_as_history()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var juan = await EmployeeAsync(client, "Juan", "Gómez");
        await Json(await client.PostAsJsonAsync("/api/v1/fleet/people", new { employeeId = juan, isCargoDriver = true }));
        await using var db = new NpgsqlConnection(_factory.DatabaseConnectionString);
        await db.OpenAsync();
        async Task StartUpAsync()
        {
            SchemaInitializationGate.ForgetDatabase(db.Database);
            using var scope = _factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<HumanResourcesDbContext>().EnsureHumanResourcesTablesAsync();
        }
        async Task Run(string sql)
        {
            await using var cmd = new NpgsqlCommand(sql, db);
            await cmd.ExecuteNonQueryAsync();
        }
        // El catálogo de una empresa que ya lo pedía, con una LiNTI vencida cargada.
        await Json(await client.GetAsync($"/api/v1/hr/employees/{juan}/dossier"));
        await Run($"""
            INSERT INTO hr."DocumentTypes" ("Id", "TenantId", "Code", "Name", "Category", "Expires", "WarnDays", "RequiresFile", "RequiredForAll", "AppliesTo", "IsActive", "SortOrder")
            VALUES (gen_random_uuid(), '{CrmWebApplicationFactory.DemoTenantId}', 'Linti', 'LINTI', 'Periodico', true, 30, true, false, 'Todos', true, 150);
            """);
        var documents = $"/api/v1/hr/employees/{juan}/documents";
        await Json(await client.PostAsJsonAsync(documents, new { documentType = "Linti", expiryDate = "2026-09-30" }));
        await Json(await client.PostAsJsonAsync(documents, new { documentType = "LicenciaConducir", detail = "E1", expiryDate = "2031-10-10" }));
        await StartUpAsync();

        Assert.Null(await StateAsync(client, juan, "Linti"));
        var panel = await Json(await client.GetAsync("/api/v1/fleet/people/expirations"));
        Assert.Equal(0, panel.GetProperty("expired").GetInt32());
        Assert.Equal(0, panel.GetProperty("missing").GetInt32());
        Assert.DoesNotContain("LINTI", await (await client.GetAsync("/api/v1/notices/mine")).Content.ReadAsStringAsync());
        Assert.Contains((await Json(await client.GetAsync(documents))).EnumerateArray(), d => d.GetProperty("documentType").GetString() == "Linti");

        // Si la empresa vuelve a activar el tipo, el próximo arranque no se lo apaga.
        await Run("""UPDATE hr."DocumentTypes" SET "IsActive" = true WHERE "Code" = 'Linti';""");
        await StartUpAsync();
        await using var active = new NpgsqlCommand("""SELECT "IsActive" FROM hr."DocumentTypes" WHERE "Code" = 'Linti'""", db);
        Assert.Equal(true, await active.ExecuteScalarAsync());
    }
}

/// <summary>El arranque en staging copia credenciales sobre un EmployeeDocuments viejo, sin las columnas nuevas.</summary>
public sealed class FleetCredentialSchemaMigrationTests : IAsyncLifetime
{
    private readonly CrmWebApplicationFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Ensure_hr_tables_copies_fleet_credentials_after_adding_missing_document_columns()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var created = await client.PostAsJsonAsync("/api/v1/hr/employees", new
        {
            firstName = "Juan", lastName = "Gómez", documentNumber = "30111222", cuil = "20301112220", hireDate = "2020-01-01T00:00:00Z"
        });
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync());
        using var createdDoc = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var juan = createdDoc.RootElement.GetProperty("id").GetGuid();

        await using var db = new NpgsqlConnection(_factory.DatabaseConnectionString);
        await db.OpenAsync();
        await using (var drop = new NpgsqlCommand("""
            ALTER TABLE hr."EmployeeDocuments"
                DROP COLUMN IF EXISTS "FileStorageKey",
                DROP COLUMN IF EXISTS "FileContentType",
                DROP COLUMN IF EXISTS "Detail",
                DROP COLUMN IF EXISTS "Number",
                DROP COLUMN IF EXISTS "Issuer",
                DROP COLUMN IF EXISTS "WarnDays"
            """, db))
            await drop.ExecuteNonQueryAsync();
        await using (var create = new NpgsqlCommand("""
            CREATE TABLE fleet."PersonCredentials" ("Id" uuid PRIMARY KEY, "TenantId" uuid NOT NULL, "EmployeeId" uuid NOT NULL, "Type" integer NOT NULL,
                "Category" character varying(40), "Number" character varying(60) NOT NULL DEFAULT '', "Issuer" character varying(120),
                "IssueDateUtc" timestamptz NOT NULL, "ExpirationDateUtc" timestamptz NOT NULL, "AlertDaysBefore" integer NOT NULL DEFAULT 30,
                "IsActive" boolean NOT NULL DEFAULT true, "CreatedAtUtc" timestamptz NOT NULL,
                "FileStorageKey" character varying(300), "FileName" character varying(200), "FileContentType" character varying(100))
            """, db))
            await create.ExecuteNonQueryAsync();
        await using (var insert = new NpgsqlCommand($"""
            INSERT INTO fleet."PersonCredentials" VALUES
                (gen_random_uuid(), '{CrmWebApplicationFactory.DemoTenantId}', '{juan}', 0, 'B1', '888', 'Municipio',
                 '2024-03-01 12:00Z', '2027-01-10 12:00Z', 30, true, now(), 'k/lic.pdf', 'lic.pdf', 'application/pdf')
            """, db))
            await insert.ExecuteNonQueryAsync();

        SchemaInitializationGate.Reset();
        using (var scope = _factory.Services.CreateScope())
        {
            var hr = scope.ServiceProvider.GetRequiredService<HumanResourcesDbContext>();
            await hr.EnsureHrTablesAsync();
        }

        var list = await client.GetAsync($"/api/v1/hr/employees/{juan}/documents");
        Assert.True(list.IsSuccessStatusCode, await list.Content.ReadAsStringAsync());
        using var docs = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        var row = Assert.Single(docs.RootElement.EnumerateArray());
        Assert.Equal("888", row.GetProperty("number").GetString());
        Assert.True(row.GetProperty("hasFile").GetBoolean());
    }
}
