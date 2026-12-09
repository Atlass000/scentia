namespace Scentia.Identity.Application;

public interface IAuditLog
{
    Task WriteAsync(string type, Guid? userId, ClientInfo client, string? detail, CancellationToken cancellationToken);
}
