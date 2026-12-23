using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>El BBVA muestra la misma operación con un texto distinto según el día en que se baja. Datos inventados.</summary>
public sealed class FinanceBankDuplicatesApiTests : IClassFixture<CrmWebApplicationFactory>
{
    private readonly CrmWebApplicationFactory _factory;

    public FinanceBankDuplicatesApiTests(CrmWebApplicationFactory factory) => _factory = factory;

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
        return doc.RootElement.Clone();
    }

    private static async Task<Guid> AccountAsync(HttpClient client, string name) => (await Json(await client.PostAsJsonAsync("/api/v1/finance/accounts",
        new { name, currency = "ARS", type = "Bank", openingBalance = 0m, bookingMode = "Statement" }))).GetProperty("id").GetGuid();

    private static object File(Guid accountId, params string[] rows) => new
    {
        accountId, fileName = "Frances.csv",
        fileBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("Fecha;Fecha Valor;Concepto;Codigo;Número Documento;Oficina;Crédito;Débito;Detalle;\r\n" + string.Join("\r\n", rows)))
    };

    private static async Task<List<JsonElement>> Movements(HttpClient client, Guid account) =>
        (await Json(await client.GetAsync($"/api/v1/finance/accounts/{account}/movements"))).EnumerateArray().ToList();

    private const string Provisional = "09-12-2026;09-12-2026;CUENTA PROPIA OP.3000001;983;;587;500.000,00;;;";
    private const string Final = "10-12-2026;09-12-2026;DNET CREDITO NE3000001;983;;587;500.000,00;;CTE 1;";

    [Fact]
    public async Task The_same_operation_with_another_text_is_updated_and_a_different_one_is_added()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var account = await AccountAsync(client, "BBVA A");
        await Json(await client.PostAsJsonAsync("/api/v1/finance/imports/bank/confirm", File(account, Provisional)));

        var second = File(account, Final, "10-12-2026;10-12-2026;DNET CREDITO NE3000002;983;;587;500.000,00;;CTE 2;");
        Assert.Equal(1, (await Json(await client.PostAsJsonAsync("/api/v1/finance/imports/bank/preview", second))).GetProperty("summary").GetProperty("duplicates").GetInt32());
        var result = await Json(await client.PostAsJsonAsync("/api/v1/finance/imports/bank/confirm", second));
        Assert.Equal((1, 1), (result.GetProperty("imported").GetInt32(), result.GetProperty("updated").GetInt32()));
        Assert.Equal(["DNET CREDITO NE3000001 · CTE 1", "DNET CREDITO NE3000002 · CTE 2"],
            (await Movements(client, account)).Select(m => m.GetProperty("description").GetString()).Order());

        // El extracto viejo, vuelto a subir, no la trae de nuevo.
        var old = await Json(await client.PostAsJsonAsync("/api/v1/finance/imports/bank/confirm", File(account, Provisional, "")));
        Assert.Equal(0, old.GetProperty("imported").GetInt32());
        Assert.Equal(2, (await Movements(client, account)).Count);
    }

    [Fact]
    public async Task A_duplicate_is_removed_with_a_reason_and_the_last_one_stays()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var account = await AccountAsync(client, "BBVA B");
        // Sin número de operación: el sistema no puede saber si son la misma, lo decide la persona.
        await Json(await client.PostAsJsonAsync("/api/v1/finance/imports/bank/confirm", File(account,
            "09-12-2026;09-12-2026;TRANSFERENCIA UNO;983;;587;700.000,00;;;", "09-12-2026;09-12-2026;TRANSFERENCIA DOS;983;;587;700.000,00;;;",
            "09-12-2026;09-12-2026;COMISION;221;;587;;-10,00;;")));
        var rows = await Movements(client, account);
        string Url(string text) => $"/api/v1/finance/movements/{rows.Single(m => m.GetProperty("description").GetString() == text).GetProperty("id").GetGuid()}/bank-duplicate";

        Assert.Equal(HttpStatusCode.BadRequest, (await client.DeleteAsync(Url("TRANSFERENCIA UNO"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteWithReasonAsync(Url("TRANSFERENCIA UNO"), "Entró dos veces")).StatusCode);
        foreach (var url in new[] { Url("TRANSFERENCIA DOS"), Url("COMISION") })
        {
            using var refused = await client.DeleteWithReasonAsync(url);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains("no es un duplicado", await refused.Content.ReadAsStringAsync());
        }
        Assert.Equal(2, (await Movements(client, account)).Count);
        var history = (await Json(await client.GetAsync("/api/v1/change-history?entity=finance.FinancialMovements&action=D"))).GetProperty("items").EnumerateArray();
        Assert.Contains(history, h => h.GetProperty("reason").GetString() == "Entró dos veces" && h.GetProperty("changes").ToString().Contains("TRANSFERENCIA UNO"));
    }
}
