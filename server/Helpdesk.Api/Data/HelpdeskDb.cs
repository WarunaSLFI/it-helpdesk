using Helpdesk.Api.Domain;
using Helpdesk.Api.Messaging.Outbox;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Data;

public class HelpdeskDb(DbContextOptions<HelpdeskDb> options) : DbContext(options), IDataProtectionKeyContext
{
    /// <summary>All tables live in their own Postgres schema, so this app can share a database.</summary>
    public const string Schema = "helpdesk";

    public DbSet<User> Users => Set<User>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<TicketEvent> TicketEvents => Set<TicketEvent>();

    /// <summary>Messages waiting to be put on the queue (the transactional outbox).</summary>
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    /// <summary>Keys that sign the login cookie. Stored here so logins survive restarts and redeploys.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema(Schema);

        model.Entity<User>(e =>
        {
            e.HasIndex(u => u.Email).IsUnique();
            e.Property(u => u.Email).HasMaxLength(200);
            e.Property(u => u.Name).HasMaxLength(100);
            e.Property(u => u.Role).HasConversion<string>().HasMaxLength(20);
        });

        model.Entity<Ticket>(e =>
        {
            e.Property(t => t.Title).HasMaxLength(150);
            e.Property(t => t.Description).HasMaxLength(5000);
            e.Property(t => t.Category).HasConversion<string>().HasMaxLength(20);
            e.Property(t => t.Priority).HasConversion<string>().HasMaxLength(20);
            e.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
            e.HasOne(t => t.CreatedBy).WithMany().HasForeignKey(t => t.CreatedById).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(t => t.Assignee).WithMany().HasForeignKey(t => t.AssigneeId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(t => new { t.Status, t.DueAt });
            e.HasIndex(t => t.CreatedById);
        });

        model.Entity<Comment>(e =>
        {
            e.Property(c => c.Body).HasMaxLength(5000);
            e.HasOne<Ticket>().WithMany(t => t.Comments).HasForeignKey(c => c.TicketId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(c => c.Author).WithMany().HasForeignKey(c => c.AuthorId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<TicketEvent>(e =>
        {
            e.Property(x => x.Field).HasMaxLength(30);
            e.Property(x => x.OldValue).HasMaxLength(100);
            e.Property(x => x.NewValue).HasMaxLength(100);
            e.HasOne<Ticket>().WithMany(t => t.Events).HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Actor).WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<OutboxMessage>(e =>
        {
            e.Property(m => m.Type).HasMaxLength(100);
            e.Property(m => m.Payload).HasColumnType("jsonb");
            e.Property(m => m.RequestId).HasMaxLength(100);
            e.Property(m => m.LastError).HasMaxLength(2000);
            // The dispatcher only looks at rows not sent yet, so the index only holds those and stays small.
            e.HasIndex(m => m.NextAttemptAt).HasFilter("\"SentAt\" IS NULL");
        });
    }
}
