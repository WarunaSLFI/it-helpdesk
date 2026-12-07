using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Helpdesk.Api.OpenApi;

/// <summary>
/// The OpenAPI document at /openapi/v1.json. It is generated from the minimal API endpoints;
/// this adds the overview text, the session cookie, and who may call each endpoint.
/// </summary>
public static class OpenApiSetup
{
    public const string CookieScheme = "sessionCookie";

    private const string Overview = """
        REST API of the IT Helpdesk demo. Users open tickets, support agents work on them,
        admins see reports.

        **Signing in:** call `POST /api/auth/demo` with `{ "role": "Agent" }` (or `User`, `Admin`).
        The response sets the `helpdesk_session` cookie (HttpOnly), and the browser sends it with
        the next requests from this page. Each endpoint says who may call it.

        Errors use [problem details](https://www.rfc-editor.org/rfc/rfc9457) (`application/problem+json`).
        Validation errors list the message for each field under `errors`.
        """;

    public static IServiceCollection AddHelpdeskOpenApi(this IServiceCollection services) =>
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info.Title = "IT Helpdesk API";
                document.Info.Version = "v1";
                document.Info.Description = Overview;

                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                document.Components.SecuritySchemes[CookieScheme] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.ApiKey,
                    In = ParameterLocation.Cookie,
                    Name = "helpdesk_session",
                    Description = "Session cookie set by the sign-in endpoints.",
                };
                return Task.CompletedTask;
            });

            options.AddOperationTransformer((operation, context, _) =>
            {
                var access = Access(context.Description.ActionDescriptor.EndpointMetadata);
                var who = $"**Who can call it:** {access ?? Anyone}";
                operation.Description = string.IsNullOrEmpty(operation.Description) ? who : $"{who}\n\n{operation.Description}";
                if (access is null) return Task.CompletedTask;

                operation.Security =
                [
                    new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(CookieScheme, context.Document)] = [] },
                ];
                operation.Responses ??= new OpenApiResponses();
                operation.Responses.TryAdd("401", new OpenApiResponse { Description = "Not signed in" });
                if (access != SignedIn)
                    operation.Responses.TryAdd("403", new OpenApiResponse { Description = "Signed in, but the role is not allowed" });
                return Task.CompletedTask;
            });
        });

    private const string SignedIn = "any signed-in user";
    private const string Anyone = "anyone, no sign-in needed";

    /// <summary>Who may call an endpoint, from its authorization metadata. Null when anyone can.</summary>
    public static string? Access(IEnumerable<object> metadata)
    {
        var list = metadata.ToList();
        if (list.OfType<IAllowAnonymous>().Any()) return null;

        var rules = list.OfType<IAuthorizeData>().ToList();
        if (rules.Count == 0) return null;
        if (rules.Any(r => r.Policy == "Staff")) return "support staff (Agent or Admin)";

        var roles = rules.Select(r => r.Roles).FirstOrDefault(r => !string.IsNullOrEmpty(r));
        return roles is null ? SignedIn : $"roles {roles}";
    }
}
