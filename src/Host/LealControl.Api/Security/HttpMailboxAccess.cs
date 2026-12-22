using LealControl.Modules.Communications.Infrastructure.Domain;
using LealControl.Modules.Communications.Infrastructure.Services;
using LealControl.Modules.Crm.Domain.Settings;
using Microsoft.AspNetCore.Http;

namespace LealControl.Api.Security;

/// <summary>
/// Quién ve cada casilla. Comercial y Servicios: todos los que usan el correo. Administración: Finanzas o Compras.
/// Metrología: Metrología o Calidad. RRHH: solo RRHH. Gerencia: quien administra la empresa.
/// </summary>
public sealed class HttpMailboxAccess(IHttpContextAccessor accessor, PermissionResolver resolver) : IMailboxAccess
{
    public async Task<MailboxPermissions> ForCurrentUserAsync(CancellationToken cancellationToken)
    {
        // Las rutas del correo no pasan por el control de módulos: los permisos se resuelven acá.
        if (accessor.HttpContext is not { User.Identity.IsAuthenticated: true } http) return new(new HashSet<MailUse>(), false);
        return For(await resolver.ResolveAsync(http, cancellationToken));
    }

    public static MailboxPermissions For(UserPermissions permissions)
    {
        bool Sees(params string[] modules) => modules.Any(m => permissions.Allows(m, PermissionLevel.View));
        var readable = new HashSet<MailUse> { MailUse.Commercial, MailUse.Service };
        if (Sees("finance", "purchases")) readable.Add(MailUse.Administration);
        if (Sees("metrology", "quality")) readable.Add(MailUse.Metrology);
        if (Sees("hr")) readable.Add(MailUse.HumanResources);
        if (Sees(PermissionCatalog.Administration)) readable.Add(MailUse.Management);
        return new(readable, permissions.Allows(PermissionCatalog.Administration, PermissionLevel.Edit));
    }
}
