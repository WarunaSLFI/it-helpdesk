using System.Security.Cryptography;
using Helpdesk.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Data;

/// <summary>Demo accounts (one per role) and example tickets, so the live demo is never empty.</summary>
public static class Seed
{
    public static string DemoEmail(Role role) => $"demo-{role.ToString().ToLowerInvariant()}@helpdesk.demo";

    public static async Task RunAsync(HelpdeskDb db, bool withSampleTickets)
    {
        if (await db.Users.AnyAsync(u => u.Email.EndsWith("@helpdesk.demo"))) return;

        // Demo accounts sign in with the "demo" button only, so their password is random and never used.
        User Demo(Role role, string name) => new()
        {
            Email = DemoEmail(role),
            Name = name,
            Role = role,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))),
        };

        var user = Demo(Role.User, "Emma Virtanen");
        var agent = Demo(Role.Agent, "Alex Korhonen");
        var admin = Demo(Role.Admin, "Sam Admin");
        var colleague = Demo(Role.User, "Jon Lehto");
        colleague.Email = "demo-user2@helpdesk.demo";
        db.Users.AddRange(user, agent, admin, colleague);
        await db.SaveChangesAsync();

        if (!withSampleTickets) return;

        var now = DateTime.UtcNow;
        Ticket Make(User by, string title, string description, Category category, Priority priority, double hoursAgo)
        {
            var created = now.AddHours(-hoursAgo);
            return new Ticket
            {
                Title = title, Description = description, Category = category, Priority = priority,
                CreatedBy = by, CreatedAt = created, UpdatedAt = created, DueAt = Sla.DueAt(created, priority),
            };
        }

        var vpn = Make(user, "VPN disconnects every few minutes",
            "Since this morning the VPN drops every 5–10 minutes when I work from home. Wi-Fi itself is fine.",
            Category.Network, Priority.High, 10);
        vpn.Status = TicketStatus.InProgress;
        vpn.Assignee = agent;
        vpn.Comments.Add(new Comment { Author = agent, Body = "Thanks Emma! Which VPN client version do you have? You can see it under Help → About.", CreatedAt = now.AddHours(-9) });
        vpn.Comments.Add(new Comment { Author = agent, Body = "Probably the old client. Push 4.2 to her laptop if she confirms.", IsInternal = true, CreatedAt = now.AddHours(-9) });
        vpn.Events.Add(new TicketEvent { Actor = agent, Field = "Assignee", NewValue = agent.Name, CreatedAt = now.AddHours(-9.5) });
        vpn.Events.Add(new TicketEvent { Actor = agent, Field = "Status", OldValue = "Open", NewValue = "InProgress", CreatedAt = now.AddHours(-9.5) });

        var printer = Make(colleague, "Printer on 2nd floor says offline",
            "The printer next to the kitchen shows as offline for everyone. Restarting it did not help.",
            Category.Hardware, Priority.Medium, 3);

        var password = Make(user, "Locked out after password change",
            "I changed my password yesterday and now Outlook keeps asking for it and then says my account is locked.",
            Category.Account, Priority.Urgent, 1.5);

        var excel = Make(colleague, "Excel crashes when opening big files",
            "Excel closes without an error when I open the monthly report (about 40 MB).",
            Category.Software, Priority.Low, 30);
        excel.Status = TicketStatus.Waiting;
        excel.Assignee = agent;
        excel.Comments.Add(new Comment { Author = agent, Body = "Could you send me the file name and the time it crashed? I'll check the crash logs.", CreatedAt = now.AddHours(-20) });
        excel.Events.Add(new TicketEvent { Actor = agent, Field = "Status", OldValue = "Open", NewValue = "Waiting", CreatedAt = now.AddHours(-20) });

        var monitor = Make(user, "Request: second monitor",
            "Could I get a second monitor for my desk? It would help a lot with spreadsheets.",
            Category.Hardware, Priority.Low, 80);
        monitor.Status = TicketStatus.Resolved;
        monitor.Assignee = admin;
        monitor.ResolvedAt = now.AddHours(-60);
        monitor.Comments.Add(new Comment { Author = admin, Body = "Approved and delivered to your desk. Enjoy!", CreatedAt = now.AddHours(-60) });
        monitor.Events.Add(new TicketEvent { Actor = admin, Field = "Status", OldValue = "Open", NewValue = "Resolved", CreatedAt = now.AddHours(-60) });

        var wifi = Make(colleague, "Guest Wi-Fi password for visitors",
            "We have visitors on Friday. What is the guest Wi-Fi password this week?",
            Category.Network, Priority.Medium, 50);
        wifi.Status = TicketStatus.Closed;
        wifi.Assignee = agent;
        wifi.ResolvedAt = now.AddHours(-47);
        wifi.Comments.Add(new Comment { Author = agent, Body = "It's on the info screen at reception, it changes every Monday.", CreatedAt = now.AddHours(-47) });

        db.Tickets.AddRange(vpn, printer, password, excel, monitor, wifi);
        await db.SaveChangesAsync();
    }
}
