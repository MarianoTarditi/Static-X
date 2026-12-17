using DAL;
using BLL;
using BLL.Interfaces;
using BLL.Mappings;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using DAL.Repositories.Implementation;
using Static_X.API.Integrations;
using Static_X.API.Integrations.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using System.Security.Claims;
using Microsoft.AspNetCore.DataProtection;
using Resend;
using System.Threading.RateLimiting;
using System.Globalization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.OpenApi;
using Static_X.API.Controllers;
using Static_X.API.Integrations.Ai;

var builder = WebApplication.CreateBuilder(args);
// Hosting request-start/finish diagnostics include full URLs, including the webhook subscription token.
// Filtering happens before request middleware; retain warnings/errors without logging raw query strings.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);

// Add services to the container.

var connectionString = builder.Configuration.GetConnectionString("Static-X");
if (connectionString is null)
    throw new InvalidOperationException("Connection string 'Static-X' was not found.");

builder.Services.AddDbContext<StaticXDbContext>(options => options.UseSqlServer(connectionString,
    sql => sql.MigrationsAssembly(typeof(StaticXDbContext).Assembly.GetName().Name)));
var activationKeyRing = builder.Configuration["Activation:KeyRingPath"];
if (!string.IsNullOrWhiteSpace(activationKeyRing))
{
    var contentRoot = Path.GetFullPath(builder.Environment.ContentRootPath)
        .TrimEnd(Path.DirectorySeparatorChar);
    var keyRoot = Path.GetFullPath(activationKeyRing).TrimEnd(Path.DirectorySeparatorChar);
    if (!Path.IsPathFullyQualified(activationKeyRing) || !Directory.Exists(activationKeyRing) ||
        keyRoot.Equals(contentRoot, StringComparison.OrdinalIgnoreCase) ||
        keyRoot.StartsWith(contentRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Activation key ring must be an existing external absolute directory.");
    builder.Services.AddDataProtection().SetApplicationName("Static-X.Activation")
        .PersistKeysToFileSystem(new DirectoryInfo(activationKeyRing));
}
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.AddIdentityCore<IdentityAccount>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedEmail = true;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Tokens.PasswordResetTokenProvider = PasswordResetTokenProvider.ProviderName;
        options.Tokens.ChangeEmailTokenProvider = "LoginEmailChange";
    })
    .AddEntityFrameworkStores<StaticXDbContext>()
    .AddSignInManager()
    .AddTokenProvider<PasswordResetTokenProvider>(PasswordResetTokenProvider.ProviderName)
    .AddTokenProvider<DataProtectorTokenProvider<IdentityAccount>>("LoginEmailChange");
builder.Services.Configure<PasswordResetTokenProviderOptions>(_ => { });
builder.Services.AddScoped<IUserClaimsPrincipalFactory<IdentityAccount>, GymClaimsPrincipalFactory>();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
    options.Events.OnValidatePrincipal = async context =>
    {
        // Check every request, even at the exact cookie issuance time; the periodic validator alone delays revocation.
        var signIn = context.HttpContext.RequestServices.GetRequiredService<SignInManager<IdentityAccount>>();
        if (await signIn.ValidateSecurityStampAsync(context.Principal) is null)
        {
            context.RejectPrincipal();
            await signIn.SignOutAsync();
            return;
        }
        // Person stamps are checked on every request. Periodic factory regeneration must not
        // discard the selected membership or reconstruct tenant authority from legacy fields.
        var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null || !AccountScope.TryGetGymId(context.Principal!, out var gymId))
        {
            context.RejectPrincipal();
            return;
        }
        var accounts = context.HttpContext.RequestServices.GetRequiredService<IAccountService>();
        if (context.Principal?.FindFirstValue("AspNet.Identity.SecurityStamp") is not { } stamp ||
            !Guid.TryParseExact(context.Principal.FindFirstValue("account_session_id"), "N", out var sessionId) ||
            !await accounts.IsSessionActiveAsync(userId, stamp, sessionId, context.HttpContext.RequestAborted))
        {
            context.RejectPrincipal();
            return;
        }
        var account = await accounts.FindByIdAsync(gymId, userId, context.HttpContext.RequestAborted);
        if (account is null || context.Principal?.FindFirstValue(ClaimTypes.Role) != account.Role?.ToString() ||
            context.Principal?.FindFirstValue("platform_admin") != (account.IsPlatformAdministrator ? "true" : "false") ||
            context.Principal?.FindFirstValue("membership_revision") != account.MembershipRevision?.ToString("N"))
            context.RejectPrincipal();
    };
});
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.HttpOnly = true;
});
builder.Services.AddAutoMapper(configuration =>
    configuration.LicenseKey = builder.Configuration["AutoMapper:LicenseKey"], typeof(StudentProfile));
