using System;
using System.Threading;
using System.Threading.Tasks;

namespace LealControl.BuildingBlocks.People;

/// <summary>
/// Lo que impide borrar un usuario: es colaborador (tiene legajo) o figura en registros que son evidencia (autorizaciones,
/// competencias y roles de Calidad, firmas de Metrología). En esos casos se desactiva, no se borra.
/// </summary>
public interface IUserRecords
{
    /// <summary>Motivo por el que no se puede borrar, o null si se puede.</summary>
    Task<string?> WhyKeepAsync(Guid userId, CancellationToken ct);
}
