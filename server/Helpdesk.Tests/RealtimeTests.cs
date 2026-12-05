using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;

namespace Helpdesk.Tests;

/// <summary>Live updates: who gets told when a ticket changes.</summary>
public class RealtimeTests(HelpdeskFactory app) : IClassFixture<HelpdeskFactory>
{
    private static readonly JsonSerializerOptions Json = HelpdeskFactory.Json;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private record Changed(int Id);

    /// <summary>Signs in and returns an API client plus the session cookie for the hub.</summary>
    private async Task<(HttpClient Api, string Cookie)> SignIn(string? demoRole = null)
    {
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var res = demoRole is null
            ? await client.PostAsJsonAsync("/api/auth/register",
                new { name = "Live User", email = $"{Guid.NewGuid():N}@example.com", password = "correct-horse-1" }, Json)
            : await client.PostAsJsonAsync("/api/auth/demo", new { role = demoRole }, Json);
        res.EnsureSuccessStatusCode();

        var cookie = res.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("helpdesk_session=")).Split(';')[0];
        client.DefaultRequestHeaders.Add("Cookie", cookie);
        return (client, cookie);
    }

    private async Task<(HubConnection Hub, List<int> Seen)> Listen(string cookie)
    {
        var seen = new List<int>();
        var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(app.Server.BaseAddress, "/api/hubs/tickets"), o =>
            {
                o.HttpMessageHandlerFactory = _ => app.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.Headers["Cookie"] = cookie;
            })
            .Build();
        hub.On<Changed>("ticketChanged", e => { lock (seen) seen.Add(e.Id); });
        await hub.StartAsync();
        return (hub, seen);
    }

    private static async Task<int> CreateTicket(HttpClient api)
    {
        var res = await api.PostAsJsonAsync("/api/tickets", new
        {
            title = "Printer is offline",
            description = "The printer on floor 2 shows offline for everyone.",
            category = "Hardware",
            priority = "Medium",
        }, Json);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetInt32();
    }

    private static async Task<bool> Eventually(Func<bool> check)
    {
        var until = DateTime.UtcNow + Wait;
        while (DateTime.UtcNow < until)
        {
            if (check()) return true;
            await Task.Delay(50);
        }
        return check();
    }

    [Fact]
    public async Task Hub_needs_a_login()
    {
        var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(app.Server.BaseAddress, "/api/hubs/tickets"), o =>
            {
                o.HttpMessageHandlerFactory = _ => app.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
            })
            .Build();
        await Assert.ThrowsAsync<HttpRequestException>(() => hub.StartAsync());
    }

    [Fact]
    public async Task Staff_and_owner_hear_about_changes_but_other_users_do_not()
    {
        var owner = await SignIn();
        var stranger = await SignIn();
        var agent = await SignIn("Agent");

        var (ownerHub, ownerSeen) = await Listen(owner.Cookie);
        var (strangerHub, strangerSeen) = await Listen(stranger.Cookie);
        var (agentHub, agentSeen) = await Listen(agent.Cookie);

        var id = await CreateTicket(owner.Api);
        Assert.True(await Eventually(() => agentSeen.Contains(id)), "agent was not told about the new ticket");
        Assert.True(await Eventually(() => ownerSeen.Contains(id)), "owner was not told about the new ticket");

        (await agent.Api.PatchAsJsonAsync($"/api/tickets/{id}", new { status = "InProgress" }, Json)).EnsureSuccessStatusCode();
        Assert.True(await Eventually(() => ownerSeen.Count(x => x == id) >= 2), "owner was not told about the status change");

        // Give any stray message time to arrive before checking that nothing did.
        await Task.Delay(300);
        Assert.Empty(strangerSeen);

        await Task.WhenAll(ownerHub.DisposeAsync().AsTask(), strangerHub.DisposeAsync().AsTask(), agentHub.DisposeAsync().AsTask());
    }

    [Fact]
    public async Task Internal_notes_are_only_announced_to_staff()
    {
        var owner = await SignIn();
        var agent = await SignIn("Agent");
        var id = await CreateTicket(owner.Api);

        var (ownerHub, ownerSeen) = await Listen(owner.Cookie);
        var (agentHub, agentSeen) = await Listen(agent.Cookie);

        (await agent.Api.PostAsJsonAsync($"/api/tickets/{id}/comments",
            new { body = "Probably the network card.", isInternal = true }, Json)).EnsureSuccessStatusCode();

        Assert.True(await Eventually(() => agentSeen.Contains(id)));
        await Task.Delay(300);
        Assert.DoesNotContain(id, ownerSeen);

        await Task.WhenAll(ownerHub.DisposeAsync().AsTask(), agentHub.DisposeAsync().AsTask());
    }
}
