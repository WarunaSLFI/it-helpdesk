namespace Helpdesk.Api.Messaging.Email;

/// <summary>
/// Doesn't send anything: writes one log line per email instead. Used locally, in tests and on the
/// Railway demo, whose demo accounts have made-up addresses. The address is masked and the body is
/// not logged, so no personal data ends up in the logs.
/// </summary>
public class LogEmailSender(ILogger<LogEmailSender> logger) : IEmailSender
{
    public Task SendAsync(EmailMessage email, CancellationToken ct = default)
    {
        logger.LogInformation("Email (not sent, log only) to {Recipient}: {Subject}", Mask(email.To), email.Subject);
        return Task.CompletedTask;
    }

    /// <summary>jane.doe@example.com → j***@example.com</summary>
    public static string Mask(string address)
    {
        var at = address.IndexOf('@');
        return at <= 0 ? "***" : $"{address[0]}***{address[at..]}";
    }
}
