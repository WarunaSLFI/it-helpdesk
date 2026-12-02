using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Helpdesk.Tests;

public class AuthApiTests(HelpdeskFactory app) : IClassFixture<HelpdeskFactory>
{
    private static readonly JsonSerializerOptions Json = HelpdeskFactory.Json;

    [Fact]
    public async Task Register_signs_the_user_in()
    {
        var browser = await app.RegisterNewUser("Maria Tester");

        var me = await browser.GetFromJsonAsync<JsonElement>("/api/auth/me", Json);
        Assert.Equal("Maria Tester", me.GetProperty("name").GetString());
        Assert.Equal("User", me.GetProperty("role").GetString());
    }

    [Fact]
    public async Task Register_rejects_bad_input()
    {
        var res = await app.NewBrowser().PostAsJsonAsync("/api/auth/register",
            new { name = "A", email = "not-an-email", password = "short" }, Json);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var errors = (await res.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("errors");
        Assert.True(errors.TryGetProperty("name", out _));
        Assert.True(errors.TryGetProperty("email", out _));
        Assert.True(errors.TryGetProperty("password", out _));
    }

    [Fact]
    public async Task Login_with_wrong_password_is_401()
    {
        var res = await app.NewBrowser().PostAsJsonAsync("/api/auth/login",
            new { email = "nobody@example.com", password = "whatever-123" }, Json);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Tickets_need_a_login()
    {
        var res = await app.NewBrowser().GetAsync("/api/tickets");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Logout_ends_the_session()
    {
        var browser = await app.RegisterNewUser();
        await browser.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Unknown_api_route_is_404()
    {
        var res = await app.NewBrowser().GetAsync("/api/does-not-exist");
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }
}

public class TicketApiTests(HelpdeskFactory app) : IClassFixture<HelpdeskFactory>
{
    private static readonly JsonSerializerOptions Json = HelpdeskFactory.Json;

    private static async Task<int> CreateTicket(HttpClient browser, string priority = "High")
    {
        var res = await browser.PostAsJsonAsync("/api/tickets", new
        {
            title = "Laptop will not turn on",
            description = "Pressed the power button, nothing happens. Charger light is on.",
            category = "Hardware",
            priority,
        }, Json);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetInt32();
    }

    private static Task<JsonElement> GetTicket(HttpClient browser, int id) =>
        browser.GetFromJsonAsync<JsonElement>($"/api/tickets/{id}", Json);

    [Fact]
    public async Task New_ticket_is_open_and_due_by_priority()
    {
        var user = await app.RegisterNewUser();
        var id = await CreateTicket(user, "High");

        var ticket = await GetTicket(user, id);
        Assert.Equal("Open", ticket.GetProperty("status").GetString());
        var created = ticket.GetProperty("createdAt").GetDateTime();
        var due = ticket.GetProperty("dueAt").GetDateTime();
        Assert.Equal(TimeSpan.FromHours(8), due - created);
    }

    [Fact]
    public async Task Ticket_needs_a_title_and_description()
    {
        var user = await app.RegisterNewUser();
        var res = await user.PostAsJsonAsync("/api/tickets",
            new { title = "", description = "", category = "Other", priority = "Low" }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Users_cannot_see_each_others_tickets()
    {
        var owner = await app.RegisterNewUser();
        var stranger = await app.RegisterNewUser();
        var id = await CreateTicket(owner);

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/tickets/{id}")).StatusCode);
        var list = await stranger.GetFromJsonAsync<JsonElement>("/api/tickets", Json);
        Assert.DoesNotContain(list.EnumerateArray(), t => t.GetProperty("id").GetInt32() == id);
    }

    [Fact]
    public async Task Agent_can_assign_and_resolve_and_it_is_logged()
    {
        var user = await app.RegisterNewUser();
        var id = await CreateTicket(user);
        var agent = await app.LoginAsDemo("Agent");
        var agentId = (await agent.GetFromJsonAsync<JsonElement>("/api/auth/me", Json)).GetProperty("id").GetInt32();

        var res = await agent.PatchAsJsonAsync($"/api/tickets/{id}", new { assigneeId = agentId, status = "Resolved" }, Json);
        res.EnsureSuccessStatusCode();

        var ticket = await GetTicket(user, id);
        Assert.Equal("Resolved", ticket.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, ticket.GetProperty("resolvedAt").ValueKind);
        var fields = ticket.GetProperty("events").EnumerateArray().Select(e => e.GetProperty("field").GetString()).ToList();
        Assert.Contains("Status", fields);
        Assert.Contains("Assignee", fields);
    }

    [Fact]
    public async Task Changing_priority_moves_the_due_time()
    {
        var user = await app.RegisterNewUser();
        var id = await CreateTicket(user, "Low");
        var agent = await app.LoginAsDemo("Agent");

        var updated = await (await agent.PatchAsJsonAsync($"/api/tickets/{id}", new { priority = "Urgent" }, Json))
            .Content.ReadFromJsonAsync<JsonElement>(Json);
        var due = updated.GetProperty("dueAt").GetDateTime() - updated.GetProperty("createdAt").GetDateTime();
        Assert.Equal(TimeSpan.FromHours(4), due);
    }

    [Fact]
    public async Task Users_cannot_change_priority_or_assignee()
    {
        var user = await app.RegisterNewUser();
        var id = await CreateTicket(user, "Low");

        var res = await user.PatchAsJsonAsync($"/api/tickets/{id}", new { priority = "Urgent" }, Json);
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task Users_can_close_their_own_ticket()
    {
        var user = await app.RegisterNewUser();
        var id = await CreateTicket(user);

        var res = await user.PatchAsJsonAsync($"/api/tickets/{id}", new { status = "Closed" }, Json);
        res.EnsureSuccessStatusCode();
        Assert.Equal("Closed", (await GetTicket(user, id)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Internal_notes_are_hidden_from_the_user()
    {
        var user = await app.RegisterNewUser();
        var id = await CreateTicket(user);
        var agent = await app.LoginAsDemo("Agent");

        await agent.PostAsJsonAsync($"/api/tickets/{id}/comments", new { body = "Public reply", isInternal = false }, Json);
        await agent.PostAsJsonAsync($"/api/tickets/{id}/comments", new { body = "Secret staff note", isInternal = true }, Json);

        var seenByUser = (await GetTicket(user, id)).GetProperty("comments").EnumerateArray()
            .Select(c => c.GetProperty("body").GetString()).ToList();
        var seenByAgent = (await GetTicket(agent, id)).GetProperty("comments").EnumerateArray()
            .Select(c => c.GetProperty("body").GetString()).ToList();

        Assert.Equal(["Public reply"], seenByUser);
        Assert.Contains("Secret staff note", seenByAgent);
    }

    [Fact]
    public async Task Users_cannot_write_internal_notes()
    {
        var user = await app.RegisterNewUser();
        var id = await CreateTicket(user);
        var res = await user.PostAsJsonAsync($"/api/tickets/{id}/comments", new { body = "hi", isInternal = true }, Json);
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task User_reply_moves_a_waiting_ticket_back_to_in_progress()
    {
        var user = await app.RegisterNewUser();
        var id = await CreateTicket(user);
        var agent = await app.LoginAsDemo("Agent");
        await agent.PatchAsJsonAsync($"/api/tickets/{id}", new { status = "Waiting" }, Json);

        await user.PostAsJsonAsync($"/api/tickets/{id}/comments", new { body = "Here is the info you asked for." }, Json);

        Assert.Equal("InProgress", (await GetTicket(agent, id)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Only_staff_can_list_agents()
    {
        var user = await app.RegisterNewUser();
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/agents")).StatusCode);

        var agent = await app.LoginAsDemo("Agent");
        var agents = await agent.GetFromJsonAsync<JsonElement>("/api/agents", Json);
        Assert.True(agents.GetArrayLength() >= 2);
    }

    [Fact]
    public async Task Stats_count_active_and_overdue_tickets()
    {
        var agent = await app.LoginAsDemo("Agent");
        var stats = await agent.GetFromJsonAsync<JsonElement>("/api/stats", Json);

        Assert.True(stats.GetProperty("active").GetInt32() >= 1);
        Assert.True(stats.GetProperty("overdue").GetInt32() >= 0);
        Assert.True(stats.GetProperty("byStatus").TryGetProperty("Open", out _));
    }

    [Fact]
    public async Task Search_finds_tickets_by_title()
    {
        var user = await app.RegisterNewUser();
        var id = await CreateTicket(user);

        var found = await user.GetFromJsonAsync<JsonElement>("/api/tickets?q=laptop", Json);
        Assert.Contains(found.EnumerateArray(), t => t.GetProperty("id").GetInt32() == id);
        var none = await user.GetFromJsonAsync<JsonElement>("/api/tickets?q=zebra%25", Json);
        Assert.Equal(0, none.GetArrayLength());
    }
}
