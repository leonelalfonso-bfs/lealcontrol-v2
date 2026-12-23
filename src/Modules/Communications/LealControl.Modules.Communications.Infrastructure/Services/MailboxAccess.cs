using LealControl.Modules.Communications.Infrastructure.Domain;
using LealControl.Modules.Communications.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LealControl.Modules.Communications.Infrastructure.Services;

/// <summary>El usuario del pedido: los módulos que ve y en los que carga, y si puede configurar casillas.</summary>
public sealed record MailboxPermissions(Guid UserId, string? UserName, IReadOnlySet<string> Viewable, IReadOnlySet<string> Editable, bool CanManage)
{
    public bool Reads(MailUse use, IReadOnlyCollection<Guid>? chosen) => MailReaders.Reads(use, chosen, UserId, Viewable);
    public bool Sees(MailDocument document) => document.Modules.Any(Viewable.Contains);
    public bool Sends(MailDocument document) => document.Modules.Any(Editable.Contains);
}

/// <summary>Lo resuelve la aplicación con los permisos del usuario: el módulo no los conoce.</summary>
public interface IMailboxAccess
{
    Task<MailboxPermissions> ForCurrentUserAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Se aplica a todas las rutas de Comunicaciones: las casillas que el usuario no ve quedan fuera de toda consulta del
/// pedido (conversaciones, mensajes, contadores), así ninguna pantalla puede olvidarse de controlarlo.
/// </summary>
public sealed class MailboxVisibilityFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (http.User.Identity?.IsAuthenticated == true)
        {
            var permissions = await http.RequestServices.GetRequiredService<IMailboxAccess>().ForCurrentUserAsync(http.RequestAborted);
            var db = http.RequestServices.GetRequiredService<CommunicationsDbContext>();
            var boxes = await db.MailAccounts.AsNoTracking().Select(a => new { a.Id, a.Use, a.ReaderUserIds }).ToListAsync(http.RequestAborted);
            db.HiddenMailAccountIds = [.. boxes.Where(a => !permissions.Reads(a.Use, a.ReaderUserIds)).Select(a => a.Id)];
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
