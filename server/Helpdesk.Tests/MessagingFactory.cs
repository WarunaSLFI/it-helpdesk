using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using Helpdesk.Api.Messaging.Email;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helpdesk.Tests;

/// <summary>Remembers emails instead of sending them. Can be told to fail, like a mail server that is down.</summary>
public class FakeEmailSender : IEmailSender
{
    public ConcurrentQueue<EmailMessage> Sent { get; } = new();

    /// <summary>When set, every send throws this.</summary>
    public Exception? FailWith { get; set; }

    public Task SendAsync(EmailMessage email, CancellationToken ct = default)
    {
        if (FailWith is not null) throw FailWith;
        Sent.Enqueue(email);
        return Task.CompletedTask;
    }
}

/// <summary>
/// The app with a fake email sender. The background services (outbox dispatcher, email worker) are off,
/// so each test drives them step by step and nothing happens behind its back.
/// </summary>
public class MessagingFactory : HelpdeskFactory
{
    public FakeEmailSender Emails { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Messaging:BackgroundServices", "false");
        builder.UseSetting("Email:AppUrl", "https://helpdesk.example");
        builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<IEmailSender>(Emails)));
    }

    public static async Task<int> CreateTicket(HttpClient browser, string title = "Laptop does not start")
    {
        var res = await browser.PostAsJsonAsync("/api/tickets", new
        {
            title,
            description = "It shows a black screen after the logo.",
            category = "Hardware",
            priority = "High",
        }, Json);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetInt32();
    }

    /// <summary>Adds a comment and returns its id.</summary>
    public static async Task<int> Comment(HttpClient browser, int ticketId, string body, bool isInternal = false)
    {
        var res = await browser.PostAsJsonAsync($"/api/tickets/{ticketId}/comments", new { body, isInternal }, Json);
        res.EnsureSuccessStatusCode();
        var comments = (await res.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("comments");
        return comments.EnumerateArray().Last().GetProperty("id").GetInt32();
    }

    public static async Task<(int Id, string Email)> Me(HttpClient browser)
    {
        var me = await browser.GetFromJsonAsync<JsonElement>("/api/auth/me", Json);
        return (me.GetProperty("id").GetInt32(), me.GetProperty("email").GetString()!);
    }
}
