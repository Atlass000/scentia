using System.Collections.Concurrent;
using Scentia.Identity.Application;

namespace Scentia.Api.Tests.Support;

/// <summary>Collects outgoing mail so tests can read links without an SMTP server.</summary>
public sealed class CapturingMailSender : IMailSender
{
    private readonly ConcurrentQueue<MailContent> _sent = new();

    public Task SendAsync(MailContent mail, CancellationToken cancellationToken)
    {
        _sent.Enqueue(mail);
        return Task.CompletedTask;
    }

    public IReadOnlyList<MailContent> SentTo(string address) =>
        _sent.Where(m => string.Equals(m.To, address, StringComparison.OrdinalIgnoreCase)).ToList();
}
