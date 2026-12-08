namespace Helpdesk.Api.Messaging.Email;

public record EmailMessage(string To, string Subject, string Body);

/// <summary>Sends one email. Logged only by default; a real provider can be plugged in for the cloud.</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage email, CancellationToken ct = default);
}

/// <summary>Settings for ticket emails. Section "Email" in configuration.</summary>
public class EmailOptions
{
    public const string Section = "Email";

    /// <summary>The app's public address, used for the "open the ticket" link. No link when empty.</summary>
    public string? AppUrl { get; set; }
}
