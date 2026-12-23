using LealControl.BuildingBlocks.Persistence;
using LealControl.Modules.Crm.Domain.Activities;
using LealControl.Modules.Crm.Domain.Customers;
using LealControl.Modules.Crm.Domain.Leads;
using LealControl.Modules.Crm.Domain.Opportunities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LealControl.Modules.Crm.Infrastructure.Persistence;

public sealed class CrmDbContext : DbContext, IUnitOfWork
{
    public const string Schema = "crm";
    private readonly ILogger<CrmDbContext> _logger;

    public CrmDbContext(DbContextOptions<CrmDbContext> options)
        : this(options, null)
    {
    }

    public CrmDbContext(DbContextOptions<CrmDbContext> options, ILogger<CrmDbContext>? logger)
        : base(options)
    {
        _logger = logger ?? NullLogger<CrmDbContext>.Instance;
    }

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<CustomerEquipment> CustomerEquipments => Set<CustomerEquipment>();

    public DbSet<Lead> Leads => Set<Lead>();

    public DbSet<Opportunity> Opportunities => Set<Opportunity>();

    public DbSet<Activity> Activities => Set<Activity>();

    public DbSet<LealControl.Modules.Crm.Domain.Settings.CompanySettings> CompanySettings => Set<LealControl.Modules.Crm.Domain.Settings.CompanySettings>();

    public DbSet<LealControl.Modules.Crm.Domain.Settings.TenantUser> TenantUsers => Set<LealControl.Modules.Crm.Domain.Settings.TenantUser>();
    public DbSet<LealControl.Modules.Crm.Domain.Settings.PermissionProfile> PermissionProfiles => Set<LealControl.Modules.Crm.Domain.Settings.PermissionProfile>();

