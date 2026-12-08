using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Helpdesk.Api.Data;
using Helpdesk.Api.Domain;
using Helpdesk.Api.Endpoints;
using Helpdesk.Api.Messaging;
using Helpdesk.Api.Observability;
using Helpdesk.Api.OpenApi;
using Helpdesk.Api.Realtime;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Database: the connection string is read when the DbContext is created, so tests can override it.
builder.Services.AddDbContext<HelpdeskDb>((sp, options) => options.UseNpgsql(
    ConnectionString.From(sp.GetRequiredService<IConfiguration>()),
    npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", HelpdeskDb.Schema)));

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
// Error responses carry the request id, so a user can quote it and it can be found in the logs.
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
    ctx.ProblemDetails.Extensions["requestId"] = ctx.HttpContext.TraceIdentifier);

// Logs are JSON lines outside development (appsettings.json), each with the request id.
// Error tracking: with SENTRY_DSN set, unhandled errors are sent to Sentry, tagged with the request id.
// Without it, Sentry is not started at all.
var sentryDsn = builder.Configuration["SENTRY_DSN"];
if (!string.IsNullOrWhiteSpace(sentryDsn))
{
    builder.WebHost.UseSentry(o =>
    {
        o.Dsn = sentryDsn;
        o.Environment = builder.Environment.EnvironmentName;
        o.SendDefaultPii = false; // no IP addresses, user names, cookies or request bodies
        o.MaxRequestBodySize = Sentry.Extensibility.RequestSize.None;
        o.TracesSampleRate = 0;
    });
}

// API description at /openapi/v1.json, generated from the endpoints, and a docs page at /docs.
builder.Services.AddHelpdeskOpenApi();

// Auth: a session cookie (HttpOnly, SameSite=Strict). The Angular app is served from the same site.
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "helpdesk_session";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromDays(7);
        o.SlidingExpiration = true;
        // An API answers 401/403 instead of redirecting to a login page.
        o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
    });
// Cookie signing keys live in the database, so a restart does not log everyone out.
builder.Services.AddDataProtection().PersistKeysToDbContext<HelpdeskDb>().SetApplicationName("it-helpdesk");
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("Staff", p => p.RequireRole(nameof(Role.Agent), nameof(Role.Admin)));

// Live updates: browsers get a small "ticket changed" message over a WebSocket.
builder.Services.AddSignalR();
builder.Services.AddSingleton<TicketNotifier>();

// Ticket emails go through a queue and are sent by a background worker (see Messaging/).
builder.Services.AddMessaging(builder.Configuration);

// Slow down password guessing: limited auth requests per IP per minute.
var authPerMinute = builder.Configuration.GetValue("RateLimit:AuthPerMinute", 20);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("auth", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = authPerMinute, Window = TimeSpan.FromMinutes(1) }));
});

// Behind a proxy (Railway), trust X-Forwarded-* so the app knows the request was HTTPS.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();
// Outside the exception handler, so the log line sees the final status code (500 after an error).
app.UseRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();

// Apply database migrations and demo data on start.
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<HelpdeskDb>();
    await db.Database.MigrateAsync();
    await Seed.RunAsync(db, withSampleTickets: app.Configuration.GetValue("SeedSampleTickets", true));
}

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }))
    .WithTags("Health")
    .WithSummary("Health check for the host");
app.MapAuth();
app.MapTickets();
app.MapStats();
app.MapReports();
app.MapHub<TicketHub>(TicketHub.Path);

app.MapOpenApi();
app.MapScalarApiReference("/docs", o =>
{
    o.WithTitle("IT Helpdesk API").HideDeveloperTools().DisableAgent().DisableMcp();
    o.Telemetry = false;
});

// Unknown API routes are a 404; every other path loads the Angular app (client-side routing).
app.MapFallback("/api/{**rest}", () => Results.NotFound()).ExcludeFromDescription();
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
