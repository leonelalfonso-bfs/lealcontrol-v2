using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using LealControl.BuildingBlocks.People;
using LealControl.BuildingBlocks.Persistence;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Modules.Crm.Infrastructure.Persistence;
using LealControl.Modules.HumanResources.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LealControl.Api.People;

/// <summary>
/// Persona de la empresa: la ficha central. Usuario (public.tenant_users) y empleado (hr."Employees") apuntan a ella con
/// "PersonId". Vive en el Host porque une Configuración y RRHH, que no se conocen entre sí.
/// </summary>
public sealed class Person
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string DocumentNumber { get; set; } = "";
    public string Cuil { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    public string DisplayName => $"{FirstName} {LastName}".Trim();
}

public sealed class PeopleDbContext(DbContextOptions<PeopleDbContext> options) : DbContext(options)
{
    public DbSet<Person> People => Set<Person>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Person>(b =>
        {
            b.ToTable("people", "public");
            b.HasKey(x => x.Id);
            b.Ignore(x => x.DisplayName);
        });
    }

    public Task EnsurePeopleTablesAsync(CancellationToken ct = default) =>
        SchemaInitializationGate.RunOnceAsync(this, "people", EnsureCoreAsync);

    private async Task EnsureCoreAsync(CancellationToken ct)
    {
        await Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS public.people (
                "Id" uuid NOT NULL PRIMARY KEY,
                "TenantId" uuid NOT NULL,
                "FirstName" character varying(200) NOT NULL DEFAULT '',
                "LastName" character varying(200) NOT NULL DEFAULT '',
                "DocumentNumber" character varying(40) NOT NULL DEFAULT '',
                "Cuil" character varying(40) NOT NULL DEFAULT '',
                "Email" character varying(256) NOT NULL DEFAULT '',
                "Phone" character varying(100) NOT NULL DEFAULT '',
                "CreatedAtUtc" timestamp with time zone NOT NULL DEFAULT now(),
                "UpdatedAtUtc" timestamp with time zone NOT NULL DEFAULT now()
            );
            CREATE INDEX IF NOT EXISTS "IX_people_TenantId" ON public.people ("TenantId");
            -- Uniones de personas repetidas ("Son la misma persona"): quién, cuándo y qué se unió.
            CREATE TABLE IF NOT EXISTS public.people_merges (
                "Id" uuid NOT NULL PRIMARY KEY,
                "TenantId" uuid NOT NULL,
                "KeptPersonId" uuid NOT NULL,
                "RemovedPersonId" uuid NOT NULL,
                "KeptName" character varying(400) NOT NULL,
                "RemovedName" character varying(400) NOT NULL,
                "UserId" uuid,
                "CreatedAtUtc" timestamp with time zone NOT NULL DEFAULT now()
            );
            """, ct);
        await Database.ExecuteSqlRawAsync(PeopleBackfill.Sql, ct);
    }
}

/// <summary>
/// Primera carga, idempotente: solo toca empleados y usuarios sin persona.
/// 1) Cada empleado sin persona tiene la suya (con el mismo Id que el empleado).
/// 2) Cada usuario sin persona se asocia a una persona sin usuario por mail igual; si no, por nombre y apellido
///    (sin acentos, sin importar el orden). Solo si hay un único candidato y nadie más lo reclama: lo dudoso no se
///    decide solo (queda para "Ordenar personas").
/// 3) El resto de los usuarios tiene su propia persona (con el mismo Id que el usuario).
/// 4) El usuario de una persona que es o fue empleado toma el nombre del legajo.
/// Las columnas "PersonId" las crean RRHH y Configuración; si todavía no están, no se hace nada.
/// </summary>
public static class PeopleBackfill
{
    private const string Normalize = "lower(translate(regexp_replace(trim({0}), '\\s+', ' ', 'g'), 'ÁÉÍÓÚÜÑáéíóúüñ', 'AEIOUUNaeiouun'))";

    private static string N(string expression) => string.Format(Normalize, expression);

    private static string MatchUsers(string condition) => $"""
            WITH m AS (
                SELECT u."Id" AS uid, p."Id" AS pid
                  FROM public.tenant_users u
                  JOIN public.people p ON p."TenantId" = u."TenantId" AND ({condition})
                 WHERE u."PersonId" IS NULL
                   AND NOT EXISTS (SELECT 1 FROM public.tenant_users x WHERE x."PersonId" = p."Id")
            ), one_person AS (
                SELECT uid, min(pid::text)::uuid AS pid FROM m GROUP BY uid HAVING count(*) = 1
            ), one_user AS (
                SELECT uid, pid FROM one_person WHERE pid IN (SELECT pid FROM one_person GROUP BY pid HAVING count(*) = 1)
            )
            UPDATE public.tenant_users u SET "PersonId" = one_user.pid FROM one_user WHERE u."Id" = one_user.uid;
        """;

    public static string Sql => $$"""
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM information_schema.columns
                        WHERE table_schema = 'hr' AND table_name = 'Employees' AND column_name = 'PersonId') THEN
                INSERT INTO public.people ("Id", "TenantId", "FirstName", "LastName", "DocumentNumber", "Cuil", "Email", "Phone")
                SELECT e."Id", e."TenantId", left(coalesce(e."FirstName", ''), 200), left(coalesce(e."LastName", ''), 200),
                       left(coalesce(e."DocumentNumber", ''), 40), left(coalesce(e."Cuil", ''), 40),
                       left(coalesce(e."Email", ''), 256), left(coalesce(e."Phone", ''), 100)
                  FROM hr."Employees" e
                 WHERE e."PersonId" IS NULL
                ON CONFLICT ("Id") DO NOTHING;
                UPDATE hr."Employees" SET "PersonId" = "Id" WHERE "PersonId" IS NULL;
            END IF;

            IF EXISTS (SELECT 1 FROM information_schema.columns
                        WHERE table_schema = 'public' AND table_name = 'tenant_users' AND column_name = 'PersonId') THEN
                {{MatchUsers("p.\"Email\" <> '' AND lower(p.\"Email\") = lower(u.\"Email\")")}}
                {{MatchUsers($"{N("u.\"FullName\"")} <> '' AND ({N("p.\"FirstName\" || ' ' || p.\"LastName\"")} = {N("u.\"FullName\"")} OR {N("p.\"LastName\" || ' ' || p.\"FirstName\"")} = {N("u.\"FullName\"")})")}}

                INSERT INTO public.people ("Id", "TenantId", "FirstName", "Email")
                SELECT u."Id", u."TenantId", left(u."FullName", 200), left(u."Email", 256)
                  FROM public.tenant_users u
                 WHERE u."PersonId" IS NULL
                ON CONFLICT ("Id") DO NOTHING;
                UPDATE public.tenant_users SET "PersonId" = "Id" WHERE "PersonId" IS NULL;

                IF EXISTS (SELECT 1 FROM information_schema.columns
                            WHERE table_schema = 'hr' AND table_name = 'Employees' AND column_name = 'PersonId') THEN
                    UPDATE public.tenant_users u
                       SET "FullName" = left(trim(p."FirstName" || ' ' || p."LastName"), 128)
                      FROM public.people p
                     WHERE u."PersonId" = p."Id"
                       AND trim(p."FirstName" || ' ' || p."LastName") <> ''
                       AND u."FullName" IS DISTINCT FROM left(trim(p."FirstName" || ' ' || p."LastName"), 128)
                       AND EXISTS (SELECT 1 FROM hr."Employees" e WHERE e."PersonId" = p."Id");
                END IF;
            END IF;
        END $$;
        """;
}

public sealed class PeopleService(PeopleDbContext people, HumanResourcesDbContext hr, CrmDbContext crm, ITenantContext tenant, TimeProvider clock) : IPeople
{
    private Guid TenantId => tenant.TenantId.Value;

    public async Task<Guid> SaveFromEmployeeAsync(Guid employeeId, Guid? personId, PersonData data, CancellationToken ct)
    {
        await people.EnsurePeopleTablesAsync(ct);
        var person = personId is { } id ? await people.People.FirstOrDefaultAsync(p => p.Id == id && p.TenantId == TenantId, ct) : null;
        person ??= await MatchForEmployeeAsync(employeeId, data, ct);
        if (person is null)
        {
            person = NewPerson(await people.People.AnyAsync(p => p.Id == employeeId, ct) ? Guid.NewGuid() : employeeId);
            people.People.Add(person);
        }

        person.FirstName = Clip(data.FirstName, 200);
        person.LastName = Clip(data.LastName, 200);
        person.DocumentNumber = Clip(data.DocumentNumber, 40);
        person.Cuil = Clip(data.Cuil, 40);
        person.Email = Clip(data.Email, 256);
        person.Phone = Clip(data.Phone, 100);
        person.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;
        await people.SaveChangesAsync(ct);

        // El usuario de esta persona se llama como en el legajo.
        var name = Clip(person.DisplayName, 128);
        if (name.Length > 0)
        {
            var personKey = person.Id;
            await crm.TenantUsers.Where(u => u.PersonId == personKey && u.FullName != name)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.FullName, name), ct);
        }
        return person.Id;
    }

    /// <summary>Persona sin empleado vigente con el mismo CUIL, DNI o mail (un reingreso, o un usuario que pasa a ser empleado).</summary>
    private async Task<Person?> MatchForEmployeeAsync(Guid employeeId, PersonData data, CancellationToken ct)
    {
        var cuil = Digits(data.Cuil);
        var dni = Digits(data.DocumentNumber);
        var email = (data.Email ?? "").Trim().ToLowerInvariant();
        if (cuil.Length == 0 && dni.Length == 0 && email.Length == 0) return null;

        var candidates = await people.People.Where(p => p.TenantId == TenantId
                && ((cuil.Length > 0 && p.Cuil != "") || (dni.Length > 0 && p.DocumentNumber != "") || (email.Length > 0 && p.Email.ToLower() == email)))
            .ToListAsync(ct);
        candidates = candidates.Where(p => (cuil.Length > 0 && Digits(p.Cuil) == cuil) || (dni.Length > 0 && Digits(p.DocumentNumber) == dni)
            || (email.Length > 0 && p.Email.Equals(email, StringComparison.OrdinalIgnoreCase))).ToList();
        if (candidates.Count == 0) return null;

        var ids = candidates.Select(p => p.Id).ToList();
        var busy = await hr.Employees.AsNoTracking()
            .Where(e => e.TenantId == TenantId && e.PersonId != null && ids.Contains(e.PersonId.Value) && e.Id != employeeId && e.Status != EmployeeStatus.Terminated)
            .Select(e => e.PersonId!.Value).ToListAsync(ct);
        var free = candidates.Where(p => !busy.Contains(p.Id)).ToList();
        // Primero lo que identifica (CUIL, DNI); el mail solo si es el único candidato.
        var byId = free.Where(p => (cuil.Length > 0 && Digits(p.Cuil) == cuil) || (dni.Length > 0 && Digits(p.DocumentNumber) == dni)).ToList();
        if (byId.Count == 1) return byId[0];
        if (byId.Count > 1) return null;
        return free.Count == 1 ? free[0] : null;
    }

    public async Task<PersonName?> SaveFromUserAsync(Guid userId, Guid? personId, string fullName, string email, CancellationToken ct)
    {
        await people.EnsurePeopleTablesAsync(ct);
        var mail = (email ?? "").Trim().ToLowerInvariant();
        Person? person;
        if (personId is { } id)
        {
            person = await people.People.FirstOrDefaultAsync(p => p.Id == id && p.TenantId == TenantId, ct);
            if (person is null || await crm.TenantUsers.AnyAsync(u => u.PersonId == id && u.Id != userId, ct)) return null;
        }
        else
        {
            person = await MatchForUserAsync(userId, mail, ct);
        }

        var isEmployee = person is not null && await hr.Employees.AnyAsync(e => e.PersonId == person.Id, ct);
        if (person is null)
        {
            person = NewPerson(await people.People.AnyAsync(p => p.Id == userId, ct) ? Guid.NewGuid() : userId);
            people.People.Add(person);
        }

        // El nombre de un empleado (o ex empleado) lo maneja RRHH.
        if (!isEmployee && !string.IsNullOrWhiteSpace(fullName))
        {
            person.FirstName = Clip(fullName, 200);
            person.LastName = "";
        }
        if (person.Email.Length == 0) person.Email = Clip(mail, 256);
        person.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;
        await people.SaveChangesAsync(ct);
        return new PersonName(person.Id, person.DisplayName, isEmployee);
    }

    private async Task<Person?> MatchForUserAsync(Guid userId, string mail, CancellationToken ct)
    {
        if (mail.Length == 0) return null;
        var candidates = await people.People.Where(p => p.TenantId == TenantId && p.Email.ToLower() == mail).ToListAsync(ct);
        var ids = candidates.Select(p => p.Id).ToList();
        var taken = await crm.TenantUsers.AsNoTracking().Where(u => u.PersonId != null && ids.Contains(u.PersonId.Value) && u.Id != userId)
            .Select(u => u.PersonId!.Value).ToListAsync(ct);
        var free = candidates.Where(p => !taken.Contains(p.Id)).ToList();
        return free.Count == 1 ? free[0] : null;
    }

    public async Task<bool> CanBecomeEmployeeAsync(Guid personId, CancellationToken ct)
    {
        await people.EnsurePeopleTablesAsync(ct);
        return await people.People.AnyAsync(p => p.Id == personId && p.TenantId == TenantId, ct)
            && !await hr.Employees.AnyAsync(e => e.PersonId == personId && e.Status != EmployeeStatus.Terminated, ct);
    }

    public async Task<Guid?> EmployeeOfUserAsync(Guid userId, CancellationToken ct)
    {
        var personId = await crm.TenantUsers.AsNoTracking().Where(u => u.Id == userId).Select(u => u.PersonId).FirstOrDefaultAsync(ct);
        if (personId is null) return null;
        return await hr.Employees.AsNoTracking()
            .Where(e => e.TenantId == TenantId && e.PersonId == personId && e.Status != EmployeeStatus.Terminated)
            .OrderByDescending(e => e.HireDate).Select(e => (Guid?)e.Id).FirstOrDefaultAsync(ct);
    }

    public async Task<Guid?> UserOfEmployeeAsync(Guid employeeId, CancellationToken ct)
    {
        var personId = await hr.Employees.AsNoTracking().Where(e => e.Id == employeeId && e.TenantId == TenantId).Select(e => e.PersonId).FirstOrDefaultAsync(ct);
        if (personId is null) return null;
        return await crm.TenantUsers.AsNoTracking().Where(u => u.PersonId == personId).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct);
    }

    private Person NewPerson(Guid id)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return new Person { Id = id, TenantId = TenantId, CreatedAtUtc = now, UpdatedAtUtc = now };
    }

    private static string Clip(string? value, int max)
    {
        var text = (value ?? "").Trim();
        return text.Length <= max ? text : text[..max];
    }

    private static string Digits(string? value) => new((value ?? "").Where(char.IsDigit).ToArray());
}

public sealed record PersonUserView(Guid Id, string Email, bool IsActive, DateTime? LastLoginUtc, string? Username = null);
public sealed record PersonEmployeeView(Guid Id, string FileNumber, string JobTitle, string Status, DateTime HireDate, DateTime? TerminationDate);
public sealed record PersonView(Guid Id, string DisplayName, string FirstName, string LastName, string DocumentNumber, string Cuil,
    string Email, string Phone, PersonUserView? User, PersonEmployeeView? Employee, IReadOnlyList<PersonEmployeeView> PastEmployments);

public static class PeopleEndpoints
{
    public static void MapPeople(IEndpointRouteBuilder app)
    {
        // Antes que "/{id}": rutas fijas de "Ordenar personas".
        PeopleOrdering.Map(app);
        var group = app.MapGroup("/api/v1/people").WithTags("People").RequireAuthorization();

        // Personas: quien ve RRHH o administra usuarios (la regla está en PermissionRules).
        group.MapGet("/", async (string? search, PeopleDbContext people, HumanResourcesDbContext hr, CrmDbContext crm, ITenantContext tenant, CancellationToken ct) =>
        {
            await people.EnsurePeopleTablesAsync(ct);
            var list = await people.People.AsNoTracking().Where(p => p.TenantId == tenant.TenantId.Value).ToListAsync(ct);
            var term = (search ?? "").Trim();
            if (term.Length > 0)
                list = list.Where(p => p.DisplayName.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || p.Email.Contains(term, StringComparison.OrdinalIgnoreCase) || p.Cuil.Contains(term) || p.DocumentNumber.Contains(term)).ToList();
            return Results.Ok(await ViewsAsync(list, hr, crm, tenant, ct));
        });

        group.MapGet("/{id:guid}", async (Guid id, PeopleDbContext people, HumanResourcesDbContext hr, CrmDbContext crm, ITenantContext tenant, CancellationToken ct) =>
        {
            await people.EnsurePeopleTablesAsync(ct);
            var person = await people.People.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenant.TenantId.Value, ct);
            return person is null ? Results.NotFound(new { message = "La persona no existe." }) : Results.Ok((await ViewsAsync([person], hr, crm, tenant, ct))[0]);
        });

        // La persona de quien está usando el sistema: cualquier usuario la puede ver (ruta exenta de niveles).
        group.MapGet("/me", async (HttpContext http, PeopleDbContext people, HumanResourcesDbContext hr, CrmDbContext crm, ITenantContext tenant, CancellationToken ct) =>
        {
            var claim = http.User.FindFirst("sub")?.Value ?? http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(claim, out var userId)) return Results.NotFound(new { message = "Tu usuario no tiene una persona asociada." });
            await people.EnsurePeopleTablesAsync(ct);
            var personId = await crm.TenantUsers.AsNoTracking().Where(u => u.Id == userId).Select(u => u.PersonId).FirstOrDefaultAsync(ct);
            var person = personId is null ? null : await people.People.AsNoTracking().FirstOrDefaultAsync(p => p.Id == personId && p.TenantId == tenant.TenantId.Value, ct);
            return person is null ? Results.NotFound(new { message = "Tu usuario no tiene una persona asociada." }) : Results.Ok((await ViewsAsync([person], hr, crm, tenant, ct))[0]);
        });
    }

    internal static async Task<List<PersonView>> ViewsAsync(List<Person> list, HumanResourcesDbContext hr, CrmDbContext crm, ITenantContext tenant, CancellationToken ct)
    {
        await hr.EnsureHrTablesAsync(ct);
        var ids = list.Select(p => p.Id).ToList();
        var tenantId = tenant.TenantId;
        var users = await crm.TenantUsers.AsNoTracking().Where(u => u.TenantId == tenantId && u.PersonId != null && ids.Contains(u.PersonId.Value))
            .Select(u => new { PersonId = u.PersonId!.Value, View = new PersonUserView(u.Id, u.Email, u.IsActive, u.LastLoginUtc, u.Username) })
            .ToListAsync(ct);
        var employees = await hr.Employees.AsNoTracking().Where(e => e.TenantId == tenantId.Value && e.PersonId != null && ids.Contains(e.PersonId.Value))
            .Select(e => new { PersonId = e.PersonId!.Value, e.Id, e.FileNumber, e.JobTitle, e.Status, e.HireDate, e.TerminationDate })
            .ToListAsync(ct);

        return list.OrderBy(p => p.LastName.Length == 0 ? p.FirstName : p.LastName).ThenBy(p => p.FirstName).Select(p =>
        {
            var jobs = employees.Where(e => e.PersonId == p.Id).OrderByDescending(e => e.HireDate)
                .Select(e => (e.Status, View: new PersonEmployeeView(e.Id, e.FileNumber, e.JobTitle, e.Status.ToString(), e.HireDate, e.TerminationDate))).ToList();
            var current = jobs.FirstOrDefault(j => j.Status != EmployeeStatus.Terminated).View;
            return new PersonView(p.Id, p.DisplayName, p.FirstName, p.LastName, p.DocumentNumber, p.Cuil, p.Email, p.Phone,
                users.FirstOrDefault(u => u.PersonId == p.Id)?.View, current,
                jobs.Where(j => j.View != current).Select(j => j.View).ToList());
        }).ToList();
    }
}

public sealed record PeopleMergeRequest(Guid KeepId, Guid RemoveId);
public sealed record PeopleSuggestion(PersonView A, PersonView B, string Reason);

/// <summary>
/// "Ordenar personas": pares que parecen la misma persona (un usuario sin legajo y un legajo sin usuario con el mismo
/// nombre o mail, o dos legajos con el mismo CUIL o DNI que no estén los dos vigentes) y la unión de dos personas.
/// </summary>
public static class PeopleOrdering
{
    public static string NormalizeName(string? value)
    {
        var decomposed = (value ?? "").Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var letters = new string(decomposed.Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)
            != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());
        return string.Join(' ', letters.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static string Key(string first, string last) =>
        string.Join(' ', NormalizeName($"{first} {last}").Split(' ').OrderBy(w => w, StringComparer.Ordinal));

    private static string Digits(string? value) => new((value ?? "").Where(char.IsDigit).ToArray());

    public static List<PeopleSuggestion> Suggest(IReadOnlyList<PersonView> all)
    {
        var result = new List<PeopleSuggestion>();
        for (var i = 0; i < all.Count; i++)
        for (var j = i + 1; j < all.Count; j++)
        {
            var a = all[i];
            var b = all[j];
            if (a.User is not null && b.User is not null) continue; // una persona, un usuario
            if (a.Employee is not null && b.Employee is not null) continue; // dos legajos vigentes son dos personas
            string? reason = null;
            var cuil = Digits(a.Cuil);
            var dni = Digits(a.DocumentNumber);
            if (cuil.Length == 11 && cuil == Digits(b.Cuil)) reason = "Mismo CUIL";
            else if (dni.Length >= 7 && dni == Digits(b.DocumentNumber)) reason = "Mismo DNI";
            else if (a.Email.Length > 0 && a.Email.Equals(b.Email, StringComparison.OrdinalIgnoreCase)) reason = "Mismo mail";
            else if (Key(a.FirstName, a.LastName) is { Length: > 0 } key && key == Key(b.FirstName, b.LastName)) reason = "Mismo nombre y apellido";
            if (reason is null) continue;
            // Primero el que tiene legajo: sus datos son los que quedan.
            var aHasFile = a.Employee is not null || a.PastEmployments.Count > 0;
            result.Add(aHasFile ? new PeopleSuggestion(a, b, reason) : new PeopleSuggestion(b, a, reason));
        }
        return result;
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/people/suggestions", async (PeopleDbContext people, HumanResourcesDbContext hr, CrmDbContext crm, ITenantContext tenant, CancellationToken ct) =>
        {
            await people.EnsurePeopleTablesAsync(ct);
            var list = await people.People.AsNoTracking().Where(p => p.TenantId == tenant.TenantId.Value).ToListAsync(ct);
            return Results.Ok(Suggest(await PeopleEndpoints.ViewsAsync(list, hr, crm, tenant, ct)));
        }).RequireAuthorization();

        // Unir no tiene vuelta atrás fácil: solo quien administra usuarios.
        app.MapPost("/api/v1/people/merge", async (PeopleMergeRequest req, HttpContext http, PeopleDbContext people, HumanResourcesDbContext hr,
            CrmDbContext crm, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            await people.EnsurePeopleTablesAsync(ct);
            var tenantId = tenant.TenantId.Value;
            if (req.KeepId == req.RemoveId) return Results.BadRequest(new { message = "Elegí dos personas distintas." });
            var pair = await people.People.AsNoTracking().Where(p => p.TenantId == tenantId && (p.Id == req.KeepId || p.Id == req.RemoveId)).ToListAsync(ct);
            if (pair.Count != 2) return Results.NotFound(new { message = "Alguna de las dos personas ya no existe." });
            var views = await PeopleEndpoints.ViewsAsync(pair, hr, crm, tenant, ct);
            var keep = views.Single(v => v.Id == req.KeepId);
            var remove = views.Single(v => v.Id == req.RemoveId);
            if (keep.User is not null && remove.User is not null)
                return Results.Conflict(new { message = $"Las dos personas tienen usuario ({keep.User.Email} y {remove.User.Email}). Una persona entra con un solo usuario: eliminá o desactivá uno antes de unirlas." });
            if (keep.Employee is not null && remove.Employee is not null)
                return Results.Conflict(new { message = $"Las dos personas tienen un legajo vigente (N° {keep.Employee.FileNumber} y N° {remove.Employee.FileNumber}). Dá de baja el que sobra antes de unirlas." });

            // Los datos personales salen del legajo: si solo la que se va tiene legajo, sus datos pasan a la que queda.
            var keepHasFile = keep.Employee is not null || keep.PastEmployments.Count > 0;
            var removeHasFile = remove.Employee is not null || remove.PastEmployments.Count > 0;
            var source = !keepHasFile && removeHasFile ? pair.Single(p => p.Id == remove.Id) : pair.Single(p => p.Id == keep.Id);
            var userId = Guid.TryParse(http.User.FindFirst("sub")?.Value ?? http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var u) ? u : (Guid?)null;
            var now = clock.GetUtcNow().UtcDateTime;

            await using var tx = await people.Database.BeginTransactionAsync(ct);
            await people.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hr."Employees" SET "PersonId" = {keep.Id} WHERE "PersonId" = {remove.Id} AND "TenantId" = {tenantId};
                """, ct);
            await people.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE public.tenant_users SET "PersonId" = {keep.Id} WHERE "PersonId" = {remove.Id} AND "TenantId" = {tenantId};
                """, ct);
            await people.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE public.people SET "FirstName" = {source.FirstName}, "LastName" = {source.LastName},
                       "DocumentNumber" = {source.DocumentNumber}, "Cuil" = {source.Cuil},
                       "Email" = CASE WHEN {source.Email} <> '' THEN {source.Email} ELSE "Email" END,
                       "Phone" = CASE WHEN {source.Phone} <> '' THEN {source.Phone} ELSE "Phone" END, "UpdatedAtUtc" = {now}
                 WHERE "Id" = {keep.Id};
                """, ct);
            await people.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM public.people WHERE "Id" = {remove.Id} AND "TenantId" = {tenantId};
                """, ct);
            var name = source.DisplayName.Length <= 128 ? source.DisplayName : source.DisplayName[..128];
            if (keepHasFile || removeHasFile)
                await people.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public.tenant_users SET "FullName" = {name} WHERE "PersonId" = {keep.Id} AND {name} <> '';
                    """, ct);
            await people.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.people_merges ("Id", "TenantId", "KeptPersonId", "RemovedPersonId", "KeptName", "RemovedName", "UserId", "CreatedAtUtc")
                VALUES ({Guid.NewGuid()}, {tenantId}, {keep.Id}, {remove.Id}, {keep.DisplayName}, {remove.DisplayName}, {userId}, {now});
                """, ct);
            await tx.CommitAsync(ct);

            var merged = await people.People.AsNoTracking().FirstAsync(p => p.Id == keep.Id, ct);
            return Results.Ok((await PeopleEndpoints.ViewsAsync([merged], hr, crm, tenant, ct))[0]);
        }).RequireAuthorization("RequireAdmin");
    }
}
