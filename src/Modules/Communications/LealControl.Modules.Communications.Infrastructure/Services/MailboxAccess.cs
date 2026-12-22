using LealControl.Modules.Communications.Infrastructure.Domain;
using LealControl.Modules.Communications.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LealControl.Modules.Communications.Infrastructure.Services;

/// <summary>Qué casillas ve el usuario del pedido, según su uso, y si puede configurarlas.</summary>
public sealed record MailboxPermissions(IReadOnlySet<MailUse> Readable, bool CanManage);

/// <summary>Lo resuelve la aplicación con los permisos del usuario: el módulo no los conoce.</summary>
public interface IMailboxAccess
{
    Task<MailboxPermissions> ForCurrentUserAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Se aplica a todas las rutas de Comunicaciones: las casillas que el usuario no ve quedan fuera de toda consulta del
/// pedido (conversaciones, mensajes, contadores), así ninguna pantalla puede olvidarse de controlarlo.
/// </summary>
internal sealed class MailboxVisibilityFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (http.User.Identity?.IsAuthenticated == true)
        {
            var permissions = await http.RequestServices.GetRequiredService<IMailboxAccess>().ForCurrentUserAsync(http.RequestAborted);
            var hidden = Enum.GetValues<MailUse>().Where(u => !permissions.Readable.Contains(u)).ToList();
            if (hidden.Count > 0)
            {
                var db = http.RequestServices.GetRequiredService<CommunicationsDbContext>();
                db.HiddenMailAccountIds = await db.MailAccounts.AsNoTracking().Where(a => hidden.Contains(a.Use)).Select(a => a.Id).ToArrayAsync(http.RequestAborted);
            }
        }
        return await next(context);
    }
}

/// <summary>Configurar casillas (crear, cambiar, conectar) es de quien administra la empresa.</summary>
internal sealed class ManageMailboxesFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var permissions = await http.RequestServices.GetRequiredService<IMailboxAccess>().ForCurrentUserAsync(http.RequestAborted);
        return permissions.CanManage
            ? await next(context)
            : Results.Json(new { detail = "Las casillas las configura quien tiene permiso en Administración." }, statusCode: StatusCodes.Status403Forbidden);
    }
}
