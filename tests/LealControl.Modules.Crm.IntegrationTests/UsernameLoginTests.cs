using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>Se entra con el usuario; el correo es opcional y sigue sirviendo a los usuarios de antes.</summary>
public sealed class UsernameLoginTests : IAsyncLifetime
{
    private const string Password = "Clave-1234";
    private readonly CrmWebApplicationFactory _factory = new();

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private Task<HttpResponseMessage> Create(string? username, string? email = null, string password = Password) =>
        _factory.CreateAuthenticatedClient().PostAsJsonAsync("/api/v1/company/users", new { fullName = "Persona Inventada", username, email, role = "Comercial", password });

    private Task<HttpResponseMessage> Login(object body) => _factory.CreateClient().PostAsJsonAsync("/api/v1/auth/login", body);

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(text);
        return JsonDocument.Parse(text).RootElement;
    }

    [Fact]
    public async Task Enters_with_the_username_without_any_email()
    {
        await Json(await Create(" Ana.Prueba "));
        var session = await Json(await Login(new { username = "ANA.prueba", password = Password }));

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("token").GetString());
        var me = await Json(await client.GetAsync("/api/v1/auth/me"));
        me.GetProperty("user").GetProperty("fullName").GetString().Should().Be("Persona Inventada");
    }

    [Fact]
    public async Task Two_users_without_email_do_not_collide_and_usernames_are_unique()
    {
        await Json(await Create("uno.prueba"));
        await Json(await Create("dos.prueba"));
        (await Create("Uno.Prueba")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Create("con espacio")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Create("mail@example.com")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Create(null)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Create("tres.prueba", password: "corta1")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        // Sin correo, un correo vacío no abre ninguna puerta.
        (await Login(new { username = "", email = "", password = Password })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task An_email_user_gets_a_username_and_both_work()
    {
        var user = await Json(await Create(null, "antes@example.com"));
        await Json(await Login(new { email = "antes@example.com", password = Password }));

        var id = user.GetProperty("id").GetGuid();
        await Json(await _factory.CreateAuthenticatedClient().PutAsJsonAsync($"/api/v1/company/users/{id}",
            new { id, fullName = "Persona Inventada", role = "Comercial", isActive = true, username = "antes.ahora" }));

        await Json(await Login(new { username = "antes.ahora", password = Password }));
        await Json(await Login(new { username = "antes@example.com", password = Password }));
    }

    [Fact]
    public async Task Five_failures_lock_the_user_and_a_new_password_unlocks()
    {
        var user = await Json(await Create("bloqueo.prueba"));
        for (var i = 0; i < 5; i++)
            (await Login(new { username = "bloqueo.prueba", password = "Otra-9999" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Login(new { username = "bloqueo.prueba", password = Password })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var id = user.GetProperty("id").GetGuid();
        var updated = await Json(await _factory.CreateAuthenticatedClient().PutAsJsonAsync($"/api/v1/company/users/{id}",
            new { id, fullName = "Persona Inventada", role = "Comercial", isActive = true, password = "Nueva-5678" }));
        updated.GetProperty("lockedUntilUtc").ValueKind.Should().Be(JsonValueKind.Null);
        await Json(await Login(new { username = "bloqueo.prueba", password = "Nueva-5678" }));
    }

    [Fact]
    public async Task Each_person_changes_their_own_password()
    {
        await Json(await Create("cambio.prueba"));
        var session = await Json(await Login(new { username = "cambio.prueba", password = Password }));
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("token").GetString());

        (await client.PostAsJsonAsync("/api/v1/auth/change-password", new { currentPassword = "Mal-0000", newPassword = "Nueva-5678" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.PostAsJsonAsync("/api/v1/auth/change-password", new { currentPassword = Password, newPassword = "cambio.prueba1" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.PostAsJsonAsync("/api/v1/auth/change-password", new { currentPassword = Password, newPassword = "Nueva-5678" })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await Login(new { username = "cambio.prueba", password = Password })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await Json(await Login(new { username = "cambio.prueba", password = "Nueva-5678" }));
    }
}
