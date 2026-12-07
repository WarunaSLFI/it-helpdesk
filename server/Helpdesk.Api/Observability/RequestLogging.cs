using System.Diagnostics;
using System.Security.Claims;

namespace Helpdesk.Api.Observability;

/// <summary>
/// Gives every response an X-Request-Id header and writes one structured log line per API request.
/// The same id is in every log line of the request (the RequestId scope), in error responses
/// (problem details "requestId") and on error reports, so a problem a user reports can be found in the logs.
/// </summary>
public static class RequestLogging
{
    public const string Header = "X-Request-Id";
    public const string Category = "Helpdesk.Requests";

    public static IApplicationBuilder UseRequestLogging(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        var requestId = context.TraceIdentifier;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[Header] = requestId;
            return Task.CompletedTask;
        });
        Sentry.SentrySdk.ConfigureScope(scope => scope.SetTag("request_id", requestId));

        if (!context.Request.Path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        var start = Stopwatch.GetTimestamp();
        try
        {
            await next(context);
        }
        finally
        {
            var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(Category);
            var status = context.Response.StatusCode;

            // Extra fields that are searchable in the JSON logs but kept out of the message.
            // The user is logged by id only.
            using var fields = logger.BeginScope(
                "Route {Route}, user {UserId}",
                (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText,
                context.User.FindFirstValue(ClaimTypes.NameIdentifier));

            // Only the path is logged, never the query string or body, which can hold search text or passwords.
            logger.Log(
                status >= 500 ? LogLevel.Warning : LogLevel.Information,
                "{Method} {Path} responded {StatusCode} in {ElapsedMs} ms",
                context.Request.Method,
                context.Request.Path.Value,
                status,
                Math.Round(Stopwatch.GetElapsedTime(start).TotalMilliseconds, 1));
        }
    });
}
