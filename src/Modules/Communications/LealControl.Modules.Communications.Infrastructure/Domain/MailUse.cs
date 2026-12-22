namespace LealControl.Modules.Communications.Infrastructure.Domain;

/// <summary>Para qué usa la empresa una casilla. Decide qué lee la IA, quién la ve y qué mails esperan respuesta.</summary>
public enum MailUse { Commercial, Service, Administration, Metrology, HumanResources, Management }

public static class MailUses
{
    /// <summary>El uso que se propone según la dirección (rrhh@, admin@…); si no dice nada, comercial.</summary>
    public static MailUse ForAddress(string address) => address.Trim().ToLowerInvariant().Split('@')[0] switch
    {
        "servicios" or "servicio" => MailUse.Service,
        "admin" or "administracion" => MailUse.Administration,
        "metrologia" => MailUse.Metrology,
        "rrhh" => MailUse.HumanResources,
        "gerencia" => MailUse.Management,
        _ => MailUse.Commercial
    };

    /// <summary>
    /// Clave del hilo según el uso: el mismo mail recibido en ventas@ y en rrhh@ queda en dos conversaciones, para que
    /// lo que se siga hablando en una no aparezca en la otra.
    /// </summary>
    public static string ThreadKey(MailUse use, string key) => use == MailUse.Commercial ? key : $"{use}:{key}";
}
