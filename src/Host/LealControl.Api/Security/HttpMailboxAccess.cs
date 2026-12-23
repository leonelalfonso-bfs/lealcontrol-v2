using System.Security.Claims;
using LealControl.Modules.Communications.Infrastructure.Services;
using LealControl.Modules.Communications.Infrastructure.Persistence;
using LealControl.Modules.Crm.Domain.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Api.Security;

/// <summary>
/// El usuario del pedido, para el correo. Quién lee cada casilla lo decide MailReaders.
/// </summary>
public sealed class HttpMailboxAccess(IHttpContextAccessor accessor, PermissionResolver resolver) : IMailboxAccess
{
    public async Task<MailboxPermissions> ForCurrentUserAsync(CancellationToken cancellationToken)
    {
        // Las rutas del correo no pasan por el control de módulos: los permisos se resuelven acá.
        if (accessor.HttpContext is not { User.Identity.IsAuthenticated: true } http) return new(Guid.Empty, null, new HashSet<string>(), new HashSet<string>(), false);
        Guid.TryParse(http.User.FindFirst("sub")?.Value ?? http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId);
        return For(await resolver.ResolveAsync(http, cancellationToken), userId, http.User.FindFirst("name")?.Value ?? http.User.FindFirst("email")?.Value);
    }

    public static MailboxPermissions For(UserPermissions permissions, Guid userId, string? userName) =>
        new(userId, userName, Modules(permissions, PermissionLevel.View), Modules(permissions, PermissionLevel.Edit),
            permissions.Allows(PermissionCatalog.Administration, PermissionLevel.Edit));

    public static IReadOnlySet<string> Modules(UserPermissions permissions, PermissionLevel level) =>
        PermissionCatalog.Modules.Select(m => m.Key).Where(m => permissions.Allows(m, level)).ToHashSet(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Lo que la IA hace sobre una conversación, solo para quien lee esa casilla.</summary>
internal sealed class ConversationReaderFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var db = http.RequestServices.GetRequiredService<CommunicationsDbContext>();
        var id = Guid.Parse((string)http.Request.RouteValues["id"]!);
        return await db.Conversations.AnyAsync(c => c.Id == id, http.RequestAborted) ? await next(context) : Results.NotFound();
    }
}
