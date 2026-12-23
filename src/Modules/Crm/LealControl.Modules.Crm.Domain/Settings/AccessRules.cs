using System.Text.RegularExpressions;

namespace LealControl.Modules.Crm.Domain.Settings;

/// <summary>Reglas del acceso: el nombre de usuario, la contraseña y el bloqueo por intentos fallidos.</summary>
public static partial class AccessRules
{
    public const int MinimumPasswordLength = 8;
    public const int MaxFailedLogins = 5;
    public const int LockMinutes = 15;

    // Sin arroba: así un usuario nunca se confunde con un correo.
    [GeneratedRegex("^[a-z0-9](?:[a-z0-9._-]{1,38}[a-z0-9])$")]
    private static partial Regex UsernamePattern();

    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "password1", "password123", "contraseña1", "contrasena1", "qwerty123", "abcd1234", "abc12345", "a1234567", "admin123", "admin1234", "leal1234"
    };

    public static string NormalizeUsername(string? username) => (username ?? "").Trim().ToLowerInvariant();

    public static string? UsernameProblem(string username) => UsernamePattern().IsMatch(username) ? null
        : "El usuario lleva de 3 a 40 letras sin acento, números, punto, guion o guion bajo, sin espacios (por ejemplo: juan.perez).";

    public static string? PasswordProblem(string password, string? username)
    {
        if (password.Length < MinimumPasswordLength) return $"La contraseña tiene que tener al menos {MinimumPasswordLength} caracteres.";
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit)) return "La contraseña tiene que combinar letras y números.";
        if (Common.Contains(password)) return "Esa contraseña es muy común: elegí otra.";
        return !string.IsNullOrEmpty(username) && password.Contains(username, StringComparison.OrdinalIgnoreCase)
            ? "La contraseña no puede contener el nombre de usuario." : null;
    }
}
