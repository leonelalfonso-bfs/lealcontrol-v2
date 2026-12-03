using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LealControl.Api.Ai;
using LealControl.Api.Security;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Crm.Domain.Customers;
using LealControl.Modules.Crm.Domain.Settings;
using LealControl.Modules.Crm.Domain.ValueObjects;
using LealControl.Modules.Crm.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LealControl.Api.Automation;

/// <summary>Avance de la actualización del directorio con ARCA.</summary>
public sealed class DirectoryArcaProgress
{
    public bool Running { get; set; }
    public int Total { get; set; }
    public int Done { get; set; }
    public int Updated { get; set; }
    public int Unchanged { get; set; }
    public int NotFound { get; set; }
    public int Inactive { get; set; }
    public int Failed { get; set; }
    public DateTime StartedAtUtc { get; set; }
    public DateTime? FinishedAtUtc { get; set; }
    public List<string> Notes { get; } = [];
}

/// <summary>
/// Completar el directorio con ARCA: para cada cliente y proveedor con CUIT, hace lo mismo que el botón "ARCA" de su ficha
/// y guarda: razón social, condición de IVA y domicilio fiscal oficiales (el nombre de fantasía cargado se respeta). Corre
/// en segundo plano, de a una consulta por vez, y la pantalla muestra el avance. Un CUIT inactivo o inexistente no se toca.
/// </summary>
public static class DirectoryArcaRefresh
{
    private static readonly ConcurrentDictionary<Guid, DirectoryArcaProgress> Jobs = new();
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(400);

    private static string Digits(string? s) => new((s ?? "").Where(char.IsDigit).ToArray());

