using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Scentia.Library.Application;

namespace Scentia.Library.Infrastructure;

/// <summary>
/// The visitor-allowance cookie value: <c>yyyy-MM|count</c>, encrypted and authenticated with the application's Data
/// Protection key ring (the same keys as the session cookie, encrypted at rest in production). Holds no identifier.
/// </summary>
public sealed class DataProtectionVisitorAllowanceToken(IDataProtectionProvider provider) : IVisitorAllowanceToken
{
    private const int MaxTokenLength = 512;
    private readonly IDataProtector _protector = provider.CreateProtector("Scentia.Library.VisitorAllowance.v1");

    public VisitorAllowance? Read(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > MaxTokenLength) return null;
        string plain;
        try
        {
            plain = _protector.Unprotect(token);
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            return null; // tampered, from another key ring, or not ours: treated like a new browser
        }

        var parts = plain.Split('|');
        if (parts.Length != 2 || parts[0].Length != 7) return null;
        if (!DateOnly.TryParseExact(parts[0], "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) return null;
        if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var used)) return null;
        return new VisitorAllowance(parts[0], used);
    }

    public string Write(VisitorAllowance allowance) =>
        _protector.Protect(string.Create(CultureInfo.InvariantCulture, $"{allowance.Month}|{allowance.Used}"));
}
