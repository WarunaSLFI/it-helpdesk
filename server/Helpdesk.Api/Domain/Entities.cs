namespace Helpdesk.Api.Domain;

public enum Role { User, Agent, Admin }

public enum TicketStatus { Open, InProgress, Waiting, Resolved, Closed }

public enum Priority { Low, Medium, High, Urgent }

public enum Category { Hardware, Software, Network, Account, Other }

public class User
{
    public int Id { get; set; }
    public required string Email { get; set; }
    public required string Name { get; set; }
    public required string PasswordHash { get; set; }
    public Role Role { get; set; } = Role.User;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Ticket
{
    public int Id { get; set; }
    public required string Title { get; set; }
    public required string Description { get; set; }
    public Category Category { get; set; }
    public Priority Priority { get; set; }
    public TicketStatus Status { get; set; } = TicketStatus.Open;

    public int CreatedById { get; set; }
    public User CreatedBy { get; set; } = null!;
    public int? AssigneeId { get; set; }
    public User? Assignee { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>When the ticket should be resolved, based on its priority (SLA).</summary>
    public DateTime DueAt { get; set; }
    public DateTime? ResolvedAt { get; set; }

    public List<Comment> Comments { get; set; } = [];
    public List<TicketEvent> Events { get; set; } = [];
}

public class Comment
{
    public int Id { get; set; }
    public int TicketId { get; set; }
    public int AuthorId { get; set; }
    public User Author { get; set; } = null!;
    public required string Body { get; set; }
    /// <summary>Internal notes are only visible to support staff.</summary>
    public bool IsInternal { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>One change to a ticket, for the history log (e.g. status Open → InProgress).</summary>
public class TicketEvent
{
    public int Id { get; set; }
    public int TicketId { get; set; }
    public int ActorId { get; set; }
    public User Actor { get; set; } = null!;
    public required string Field { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