builder.Services.AddScoped<IAccountRepository, AccountRepository>();
builder.Services.AddScoped<IAccountService, AccountService>();
builder.Services.AddScoped<IStudentRepository, StudentRepository>();
builder.Services.AddScoped<IStudentService, StudentService>();
builder.Services.AddSingleton(services => new StudentDniLookup(services.GetRequiredService<IConfiguration>()["StudentDni:LookupKey"]));
builder.Services.AddScoped<IDashboardRepository, DashboardRepository>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IRoutineRepository, RoutineRepository>();
builder.Services.AddScoped<IRoutineService, RoutineService>();
builder.Services.AddScoped<IRoutineAiSuggestionRepository, RoutineAiSuggestionRepository>();
builder.Services.AddScoped<IRoutineAiSuggestionService, RoutineAiSuggestionService>();
if (RoutineAiOptions.Load(builder.Configuration) is { } routineAiOptions)
{
    builder.Services.AddSingleton(routineAiOptions);
    builder.Services.AddSingleton<IRoutineAiProvider, GeminiRoutineAiProvider>();
    builder.Services.AddSingleton<IRoutineDraftGenerator>(services => services.GetRequiredService<IRoutineAiProvider>());
}
else builder.Services.AddSingleton<IRoutineDraftGenerator, TemplateRoutineDraftGenerator>();
builder.Services.AddScoped<IVideoLibraryRepository, VideoLibraryRepository>();
builder.Services.AddScoped<IVideoLibraryService, VideoLibraryService>();
builder.Services.Configure<VideoStorageOptions>(builder.Configuration.GetSection("VideoStorage"));
builder.Services.AddScoped<IVideoObjectStore, S3VideoObjectStore>();
builder.Services.AddHostedService<Static_X.API.Integrations.VideoLibrary.VideoCleanupWorker>();
builder.Services.AddScoped<IPaymentRepository, PaymentRepository>();
builder.Services.AddScoped<INotificationRepository, NotificationRepository>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<IReceptionRepository, ReceptionRepository>();
builder.Services.AddScoped<IReceptionService, ReceptionService>();
builder.Services.AddScoped<IClassScheduleRepository, ClassScheduleRepository>();
builder.Services.AddScoped<IClassScheduleService, ClassScheduleService>();
builder.Services.AddScoped<IWaitlistWhatsAppRepository, WaitlistWhatsAppRepository>();
builder.Services.AddScoped<IWaitlistWhatsAppService, WaitlistWhatsAppService>();
builder.Services.AddScoped<IWaitlistWhatsAppVerifier, WaitlistWhatsAppVerifier>();
builder.Services.AddSingleton<MetaWhatsAppWebhook>();
builder.Services.AddSingleton(new Entity.ClassWaitlistReconciliationSettings(
    builder.Configuration.GetSection("ClassWaitlist:GymIds").GetChildren().Select(section =>
        int.TryParse(section.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0
            ? id : throw new InvalidOperationException("ClassWaitlist:GymIds requires positive gym identifiers."))));
builder.Services.AddScoped<IClassWaitlistReconciler, ClassWaitlistReconciler>();
builder.Services.AddHostedService<ClassWaitlistWorker>();
builder.Services.AddHostedService<FeeReminderSimulationWorker>();
builder.Services.AddSingleton<IFeeReminderDeliverySimulator, LocalFeeReminderDeliverySimulator>();
// Real Meta reminder delivery is registered only when explicitly enabled and fully valid; otherwise the local simulator remains.
if (FeeReminderDeliveryOptions.Load(builder.Configuration) is { } feeReminderDelivery)
    builder.Services.AddSingleton<IFeeReminderDeliveryTransport>(services => new MetaWhatsAppFeeReminderTransport(feeReminderDelivery,
        services.GetRequiredService<ILogger<MetaWhatsAppFeeReminderTransport>>()));
builder.Services.AddSingleton<IReceptionPassProtector, ReceptionPassProtector>();
builder.Services.AddScoped<IGymRepository, GymRepository>();
builder.Services.AddScoped<IGymService, GymService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IActivationRepository, ActivationRepository>();
builder.Services.AddScoped<IActivationService, ActivationService>();
builder.Services.AddScoped<IActivationDeliveryRepository, ActivationDeliveryRepository>();
builder.Services.AddScoped<IActivationDispatcher, ActivationDispatcher>();
builder.Services.AddScoped<IPasswordRecoveryDispatcher, PasswordRecoveryDispatcher>();
builder.Services.AddTransient<IPasswordRecoveryEmailSender, ResendPasswordRecoveryEmailSender>();
builder.Services.AddTransient<ILoginEmailChangeSender, ResendLoginEmailChangeSender>();
builder.Services.AddHostedService<PasswordRecoveryOutboxWorker>();
builder.Services.AddHostedService<Static_X.API.Integrations.ActivationOutboxWorker>();
builder.Services.AddTransient<IActivationEmailSender, ResendActivationEmailSender>();
builder.Services.AddHttpClient<ResendClient>();
builder.Services.Configure<ResendClientOptions>(options =>
{
    options.ApiToken = builder.Configuration["Resend:ApiKey"] ?? string.Empty;
    options.ThrowExceptions = false;
});
builder.Services.AddTransient<IResend, ResendClient>();

builder.Services.AddControllersWithViews(options => options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()))
    .ConfigureApiBehaviorOptions(options =>
    {
        // Preserve MVC validation, field keys, status and envelopes; never display attempted values or raw errors.
        var defaultFactory = options.InvalidModelStateResponseFactory;
        options.InvalidModelStateResponseFactory = context =>
        {
            var result = defaultFactory(context);
            if (result is ObjectResult { Value: ValidationProblemDetails problem })
            {
                problem.Title = "La solicitud contiene datos no válidos.";
                foreach (var key in problem.Errors.Keys.ToArray())
                    problem.Errors[key] = problem.Errors[key].Select(_ => "El valor proporcionado no es válido.").ToArray();
            }
            return result;
        };
        foreach (var (status, title) in new Dictionary<int, string>
        {
            [400] = "La solicitud no es válida.", [401] = "Se requiere iniciar sesión.",
            [403] = "No tiene permiso para realizar esta operación.", [404] = "No se encontró el recurso.",
            [405] = "El método no está permitido.", [406] = "El formato solicitado no está disponible.",
            [409] = "La solicitud entra en conflicto con el estado actual.", [415] = "El formato del contenido no es compatible.",
            [422] = "No se pudo procesar la solicitud.", [500] = "Se produjo un error inesperado."
        })
            if (options.ClientErrorMapping.TryGetValue(status, out var error)) error.Title = title;
    });

