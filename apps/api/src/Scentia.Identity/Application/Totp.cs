using System.Security.Cryptography;
using System.Text;

namespace Scentia.Identity.Application;

/// <summary>Time-based one-time passwords (RFC 6238, SHA-1, 6 digits, 30 s), the format every authenticator app supports.</summary>
public static class Totp
{
    public const int StepSeconds = 30;
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string NewSecret() => Base32Encode(RandomNumberGenerator.GetBytes(20));

    public static long StepOf(DateTimeOffset time) => time.ToUnixTimeSeconds() / StepSeconds;

    public static string CodeFor(string base32Secret, long step)
    {
        var counter = BitConverter.GetBytes(step);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(counter);
        }

        var hash = HMACSHA1.HashData(Base32Decode(base32Secret), counter);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Accepts the code of the current step or one step either side (clock drift), but never a step at or before
    /// <paramref name="lastUsedStep"/>, so a code works once. Compares every candidate in constant time.
    /// </summary>
    public static bool TryMatch(string base32Secret, string? code, DateTimeOffset now, long lastUsedStep, out long matchedStep)
    {
        matchedStep = 0;
        var typed = new string((code ?? string.Empty).Where(char.IsDigit).ToArray());
        if (typed.Length != 6)
        {
            return false;
        }

        var current = StepOf(now);
        var found = false;
        for (var step = current - 1; step <= current + 1; step++)
        {
            var match = CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(CodeFor(base32Secret, step)), Encoding.ASCII.GetBytes(typed));
            if (match && step > lastUsedStep)
            {
                matchedStep = step;
                found = true;
            }
        }

        return found;
    }

    public static string Base32Encode(byte[] data)
    {
        var result = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                result.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }

        if (bits > 0)
        {
            result.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        }

        return result.ToString();
    }

    public static byte[] Base32Decode(string text)
    {
        var bytes = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in text.TrimEnd('=').ToUpperInvariant())
        {
            var value = Alphabet.IndexOf(c, StringComparison.Ordinal);
            if (value < 0)
            {
                throw new FormatException("Not a base32 character.");
            }

            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits >= 8)
            {
                bytes.Add((byte)((buffer >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }

        return [.. bytes];
    }
}
