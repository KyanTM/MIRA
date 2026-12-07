using System.Net.Http.Headers;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using Mira.Infrastructure.DbContexts;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Mira.Infrastructure.Identity;
using Mira.Infrastructure.Repositories;
using Mira.Infrastructure.Storage;
using Mira.API.MappingProfiles;
using Mira.API.Services.Documents;
using Mira.API.Services.Security;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

var onRender = builder.Configuration.GetValue<bool>("RENDER");
var frontendOrigin = builder.Configuration["FrontendOrigin"] ?? builder.Configuration["RENDER_EXTERNAL_URL"]
    ?? throw new InvalidOperationException("FrontendOrigin was not configured");

var maxFileSizeBytes = builder.Configuration.GetValue<long?>(
        $"{DocumentUploadOptions.SectionName}:MaxFileSizeBytes")
    ?? 20 * 1024 * 1024;

if (maxFileSizeBytes <= 0)
{
    throw new InvalidOperationException(
        "DocumentUploads:MaxFileSizeBytes must be greater than zero.");
}

var configuredStorageRoot = builder.Configuration["FileStorage:RootPath"]
    ?? "App_Data/uploads";
var storageRoot = Path.IsPathRooted(configuredStorageRoot)
    ? configuredStorageRoot
    : Path.Combine(builder.Environment.ContentRootPath, configuredStorageRoot);

builder.Services.AddDbContext<MiraContext>((services, options) =>
{
    var connectionString = services.GetRequiredService<IConfiguration>()
        .GetConnectionString("MiraDatabase")
        ?? throw new InvalidOperationException("Connection string 'MiraDatabase' was not found.");

    options.UseNpgsql(connectionString);
});

builder.Services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
    {
        options.User.RequireUniqueEmail = true;

        options.Password.RequiredLength = 8;
        options.Password.RequireUppercase = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireDigit = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredUniqueChars = 1;

        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);

        // Zet dit pas op true zodra e-mailbevestiging werkelijk werkt.
        options.SignIn.RequireConfirmedEmail = false;
    })
    .AddEntityFrameworkStores<MiraContext>().AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "Mira.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;

    options.Cookie.SameSite = builder.Environment.IsDevelopment()
        ? SameSiteMode.None
        : SameSiteMode.Lax;

    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;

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
});

builder.Services
    .AddAuthorizationBuilder()
    .SetFallbackPolicy(
        new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.AddCors(options =>
{
    options.AddPolicy("Angular", policy =>
    {
        policy
        .WithOrigins(frontendOrigin)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials();

    });
});

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-XSRF-TOKEN";
    options.Cookie.Name = "Mira.Xsrf";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;

    options.Cookie.SameSite = builder.Environment.IsDevelopment() ? SameSiteMode.None : SameSiteMode.Lax;
});


builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});

builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        context.ProblemDetails.Extensions["traceId"] =
            context.HttpContext.TraceIdentifier;
    };
});

builder.Services.Configure<DocumentUploadOptions>(options =>
{
    options.MaxFileSizeBytes = maxFileSizeBytes;
});

builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = maxFileSizeBytes + 1024 * 1024;
});

builder.Services.Configure<LocalFileStorageOptions>(options =>
{
    options.RootPath = storageRoot;
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IDocumentUploadValidator, DocumentUploadValidator>();
if (onRender)
{
    var storageUrl = builder.Configuration["Supabase:Url"];
    if (!Uri.TryCreate(storageUrl, UriKind.Absolute, out var supabase) ||
        supabase.Scheme != Uri.UriSchemeHttps || !supabase.Host.EndsWith(".supabase.co", StringComparison.Ordinal))
    {
        throw new InvalidOperationException("Supabase:Url must be the HTTPS URL of the Supabase project.");
    }

    var serviceKey = builder.Configuration["Supabase:ServiceKey"]
        ?? throw new InvalidOperationException("Supabase:ServiceKey was not configured.");
    var bucket = builder.Configuration["Supabase:Bucket"] ?? "mira-documents";

    builder.Services.AddHttpClient("SupabaseStorage", client =>
    {
        client.BaseAddress = new Uri(supabase, "/storage/v1/");
        client.DefaultRequestHeaders.Add("apikey", serviceKey);
        if (!serviceKey.StartsWith("sb_secret_", StringComparison.Ordinal))
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", serviceKey);
        }
    }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

    builder.Services.AddScoped<IPrivateFileStorage>(services => new SupabasePrivateFileStorage(
        services.GetRequiredService<IHttpClientFactory>().CreateClient("SupabaseStorage"),
        bucket,
        new LocalPrivateFileStorage(
            Options.Create(new LocalFileStorageOptions
            {
                RootPath = Path.Combine(Path.GetTempPath(), "mira-upload-staging")
            }),
            services.GetRequiredService<TimeProvider>())));

    builder.Services.AddDataProtection()
        .SetApplicationName("MIRA")
        .PersistKeysToDbContext<MiraContext>();

    var encryptor = new KeyRingXmlEncryptor(builder.Configuration);
    builder.Services.Configure<KeyManagementOptions>(options => options.XmlEncryptor = encryptor);
}
else
{
    builder.Services.AddSingleton<IPrivateFileStorage, LocalPrivateFileStorage>();
}

builder.Services.AddScoped<IAssetRepository, AssetRepository>();

builder.Services.AddScoped<ISubscriptionRepository, SubscriptionRepository>();

builder.Services.AddScoped<IContractRepository, ContractRepository>();

builder.Services.AddScoped<IWarrantyRepository, WarrantyRepository>();

builder.Services.AddScoped<IDocumentRepository, DocumentRepository>();

builder.Services.AddScoped<IDashboardRepository, DashboardRepository>();

builder.Services.AddAutoMapper(configuration =>
{
    var licenseKey = builder.Configuration["AutoMapperKey"];

    if (!string.IsNullOrWhiteSpace(licenseKey))
    {
        configuration.LicenseKey = licenseKey;
    }
}, typeof(AssetProfile).Assembly);

builder.Services.AddSwaggerGen(options =>
{
    const string antiforgeryScheme = "XSRF";

    options.AddSecurityDefinition(antiforgeryScheme, new OpenApiSecurityScheme
    {
        Name = "X-XSRF-TOKEN",
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Description = "Haal eerst een token op via GET /api/security/antiforgery en plak het hier."
    });

    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference(antiforgeryScheme, document)] = []
    });
});

var app = builder.Build();

if (onRender || builder.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<MiraContext>().Database.MigrateAsync();
}

if (onRender)
{
    // Public traffic can only reach this service after Render's HTTPS redirect and TLS termination.
    app.Use((context, next) =>
    {
        context.Request.Scheme = Uri.UriSchemeHttps;
        return next(context);
    });
}

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    app.UseHsts();
}

// Render terminates TLS and redirects HTTP at its edge.
if (!onRender)
{
    app.UseHttpsRedirection();
}

// Only files from the published wwwroot directory are publicly served.
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseCors("Angular");

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
// Liveness does not query the database or use its free compute allowance.
app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
// Keep unknown API routes separate from Angular's client-side routing.
app.MapFallback("/api/{**path}", () => Results.NotFound()).AllowAnonymous();
app.MapFallbackToFile("index.html").AllowAnonymous();

app.Run();

public partial class Program;
