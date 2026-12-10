namespace Scentia.Identity.Application;

public interface IAuditLog
{
    Task WriteAsync(string type, Guid? userId, ClientInfo client, string? detail, CancellationToken cancellationToken);

    /// <summary>Removes IP address and browser details from a user's events (erasure).</summary>
    Task ForgetClientDataAsync(Guid userId, CancellationToken cancellationToken);
}