builder.Services.AddOpenApi(options => options.AddOperationTransformer((operation, context, _) =>
{
    if (context.Description.ActionDescriptor is not ControllerActionDescriptor action ||
        action.ControllerTypeInfo.AsType() != typeof(GymLogoController))
        return Task.CompletedTask;

    // The actions use the raw stream, so MVC cannot infer the binary OpenAPI shapes.
    static OpenApiMediaType Binary() => new() { Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" } };
    if (action.ActionName == nameof(GymLogoController.Put))
        operation.RequestBody = new OpenApiRequestBody
        {
            Required = true,
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["application/octet-stream"] = Binary(),
                ["image/png"] = Binary(),
                ["image/jpeg"] = Binary(),
                ["image/webp"] = Binary()
            }
        };
    else if (action.ActionName == nameof(GymLogoController.Get) &&
        operation.Responses?["200"] is OpenApiResponse response)
        response.Content = new Dictionary<string, OpenApiMediaType>
        {
            ["image/png"] = Binary(),
            ["image/jpeg"] = Binary(),
            ["image/webp"] = Binary()
        };
    return Task.CompletedTask;
}));
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("routine-ai-draft", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unauthenticated", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10, Window = TimeSpan.FromHours(1), QueueLimit = 0, AutoReplenishment = true
        }));
    options.AddPolicy("login-email-change", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(15),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
    options.AddPolicy("password-recovery", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(15),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
    options.AddPolicy("trial-request", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5, Window = TimeSpan.FromMinutes(15), QueueLimit = 0, AutoReplenishment = true
        }));
    options.OnRejected = async (context, cancellationToken) =>
    {
        var seconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry) ? retry.TotalSeconds : 900;
        context.HttpContext.Response.StatusCode = 429;
        context.HttpContext.Response.Headers.RetryAfter = Math.Clamp(Math.Ceiling(seconds), 1, 900).ToString(CultureInfo.InvariantCulture);
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        var path = context.HttpContext.Request.Path;
        var title = path.Value?.Contains("/routine/ai-suggestions", StringComparison.OrdinalIgnoreCase) == true
            ? "Alcanzaste el límite de borradores por hora. Intentá de nuevo más tarde."
            : path.StartsWithSegments("/api/trial-requests") ? "Se recibieron demasiadas solicitudes de prueba."
            : path.StartsWithSegments("/api/account/login-email") ? "Se recibieron demasiadas solicitudes de cambio de correo."
            : "Se recibieron demasiadas solicitudes de recuperación.";
        await context.HttpContext.Response.WriteAsJsonAsync(new ProblemDetails { Status = 429, Title = title }, cancellationToken);
    };
});

