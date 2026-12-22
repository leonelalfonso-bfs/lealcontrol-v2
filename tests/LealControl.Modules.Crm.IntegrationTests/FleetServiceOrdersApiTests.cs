using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LealControl.BuildingBlocks.Persistence;
using LealControl.Modules.Fleet.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace LealControl.Modules.Crm.IntegrationTests;

/// <summary>
/// Ventas: órdenes de servicio y agenda. No se asigna a nadie ni nada vencido (o que venza antes
/// del fin), en taller u ocupado en ese horario. Reloj: 2/10/2026.
/// </summary>
public sealed class FleetServiceOrdersApiTests : IAsyncLifetime
{
    private readonly CrmWebApplicationFactory _factory = new();
    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => _factory.DisposeAsync();

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.Clone();
    }

    private static async Task<string> RejectedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("detail").GetString()!;
    }

    [Fact]
    public async Task Assignments_are_blocked_when_something_is_expired_busy_or_in_the_shop()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var customer = (await Json(await client.PostAsJsonAsync("/api/v1/crm/customers", new
        {
            legalName = "Molinos del Sur SA", documentType = "Cuit", documentNumber = "20123456786",
            taxCondition = "ResponsableInscripto", iibbRegime = "Local", isCustomer = true, isSupplier = false
        }))).GetProperty("id").GetGuid();
        var found = await Json(await client.GetAsync("/api/v1/sales/service-orders/customers?search=molinos"));
        Assert.Equal("Molinos del Sur SA", found[0].GetProperty("name").GetString());
        Assert.Equal(0, (await Json(await client.GetAsync("/api/v1/sales/service-orders/sales-orders"))).GetArrayLength());

        // Camioneta con la documentación al día y un chofer con la licencia por vencer el 10/10.
        var pickup = (await Json(await client.PostAsJsonAsync("/api/v1/fleet/vehicles", new
        {
            type = "Pickup", plate = "AB123CD", brand = "Toyota", model = "Hilux", year = 2022, meterType = "Kilometers", initialKilometers = 50000
        }))).GetProperty("id").GetGuid();
        foreach (var doc in new[] { "VtvRto", "InsurancePolicy" })
            await Json(await client.PostAsJsonAsync($"/api/v1/fleet/vehicles/{pickup}/documents", new { documentType = doc, expirationDate = "2027-06-30" }));
        var employee = (await Json(await client.PostAsJsonAsync("/api/v1/hr/employees", new
        {
            firstName = "Juan", lastName = "Gómez", documentNumber = "30111222", cuil = "20301112220", hireDate = "2020-01-01T00:00:00Z"
        }))).GetProperty("id").GetGuid();
        var member = await Json(await client.PostAsJsonAsync("/api/v1/fleet/people", new { employeeId = employee, isDriver = true, isTechnician = true }));
        await Json(await client.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/documents",
            new { documentType = "LicenciaConducir", detail = "B1", expiryDate = "2026-10-10" }));

        var availability = await Json(await client.GetAsync(
            "/api/v1/sales/service-orders/availability?start=2026-10-05T08:00:00-03:00&end=2026-10-05T18:00:00-03:00"));
        Assert.Empty(availability.GetProperty("people")[0].GetProperty("blockers").EnumerateArray());
        Assert.Empty(availability.GetProperty("vehicles")[0].GetProperty("blockers").EnumerateArray());

        var first = await Json(await client.PostAsJsonAsync("/api/v1/sales/service-orders", new
        {
            customerId = customer, noOrderReason = "Courtesy", description = "Calibración de balanza de camiones", location = "Planta Bahía Blanca",
            start = "2026-10-05T08:00:00-03:00", end = "2026-10-05T18:00:00-03:00", employeeIds = new[] { employee }, vehicleIds = new[] { pickup }
        }));
        Assert.Equal("OS-00001", first.GetProperty("code").GetString());
        Assert.Equal("Scheduled", first.GetProperty("status").GetString());
        Assert.Equal("Molinos del Sur SA", first.GetProperty("customerName").GetString());
        Assert.Equal("AB123CD", first.GetProperty("vehicles")[0].GetProperty("label").GetString());
        var firstId = first.GetProperty("id").GetGuid();

        // La misma camioneta en un horario que se superpone: ocupada.
        var busy = await RejectedAsync(await client.PostAsJsonAsync("/api/v1/sales/service-orders", new
        {
            customerName = "Otro cliente", noOrderReason = "Visit", description = "Visita", start = "2026-10-05T12:00:00-03:00", end = "2026-10-05T14:00:00-03:00", vehicleIds = new[] { pickup }
        }));
        Assert.Contains("AB123CD: ocupada en OS-00001", busy);

        // Un trabajo que termina después de que vence la licencia.
        var expiring = await RejectedAsync(await client.PostAsJsonAsync("/api/v1/sales/service-orders", new
        {
            customerName = "Otro cliente", noOrderReason = "Visit", description = "Visita", start = "2026-10-12T08:00:00-03:00", end = "2026-10-12T12:00:00-03:00", employeeIds = new[] { employee }
        }));
        Assert.Contains("Licencia de conducir vence el 10/10", expiring);

        // Sin fecha: queda para coordinar, sin controles de horario.
        var pending = await Json(await client.PostAsJsonAsync("/api/v1/sales/service-orders", new { customerName = "Otro cliente", noOrderReason = "Visit", description = "Visita", employeeIds = new[] { employee } }));
        Assert.Equal("Pending", pending.GetProperty("status").GetString());
        Assert.Equal("OS-00002", pending.GetProperty("code").GetString());

        var agenda = await Json(await client.GetAsync("/api/v1/sales/agenda?from=2026-10-05"));
        Assert.Equal("2026-10-11", agenda.GetProperty("to").GetString());
        Assert.Equal(1, agenda.GetProperty("orders").GetArrayLength());
        Assert.Equal(1, agenda.GetProperty("unscheduled").GetArrayLength());
        Assert.Contains(agenda.GetProperty("events").EnumerateArray(), e => e.GetProperty("title").GetString() == "Gómez, Juan — vence Licencia de conducir");

        // Después de programar, la camioneta entra al taller: la orden lo muestra y llega el aviso.
        await Json(await client.PostAsJsonAsync($"/api/v1/fleet/vehicles/{pickup}/maintenances", new { type = "Corrective", status = "InProgress", title = "Embrague", date = "2026-10-02" }));
        var withProblem = await Json(await client.GetAsync($"/api/v1/sales/service-orders/{firstId}"));
        Assert.Contains("AB123CD: en taller", withProblem.GetProperty("problems")[0].GetString());
        var notices = (await Json(await client.GetAsync("/api/v1/notices/mine"))).GetProperty("groups").EnumerateArray()
            .Single(g => g.GetProperty("code").GetString() == "fleet.service-orders");
        Assert.Equal("OS-00001 — Molinos del Sur SA", notices.GetProperty("items")[0].GetProperty("title").GetString());
        // Mientras siga en taller, no se puede reprogramar con esa unidad.
        Assert.Contains("en taller", await RejectedAsync(await client.PutAsJsonAsync($"/api/v1/sales/service-orders/{firstId}", new
        {
            customerId = customer, noOrderReason = "Courtesy", description = "Calibración", start = "2026-10-05T08:00:00-03:00", end = "2026-10-05T18:00:00-03:00", vehicleIds = new[] { pickup }
        })));

        // Iniciar y terminar.
        Assert.Equal("InProgress", (await Json(await client.PostAsync($"/api/v1/sales/service-orders/{firstId}/start", null))).GetProperty("status").GetString());
        await RejectedAsync(await client.PostAsJsonAsync($"/api/v1/sales/service-orders/{firstId}/complete", new { workPerformed = "" }));
        var done = await Json(await client.PostAsJsonAsync($"/api/v1/sales/service-orders/{firstId}/complete", new { workPerformed = "Calibrada con pesas patrón clase M1." }));
        Assert.Equal("Completed", done.GetProperty("status").GetString());
        await RejectedAsync(await client.PutAsJsonAsync($"/api/v1/sales/service-orders/{firstId}", new { customerName = "X", description = "Y" }));
        Assert.Equal(1, (await Json(await client.GetAsync("/api/v1/sales/service-orders?status=open"))).GetArrayLength());
    }

    private static async Task<Guid> CustomerAsync(HttpClient client) =>
        (await Json(await client.PostAsJsonAsync("/api/v1/crm/customers", new
        {
            legalName = "Molinos del Sur SA", documentType = "Cuit", documentNumber = "20123456786",
            taxCondition = "ResponsableInscripto", iibbRegime = "Local", isCustomer = true, isSupplier = false
        }))).GetProperty("id").GetGuid();

    private const string Orders = "/api/v1/sales/service-orders";

    [Fact]
    public async Task An_order_comes_from_a_sales_order_or_says_why_not_and_a_warranty_closes_with_its_remito()
    {
        using var client = _factory.CreateAuthenticatedClient();
        var customer = await CustomerAsync(client);
        var service = (await Json(await client.PostAsJsonAsync("/api/v1/sales/products", new
        {
            code = "CAL", name = "Calibración", type = "Service", saleCurrency = "ARS", basePrice = 1000m, purchaseCurrency = "ARS", costPrice = 0m,
            taxRate = 21m, trackStock = false, minStock = 0m, baseUnit = "UN", hasSerialNumber = false, trackLot = false
        }))).GetProperty("id").GetGuid();
        var sale = (await Json(await client.PostAsJsonAsync("/api/v1/sales/orders", new
        {
            customerId = customer, currency = "ARS", exchangeRateUsdBillete = 1m, exchangeRateUsdDivisa = 1m, discountPercent = 0m,
            lines = new[] { new { productId = service, description = "Calibración", quantity = 3m, unitPrice = 1000m, currencyCode = "ARS", discountPercent = 0m, taxRate = 21m, isOptional = false } }
        }))).GetProperty("id").GetGuid();

        // Sin pedido y sin motivo no se crea.
        Assert.Contains("indicá el motivo", await RejectedAsync(await client.PostAsJsonAsync(Orders, new { customerId = customer, description = "Visita" })));

        // Con pedido: el motivo no se guarda y el pedido muestra sus órdenes y cuántos servicios vendió.
        var sold = await Json(await client.PostAsJsonAsync(Orders, new { salesOrderId = sale, noOrderReason = "Courtesy", description = "Calibración 1" }));
        Assert.Equal(JsonValueKind.Null, sold.GetProperty("noOrderReason").ValueKind);
        var visit = await Json(await client.PostAsJsonAsync(Orders, new { customerName = "Todavía no es cliente", noOrderReason = "Visit", description = "Relevamiento" }));
        Assert.Equal("Visit", visit.GetProperty("noOrderReason").GetString());
        var ofSale = await Json(await client.GetAsync($"{Orders}?salesOrderId={sale}"));
        Assert.Equal(sold.GetProperty("id").GetGuid(), Assert.Single(ofSale.EnumerateArray().ToArray()).GetProperty("id").GetGuid());
        var info = await Json(await client.GetAsync($"{Orders}/sales-orders/{sale}"));
        Assert.Equal(3m, info.GetProperty("services").GetDecimal());
        Assert.Equal(1, info.GetProperty("serviceOrders").GetInt32());

        // Trabajo interno: sin cliente.
        Assert.Equal("Trabajo interno", (await Json(await client.PostAsJsonAsync(Orders, new { noOrderReason = "Internal", description = "Revisar el taller" }))).GetProperty("customerName").GetString());

        // Garantía: con un cliente de la base, y no se termina sin su remito.
        await RejectedAsync(await client.PostAsJsonAsync(Orders, new { customerName = "Suelto", noOrderReason = "Warranty", description = "Garantía" }));
        object Warranty(Guid? remito) => new
        {
            customerId = customer, noOrderReason = "Warranty", remitoId = remito, description = "Garantía de celda",
            start = "2026-10-05T08:00:00-03:00", end = "2026-10-05T10:00:00-03:00"
        };
        var pending = (await Json(await client.PostAsJsonAsync(Orders, Warranty(null)))).GetProperty("id").GetGuid();
        Assert.Contains("se termina con su remito", await RejectedAsync(await client.PostAsJsonAsync($"{Orders}/{pending}/complete", new { workPerformed = "Cambio de celda" })));

        // Se genera desde la orden, y otra garantía puede vincularse a un remito que ya existe.
        var remito = (await Json(await client.PostAsJsonAsync($"{Orders}/{pending}/remito", new { lines = Array.Empty<object>() }))).GetProperty("remitoId").GetGuid();
        Assert.Equal("Completed", (await Json(await client.PostAsJsonAsync($"{Orders}/{pending}/complete", new { workPerformed = "Cambio de celda" }))).GetProperty("status").GetString());
        Assert.Equal(remito, (await Json(await client.GetAsync($"{Orders}/remitos?search=molinos")))[0].GetProperty("id").GetGuid());
        await RejectedAsync(await client.PostAsJsonAsync(Orders, new { customerId = customer, noOrderReason = "Visit", remitoId = remito, description = "Visita" }));
        await RejectedAsync(await client.PostAsJsonAsync(Orders, Warranty(Guid.NewGuid())));
        var linked = await Json(await client.PostAsJsonAsync(Orders, Warranty(remito)));
        var linkedId = linked.GetProperty("id").GetGuid();
        Assert.Equal(remito, linked.GetProperty("remitoId").GetGuid());

        // Ese remito ya movió su stock: la orden no carga repuestos ni genera otro.
        Assert.Contains("ya los descontó", await RejectedAsync(await client.PutAsJsonAsync($"{Orders}/{linkedId}/items", new { items = new[] { new { description = "Celda", quantity = 1m } } })));
        await RejectedAsync(await client.PostAsJsonAsync($"{Orders}/{linkedId}/remito", new { lines = Array.Empty<object>() }));
        Assert.Equal("Completed", (await Json(await client.PostAsJsonAsync($"{Orders}/{linkedId}/complete", new { workPerformed = "Cambio de celda" }))).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Sales_schedules_and_technicians_only_look()
    {
        using var admin = _factory.CreateAuthenticatedClient();
        var customer = await CustomerAsync(admin);
        var profiles = await Json(await admin.GetAsync("/api/v1/company/permission-profiles"));
        async Task<HttpClient> UserAsync(string systemKey, string email)
        {
            var profileId = profiles.EnumerateArray().Single(p => p.TryGetProperty("systemKey", out var k) && k.GetString() == systemKey).GetProperty("id").GetGuid();
            var user = await Json(await admin.PostAsJsonAsync("/api/v1/company/users", new { fullName = email, email, role = "Comercial", password = "Clave-1234", profileId }));
            return _factory.CreateClientForUser(user.GetProperty("id").GetGuid(), email);
        }
        using var sales = await UserAsync("sales", "ventas@test.local");
        using var technician = await UserAsync("technician", "tecnico@test.local");
        var body = new { customerId = customer, noOrderReason = "Courtesy", description = "Calibración", start = "2026-10-05T08:00:00-03:00", end = "2026-10-05T18:00:00-03:00" };

        var order = (await Json(await sales.PostAsJsonAsync(Orders, body))).GetProperty("id").GetGuid();
        await Json(await technician.GetAsync($"{Orders}/{order}"));
        Assert.Equal(1, (await Json(await technician.GetAsync("/api/v1/sales/agenda?from=2026-10-05"))).GetProperty("orders").GetArrayLength());

        Assert.Equal(HttpStatusCode.Forbidden, (await technician.PostAsJsonAsync(Orders, body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await technician.PutAsJsonAsync($"{Orders}/{order}", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await technician.PostAsJsonAsync($"{Orders}/{order}/complete", new { workPerformed = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await technician.PostAsJsonAsync($"{Orders}/{order}/remito", new { lines = Array.Empty<object>() })).StatusCode);
        // Ver las órdenes no abre el resto de Ventas.
        Assert.Equal(HttpStatusCode.Forbidden, (await technician.GetAsync("/api/v1/sales/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await technician.GetAsync("/api/v1/sales/remitos")).StatusCode);
        // El cierre lleva precios: es solo de Ventas.
        Assert.Equal(HttpStatusCode.Forbidden, (await technician.GetAsync($"{Orders}/{order}/closing")).StatusCode);
        await Json(await sales.GetAsync($"{Orders}/{order}/closing"));
    }

    [Fact]
    public async Task Orders_from_before_the_change_keep_working_and_ask_for_the_reason_when_edited()
    {
        using var client = _factory.CreateAuthenticatedClient();
        await using var db = new NpgsqlConnection(_factory.DatabaseConnectionString);
        await db.OpenAsync();
        var id = Guid.NewGuid();
        var withRemito = Guid.NewGuid();
        await using (var cmd = new NpgsqlCommand($"""
            ALTER TABLE fleet."ServiceOrders" DROP COLUMN "NoOrderReason", DROP COLUMN "RemitoGenerated", DROP COLUMN "ClosedBy",
                DROP COLUMN "SignedFileKey", DROP COLUMN "SignedFileName", DROP COLUMN "SignedFileType";
            ALTER TABLE fleet."ServiceOrderItems" DROP COLUMN "Billable", DROP COLUMN "UnitPrice", DROP COLUMN "DiscountPercent", DROP COLUMN "TaxRate", DROP COLUMN "Quoted";
            DROP TABLE fleet."ServiceOrderEvents";
            INSERT INTO fleet."ServiceOrders" ("Id", "TenantId", "Number", "CustomerName", "Description", "CreatedAtUtc")
            VALUES ('{id}', '{CrmWebApplicationFactory.DemoTenantId}', 7, 'Cliente anterior', 'Trabajo anterior', now());
            INSERT INTO fleet."ServiceOrders" ("Id", "TenantId", "Number", "Status", "StartUtc", "EndUtc", "CustomerName", "Description", "RemitoId", "RemitoNumber", "StockAppliedAtUtc", "CreatedAtUtc")
            VALUES ('{withRemito}', '{CrmWebApplicationFactory.DemoTenantId}', 8, 1, now(), now() + interval '1 hour', 'Cliente anterior', 'Con remito y stock ya descontado', '{Guid.NewGuid()}', '0001-00000009', now(), now());
            INSERT INTO fleet."ServiceOrderItems" ("Id", "TenantId", "ServiceOrderId", "Description", "Quantity")
            VALUES ('{Guid.NewGuid()}', '{CrmWebApplicationFactory.DemoTenantId}', '{withRemito}', 'Celda', 1);
            """, db))
            await cmd.ExecuteNonQueryAsync();
        SchemaInitializationGate.ForgetDatabase(db.Database);
        using (var scope = _factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<FleetDbContext>().EnsureFleetTablesAsync();

        var old = await Json(await client.GetAsync($"{Orders}/{id}"));
        Assert.Equal("OS-00007", old.GetProperty("code").GetString());
        Assert.Equal(JsonValueKind.Null, old.GetProperty("noOrderReason").ValueKind);
        await RejectedAsync(await client.PutAsJsonAsync($"{Orders}/{id}", new { customerName = "Cliente anterior", description = "Trabajo anterior" }));
        await Json(await client.PutAsJsonAsync($"{Orders}/{id}", new { customerName = "Cliente anterior", noOrderReason = "Visit", description = "Trabajo anterior" }));

        // Una orden que ya había generado su remito se cierra sin volver a tocar el stock, y no se reabre.
        Assert.True((await Json(await client.GetAsync($"{Orders}/{withRemito}"))).GetProperty("remitoGenerated").GetBoolean());
        Assert.False((await Json(await client.GetAsync($"{Orders}/{withRemito}/closing"))).GetProperty("partsEditable").GetBoolean());
        Assert.Equal("Completed", (await Json(await client.PostAsJsonAsync($"{Orders}/{withRemito}/complete", new { workPerformed = "Listo" }))).GetProperty("status").GetString());
        Assert.Contains("circuito anterior", await RejectedAsync(await client.PostAsJsonAsync($"{Orders}/{withRemito}/reopen", new { reason = "Prueba" })));
    }
}
