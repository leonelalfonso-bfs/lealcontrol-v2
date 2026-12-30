using System.IO;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using LealControl.BuildingBlocks.Time;
using LealControl.Modules.Crm.Infrastructure;
using LealControl.Modules.Crm.Infrastructure.Http;
using LealControl.Modules.Crm.Infrastructure.Persistence;
using LealControl.Modules.Sales.Infrastructure;
using LealControl.Modules.Sales.Infrastructure.Http;
using LealControl.Modules.Sales.Infrastructure.Persistence;
using LealControl.Modules.Communications.Infrastructure;
using LealControl.Modules.Communications.Infrastructure.Http;
using LealControl.Modules.Communications.Infrastructure.Persistence;
using LealControl.Modules.Finance.Infrastructure;
using LealControl.Modules.HumanResources.Infrastructure;
using LealControl.Modules.Fleet.Infrastructure;
using LealControl.Modules.Accounting.Infrastructure;
using LealControl.Modules.Metrology.Infrastructure;
using LealControl.Modules.Quality.Infrastructure;
using LealControl.BuildingBlocks.Tenancy;
using LealControl.Api.SuperAdmin;
using LealControl.Api.Automation;
using LealControl.Api.Public;
using LealControl.Api.Security;
using LealControl.Api.Logging;
using LealControl.Api.Health;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    if (builder.Environment.IsProduction())
    {
        var preferredLogDir = "/var/log/lealcontrol";
        var logDir = preferredLogDir;
        try
        {
            Directory.CreateDirectory(logDir);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            logDir = Path.Combine(Path.GetTempPath(), "lealcontrol-logs");
            Directory.CreateDirectory(logDir);
            builder.Configuration["Serilog:WriteTo:1:Args:path"] = Path.Combine(logDir, "api-.log");
            Log.Warning(
                ex,
                "No se pudo usar {PreferredLogDir}; logs de archivo en {FallbackLogDir}",
                preferredLogDir,
                logDir);
        }
    }

    builder.Services.AddHttpContextAccessor();

    builder.Host.UseSerilog((context, services, configuration) =>
        configuration
            .ReadFrom.Configuration(context.Configuration)
            .Enrich.FromLogContext()
            .Enrich.With(services.GetRequiredService<TenantIdEnricher>())
            .WriteTo.Console());

    builder.WebHost.ConfigureKestrel(options =>
    {
        options.Limits.MaxRequestBodySize = 52428800; // 50MB
    });

    var dbConnectionString = builder.Configuration.GetConnectionString("Database")
        ?? throw new InvalidOperationException(
            "ConnectionStrings:Database es obligatorio. En desarrollo usá appsettings.Development.json o user-secrets.");

    builder.Services.AddSingleton<TenantIdEnricher>();

    builder.Services.AddDbContext<MasterDbContext>(options =>
        options.UseNpgsql(dbConnectionString));
    builder.Services.AddScoped<ICommunicationsInboxSettings, CommunicationsInboxSettings>();
    builder.Services.AddSingleton<ITenantConnectionProvider, TenantConnectionProvider>();
    builder.Services.AddScoped<LealControl.Modules.Communications.Infrastructure.Services.ICommunicationsTenantCatalog, CommunicationsTenantCatalog>();
    builder.Services.AddScoped<ITenantProvisionerService, TenantProvisionerService>();
    builder.Services.AddSingleton<LealControl.Api.Security.PermissionResolver>();
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddScoped<LealControl.BuildingBlocks.Security.ISensitiveDataAccess, LealControl.Api.Security.HttpSensitiveDataAccess>();
    builder.Services.AddScoped<LealControl.Modules.Communications.Infrastructure.Services.IMailboxAccess, LealControl.Api.Security.HttpMailboxAccess>();
    builder.Services.AddSingleton<LealControl.BuildingBlocks.Security.IPermissionChangeNotifier>(sp =>
        sp.GetRequiredService<LealControl.Api.Security.PermissionResolver>());
    LealControl.Api.Notices.NoticeEndpoints.AddPersonalNotices(builder.Services);
    LealControl.Api.Ai.AiEndpoints.AddAi(builder.Services);

    builder.Services.AddSingleton<IClock, SystemClock>();
    builder.Services.AddHttpClient<BcraApiClient>();
    builder.Services.AddSingleton<LealControl.BuildingBlocks.Notices.INoticeProvider, LealControl.Api.Automation.UnansweredQuoteNotices>();
    builder.Services.AddHostedService<LealControl.Api.Automation.QuoteFollowUpBackgroundService>();
    builder.Services.AddCrmModule(builder.Configuration);
    builder.Services.AddSalesModule(builder.Configuration);
    builder.Services.AddScoped<LealControl.Modules.Crm.Contracts.Opportunities.IOpportunityLossGuard, LealControl.Api.Automation.SalesOpportunityLossGuard>();
    builder.Services.AddCommunicationsModule(builder.Configuration);
    builder.Services.AddFinanceModule(builder.Configuration);
    builder.Services.AddHumanResourcesModule(builder.Configuration);
    // Persona: la ficha central de usuarios y empleados (la une el Host).
    LealControl.BuildingBlocks.Persistence.TenantDbContextServiceCollectionExtensions.AddTenantDbContext<LealControl.Api.People.PeopleDbContext>(builder.Services);
    builder.Services.AddScoped<LealControl.BuildingBlocks.People.IPeople, LealControl.Api.People.PeopleService>();
    builder.Services.AddScoped<LealControl.BuildingBlocks.People.IUserRecords, LealControl.Api.People.UserRecords>();
    builder.Services.AddSingleton<LealControl.BuildingBlocks.Notices.INoticeProvider, LealControl.Api.People.TerminatedWithAccessNotices>();
    builder.Services.AddFleetModule(builder.Configuration);
    // NoOp por defecto; AddAccountingModule registra el gateway real que encola en pending_documents.
    builder.Services.AddNoOpAccountingPostingGateway();
    builder.Services.AddAccountingModule(builder.Configuration);
    builder.Services.AddMetrologyModule(builder.Configuration);
    builder.Services.AddQualityModule(builder.Configuration);
    builder.Services.ConfigureHttpJsonOptions(options =>
        options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

    var jwtSecret = builder.Configuration["Jwt:Secret"]
        ?? builder.Configuration["JWT_SECRET"]
        ?? Environment.GetEnvironmentVariable("JWT_SECRET");

    if (string.IsNullOrWhiteSpace(jwtSecret))
    {
        if (builder.Environment.IsProduction())
        {
            throw new InvalidOperationException(
                "JWT_SECRET (o Jwt:Secret) es obligatorio en Production. No hay clave de respaldo en el código.");
        }

        jwtSecret = "DevOnly_LealControl_Local_JWT_Key_Not_For_Production_Use_32b!";
        Log.Warning("Usando clave JWT local de desarrollo. Definí Jwt:Secret o JWT_SECRET para coincidir con los tests.");
    }

    var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "lealcontrol";
    var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "lealcontrol-web";
    var jwtLifetimeHours = 8;
    if (int.TryParse(builder.Configuration["Jwt:LifetimeHours"], out var parsedHours) && parsedHours > 0)
    {
        jwtLifetimeHours = parsedHours;
    }

    var requireHttpsMetadata = builder.Configuration.GetValue("Jwt:RequireHttpsMetadata", false);

    SimpleJwt.SecretKey = jwtSecret;
    SimpleJwt.Issuer = jwtIssuer;
    SimpleJwt.Audience = jwtAudience;
    SimpleJwt.LifetimeHours = jwtLifetimeHours;
    var jwtKeyBytes = Encoding.UTF8.GetBytes(jwtSecret);

    builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.RequireHttpsMetadata = requireHttpsMetadata;
        options.SaveToken = true;
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(jwtKeyBytes),
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(2),
            RoleClaimType = "role",
            NameClaimType = "sub"
        };
    });
    builder.Services.AddAuthorization(options =>
    {
        // Las políticas de antes se basaban en roles fijos; desde los perfiles (P2) piden nivel.
        // Si el control por ruta ya validó el pedido (PermissionMiddleware), la política lo acepta.
        static Func<AuthorizationHandlerContext, Task<bool>> Level(string module, LealControl.Modules.Crm.Domain.Settings.PermissionLevel level) =>
            async ctx =>
            {
                if (ctx.Resource is not HttpContext http) return false;
                if (http.Items[LealControl.Api.Security.PermissionMiddleware.CheckedKey] is true) return true;
                var resolver = http.RequestServices.GetRequiredService<LealControl.Api.Security.PermissionResolver>();
                var permissions = await resolver.ResolveAsync(http, http.RequestAborted);
                return permissions.Allows(module, level);
            };
        options.AddPolicy("RequireAdmin", policy => policy.RequireAssertion(async ctx =>
        {
            if (ctx.Resource is not HttpContext http) return ctx.User.IsInRole("SuperAdmin");
            var resolver = http.RequestServices.GetRequiredService<LealControl.Api.Security.PermissionResolver>();
            var permissions = await resolver.ResolveAsync(http, http.RequestAborted);
            return permissions.Allows(LealControl.Modules.Crm.Domain.Settings.PermissionCatalog.Administration,
                LealControl.Modules.Crm.Domain.Settings.PermissionLevel.Admin);
        }));
        options.AddPolicy("RequireFinance", policy => policy.RequireAssertion(Level("finance", LealControl.Modules.Crm.Domain.Settings.PermissionLevel.Edit)));
        options.AddPolicy("RequireAccounting", policy => policy.RequireAssertion(Level("accounting", LealControl.Modules.Crm.Domain.Settings.PermissionLevel.Edit)));
        options.AddPolicy("RequireSales", policy => policy.RequireAssertion(Level("sales", LealControl.Modules.Crm.Domain.Settings.PermissionLevel.Edit)));
        options.AddPolicy("RequirePurchases", policy => policy.RequireAssertion(Level("purchases", LealControl.Modules.Crm.Domain.Settings.PermissionLevel.Edit)));
        options.AddPolicy("RequireQuality", policy => policy.RequireAssertion(Level("quality", LealControl.Modules.Crm.Domain.Settings.PermissionLevel.Edit)));
        // Emisión fiscal (autorizar, recuperar, ver intentos, cotización ARCA): Ventas en nivel Aprobar.
        options.AddPolicy("RequireSalesApprove", policy => policy.RequireAssertion(async ctx =>
        {
            if (ctx.Resource is not HttpContext http) return false;
            var resolver = http.RequestServices.GetRequiredService<LealControl.Api.Security.PermissionResolver>();
            var permissions = await resolver.ResolveAsync(http, http.RequestAborted);
            return permissions.Allows("sales", LealControl.Modules.Crm.Domain.Settings.PermissionLevel.Approve);
        }));
        options.AddPolicy("RequireTechnicalDirector", policy =>
            policy.RequireAssertion(ctx =>
                ctx.User.IsInRole("Admin")
                || ctx.User.IsInRole("Administrador")
                || ctx.User.IsInRole("SuperAdmin")
                || ctx.User.IsInRole("DirectorTecnico")
                || string.Equals(ctx.User.FindFirst("technical_director")?.Value, "true", StringComparison.OrdinalIgnoreCase)));
        options.FallbackPolicy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .Build();
    });

    builder.Services.AddProblemDetails();

    // Persistencia de Llaves Criptográficas (Data Protection)
    var keysFolder = builder.Configuration["DataProtection:KeysFolder"]
        ?? Environment.GetEnvironmentVariable("DATAPROTECTION_KEYS_FOLDER")
        ?? (builder.Environment.IsDevelopment()
            ? Path.Combine(Path.GetTempPath(), "lealcontrol-dataprotection-keys")
            : "/root/.aspnet/DataProtection-Keys");

    try
    {
        if (!Directory.Exists(keysFolder)) Directory.CreateDirectory(keysFolder);
        builder.Services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(keysFolder))
            .SetApplicationName("LealControl");
        builder.Services.AddSingleton(new LealControl.Modules.Crm.Infrastructure.Arca.ArcaTicketFolder(Path.Combine(keysFolder, "arca-tickets")));
    }
    catch (Exception ex)
    {
        Log.Warning(ex, "No se pudo inicializar la persistencia de DataProtection en {Folder}. Se utilizará el proveedor en memoria.", keysFolder);
    }

    // La API corre detrás de dos nginx (host con TLS → contenedor web → api). Sin esto,
    // RemoteIpAddress es siempre la IP del contenedor web y todos los clientes comparten
    // un único cupo de rate limiting. Solo se confía en proxies de redes privadas/loopback,
    // así un X-Forwarded-For falsificado por el cliente no se acepta.
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = null;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        foreach (var network in TrustedProxyNetworks)
        {
            options.KnownIPNetworks.Add(network);
        }
    });

    // Rate Limiting: por usuario autenticado (cada empresa/usuario con su cupo) y por IP real
    // para pedidos anónimos; login con cupo propio por IP.
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
        {
            var userId = httpContext.User.Identity?.IsAuthenticated == true
                ? httpContext.User.FindFirst("sub")?.Value
                : null;
            var partition = userId is not null
                ? $"user:{userId}"
                : $"ip:{httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
            var permitLimit = userId is not null ? 600 : 200;

            return RateLimitPartition.GetFixedWindowLimiter(partition, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            });
        });
        options.AddPolicy("auth-policy", httpContext =>
        {
            var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            });
        });
    });

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "Leal Control ERP 2.0",
            Version = "v1",
            Description = "API modular. Módulos: CRM + Sales + Finance + RRHH + Flota."
        });

        options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Description = "JWT Authorization header using the Bearer scheme. Formato: Bearer {token}",
            Name = "Authorization",
            In = ParameterLocation.Header,
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT"
        });

        options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", document)] = []
        });
    });
    builder.Services.AddHealthChecks()
        .AddDbContextCheck<MasterDbContext>("master-db")
        .AddDbContextCheck<CrmDbContext>("crm-db")
        .AddDbContextCheck<SalesDbContext>("sales-db")
        .AddDbContextCheck<CommunicationsDbContext>("communications-db")
        .AddDbContextCheck<FinanceDbContext>("finance-db")
        .AddDbContextCheck<AccountingDbContext>("accounting-db")
        .AddDbContextCheck<HumanResourcesDbContext>("hr-db")
        .AddDbContextCheck<FleetDbContext>("fleet-db")
        .AddDbContextCheck<MetrologyDbContext>("metrology-db")
        .AddDbContextCheck<QualityDbContext>("quality-db");
    var configuredOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>()
        ?.Where(o => !string.IsNullOrWhiteSpace(o))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray() ?? Array.Empty<string>();

    if (configuredOrigins.Length == 0)
    {
        configuredOrigins =
        [
            "http://localhost:5173",
            "http://127.0.0.1:5173",
            "http://localhost:5273",
            "http://127.0.0.1:5273"
        ];
    }

    builder.Services.AddCors(options =>
    {
        options.AddPolicy("web", policy =>
            policy.WithOrigins(configuredOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod());
    });

    var app = builder.Build();

    app.UseForwardedHeaders();

    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler(exceptionHandlerApp =>
        {
            exceptionHandlerApp.Run(async context =>
            {
                var error = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
                if (error is not null)
                {
                    Log.Error(error, "Error no controlado en {Method} {Path}", context.Request.Method, context.Request.Path);
                }

                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                context.Response.ContentType = "application/problem+json";
                await context.Response.WriteAsJsonAsync(new Microsoft.AspNetCore.Mvc.ProblemDetails
                {
                    Status = StatusCodes.Status500InternalServerError,
                    Title = "Error interno del servidor",
                    Detail = DescribeUnhandled(error),
                    Type = "https://tools.ietf.org/html/rfc7231#section-6.6.1"
                });
            });
        });
        app.UseHttpsRedirection();
        app.UseHsts();
    }

    app.UseSerilogRequestLogging();
    app.UseCors("web");
    app.UseAuthentication();
    app.UseRateLimiter();
    app.UseMiddleware<CommunicationsInboxGateMiddleware>();
    app.UseMiddleware<LealControl.Api.Security.PermissionMiddleware>();
    app.UseMiddleware<LealControl.Api.History.DeletionReasonMiddleware>();
    app.UseMiddleware<LealControl.Modules.Quality.Infrastructure.PresentationModeMiddleware>();
    app.UseAuthorization();
    app.Use(async (context, next) =>
    {
        try
        {
            await next();
        }
        catch (TenantNotFoundException ex)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new { message = ex.Message });
        }
    });

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    app.MapGet("/", () => Results.Redirect("/swagger")).AllowAnonymous();
    app.MapHealthChecks("/health/live", new HealthCheckOptions
    {
        Predicate = _ => false,
        ResponseWriter = HealthCheckJsonWriter.WriteDetailedResponse
    }).AllowAnonymous();
    app.MapHealthChecks("/health", new HealthCheckOptions
    {
        ResponseWriter = HealthCheckJsonWriter.WriteDetailedResponse
    }).AllowAnonymous();
    app.MapCrmModule();
    app.MapSalesModule();
    app.MapCommunicationsModule();
    app.MapFinanceModule();
    app.MapHumanResourcesModule();
    app.MapFleetModule();
    LealControl.Api.Fleet.ServiceOrderClosingEndpoints.MapServiceOrderClosing(app);
    LealControl.Api.Security.PermissionEndpoints.MapPermissionEndpoints(app);
    LealControl.Api.Notices.NoticeEndpoints.MapPersonalNotices(app);
    app.MapAccountingModule();
    app.MapMetrologyModule();
    app.MapQualityModule();
    app.MapAutomationEndpoints();
    LealControl.Api.Ai.AiEndpoints.MapAiEndpoints(app);
    LealControl.Api.Ai.CrmReview.MapCrmReview(app);
    LealControl.Api.Automation.CustomerMerge.MapCustomerMerge(app);
    LealControl.Api.People.PeopleEndpoints.MapPeople(app);
    LealControl.Api.History.ChangeHistory.Map(app);
    LealControl.Api.Settings.DocumentNumbers.Map(app);
    LealControl.Api.People.PeopleOffboardingEndpoints.Map(app);
    LealControl.Api.Automation.DirectoryArcaRefresh.MapDirectoryArcaRefresh(app);
    LealControl.Api.Automation.CrmSalesSyncEndpoints.MapCrmSalesSyncEndpoints(app);
    app.MapPublicWebhookEndpoints();
    app.MapGet("/api/v1/public/features", async (ICommunicationsInboxSettings settings, CancellationToken ct) =>
        Results.Ok(new { communicationsInboxEnabled = await settings.IsEnabledAsync(ct) })).AllowAnonymous();
    LealControl.Api.Branding.TenantLogoEndpoint.MapTenantLogo(app);
    app.MapSuperAdminModule();
    app.MapTenantBackupSelfService();

    // En Development/tests el host no debe aceptar requests hasta tener esquema CRM/Sales.
    // El fire-and-forget dejaba POST /api/v1/crm/customers en 500 (Testcontainers).
    if (app.Environment.IsDevelopment())
    {
        try
        {
            await TenantDatabaseBootstrapper.InitializeAllAsync(app.Services, app.Configuration, app.Environment);
            Log.Information("Bootstrap de bases de tenant completado.");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Bootstrap de bases de tenant falló en Development; la API sigue en pie.");
        }
    }
    else
    {
        _ = TenantDatabaseBootstrapper.InitializeAllAsync(app.Services, app.Configuration, app.Environment)
            .ContinueWith(task =>
            {
                if (task.IsFaulted)
                {
                    Log.Fatal(task.Exception, "Bootstrap de bases de tenant falló; deteniendo la API.");
                    app.Lifetime.StopApplication();
                    return;
                }

                Log.Information("Bootstrap de bases de tenant completado.");
            }, TaskScheduler.Default);
    }

    await app.RunAsync();

    static string DescribeUnhandled(Exception? error)
    {
        if (error is null)
        {
            return "Error interno del servidor.";
        }

        var pg = error.GetBaseException() as Npgsql.PostgresException
            ?? error.InnerException as Npgsql.PostgresException;
        if (pg is null)
        {
            return error.GetBaseException().Message;
        }

        return pg.SqlState switch
        {
            "23505" => "Ya existe un registro con el mismo número. Volvé a guardar.",
            "22001" => "Hay un texto demasiado largo; revisá los datos.",
            _ => "No se pudo completar la operación por un error de base de datos."
        };
    }
}
catch (HostAbortedException)
{
    throw;
}
catch (Exception exception)
{
    Log.Fatal(exception, "La API no pudo iniciar.");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}

public partial class Program
{
    private static readonly System.Net.IPNetwork[] TrustedProxyNetworks =
    [
        System.Net.IPNetwork.Parse("127.0.0.0/8"),
        System.Net.IPNetwork.Parse("10.0.0.0/8"),
        System.Net.IPNetwork.Parse("172.16.0.0/12"),
        System.Net.IPNetwork.Parse("192.168.0.0/16"),
        System.Net.IPNetwork.Parse("::1/128"),
        System.Net.IPNetwork.Parse("fc00::/7")
    ];
}
