namespace LealControl.BuildingBlocks.Mail;

public sealed record MailSender(Guid Id, string Name, string Address);

public sealed record MailFile(string FileName, string ContentType, byte[] Content);

public sealed record MailToSend(Guid TenantId, Guid SenderId, IReadOnlyList<string> To, string Subject, string Text, IReadOnlyList<MailFile> Files,
    string? RelatedEntityType = null, Guid? RelatedEntityId = null);

/// <summary>
/// Envío de correo desde una casilla de la empresa, para los módulos que no son Comunicaciones. El mensaje queda en la bandeja
/// con los nombres de los adjuntos pero sin los archivos: así la documentación personal no se copia ahí.
/// </summary>
public interface IOutgoingMail
{
    /// <summary>Casillas activas y con credenciales.</summary>
    Task<IReadOnlyList<MailSender>> SendersAsync(Guid tenantId, CancellationToken cancellationToken);

    /// <summary>Envía el correo; devuelve el motivo si no se pudo, o null.</summary>
    Task<string?> SendAsync(MailToSend mail, CancellationToken cancellationToken);
}
