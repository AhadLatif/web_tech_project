using Api.Common;
using Api.Data;
using Api.Data.Entities;
using Api.Features.Collaboration;
using Api.Features.Documents;
using Api.Features.Sharing;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Bind and validate all configuration sections eagerly at startup so a misconfigured
// deployment fails immediately instead of crashing later on live user traffic.
builder.Services
    .AddOptions<FrontendOptions>()
    .BindConfiguration(FrontendOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services
    .AddOptions<EmailOptions>()
    .BindConfiguration(EmailOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services
    .AddOptions<GoogleAuthOptions>()
    .BindConfiguration(GoogleAuthOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

// Reject both missing and blank connection strings (appsettings.json intentionally ships empty).
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedEmail = true;
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireNonAlphanumeric = false;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "webtech.auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;

    options.Events.OnRedirectToLogin = ctx =>
    {
        if (ctx.Request.Path.StartsWithSegments("/api") || ctx.Request.Path.StartsWithSegments("/hubs"))
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }

        ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };

    options.Events.OnRedirectToAccessDenied = ctx =>
    {
        if (ctx.Request.Path.StartsWithSegments("/api") || ctx.Request.Path.StartsWithSegments("/hubs"))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };
});

var googleOptions = builder.Configuration
    .GetSection(GoogleAuthOptions.SectionName)
    .Get<GoogleAuthOptions>();

if (!string.IsNullOrWhiteSpace(googleOptions?.ClientId) &&
    !string.IsNullOrWhiteSpace(googleOptions.ClientSecret))
{
    builder.Services.AddAuthentication().AddGoogle(options =>
    {
        options.ClientId = googleOptions.ClientId;
        options.ClientSecret = googleOptions.ClientSecret;
    });
}

builder.Services.AddSingleton<DocumentConnectionTracker>();
builder.Services.AddScoped<IDocumentAccessService, DocumentAccessService>();
builder.Services.AddScoped<ICollaborationRepository, CollaborationRepository>();
builder.Services.AddScoped<IDocumentAccessNotifier, DocumentAccessNotifier>();
builder.Services.AddScoped<IPermissionRepository, PermissionRepository>();
builder.Services.AddScoped<ISharingService, SharingService>();

builder.Services.AddScoped<IDocumentRepository, DocumentRepository>();
builder.Services.AddScoped<IDocumentService, DocumentService>();

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddControllers();
builder.Services.AddSignalR(options =>
{
    // Allow 2 MB frames so Base64-encoded 256 KB updates (~341 KB) and 1 MB snapshots (~1.33 MB)
    // reach DocumentHub cleanly, where strict per-method binary limits are enforced.
    options.MaximumReceiveMessageSize = 2 * 1024 * 1024;
});
builder.Services.AddOpenApi();

var frontendOrigin = builder.Configuration
    .GetSection(FrontendOptions.SectionName)
    .GetValue<string>(nameof(FrontendOptions.Origin)) ?? "http://localhost:5173";

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        policy.WithOrigins(frontendOrigin)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

var app = builder.Build();

app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
    app.UseDefaultFiles();
    app.UseStaticFiles();
}

app.UseRouting();
app.UseCors("Frontend");

// Browsers do not enforce CORS on raw WebSocket handshakes, so enforce Origin matching
// explicitly on /hubs WebSocket upgrades to block same-site cross-origin hijacking.
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/hubs") && context.WebSockets.IsWebSocketRequest)
    {
        var requestOrigin = context.Request.Headers.Origin.ToString();
        if (!IsAllowedWebSocketOrigin(requestOrigin, frontendOrigin))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
    }

    await next();
});

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));
app.MapControllers();
app.MapHub<DocumentHub>("/hubs/documents");

if (!app.Environment.IsDevelopment())
{
    app.MapFallbackToFile("index.html");
}

if (app.Environment.IsDevelopment() &&
    !string.Equals(builder.Configuration["SeedDevData"], "false", StringComparison.OrdinalIgnoreCase))
{
    await DevDataSeeder.SeedAsync(app.Services);
}

app.Run();

static bool IsAllowedWebSocketOrigin(string? requestOrigin, string allowedOrigin)
{
    if (string.IsNullOrWhiteSpace(requestOrigin))
    {
        return false;
    }

    if (Uri.TryCreate(requestOrigin, UriKind.Absolute, out var requestUri) &&
        Uri.TryCreate(allowedOrigin, UriKind.Absolute, out var allowedUri))
    {
        return string.Equals(requestUri.Scheme, allowedUri.Scheme, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(requestUri.Host, allowedUri.Host, StringComparison.OrdinalIgnoreCase) &&
               requestUri.Port == allowedUri.Port;
    }

    return string.Equals(
        requestOrigin.TrimEnd('/'),
        allowedOrigin.TrimEnd('/'),
        StringComparison.OrdinalIgnoreCase);
}

public partial class Program;

