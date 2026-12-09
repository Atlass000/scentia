namespace Scentia.Identity.Application;

public sealed record MailContent(string To, string Subject, string TextBody);

/// <summary>Sends transactional e-mail. Implemented by SMTP infrastructure; faked in tests.</summary>
public interface IMailSender
{
    Task SendAsync(MailContent mail, CancellationToken cancellationToken);
}
