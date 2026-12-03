using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>
/// Importar el catálogo con la columna "Imagen": el servidor baja la foto solo de direcciones públicas, y a un producto
/// que ya existe se le carga solo la foto.
/// </summary>
public sealed class ProductImageImportTests : IAsyncLifetime
{
    private readonly CrmWebApplicationFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    [Theory]
    [InlineData("http://127.0.0.1:5432/")]
    [InlineData("http://localhost/")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("http://10.0.0.1/foto.jpg")]
    [InlineData("file:///etc/passwd")]
    [InlineData("no es un enlace")]
    public async Task Does_not_fetch_internal_or_invalid_addresses(string url)
    {
        using var client = _factory.CreateAuthenticatedClient();
        var response = await client.PostAsJsonAsync("/api/v1/sales/products/image-from-url", new { url });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Existing_product_gets_only_the_photo()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var created = await client.PostAsJsonAsync("/api/v1/sales/products", new
        {
            code = "PD-ID-01", name = "Cámara de prueba", type = "Product", saleCurrency = "ARS", basePrice = 150m, purchaseCurrency = "ARS",
            costPrice = 100m, taxRate = 21m, trackStock = true, minStock = 0m, baseUnit = "UN", hasSerialNumber = false, trackLot = false
        });
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync());
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var notImage = await client.PutAsJsonAsync($"/api/v1/sales/products/{id}/image", new { imagePath = "javascript:alert(1)" });
        Assert.Equal(HttpStatusCode.BadRequest, notImage.StatusCode);

        const string photo = "data:image/png;base64,iVBORw0KGgo=";
        var set = await client.PutAsJsonAsync($"/api/v1/sales/products/{id}/image", new { imagePath = photo });
        Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);

        var images = await client.GetFromJsonAsync<Dictionary<Guid, string>>($"/api/v1/sales/products/images?ids={id}");
        Assert.Equal(photo, images![id]);
        var product = await client.GetFromJsonAsync<JsonElement>($"/api/v1/sales/products/{id}");
        Assert.Equal(150m, product.GetProperty("basePrice").GetDecimal());
    }
}
