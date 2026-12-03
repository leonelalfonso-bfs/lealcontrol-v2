using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Sales.Domain.Products;
using LealControl.Modules.Sales.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Sales.Infrastructure.Http;

public sealed record ProductImageFromUrlRequest(string Url);
public sealed record ProductImageRequest(string? ImagePath);

/// <summary>
/// Fotos de productos al importar el catálogo: la columna "Imagen" trae un enlace; el servidor baja la foto (solo
/// direcciones públicas, solo imágenes, hasta 10 MB) y la pantalla la achica como cuando se carga a mano.
/// </summary>
public static class ProductImageEndpoints
{
    private const long MaxBytes = 10 * 1024 * 1024;
    private static readonly string[] AllowedTypes = ["image/jpeg", "image/png", "image/webp", "image/gif"];

    // Cada conexión se valida contra la IP real a la que se conecta (también en las redirecciones): no se puede
    // usar para leer servicios internos del servidor.
    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 3,
        ConnectTimeout = TimeSpan.FromSeconds(10),
        ConnectCallback = async (context, ct) =>
        {
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
            var address = addresses.FirstOrDefault(IsPublic)
                ?? throw new HttpRequestException("La dirección de la imagen no es pública.");
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), ct);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
    })
    {
        Timeout = TimeSpan.FromSeconds(20),
        DefaultRequestHeaders = { { "User-Agent", "Mozilla/5.0 (compatible; LealControl/2.0)" } }
    };

    internal static bool IsPublic(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)) return false;
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            return !(ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || ip.IsIPv6UniqueLocal);
        var b = ip.GetAddressBytes();
        return !(b[0] == 10 || b[0] == 0 || b[0] == 127 || b[0] >= 224
                 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                 || (b[0] == 192 && b[1] == 168)
                 || (b[0] == 169 && b[1] == 254)
                 || (b[0] == 100 && b[1] >= 64 && b[1] <= 127));
    }

    public static RouteGroupBuilder MapProductImageEndpoints(this RouteGroupBuilder sales)
    {
        sales.MapPost("/products/image-from-url", async (ProductImageFromUrlRequest body, CancellationToken ct) =>
        {
            if (!Uri.TryCreate(body.Url?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
                return Results.BadRequest(new { error = "El enlace de la imagen no es válido." });
            try
            {
                using var response = await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
                if (!response.IsSuccessStatusCode)
                    return Results.BadRequest(new { error = $"La imagen no se pudo bajar (HTTP {(int)response.StatusCode})." });
                var type = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() ?? "";
                if (!AllowedTypes.Contains(type))
                    return Results.BadRequest(new { error = "El enlace no es una imagen (JPG, PNG, WEBP o GIF)." });
                if (response.Content.Headers.ContentLength > MaxBytes)
                    return Results.BadRequest(new { error = "La imagen pesa más de 10 MB." });
                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                using var buffer = new System.IO.MemoryStream();
                var chunk = new byte[81920];
                int read;
                while ((read = await stream.ReadAsync(chunk, ct)) > 0)
                {
                    if (buffer.Length + read > MaxBytes) return Results.BadRequest(new { error = "La imagen pesa más de 10 MB." });
                    buffer.Write(chunk, 0, read);
                }
                return Results.File(buffer.ToArray(), type);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or SocketException)
            {
                return Results.BadRequest(new { error = "La imagen no se pudo bajar: " + ex.Message });
            }
        });

        // Solo la foto: al reimportar el catálogo, un producto que ya existe recibe la imagen sin tocar precios ni datos.
        sales.MapPut("/products/{id:guid}/image", async (Guid id, ProductImageRequest body, ITenantContext tenant, SalesDbContext db, CancellationToken ct) =>
        {
            if (body.ImagePath is { Length: > 0 } path && !path.StartsWith("data:image/", StringComparison.Ordinal))
                return Results.BadRequest(new { error = "La foto tiene que ser una imagen." });
            var product = await db.Products.FirstOrDefaultAsync(p => p.TenantId == tenant.TenantId && p.Id == new ProductId(id), ct);
            if (product is null) return Results.NotFound();
            product.SetImage(body.ImagePath);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        return sales;
    }
}
