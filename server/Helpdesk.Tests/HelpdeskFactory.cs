using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Helpdesk.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.Tests;

/// <summary>
/// Runs the real API against a fresh, throw-away PostgreSQL database for each test class.
/// Set TEST_DATABASE_URL to point at another server (default: docker compose on port 5435).
/// </summary>
public class HelpdeskFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _connectionString;

    public HelpdeskFactory() : this(NewDatabaseConnectionString()) { }

    /// <summary>An app on a given database, e.g. a second app on the same database to simulate a restart.</summary>
    protected HelpdeskFactory(string connectionString) => _connectionString = connectionString;

    /// <summary>False keeps the database after the app stops, so another app can carry on with it.</summary>
    protected virtual bool DropDatabaseOnDispose => true;

    /// <summary>A connection string for a database that doesn't exist yet (the app creates it on start).</summary>
    public static string NewDatabaseConnectionString() =>
        (Environment.GetEnvironmentVariable("TEST_DATABASE_URL")
         ?? "Host=localhost;Port=5435;Username=postgres;Password=postgres")
        + $";Database=helpdesk_test_{Guid.NewGuid():N}";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("DATABASE_URL", _connectionString);
        builder.UseSetting("RateLimit:AuthPerMinute", "10000");
    }

    /// <summary>A client that keeps its own login cookie, like a separate browser.</summary>
    public HttpClient NewBrowser() => CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    public async Task<HttpClient> LoginAsDemo(string role)
    {
        var browser = NewBrowser();
        var res = await browser.PostAsJsonAsync("/api/auth/demo", new { role }, Json);
        res.EnsureSuccessStatusCode();
        return browser;
    }

    public async Task<HttpClient> RegisterNewUser(string name = "Test User")
    {
        var browser = NewBrowser();
        var res = await browser.PostAsJsonAsync("/api/auth/register",
            new { name, email = $"{Guid.NewGuid():N}@example.com", password = "correct-horse-1" }, Json);
        res.EnsureSuccessStatusCode();
        return browser;
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public new async Task DisposeAsync()
    {
        // Stop the app first, so its background services are no longer using the database.
        await base.DisposeAsync();
        if (DropDatabaseOnDispose) await DropDatabase(_connectionString);
    }

    public static async Task DropDatabase(string connectionString)
    {
        var options = new DbContextOptionsBuilder<HelpdeskDb>().UseNpgsql(connectionString).Options;
        await using var db = new HelpdeskDb(options);
        await db.Database.EnsureDeletedAsync();
    }
}
