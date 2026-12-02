using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>
/// CAE dañado por Excel ("8,64854E+13"): no se guarda y se avisa; al reimportar el archivo original de ARCA se repara.
/// </summary>
public sealed class ArcaBrokenCaeTests : IAsyncLifetime
{
    private readonly CrmWebApplicationFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static string Csv(string cae) =>
        "Fecha de Emisión;Tipo de Comprobante;Punto de Venta;Número Desde;Cód. Autorización;Nro. Doc. Emisor;Denominación Emisor;Imp. Neto Gravado Total;Total IVA;Imp. Total;Moneda\n"
        + $"30/11/2026;1 - Factura A;15;269;{cae};30712345671;PROVEEDOR DE PRUEBA SA;1000,00;210,00;1210,00;$\n";

    [Fact]
    public async Task Broken_cae_is_not_stored_and_reimporting_the_original_repairs_it()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var first = await Json(await client.PostAsJsonAsync("/api/v1/purchases/arca/import", new { csvContent = Csv("8,64854E+13") }));
        Assert.Contains("notación científica", first.GetProperty("message").GetString());
        var voucher = (await Json(await client.GetAsync("/api/v1/purchases/arca/vouchers"))).EnumerateArray().Single();
        Assert.True(voucher.GetProperty("cae").ValueKind is JsonValueKind.Null || voucher.GetProperty("cae").GetString() == "");

        var second = await Json(await client.PostAsJsonAsync("/api/v1/purchases/arca/import", new { csvContent = Csv("86485412345678") }));
        Assert.Contains("repararon 1 CAE", second.GetProperty("message").GetString());
        voucher = (await Json(await client.GetAsync("/api/v1/purchases/arca/vouchers"))).EnumerateArray().Single();
        Assert.Equal("86485412345678", voucher.GetProperty("cae").GetString());
    }
}
