using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace LealControl.Modules.Finance.Infrastructure;

internal static class FinanceUser
{
    /// <summary>Quién hace la operación, para dejarlo escrito en el documento.</summary>
    public static string? Name(HttpContext? http) =>
        http?.User.FindFirst("name")?.Value ?? http?.User.FindFirst(ClaimTypes.Name)?.Value ?? http?.User.Identity?.Name;
}
