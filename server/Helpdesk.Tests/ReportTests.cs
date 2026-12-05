using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Helpdesk.Tests;

public class ReportApiTests(HelpdeskFactory app) : IClassFixture<HelpdeskFactory>
{
    private static readonly JsonSerializerOptions Json = HelpdeskFactory.Json;

    [Fact]
    public async Task Reports_are_for_staff_only()
    {
        var user = await app.LoginAsDemo("User");
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/reports")).StatusCode);
    }

    [Fact]
    public async Task Only_known_periods_are_allowed()
    {
        var agent = await app.LoginAsDemo("Agent");
        Assert.Equal(HttpStatusCode.BadRequest, (await agent.GetAsync("/api/reports?days=365")).StatusCode);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(14)]
    [InlineData(30)]
    public async Task Report_has_one_row_per_day_ending_today(int days)
    {
        var agent = await app.LoginAsDemo("Agent");
        var report = await agent.GetFromJsonAsync<JsonElement>($"/api/reports?days={days}", Json);

        var daily = report.GetProperty("daily").EnumerateArray().ToList();
        Assert.Equal(days, daily.Count);
        Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd"), daily[^1].GetProperty("date").GetString());
    }

    [Fact]
    public async Task New_and_resolved_tickets_show_up_in_today_and_sla()
    {
        var agent = await app.LoginAsDemo("Agent");
        var before = await agent.GetFromJsonAsync<JsonElement>("/api/reports?days=7", Json);

        var user = await app.RegisterNewUser();
        var created = await user.PostAsJsonAsync("/api/tickets", new
        {
            title = "Mouse stopped working",
            description = "The wireless mouse does not move the cursor anymore.",
            category = "Hardware",
            priority = "Urgent",
        }, Json);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetInt32();
        (await agent.PatchAsJsonAsync($"/api/tickets/{id}", new { status = "Resolved" }, Json)).EnsureSuccessStatusCode();

        var after = await agent.GetFromJsonAsync<JsonElement>("/api/reports?days=7", Json);

        static JsonElement Today(JsonElement r) => r.GetProperty("daily").EnumerateArray().Last();
        Assert.Equal(Today(before).GetProperty("created").GetInt32() + 1, Today(after).GetProperty("created").GetInt32());
        Assert.Equal(Today(before).GetProperty("resolved").GetInt32() + 1, Today(after).GetProperty("resolved").GetInt32());

        static JsonElement Urgent(JsonElement r) =>
            r.GetProperty("slaByPriority").EnumerateArray().Single(x => x.GetProperty("priority").GetString() == "Urgent");
        // Fixed within minutes, so it counts as on time.
        Assert.Equal(Urgent(before).GetProperty("onTime").GetInt32() + 1, Urgent(after).GetProperty("onTime").GetInt32());
    }

    [Fact]
    public async Task Agent_load_includes_an_unassigned_row()
    {
        var agent = await app.LoginAsDemo("Agent");
        var report = await agent.GetFromJsonAsync<JsonElement>("/api/reports", Json);

        var load = report.GetProperty("agentLoad").EnumerateArray().ToList();
        Assert.Contains(load, x => x.GetProperty("agent").GetProperty("name").GetString() == "Unassigned");
        Assert.Contains(load, x => x.GetProperty("agent").GetProperty("name").GetString() == "Alex Korhonen");
    }
}