    public static async Task RunAsync(IServiceScopeFactory scopes, Guid tenantId, string cs, DirectoryArcaProgress progress, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var arca = scope.ServiceProvider.GetRequiredService<IAiArcaCuitLookup>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DirectoryArcaRefresh");
        var tenant = new TenantId(tenantId);
        try
        {
            List<(string Kind, Guid Id, string Cuit)> work;
            await using (var crm = new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(cs).Options))
            {
                var customers = await crm.Customers.AsNoTracking().Where(c => c.TenantId == tenant && c.DeletedAtUtc == null)
                    .Select(c => new { c.Id, c.Document.Number }).ToListAsync(ct);
                var suppliers = await crm.Suppliers.AsNoTracking().Where(s => s.TenantId == tenant)
                    .Select(s => new { s.Id, s.DocumentNumber }).ToListAsync(ct);
                work = customers.Select(c => ("customer", c.Id.Value, Digits(c.Number)))
                    .Concat(suppliers.Select(s => ("supplier", s.Id, Digits(s.DocumentNumber))))
                    .Where(w => w.Item3.Length == 11).ToList();
            }
            progress.Total = work.Count;

            foreach (var (kind, id, cuit) in work)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var lookup = await arca.LookupCuitAsync(cs, tenantId, cuit, ct);
                    if (lookup.IsFailure) { progress.NotFound++; continue; }
                    var data = lookup.Value;
                    if (!data.IsActive) { progress.Inactive++; continue; }

                    await using var crm = new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(cs).Options);
                    var changed = kind == "customer"
                        ? await UpdateCustomerAsync(crm, tenant, id, data, progress)
                        : await UpdateSupplierAsync(crm, tenant, id, data);
                    if (changed) { await crm.SaveChangesAsync(ct); progress.Updated++; } else progress.Unchanged++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    progress.Failed++;
                    logger.LogWarning(ex, "ARCA: no se pudo actualizar {Kind} {Id}", kind, id);
                    if (progress.Notes.Count < 20) progress.Notes.Add($"CUIT {cuit}: {ex.Message}");
                }
                finally
                {
                    progress.Done++;
                    await Task.Delay(Pause, ct);
                }
            }
        }
        finally
        {
            progress.Running = false;
            progress.FinishedAtUtc = DateTime.UtcNow;
        }
    }

    private static async Task<bool> UpdateCustomerAsync(CrmDbContext crm, TenantId tenant, Guid id,
        LealControl.Modules.Crm.Application.Customers.ArcaCuitLookupResult data, DirectoryArcaProgress progress)
    {
        var customer = await crm.Customers.FirstOrDefaultAsync(c => c.TenantId == tenant && c.Id == new CustomerId(id));
        if (customer is null) return false;

        var tax = AiMailReader.TryParseKnownTaxCondition(data.TaxCondition, out var parsedTax) ? parsedTax : customer.TaxCondition;
        var document = PartyDocument.ForTaxCondition(tax, customer.Document.Type, customer.Document.Number);
        if (document.IsFailure) { tax = customer.TaxCondition; document = PartyDocument.ForTaxCondition(tax, customer.Document.Type, customer.Document.Number); }
        if (document.IsFailure) return false;

        var address = customer.FiscalAddress;
        if (!string.IsNullOrWhiteSpace(data.FiscalStreet) && !string.IsNullOrWhiteSpace(data.FiscalCity) && !string.IsNullOrWhiteSpace(data.FiscalPostalCode)
            && AiMailReader.TryParseProvince(data.FiscalProvince, out var province)
            && PostalAddress.Create(data.FiscalStreet, data.FiscalCity, province, data.FiscalPostalCode) is { IsSuccess: true } created)
            address = created.Value;
        else if (progress.Notes.Count < 20 && customer.FiscalAddress is null)
            progress.Notes.Add($"{data.LegalName}: ARCA no informó un domicilio completo (cargalo a mano).");

        var legalName = string.IsNullOrWhiteSpace(data.LegalName) ? customer.LegalName : data.LegalName.Trim();
        if (legalName == customer.LegalName && tax == customer.TaxCondition && Equals(address, customer.FiscalAddress)) return false;

        var wasAutomatic = customer.AddedAutomatically;
        var result = customer.UpdateProfile(new CustomerProfileUpdate(
            legalName, customer.TradeName ?? data.TradeName, document.Value, tax, customer.IibbRegime, customer.IsCustomer, customer.IsSupplier,
            customer.Email, customer.Phone, customer.WhatsApp, address, customer.CreditLimit, customer.PaymentTermsDays, customer.SellerId,
            customer.Notes, DateTime.UtcNow));
        if (result.IsFailure) return false;
        // Actualizar con ARCA no lo da por revisado: si estaba "A revisar", sigue así.
        if (wasAutomatic) crm.Entry(customer).Property(c => c.AddedAutomatically).CurrentValue = true;
        return true;
    }

    private static async Task<bool> UpdateSupplierAsync(CrmDbContext crm, TenantId tenant, Guid id,
        LealControl.Modules.Crm.Application.Customers.ArcaCuitLookupResult data)
    {
        var supplier = await crm.Suppliers.FirstOrDefaultAsync(s => s.TenantId == tenant && s.Id == id);
        if (supplier is null) return false;
        var legalName = string.IsNullOrWhiteSpace(data.LegalName) ? supplier.LegalName : data.LegalName.Trim();
        var tax = string.IsNullOrWhiteSpace(data.TaxCondition) ? supplier.TaxCondition : data.TaxCondition;
        var hasAddress = !string.IsNullOrWhiteSpace(data.FiscalStreet);
        var street = hasAddress ? data.FiscalStreet : supplier.FiscalStreet;
        var city = hasAddress ? data.FiscalCity : supplier.FiscalCity;
        var province = hasAddress ? data.FiscalProvince : supplier.FiscalProvince;
        var postal = hasAddress ? data.FiscalPostalCode : supplier.FiscalPostalCode;
        if (legalName == supplier.LegalName && tax == supplier.TaxCondition && street == supplier.FiscalStreet && city == supplier.FiscalCity
            && province == supplier.FiscalProvince && postal == supplier.FiscalPostalCode) return false;
        supplier.Update(legalName, supplier.TradeName ?? data.TradeName, supplier.DocumentType, supplier.DocumentNumber, tax, supplier.Email,
            supplier.Phone, supplier.ContactName, street, city, province, postal, supplier.PaymentTermsDays, supplier.Notes);
        return true;
    }

    public static IEndpointRouteBuilder MapDirectoryArcaRefresh(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/crm/directory-arca").RequireAuthorization();

        group.MapGet("", (ITenantContext tenant) =>
            Jobs.TryGetValue(tenant.TenantId.Value, out var job) ? Results.Ok(job) : Results.Ok(new DirectoryArcaProgress()));

        group.MapPost("", async (HttpContext http, PermissionResolver resolver, ITenantContext tenant, ITenantConnectionProvider connections,
            IServiceScopeFactory scopes, IHostApplicationLifetime lifetime, CancellationToken ct) =>
        {
            if (!(await resolver.ResolveAsync(http, ct)).Allows("sales", PermissionLevel.Admin))
                return Results.Json(new { message = "Actualizar todo el directorio con ARCA pide nivel Administrar en Ventas." }, statusCode: StatusCodes.Status403Forbidden);
            var tenantId = tenant.TenantId.Value;
            if (Jobs.TryGetValue(tenantId, out var current) && current.Running) return Results.Ok(current);
            var cs = await connections.GetConnectionStringAsync(tenant.TenantId, ct);
            var progress = new DirectoryArcaProgress { Running = true, StartedAtUtc = DateTime.UtcNow };
            Jobs[tenantId] = progress;
            _ = Task.Run(() => RunAsync(scopes, tenantId, cs, progress, lifetime.ApplicationStopping));
            return Results.Ok(progress);
        });

        return app;
    }
}
