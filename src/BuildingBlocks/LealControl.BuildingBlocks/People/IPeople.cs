using System;
using System.Threading;
using System.Threading.Tasks;

namespace LealControl.BuildingBlocks.People;

/// <summary>Datos personales de una persona de la empresa. Se cargan una sola vez, en la persona.</summary>
public sealed record PersonData(string FirstName, string LastName, string? DocumentNumber, string? Cuil, string? Email, string? Phone);

/// <summary>Persona a la que quedó asociado un usuario: su nombre manda sobre el del usuario.</summary>
public sealed record PersonName(Guid Id, string DisplayName, bool IsEmployee);

/// <summary>
/// La persona es la ficha central: un usuario (acceso al sistema) y un empleado (legajo) son cosas que una persona
/// tiene o no, y en todos los módulos es la misma. RRHH y Configuración la usan sin depender entre sí.
/// </summary>
public interface IPeople
{
    /// <summary>
    /// RRHH es dueño de los datos personales de un empleado: los guarda en su persona (la busca o la crea) y actualiza el
    /// nombre de su usuario, si tiene. Devuelve la persona.
    /// </summary>
    Task<Guid> SaveFromEmployeeAsync(Guid employeeId, Guid? personId, PersonData data, CancellationToken ct);

    /// <summary>
    /// Usuario: usa la persona indicada, o busca una sin usuario con el mismo mail, o crea una. Si la persona es o fue
    /// empleado, el nombre no se cambia desde Usuarios. Null si la persona indicada no existe o ya tiene otro usuario.
    /// </summary>
    Task<PersonName?> SaveFromUserAsync(Guid userId, Guid? personId, string fullName, string email, CancellationToken ct);

    /// <summary>La persona existe y no tiene un legajo vigente: se le puede cargar uno.</summary>
    Task<bool> CanBecomeEmployeeAsync(Guid personId, CancellationToken ct);

    /// <summary>Empleado vigente (no dado de baja) de la persona de este usuario.</summary>
    Task<Guid?> EmployeeOfUserAsync(Guid userId, CancellationToken ct);

    /// <summary>Usuario de la persona de este empleado.</summary>
    Task<Guid?> UserOfEmployeeAsync(Guid employeeId, CancellationToken ct);
}
