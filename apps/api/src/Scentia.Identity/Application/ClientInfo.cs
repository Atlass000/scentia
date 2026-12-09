namespace Scentia.Identity.Application;

/// <summary>Where a request came from, for the audit trail.</summary>
public sealed record ClientInfo(string? IpAddress, string? UserAgent);
