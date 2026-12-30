using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;

namespace LealControl.Modules.Crm.Infrastructure.Arca;

/// <summary>Carpeta persistente (sobrevive a los deploys) donde se guardan los permisos de acceso de ARCA.</summary>
public sealed record ArcaTicketFolder(string Path);

/// <summary>
/// Permisos de acceso de ARCA, cifrados en disco. ARCA no entrega otro mientras el anterior siga vigente,
/// así que perderlos al reiniciar deja sin servicio hasta que vencen. Si el disco falla se sigue solo con memoria.
/// </summary>
internal sealed class ArcaTicketStore(IDataProtectionProvider protection, ArcaTicketFolder folder, ILogger<ArcaTicketStore> logger)
{
    private readonly IDataProtector _protector = protection.CreateProtector("Arca.AccessTickets.v1");

    private string FileFor(ArcaWsaaTicketCache.Key key) => Path.Combine(folder.Path,
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{key.Thumbprint}|{key.Service}|{key.Production}"))) + ".ticket");

    internal ArcaWsaaTicketCache.Ticket? Load(ArcaWsaaTicketCache.Key key)
    {
        try
        {
            var file = FileFor(key);
            return File.Exists(file)
                ? JsonSerializer.Deserialize<ArcaWsaaTicketCache.Ticket>(_protector.Unprotect(File.ReadAllText(file)))
                : null;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo leer el permiso de ARCA guardado para {Service}", key.Service);
            return null;
        }
    }

    internal void Save(ArcaWsaaTicketCache.Key key, ArcaWsaaTicketCache.Ticket ticket)
    {
        try
        {
            System.IO.Directory.CreateDirectory(folder.Path);
            var file = FileFor(key);
            var temp = $"{file}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(temp, _protector.Protect(JsonSerializer.Serialize(ticket)));
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(temp, file, overwrite: true);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo guardar el permiso de ARCA para {Service}", key.Service);
        }
    }
}
