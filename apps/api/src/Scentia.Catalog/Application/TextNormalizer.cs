using System.Text;
using System.Text.RegularExpressions;

namespace Scentia.Catalog.Application;

/// <summary>Turns names from any source into comparable keys and url-safe slugs. Pure and culture independent.</summary>
public static partial class TextNormalizer
{
    // Accent folding by table so the result never depends on ICU or the invariant-globalization setting.
    private const string From = "àáâãäåāăąçćčďéèêëēėęěğìíîïīįłñńňòóôõöøōőřśšşșťţțùúûüūůűųýÿźżžæœß";
    private const string To = "aaaaaaaaacccdeeeeeeeegiiiiiilnnnoooooooorsssstttuuuuuuuuyyzzzaos";

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlphanumeric();

    /// <summary>Lowercase, accents and punctuation removed, Turkish dotted/dotless i folded, whitespace collapsed.</summary>
    public static string Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return "";
        }

        var sb = new StringBuilder(input.Length);
        foreach (var raw in input)
        {
            var c = raw switch { 'İ' or 'I' or 'ı' => 'i', _ => char.ToLowerInvariant(raw) };
            var index = From.IndexOf(c, StringComparison.Ordinal);
            if (index >= 0)
            {
                var folded = To[index];
                sb.Append(folded);
                if (c == 'æ') sb.Append('e');
                if (c == 'œ') sb.Append('e');
                if (c == 'ß') sb.Append('s');
            }
            else if (c == '&')
            {
                sb.Append(" and ");
            }
            else
            {
                sb.Append(c);
            }
        }

        return NonAlphanumeric().Replace(sb.ToString(), " ").Trim();
    }

    public static string Slugify(string? input) => Normalize(input).Replace(' ', '-');

    /// <summary>Removes control characters and surrounding whitespace, collapses inner whitespace, caps the length.</summary>
    public static string? Clean(string? input, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        var sb = new StringBuilder(Math.Min(input.Length, maxLength));
        var lastSpace = true;
        foreach (var c in input)
        {
            if (char.IsControl(c) || char.IsWhiteSpace(c))
            {
                if (!lastSpace) sb.Append(' ');
                lastSpace = true;
                continue;
            }

            sb.Append(c);
            lastSpace = false;
            if (sb.Length >= maxLength) break;
        }

        var result = sb.ToString().Trim();
        return result.Length == 0 ? null : result;
    }
}