var app = builder.Build();
// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    Static_X.API.ActivationPage.ActivationPageEndpoints.Map(app);
}

app.UseHttpsRedirection();

app.UseWhen(context => context.Request.Path.StartsWithSegments("/api/students") ||
    context.Request.Path.StartsWithSegments("/api/student/me/routine") ||
    context.Request.Path.StartsWithSegments("/api/student/me/reception") ||
    context.Request.Path.StartsWithSegments("/api/reception") ||
    context.Request.Path.StartsWithSegments("/api/classes"), branch =>
    branch.UseMiddleware<Static_X.API.Middleware.StudentApiErrorsMiddleware>());
app.UseWhen(context => context.Request.Path.StartsWithSegments("/api/accounts/invitations"), branch =>
    branch.UseMiddleware<Static_X.API.Middleware.InvitationApiErrorsMiddleware>());

// Prevent caching for marked administrative actions, including authorization short circuits.
app.Use(async (context, next) =>
{
    if (context.GetEndpoint()?.Metadata.GetMetadata<Static_X.API.Filters.AdministrativeQueryResponseAttribute>() is not null)
        context.Response.Headers.CacheControl = "no-store";
    if (context.GetEndpoint()?.Metadata.GetMetadata<GymLogoResponseHeadersAttribute>() is not null)
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    await next(context);
});

app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<Static_X.API.Middleware.PaymentAccessMiddleware>();
app.UseRateLimiter();

app.MapControllers();

app.Run();

public partial class Program { }
