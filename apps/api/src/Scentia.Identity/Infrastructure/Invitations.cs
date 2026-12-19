using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Scentia.Contracts;
using Scentia.Identity.Application;
using Scentia.Identity.Domain;

namespace Scentia.Identity.Infrastructure;

/// <summary>
/// Closed pilot (F9): while <c>Pilot:InviteRequired</c> is true, sign-up needs a one-time invitation code.
/// Codes are random (50 bits), kept only as a hash, used once and expire. Switching the setting off opens sign-up again.
/// </summary>
public sealed class Invitations(IdentityDb db, IConfiguration configuration, TimeProvider clock) : IInvitationAdmin, IInvitationGate
{
    private const string Alphabet = "ABCDEFGHJKMNPQRSTVWXYZ23456789"; // no 0/O, 1/I/L
    public const int MaxBatch = 50;
    public const int MaxDays = 60;

    public bool Required => configuration.GetValue("Pilot:InviteRequired", false);

    /// <summary>Upper case, no spaces or dashes. Null when it cannot be a code (so no database call is made).</summary>
    public static string? Normalize(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length > 40) return null;
        var clean = new string(code.Where(c => c is not ('-' or ' ')).Select(char.ToUpperInvariant).ToArray());
        return clean.Length == 10 && clean.All(c => Alphabet.Contains(c)) ? clean : null;
    }

    private static string Hash(string normalized) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));

    /// <summary>True when the code exists, is unused and not expired. Does not use it up.</summary>
    public async Task<bool> IsUsableAsync(string? code, CancellationToken ct)
    {
        if (Normalize(code) is not { } clean) return false;
        var hash = Hash(clean);
        var now = clock.GetUtcNow();
        return await db.Invitations.AsNoTracking().AnyAsync(i => i.CodeHash == hash && i.UsedAt == null && i.ExpiresAt > now, ct);
    }

    /// <summary>Uses the code up. Exactly one of several parallel callers wins.</summary>
    public async Task<bool> TryConsumeAsync(string? code, CancellationToken ct)
    {
        if (Normalize(code) is not { } clean) return false;
        var hash = Hash(clean);
        var now = clock.GetUtcNow();
        var changed = await db.Invitations.Where(i => i.CodeHash == hash && i.UsedAt == null && i.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.UsedAt, now), ct);
        return changed == 1;
    }

    public async Task<InvitationBatch> CreateAsync(int count, int days, string? note, CancellationToken ct)
    {
        count = Math.Clamp(count, 1, MaxBatch);
        days = Math.Clamp(days, 1, MaxDays);
        var now = clock.GetUtcNow();
        var expires = now.AddDays(days);
        var cleanNote = note?.Trim();
        if (cleanNote is { Length: > 100 }) cleanNote = cleanNote[..100];
        var codes = new List<string>();
        for (var i = 0; i < count; i++)
        {
            var chars = new char[10];
            for (var k = 0; k < chars.Length; k++) chars[k] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
            var code = new string(chars);
            db.Invitations.Add(new Invitation { Id = Guid.NewGuid(), CodeHash = Hash(code), Note = string.IsNullOrEmpty(cleanNote) ? null : cleanNote, CreatedAt = now, ExpiresAt = expires });
            codes.Add($"{code[..5]}-{code[5..]}");
        }

        await db.SaveChangesAsync(ct);
        return new InvitationBatch(codes, expires);
    }

    public async Task<IReadOnlyList<InvitationRow>> ListAsync(CancellationToken ct) =>
        await db.Invitations.AsNoTracking().OrderByDescending(i => i.CreatedAt).Take(200)
            .Select(i => new InvitationRow(i.Id, i.Note, i.CreatedAt, i.ExpiresAt, i.UsedAt)).ToListAsync(ct);
}