    public DbSet<LealControl.Modules.Crm.Domain.Suppliers.Supplier> Suppliers => Set<LealControl.Modules.Crm.Domain.Suppliers.Supplier>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddSearchTextFunctions();
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CrmDbContext).Assembly);
    }

    public Task EnsureCrmTablesAsync(CancellationToken cancellationToken = default) =>
        SchemaInitializationGate.RunOnceAsync(this, "crm", EnsureCrmTablesCoreAsync);

    /// <summary>Fuerza el script aunque ya haya corrido en este proceso (reparación ante esquema faltante).</summary>
    public Task RepairCrmTablesAsync(CancellationToken cancellationToken = default) =>
        SchemaInitializationGate.RerunAsync(this, "crm", EnsureCrmTablesCoreAsync);

    private async Task EnsureCrmTablesCoreAsync(CancellationToken cancellationToken = default)
    {
        // Cada bloque es independiente: un fallo en equipos/fiscal no debe impedir
        // columnas de opportunities/activities (causaba 500 en timeline y oportunidades).
        await TryEnsureAsync("tenant_settings/users", @"
                CREATE TABLE IF NOT EXISTS public.tenant_settings (
                    ""TenantId"" uuid NOT NULL PRIMARY KEY,
                    ""LegalName"" character varying(256) NOT NULL,
                    ""TradeName"" character varying(256),
                    ""DocumentType"" character varying(20) NOT NULL DEFAULT 'Cuit',
                    ""DocumentNumber"" character varying(20) NOT NULL DEFAULT '',
                    ""TaxCondition"" character varying(64) NOT NULL DEFAULT 'ResponsableInscripto',
                    ""IibbRegime"" character varying(64) NOT NULL DEFAULT 'ConvenioMultilateral',
                    ""IibbNumber"" character varying(64),
                    ""ActivityStartDate"" character varying(32),
                    ""Email"" character varying(128),
                    ""Phone"" character varying(64),
                    ""WhatsApp"" character varying(64),
                    ""Website"" character varying(256),
                    ""FiscalStreet"" character varying(256),
                    ""FiscalCity"" character varying(128),
                    ""FiscalProvince"" character varying(64),
                    ""FiscalPostalCode"" character varying(20),
                    ""LogoUrl"" text,
                    ""ArcaCertificateCrt"" text,
                    ""ArcaCertificateKey"" text,
                    ""ArcaEnvironment"" character varying(32) NOT NULL DEFAULT 'Homologacion',
                    ""ArcaSignerCuit"" character varying(20),
                    ""BankName"" character varying(128),
                    ""BankCbu"" character varying(64),
                    ""BankAlias"" character varying(64),
                    ""DefaultQuoteValidDays"" integer NOT NULL DEFAULT 15,
                    ""DefaultDeliveryDays"" integer NOT NULL DEFAULT 7,
                    ""DefaultWarranty"" character varying(256),
                    ""DefaultPaymentTerms"" character varying(256),
                    ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT now(),
                    ""UpdatedAtUtc"" timestamp with time zone NOT NULL DEFAULT now()
                );

                CREATE TABLE IF NOT EXISTS public.tenant_users (
                    ""Id"" uuid NOT NULL PRIMARY KEY,
                    ""TenantId"" uuid NOT NULL,
                    ""FullName"" character varying(128) NOT NULL,
                    ""Email"" character varying(128) NOT NULL,
                    ""Role"" character varying(64) NOT NULL DEFAULT 'Comercial',
                    ""PasswordHash"" character varying(256),
                    ""IsActive"" boolean NOT NULL DEFAULT true,
                    ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT now(),
                    ""LastLoginUtc"" timestamp with time zone
                );

                ALTER TABLE public.tenant_settings ADD COLUMN IF NOT EXISTS ""ActivityStartDate"" character varying(32);
                ALTER TABLE public.tenant_settings ADD COLUMN IF NOT EXISTS ""ArcaPointOfSale"" integer;
                ALTER TABLE public.tenant_settings ADD COLUMN IF NOT EXISTS ""DocumentTemplatesJson"" text;
                ALTER TABLE public.tenant_settings ALTER COLUMN ""DocumentNumber"" SET DEFAULT '';
                -- Datos bancarios de ejemplo con los que arrancaban las empresas nuevas: no son de nadie.
                UPDATE public.tenant_settings SET ""BankName"" = NULL, ""BankCbu"" = NULL, ""BankAlias"" = NULL
                 WHERE ""BankCbu"" = '2850001240000012345678' AND ""BankAlias"" = 'LEAL.CONTROL.ERP';
                ALTER TABLE public.tenant_settings ADD COLUMN IF NOT EXISTS ""CreatedAtUtc"" timestamp with time zone DEFAULT now();
                ALTER TABLE public.tenant_settings ADD COLUMN IF NOT EXISTS ""UpdatedAtUtc"" timestamp with time zone DEFAULT now();
                ALTER TABLE public.tenant_users ADD COLUMN IF NOT EXISTS ""PasswordHash"" character varying(256);
                ALTER TABLE public.tenant_users ADD COLUMN IF NOT EXISTS ""LastLoginUtc"" timestamp with time zone;
                ALTER TABLE public.tenant_users ADD COLUMN IF NOT EXISTS ""IsActive"" boolean DEFAULT true;
                ALTER TABLE public.tenant_users ADD COLUMN IF NOT EXISTS ""AllowedModulesJson"" text DEFAULT '[""sales"", ""crm"", ""purchases"", ""inventory"", ""finance"", ""fleet"", ""hr"", ""grains""]';
                ALTER TABLE public.tenant_users ADD COLUMN IF NOT EXISTS ""IsTechnicalDirector"" boolean NOT NULL DEFAULT false;
                -- Persona a la que pertenece el acceso (public.people, la crea el Host): una persona, un usuario.
                ALTER TABLE public.tenant_users ADD COLUMN IF NOT EXISTS ""PersonId"" uuid;
                -- Se entra con el usuario; el correo es de contacto. Bloqueo por intentos fallidos.
                ALTER TABLE public.tenant_users ADD COLUMN IF NOT EXISTS ""Username"" character varying(40);
                ALTER TABLE public.tenant_users ADD COLUMN IF NOT EXISTS ""FailedLogins"" integer NOT NULL DEFAULT 0;
                ALTER TABLE public.tenant_users ADD COLUMN IF NOT EXISTS ""LockedUntilUtc"" timestamp with time zone;
                CREATE UNIQUE INDEX IF NOT EXISTS ""UX_tenant_users_Username"" ON public.tenant_users (""TenantId"", lower(""Username"")) WHERE ""Username"" IS NOT NULL;
                CREATE UNIQUE INDEX IF NOT EXISTS ""UX_tenant_users_PersonId"" ON public.tenant_users (""PersonId"") WHERE ""PersonId"" IS NOT NULL;
            ", cancellationToken);

        // Huecos de producción: opportunities/activities. No crear crm.customers a mano.
        await TryEnsureAsync("opportunities/activities base", @"
                CREATE SCHEMA IF NOT EXISTS crm;

                CREATE TABLE IF NOT EXISTS crm.opportunities (
                    ""Id"" uuid NOT NULL PRIMARY KEY,
                    ""TenantId"" uuid NOT NULL,
                    ""Title"" character varying(200) NOT NULL,
                    ""CustomerId"" uuid,
                    ""LeadId"" uuid,
                    ""Stage"" character varying(30) NOT NULL,
                    ""Amount"" numeric(18,2),
                    ""Currency"" character varying(3),
                    ""OwnerId"" uuid,
                    ""LostReason"" character varying(400),
                    ""CreatedAtUtc"" timestamp with time zone NOT NULL,
                    ""UpdatedAtUtc"" timestamp with time zone NOT NULL
                );

                CREATE TABLE IF NOT EXISTS crm.activities (
                    ""Id"" uuid NOT NULL PRIMARY KEY,
                    ""TenantId"" uuid NOT NULL,
                    ""Type"" character varying(30) NOT NULL,
                    ""Description"" character varying(4000) NOT NULL,
                    ""CustomerId"" uuid,
                    ""LeadId"" uuid,
                    ""OpportunityId"" uuid,
                    ""AuthorId"" uuid,
                    ""NextFollowUpOn"" timestamp with time zone,
                    ""OccurredAtUtc"" timestamp with time zone NOT NULL,
                    ""CreatedAtUtc"" timestamp with time zone NOT NULL
                );
            ", cancellationToken);

        await TryEnsureAsync("customer child tables", @"
                CREATE SCHEMA IF NOT EXISTS crm;

                CREATE TABLE IF NOT EXISTS crm.customer_locations (
                    ""Id"" uuid NOT NULL PRIMARY KEY,
                    ""Name"" character varying(160) NOT NULL,
                    street character varying(200) NOT NULL,
                    city character varying(120) NOT NULL,
                    province character varying(40) NOT NULL,
                    postal_code character varying(12) NOT NULL,
                    phone character varying(20),
                    ""Notes"" character varying(2000),
                    customer_id uuid
                );

                CREATE TABLE IF NOT EXISTS crm.customer_contacts (
                    ""Id"" uuid NOT NULL PRIMARY KEY,
                    ""Name"" character varying(160) NOT NULL,
                    ""Role"" character varying(30) NOT NULL,
                    ""LocationId"" uuid,
                    email character varying(200),
                    phone character varying(20),
                    whatsapp character varying(20),
                    ""IsPrimary"" boolean NOT NULL DEFAULT false,
                    ""Notes"" character varying(2000),
                    customer_id uuid
                );

                CREATE TABLE IF NOT EXISTS crm.customer_fiscal_rates (
                    id uuid NOT NULL PRIMARY KEY,
                    ""Jurisdiction"" character varying(40) NOT NULL,
                    ""PerceptionRate"" numeric(8,4) NOT NULL,
                    ""RetentionRate"" numeric(8,4) NOT NULL,
                    ""HasPerceptionExclusion"" boolean NOT NULL DEFAULT false,
                    ""PerceptionExclusionExpiresOn"" date,
                    ""HasRetentionExclusion"" boolean NOT NULL DEFAULT false,
                    ""RetentionExclusionExpiresOn"" date,
                    ""ExclusionCertificateNumber"" character varying(80),
                    customer_id uuid NOT NULL
                );

                CREATE TABLE IF NOT EXISTS crm.customer_equipments (
                    ""Id"" uuid NOT NULL PRIMARY KEY,
                    ""InternalCode"" character varying(80) NOT NULL,
                    ""EquipmentType"" character varying(120) NOT NULL,
                    ""Brand"" character varying(120),
                    ""Model"" character varying(120),
                    ""SerialNumber"" character varying(120),
                    ""MaxCapacity"" character varying(80),
                    ""DivisionScale"" character varying(80),
                    ""LocationId"" uuid,
                    ""Status"" character varying(40),
                    ""LastCalibrationDate"" timestamp with time zone,
                    ""CalibrationIntervalMonths"" integer,
                    ""NextCalibrationDueDate"" timestamp with time zone,
                    ""Notes"" character varying(2000),
                    ""CustomAttributes"" jsonb,
                    customer_id uuid NOT NULL
                );
            ", cancellationToken);

        // ProductionSchemaParity can stop at an already existing CRM column before
        // reaching suppliers. Keep supplier creation independent so a tenant remains
        // usable even when that migration needs reconciliation.
        await TryEnsureAsync("suppliers base", @"
                CREATE TABLE IF NOT EXISTS crm.suppliers (
                    ""Id"" uuid NOT NULL PRIMARY KEY,
                    ""TenantId"" uuid NOT NULL,
                    ""LegalName"" character varying(256) NOT NULL,
                    ""TradeName"" character varying(256),
                    ""DocumentType"" character varying(20) NOT NULL,
                    ""DocumentNumber"" character varying(20) NOT NULL,
                    ""TaxCondition"" character varying(64) NOT NULL,
                    ""Email"" character varying(128),
                    ""Phone"" character varying(64),
                    ""ContactName"" character varying(128),
                    ""FiscalStreet"" character varying(256),
                    ""FiscalCity"" character varying(128),
                    ""FiscalProvince"" character varying(64),
                    ""FiscalPostalCode"" character varying(20),
                    ""PaymentTermsDays"" integer,
                    ""Notes"" text,
                    ""CreatedAtUtc"" timestamp with time zone NOT NULL
                );
            ", cancellationToken);

        await TryEnsureAsync("customers BCRA columns", @"
                    ALTER TABLE crm.customers ADD COLUMN IF NOT EXISTS ""CreditRating"" character varying(10);
                    ALTER TABLE crm.customers ADD COLUMN IF NOT EXISTS ""BcraWorstSituation"" integer;
                    ALTER TABLE crm.customers ADD COLUMN IF NOT EXISTS ""BcraTotalDebt"" numeric(18,2);
                    ALTER TABLE crm.customers ADD COLUMN IF NOT EXISTS ""BcraRejectedChequesCount"" integer;
                    ALTER TABLE crm.customers ADD COLUMN IF NOT EXISTS ""BcraLastCheckedAtUtc"" timestamp with time zone;
                    ALTER TABLE crm.customers ADD COLUMN IF NOT EXISTS ""CreditRecommendation"" character varying(2000);
                    ALTER TABLE crm.customers ADD COLUMN IF NOT EXISTS deleted_at_utc timestamp with time zone;
                    ALTER TABLE crm.customers ADD COLUMN IF NOT EXISTS ""IsLargeCompany"" boolean NOT NULL DEFAULT false;
                    ALTER TABLE crm.customers ADD COLUMN IF NOT EXISTS ""FceThreshold"" numeric(18,2);
                    ALTER TABLE crm.customers ADD COLUMN IF NOT EXISTS ""FceCheckedAtUtc"" timestamp with time zone;
                    ALTER TABLE crm.customers ADD COLUMN IF NOT EXISTS added_automatically boolean NOT NULL DEFAULT false;
                    ALTER TABLE crm.customer_contacts ADD COLUMN IF NOT EXISTS position character varying(120);
                    ALTER TABLE crm.customer_contacts ADD COLUMN IF NOT EXISTS added_automatically boolean NOT NULL DEFAULT false;
                ", cancellationToken);

        // Crítico para GET timeline / opportunities: cada ALTER es independiente
        // (si uno falla, el resto igual se aplica — evita 500 por columna faltante).
        await TryEnsureAsync("opp.OwnerName",
            @"ALTER TABLE crm.opportunities ADD COLUMN IF NOT EXISTS ""OwnerName"" character varying(120);", cancellationToken);
        await TryEnsureAsync("opp.Priority",
            @"ALTER TABLE crm.opportunities ADD COLUMN IF NOT EXISTS ""Priority"" character varying(20) DEFAULT 'Normal';", cancellationToken);
        await TryEnsureAsync("opp.Probability",
            @"ALTER TABLE crm.opportunities ADD COLUMN IF NOT EXISTS ""Probability"" integer DEFAULT 10;", cancellationToken);
        // La provincia "Caba" pasó a llamarse "CapitalFederal" (como la pantalla y ARCA): se convierten los datos guardados.
        await TryEnsureAsync("province.capitalfederal",
            @"UPDATE crm.customers SET fiscal_province = 'CapitalFederal' WHERE fiscal_province = 'Caba';
              UPDATE crm.customer_locations SET province = 'CapitalFederal' WHERE province = 'Caba';", cancellationToken);
        // Un CUIT, un cliente: los CUIT viejos guardados con guiones o puntos pasan a solo dígitos (así los encuentra el
        // control de repetidos) y la base no deja dos clientes activos con el mismo CUIT. Si todavía hay repetidos, el
        // índice no se crea (queda en el log) hasta que se unan.
        await TryEnsureAsync("customers.cuit-digits",
            @"UPDATE crm.customers SET document_number = regexp_replace(document_number, '\D', '', 'g')
              WHERE document_type = 'Cuit' AND document_number ~ '\D' AND length(regexp_replace(document_number, '\D', '', 'g')) = 11;", cancellationToken);
        await TryEnsureAsync("customers.cuit-unique",
            @"CREATE UNIQUE INDEX IF NOT EXISTS ""UX_customers_TenantId_Cuit"" ON crm.customers (""TenantId"", document_number)
              WHERE document_type = 'Cuit' AND deleted_at_utc IS NULL;", cancellationToken);
        await TryEnsureAsync("opp.RottingDays",
            @"ALTER TABLE crm.opportunities ADD COLUMN IF NOT EXISTS ""RottingDays"" integer;", cancellationToken);
        await TryEnsureAsync("opp.ExpectedCloseDate",
            @"ALTER TABLE crm.opportunities ADD COLUMN IF NOT EXISTS ""ExpectedCloseDate"" timestamp with time zone;", cancellationToken);
        await TryEnsureAsync("opp.CustomFields",
            @"ALTER TABLE crm.opportunities ADD COLUMN IF NOT EXISTS ""CustomFields"" jsonb DEFAULT '{}'::jsonb;", cancellationToken);
        await TryEnsureAsync("opp.tags",
            @"ALTER TABLE crm.opportunities ADD COLUMN IF NOT EXISTS tags text[] DEFAULT '{}'::text[];", cancellationToken);

        await TryEnsureAsync("act.DueDate",
            @"ALTER TABLE crm.activities ADD COLUMN IF NOT EXISTS ""DueDate"" timestamp with time zone;", cancellationToken);
        await TryEnsureAsync("act.IsDone",
            @"ALTER TABLE crm.activities ADD COLUMN IF NOT EXISTS ""IsDone"" boolean DEFAULT false;", cancellationToken);
        await TryEnsureAsync("act.CompletedAtUtc",
            @"ALTER TABLE crm.activities ADD COLUMN IF NOT EXISTS ""CompletedAtUtc"" timestamp with time zone;", cancellationToken);

        await TryEnsureAsync("opp/act backfill", @"
                UPDATE crm.opportunities SET ""Priority"" = 'Normal' WHERE ""Priority"" IS NULL OR btrim(""Priority"") = '';
                UPDATE crm.opportunities SET ""Probability"" = 10 WHERE ""Probability"" IS NULL;
                UPDATE crm.opportunities SET ""CustomFields"" = '{}'::jsonb WHERE ""CustomFields"" IS NULL;
                UPDATE crm.opportunities SET tags = '{}'::text[] WHERE tags IS NULL;
                UPDATE crm.activities SET ""IsDone"" = false WHERE ""IsDone"" IS NULL;
            ", cancellationToken);

        await TryEnsureAsync("permission profiles", @"
                CREATE TABLE IF NOT EXISTS public.permission_profiles (
                    ""Id"" uuid NOT NULL PRIMARY KEY,
                    ""TenantId"" uuid NOT NULL,
                    ""SystemKey"" character varying(40),
                    ""Name"" character varying(80) NOT NULL,
                    ""Description"" character varying(300),
                    ""MatrixJson"" text NOT NULL,
                    ""SeeAmounts"" boolean NOT NULL DEFAULT false,
                    ""SeeCosts"" boolean NOT NULL DEFAULT false,
                    ""SeeSalaries"" boolean NOT NULL DEFAULT false,
                    ""LegacyRole"" character varying(64) NOT NULL DEFAULT 'Comercial',
                    ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT now(),
                    ""UpdatedAtUtc"" timestamp with time zone NOT NULL DEFAULT now()
                );
                CREATE UNIQUE INDEX IF NOT EXISTS ""UX_permission_profiles_name"" ON public.permission_profiles (""TenantId"", ""Name"");
                CREATE UNIQUE INDEX IF NOT EXISTS ""UX_permission_profiles_system"" ON public.permission_profiles (""TenantId"", ""SystemKey"") WHERE ""SystemKey"" IS NOT NULL;
                ALTER TABLE public.tenant_users ADD COLUMN IF NOT EXISTS ""ProfileId"" uuid;
                ALTER TABLE public.tenant_users ADD COLUMN IF NOT EXISTS ""PermissionOverridesJson"" text;
            ", cancellationToken);

        try
        {
            await PermissionProfilesBootstrap.MigrateAllTenantsAsync(this, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "EnsureCrmTablesAsync: migración de perfiles de permisos omitida.");
        }
    }

    private async Task TryEnsureAsync(string step, string sql, CancellationToken cancellationToken)
    {
        try
        {
            // ExecuteSqlRawAsync interpreta las llaves de JSON como marcadores de formato.
            await Database.ExecuteSqlRawAsync(sql.Replace("{", "{{").Replace("}", "}}"), cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "EnsureCrmTablesAsync: paso '{Step}' omitido.", step);
        }
    }
}
