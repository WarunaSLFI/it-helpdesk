using System.Net;
using System.Text.Json;

namespace Helpdesk.Tests;

public class OpenApiTests(HelpdeskFactory app) : IClassFixture<HelpdeskFactory>
{
    private async Task<JsonElement> Document()
    {
        var res = await app.CreateClient().GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
    }

    private static JsonElement Operation(JsonElement doc, string path, string method) =>
        doc.GetProperty("paths").GetProperty(path).GetProperty(method);

    [Fact]
    public async Task Document_lists_every_api_endpoint_and_nothing_else()
    {
        var doc = await Document();
        var paths = doc.GetProperty("paths").EnumerateObject().Select(p => p.Name).Order().ToList();

        Assert.Equal(
        [
            "/api/agents", "/api/auth/demo", "/api/auth/login", "/api/auth/logout", "/api/auth/me",
            "/api/auth/register", "/api/health", "/api/reports", "/api/stats", "/api/tickets",
            "/api/tickets/{id}", "/api/tickets/{id}/comments",
        ], paths);
    }

    [Fact]
    public async Task Every_operation_has_a_summary_and_says_who_can_call_it()
    {
        var doc = await Document();
        foreach (var path in doc.GetProperty("paths").EnumerateObject())
        foreach (var op in path.Value.EnumerateObject())
        {
            var name = $"{op.Name.ToUpperInvariant()} {path.Name}";
            Assert.False(string.IsNullOrWhiteSpace(op.Value.GetProperty("summary").GetString()), name);
            Assert.StartsWith("**Who can call it:**", op.Value.GetProperty("description").GetString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Staff_only_endpoints_are_marked_and_document_401_and_403()
    {
        var doc = await Document();
        var reports = Operation(doc, "/api/reports", "get");

        Assert.Contains("support staff (Agent or Admin)", reports.GetProperty("description").GetString());
        Assert.True(reports.TryGetProperty("security", out _));
        Assert.True(reports.GetProperty("responses").TryGetProperty("401", out _));
        Assert.True(reports.GetProperty("responses").TryGetProperty("403", out _));
    }

    [Fact]
    public async Task Sign_in_endpoints_need_no_session()
    {
        var doc = await Document();
        var demo = Operation(doc, "/api/auth/demo", "post");

        Assert.Contains("anyone, no sign-in needed", demo.GetProperty("description").GetString());
        Assert.False(demo.TryGetProperty("security", out _));
    }

    [Fact]
    public async Task Responses_have_typed_schemas_and_enums_are_strings()
    {
        var doc = await Document();
        var schema = Operation(doc, "/api/tickets/{id}", "get")
            .GetProperty("responses").GetProperty("200").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString();
        Assert.Equal("#/components/schemas/TicketDetailDto", schema);

        var priorities = doc.GetProperty("components").GetProperty("schemas").GetProperty("Priority")
            .GetProperty("enum").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Equal(["Low", "Medium", "High", "Urgent"], priorities);
    }

    [Fact]
    public async Task Docs_page_is_served()
    {
        var res = await app.CreateClient().GetAsync("/docs/");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("IT Helpdesk API", await res.Content.ReadAsStringAsync());
    }
}
