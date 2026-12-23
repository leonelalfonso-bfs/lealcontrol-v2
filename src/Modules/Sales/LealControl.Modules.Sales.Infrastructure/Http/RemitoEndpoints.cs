using System;
using System.Collections.Generic;
using LealControl.BuildingBlocks.Security;
using LealControl.Modules.Sales.Application.Remitos;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LealControl.Modules.Sales.Infrastructure.Http;

public static class RemitoEndpoints
{
    public static IEndpointRouteBuilder MapRemitoEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/sales/remitos").WithTags("Remitos").RequirePolicyOnWrites("RequireSales");

        group.MapGet("/", async (string? search, string? status, ISender sender, CancellationToken cancellationToken) =>
        {
            var res = await sender.Send(new ListRemitosQuery(search, status), cancellationToken);
            return res.IsSuccess ? Results.Ok(res.Value) : Results.BadRequest(res.Error);
        });

        group.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken cancellationToken) =>
        {
            var res = await sender.Send(new GetRemitoByIdQuery(id), cancellationToken);
            return res.IsSuccess ? Results.Ok(res.Value) : Results.NotFound(res.Error);
        });

        group.MapPost("/", async (CreateRemitoCommand cmd, ISender sender, CancellationToken cancellationToken) =>
        {
            var res = await sender.Send(cmd, cancellationToken);
            return res.IsSuccess ? Results.Created($"/api/v1/sales/remitos/{res.Value.Id}", res.Value) : Results.BadRequest(res.Error);
        });

        group.MapPost("/{id:guid}/cancel", async (Guid id, CancelDocumentRequest body, HttpContext http, ISender sender, CancellationToken cancellationToken) =>
        {
            var by = http.User.FindFirst("name")?.Value ?? http.User.FindFirst("email")?.Value ?? "Usuario";
            var res = await sender.Send(new CancelRemitoCommand(id, body.Reason ?? "", by), cancellationToken);
            return res.IsSuccess ? Results.Ok(res.Value) : Results.BadRequest(res.Error);
        });

        group.MapGet("/{id:guid}/returns", async (Guid id, ISender sender, CancellationToken cancellationToken) =>
        {
            var res = await sender.Send(new ListRemitoReturnsQuery(id), cancellationToken);
            return res.IsSuccess ? Results.Ok(res.Value) : Results.NotFound(res.Error);
        });

        group.MapPost("/{id:guid}/returns", async (Guid id, ConfirmRemitoReturnRequest body, ISender sender, CancellationToken cancellationToken) =>
        {
            var res = await sender.Send(new ConfirmRemitoReturnCommand(id, body.WarehouseId, body.Reason, body.Notes, body.Items), cancellationToken);
            return res.IsSuccess ? Results.Created($"/api/v1/sales/remitos/{id}/returns/{res.Value.Id}", res.Value) : Results.BadRequest(res.Error);
        });

        return endpoints;
    }
}

/// <summary>Anular un remito o descartar un borrador: siempre con motivo.</summary>
public sealed record CancelDocumentRequest(string? Reason);

public sealed record ConfirmRemitoReturnRequest(Guid? WarehouseId, string Reason, string? Notes,
    IReadOnlyList<RemitoReturnItemWriteDto> Items);
