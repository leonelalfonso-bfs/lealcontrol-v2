using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using LealControl.Api.People;
using Npgsql;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>Plan 70, PR 1.1: la persona es la ficha central; usuario y empleado son cosas que una persona tiene o no.</summary>
public sealed class PeopleApiTests : IAsyncLifetime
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

    private static async Task<JsonElement> EmployeeAsync(HttpClient client, string first, string last, string cuil, string? email = null, Guid? personId = null) =>
        await Json(await client.PostAsJsonAsync("/api/v1/hr/employees", new
        {
            firstName = first, lastName = last, documentNumber = new string(cuil.Where(char.IsDigit).ToArray()).Substring(2, 8), cuil, email = email ?? "", hireDate = "2020-01-01T00:00:00Z", personId
        }));

    private static async Task<JsonElement> UserAsync(HttpClient client, string fullName, string email, Guid? personId = null) =>
        await Json(await client.PostAsJsonAsync("/api/v1/company/users", new { fullName, email, role = "Comercial", password = "Clave-1234", personId }));

    private static Guid PersonOf(JsonElement element) => element.GetProperty("personId").GetGuid();

    private static async Task<JsonElement> PutEmployeeAsync(HttpClient client, Guid id, Action<JsonObject> change)
    {
        var current = JsonNode.Parse(await client.GetStringAsync($"/api/v1/hr/employees/{id}"))!.AsObject();
        change(current);
        return await Json(await client.PutAsJsonAsync($"/api/v1/hr/employees/{id}", current));
    }

    [Fact]
    public async Task An_employee_and_a_user_with_the_same_mail_are_one_person_named_as_in_the_file()
    {
        using var admin = _factory.CreateAuthenticatedClient();
        var employee = await EmployeeAsync(admin, "Ana", "Ruiz", "27301112233", "ana.ruiz@example.com");
        var person = PersonOf(employee);

        // El usuario se llama distinto, pero es la misma persona: manda el nombre del legajo.
        var user = await UserAsync(admin, "Ana R.", "Ana.Ruiz@example.com");
        Assert.Equal(person, PersonOf(user));
        Assert.Equal("Ana Ruiz", user.GetProperty("fullName").GetString());

        var view = await Json(await admin.GetAsync($"/api/v1/people/{person}"));
        Assert.Equal("Ana Ruiz", view.GetProperty("displayName").GetString());
        Assert.Equal(user.GetProperty("id").GetGuid(), view.GetProperty("user").GetProperty("id").GetGuid());
        Assert.Equal(employee.GetProperty("id").GetGuid(), view.GetProperty("employee").GetProperty("id").GetGuid());

        // Desde Usuarios no se le cambia el nombre a un empleado.
        var userId = user.GetProperty("id").GetGuid();
        var renamed = await Json(await admin.PutAsJsonAsync($"/api/v1/company/users/{userId}", new { id = userId, fullName = "Otro Nombre", role = "Comercial", isActive = true }));
        Assert.Equal("Ana Ruiz", renamed.GetProperty("fullName").GetString());

        // Corregir el nombre en el legajo corrige el usuario.
        await PutEmployeeAsync(admin, employee.GetProperty("id").GetGuid(), e => e["lastName"] = "Ruiz Díaz");
        var users = await Json(await admin.GetAsync("/api/v1/company/users"));
        Assert.Contains(users.EnumerateArray(), u => u.GetProperty("id").GetGuid() == userId && u.GetProperty("fullName").GetString() == "Ana Ruiz Díaz");

        // Cada uno ve su propia persona, con su empleado.
        using var ana = _factory.CreateClientForUser(userId, "ana.ruiz@example.com");
        var me = await Json(await ana.GetAsync("/api/v1/people/me"));
        Assert.Equal(person, me.GetProperty("id").GetGuid());
        Assert.Equal(employee.GetProperty("id").GetGuid(), me.GetProperty("employee").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task The_request_cannot_choose_the_person_of_an_employee()
    {
        using var admin = _factory.CreateAuthenticatedClient();
        var boss = await UserAsync(admin, "Dueño", "duenio@example.com");
        var bossPerson = PersonOf(boss);

        var employee = await EmployeeAsync(admin, "Juan", "Gómez", "20301112220", personId: bossPerson);
        Assert.NotEqual(bossPerson, PersonOf(employee));

        var edited = await PutEmployeeAsync(admin, employee.GetProperty("id").GetGuid(), e => e["personId"] = bossPerson);
        Assert.Equal(PersonOf(employee), PersonOf(edited));
        var view = await Json(await admin.GetAsync($"/api/v1/people/{bossPerson}"));
        Assert.Equal("Dueño", view.GetProperty("displayName").GetString());
        Assert.Equal(JsonValueKind.Null, view.GetProperty("employee").ValueKind);
    }

    [Fact]
    public async Task A_rehire_is_the_same_person_but_two_active_employees_never_share_one()
    {
        using var admin = _factory.CreateAuthenticatedClient();
        var first = await EmployeeAsync(admin, "Luis", "Pérez", "20301112247");
        var twin = await EmployeeAsync(admin, "Luis", "Pérez", "20301112247");
        Assert.NotEqual(PersonOf(first), PersonOf(twin)); // dos vigentes con el mismo CUIL: no se juntan solos

        await PutEmployeeAsync(admin, first.GetProperty("id").GetGuid(), e =>
        {
            e["status"] = "Terminated";
            e["terminationDate"] = "2024-06-30T00:00:00Z";
        });

        // Reingreso: vuelve a la persona del legajo dado de baja, no a la del que sigue vigente.
        var again = await EmployeeAsync(admin, "Luis", "Pérez", "20-30111224-7");
        Assert.Equal(PersonOf(first), PersonOf(again));
        var view = await Json(await admin.GetAsync($"/api/v1/people/{PersonOf(again)}"));
        Assert.Equal(again.GetProperty("id").GetGuid(), view.GetProperty("employee").GetProperty("id").GetGuid());
        Assert.Equal(1, view.GetProperty("pastEmployments").GetArrayLength());
    }

    [Fact]
    public async Task A_user_who_is_not_an_employee_is_a_person_too_and_a_person_has_one_user()
    {
        using var admin = _factory.CreateAuthenticatedClient();
        var accountant = await UserAsync(admin, "Estudio Contable", "estudio@example.com");
        var person = PersonOf(accountant);
        var view = await Json(await admin.GetAsync($"/api/v1/people/{person}"));
        Assert.Equal(JsonValueKind.Null, view.GetProperty("employee").ValueKind);

        // Sin legajo, el nombre se cambia desde Usuarios.
        var id = accountant.GetProperty("id").GetGuid();
        await Json(await admin.PutAsJsonAsync($"/api/v1/company/users/{id}", new { id, fullName = "Estudio Contable SRL", role = "Comercial", isActive = true }));
        Assert.Equal("Estudio Contable SRL", (await Json(await admin.GetAsync($"/api/v1/people/{person}"))).GetProperty("displayName").GetString());

        using var taken = await admin.PostAsJsonAsync("/api/v1/company/users", new { fullName = "Otro", email = "otro@example.com", role = "Comercial", password = "Clave-1234", personId = person });
        Assert.Equal(HttpStatusCode.BadRequest, taken.StatusCode);
        Assert.Contains("ya tiene otro usuario", await taken.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task First_load_joins_users_by_mail_or_name_and_leaves_doubts_apart()
    {
        using var admin = _factory.CreateAuthenticatedClient();
        var jose = await EmployeeAsync(admin, "José", "Pérez", "20301112263");
        var maria = await EmployeeAsync(admin, "María", "Gómez", "20301112298", "maria@example.com");
        var homonym1 = await EmployeeAsync(admin, "Carlos", "López", "20301112271");
        var homonym2 = await EmployeeAsync(admin, "Carlos", "López", "20301112301");
        var byName = (await UserAsync(admin, "perez  jose", "jp@example.com")).GetProperty("id").GetGuid();
        var byMail = (await UserAsync(admin, "Mari", "MARIA@example.com")).GetProperty("id").GetGuid();
        var doubtful = (await UserAsync(admin, "Carlos Lopez", "cl@example.com")).GetProperty("id").GetGuid();

        // Como antes de este cambio: nadie tiene persona.
        await using var db = new NpgsqlConnection(_factory.DatabaseConnectionString);
        await db.OpenAsync();
        await using (var reset = new NpgsqlCommand("""
            UPDATE hr."Employees" SET "PersonId" = NULL;
            UPDATE public.tenant_users SET "PersonId" = NULL, "FullName" = 'Mari' WHERE "Email" = 'maria@example.com';
            UPDATE public.tenant_users SET "PersonId" = NULL;
            DELETE FROM public.people;
            """, db))
            await reset.ExecuteNonQueryAsync();

        for (var run = 0; run < 2; run++) // dos veces: no duplica
            await using (var backfill = new NpgsqlCommand(PeopleBackfill.Sql, db))
                await backfill.ExecuteNonQueryAsync();

        async Task<Guid?> UserPerson(Guid id)
        {
            await using var cmd = new NpgsqlCommand($"""SELECT "PersonId" FROM public.tenant_users WHERE "Id" = '{id}'""", db);
            return await cmd.ExecuteScalarAsync() as Guid?;
        }

        Assert.Equal(jose.GetProperty("id").GetGuid(), await UserPerson(byName)); // nombre sin acentos y en otro orden
        Assert.Equal(maria.GetProperty("id").GetGuid(), await UserPerson(byMail)); // mail igual
        Assert.Equal(doubtful, await UserPerson(doubtful)); // dos candidatos: persona propia, se ordena a mano
        await using (var count = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM public.people) - (SELECT count(*) FROM hr."Employees")
                 - (SELECT count(*) FROM public.tenant_users WHERE "PersonId" = "Id")
            """, db))
            Assert.Equal(0L, (long)(await count.ExecuteScalarAsync())!);
        await using (var name = new NpgsqlCommand($"""SELECT "FullName" FROM public.tenant_users WHERE "Id" = '{byMail}'""", db))
            Assert.Equal("María Gómez", await name.ExecuteScalarAsync()); // el usuario toma el nombre del legajo
        Assert.NotEqual(homonym1.GetProperty("id").GetGuid(), homonym2.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task People_are_seen_by_hr_or_user_admins_and_everyone_sees_their_own()
    {
        using var admin = _factory.CreateAuthenticatedClient();
        var profile = await Json(await admin.PostAsJsonAsync("/api/v1/company/permission-profiles", new
        {
            name = "Chofer", matrix = new Dictionary<string, string> { ["fleet"] = "Edit" }, seeAmounts = false, seeCosts = false, seeSalaries = false
        }));
        var user = await Json(await admin.PostAsJsonAsync("/api/v1/company/users", new
        {
            fullName = "Chofer", email = "chofer@example.com", role = "Comercial", password = "Clave-1234", profileId = profile.GetProperty("id").GetGuid()
        }));
        using var driver = _factory.CreateClientForUser(user.GetProperty("id").GetGuid(), "chofer@example.com");

        using (var list = await driver.GetAsync("/api/v1/people"))
            Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(PersonOf(user), (await Json(await driver.GetAsync("/api/v1/people/me"))).GetProperty("id").GetGuid());
        Assert.Contains((await Json(await admin.GetAsync("/api/v1/people?search=chofer"))).EnumerateArray(),
            p => p.GetProperty("id").GetGuid() == PersonOf(user));
    }
}
