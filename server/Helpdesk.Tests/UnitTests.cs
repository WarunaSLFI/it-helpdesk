using Helpdesk.Api.Data;
using Helpdesk.Api.Domain;

namespace Helpdesk.Tests;

public class SlaTests
{
    [Theory]
    [InlineData(Priority.Urgent, 4)]
    [InlineData(Priority.High, 8)]
    [InlineData(Priority.Medium, 24)]
    [InlineData(Priority.Low, 72)]
    public void Due_time_depends_on_priority(Priority priority, int hours)
    {
        var created = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
        Assert.Equal(created.AddHours(hours), Sla.DueAt(created, priority));
    }

    [Fact]
    public void Open_ticket_past_due_is_overdue()
    {
        var due = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.True(Sla.IsOverdue(TicketStatus.Open, due, due.AddMinutes(1)));
        Assert.False(Sla.IsOverdue(TicketStatus.Open, due, due.AddMinutes(-1)));
    }

    [Theory]
    [InlineData(TicketStatus.Resolved)]
    [InlineData(TicketStatus.Closed)]
    public void Finished_tickets_are_never_overdue(TicketStatus status)
    {
        var due = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.False(Sla.IsOverdue(status, due, due.AddDays(10)));
    }
}

public class ConnectionStringTests
{
    [Fact]
    public void Turns_a_postgres_url_into_npgsql_format()
    {
        var result = ConnectionString.Normalize("postgresql://app:p%40ss@db.example.com:6543/main");
        Assert.Contains("Host=db.example.com", result);
        Assert.Contains("Port=6543", result);
        Assert.Contains("Username=app", result);
        Assert.Contains("Password=p@ss", result);
        Assert.Contains("Database=main", result);
    }

    [Fact]
    public void Leaves_key_value_strings_as_they_are()
    {
        const string value = "Host=localhost;Port=5435;Database=helpdesk";
        Assert.Equal(value, ConnectionString.Normalize(value));
    }
}
