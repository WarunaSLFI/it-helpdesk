using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Helpdesk.Api.Data;
using Helpdesk.Api.Domain;
using Helpdesk.Api.Observability;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace Helpdesk.Tests;

public record LogEntry(string Category, LogLevel Level, string Message, IReadOnlyDictionary<string, object?> Fields, Exception? Exception)
{
    public string? Field(string name) => Fields.TryGetValue(name, out var value) ? value?.ToString() : null;

    /// <summary>Everything that would end up in the log output, as one string.</summary>
    public string AllText => string.Join(" ", [Message, Exception?.ToString(), .. Fields.Values.Select(v => v?.ToString())]);
}

/// <summary>Keeps every log line in memory, with the fields of its scopes, so tests can check what is logged.</summary>
public sealed class CapturingLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

    public ConcurrentQueue<LogEntry> Entries { get; } = new();

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;
    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);
    public void Dispose() { }

    private sealed class Logger(CapturingLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => provider._scopes.Push(state);
        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var fields = new Dictionary<string, object?>();
            provider._scopes.ForEachScope((scope, f) => Add(f, scope), fields);
            Add(fields, state);
            provider.Entries.Enqueue(new LogEntry(category, logLevel, formatter(state, exception), fields, exception));
        }

        private static void Add(Dictionary<string, object?> fields, object? values)
        {
            if (values is not IEnumerable<KeyValuePair<string, object?>> pairs) return;
            foreach (var (key, value) in pairs) fields[key] = value;
        }
    }
}

public class LoggingFactory : HelpdeskFactory
{
    public CapturingLoggerProvider Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
    }
}

public class LoggingTests(LoggingFactory app) : IClassFixture<LoggingFactory>
{
    private static string RequestId(HttpResponseMessage res) =>
        Assert.Single(res.Headers.GetValues(RequestLogging.Header));

    private LogEntry RequestLine(string requestId) =>
        Assert.Single(app.Logs.Entries, e => e.Category == RequestLogging.Category && e.Field("RequestId") == requestId);

    [Fact]
    public async Task Each_api_request_gets_a_request_id_and_one_structured_log_line()
    {
        var res = await app.CreateClient().GetAsync("/api/health");
        var line = RequestLine(RequestId(res));

        Assert.Equal(LogLevel.Information, line.Level);
        Assert.Equal("GET", line.Field("Method"));
        Assert.Equal("/api/health", line.Field("Path"));
        Assert.Equal("/api/health", line.Field("Route"));
        Assert.Equal("200", line.Field("StatusCode"));
        Assert.NotNull(line.Field("ElapsedMs"));
    }

    [Fact]
    public async Task Users_are_logged_by_id_and_search_text_is_not_logged()
    {
        var agent = await app.LoginAsDemo("Agent");
        var res = await agent.GetAsync("/api/tickets?q=printer-of-jane.doe@example.com");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var line = RequestLine(RequestId(res));
        Assert.Equal("/api/tickets", line.Field("Path"));
        Assert.Matches(@"^\d+$", line.Field("UserId"));

        Assert.DoesNotContain(app.Logs.Entries, e => e.AllText.Contains("jane.doe"));
        Assert.DoesNotContain(app.Logs.Entries, e => e.AllText.Contains(Seed.DemoEmail(Role.Agent)));
    }

    [Fact]
    public async Task A_failed_sign_in_is_logged_without_the_email_or_password()
    {
        var res = await app.CreateClient().PostAsJsonAsync("/api/auth/login",
            new { email = "someone.private@example.com", password = "hunter2-secret" }, HelpdeskFactory.Json);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);

        var requestId = RequestId(res);
        var problem = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(requestId, problem.GetProperty("requestId").GetString());

        Assert.Single(app.Logs.Entries, e =>
            e.Category == "Helpdesk.Auth" && e.Level == LogLevel.Warning && e.Field("RequestId") == requestId);
        Assert.DoesNotContain(app.Logs.Entries, e => e.AllText.Contains("someone.private") || e.AllText.Contains("hunter2"));
    }

    [Fact]
    public async Task An_unhandled_error_returns_500_with_the_request_id_and_is_logged_with_it()
    {
        var agent = await app.LoginAsDemo("Agent");
        // Break the database on purpose: the ticket list query will throw.
        await RenameTicketsTable("Tickets", "Tickets_hidden");
        try
        {
            var res = await agent.GetAsync("/api/tickets");
            Assert.Equal(HttpStatusCode.InternalServerError, res.StatusCode);

            var requestId = RequestId(res);
            var problem = await res.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(requestId, problem.GetProperty("requestId").GetString());

            Assert.Contains(app.Logs.Entries, e =>
                e.Level == LogLevel.Error && e.Exception is not null && e.Field("RequestId") == requestId);
            var line = RequestLine(requestId);
            Assert.Equal("500", line.Field("StatusCode"));
            Assert.Equal(LogLevel.Warning, line.Level);
        }
        finally
        {
            await RenameTicketsTable("Tickets_hidden", "Tickets");
        }
    }

    [Fact]
    public void Console_logs_are_json_lines_with_scopes_outside_development()
    {
        var console = app.Services.GetRequiredService<IOptionsMonitor<ConsoleLoggerOptions>>().CurrentValue;
        Assert.Equal(ConsoleFormatterNames.Json, console.FormatterName);

        var json = app.Services.GetRequiredService<IOptionsMonitor<JsonConsoleFormatterOptions>>().CurrentValue;
        Assert.True(json.IncludeScopes);
    }

    private async Task RenameTicketsTable(string from, string to)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HelpdeskDb>();
        await db.Database.ExecuteSqlRawAsync($"""ALTER TABLE {HelpdeskDb.Schema}."{from}" RENAME TO "{to}" """);
    }
}
