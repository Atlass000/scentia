using System.Text;
using System.Text.RegularExpressions;

namespace Scentia.Catalog.Application;

/// <summary>
/// Tidies a perfume name that came from an open source or an admin CSV before it is deduplicated and staged. Pure and safe:
/// it only deletes size and packaging words, collapses spacing, fixes the spelling of the concentration and Title-Cases long
/// ALL CAPS words. It never adds words, never lengthens the text, never touches the brand and never removes the concentration
/// (EDT and EDP are different products). Idempotent. Rules are mirrored by the offline Python tool; keep them in step
/// (docs/INTEGRATIONS.md, "Name cleaning").
/// </summary>
public static partial class PerfumeNameCleaner
{
    // 1. Sizes: number + ml, cl, l, oz or fl oz. A bare "l" counts only when no letter follows (keeps "5 L'Eau" and "No 5 L Eau").
    [GeneratedRegex(@"(?<![\p{L}\d])\d+(?:[.,]\d+)?\s*(?:fl\.?\s*oz\.?|ml|cl|oz|l(?!\s*\p{L}))(?![\p{L}\d'’])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Size();

    // 2. Packaging words. "natural" goes only next to spray, vapo or vaporisateur (a perfume may be called "Natural ...").
    [GeneratedRegex(@"(?<![\p{L}\d])(?:natural(?=\s+(?:spray|vapo|vaporisateur)(?![\p{L}\d]))|(?<=(?:spray|vapo|vaporisateur)\s+)natural|spray|vaporisateur|vapo)(?![\p{L}\d])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Packaging();

    // 3. Concentration: full phrases and the abbreviations EDP, EDT, EDC (abbreviations are kept short, never expanded).
    [GeneratedRegex(@"(?<![\p{L}\d])(?:eau\s+de\s+(?<w>parfum|toilette|cologne)|(?<a>edp|edt|edc))(?![\p{L}\d])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Concentration();

    [GeneratedRegex(@"\(\s*\)|\[\s*\]")]
    private static partial Regex EmptyParens();

    [GeneratedRegex(@"\p{Lu}{4,}")]
    private static partial Regex UpperRun();

    [GeneratedRegex(@"^M{0,3}(CM|CD|D?C{0,3})(XC|XL|L?X{0,3})(IX|IV|V?I{0,3})$")]
    private static partial Regex Roman();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"(?<=^|\s)[-/,+](?:\s+[-/,+])+(?=\s|$)")]
    private static partial Regex SeparatorRuns();

    private static readonly char[] Edge = ['-', '/', ',', '+', ' '];

    public static string Clean(string? name)
    {
        var original = (name ?? "").Trim();
        if (original.Length == 0) return original;

        var s = Size().Replace(original, " ");
        s = Packaging().Replace(s, " ");

        var seen = new HashSet<string>();
        s = Concentration().Replace(s, m =>
        {
            var kind = m.Groups["w"].Success ? m.Groups["w"].Value.ToLowerInvariant() : m.Groups["a"].Value.ToLowerInvariant() switch { "edp" => "parfum", "edt" => "toilette", _ => "cologne" };
            if (!seen.Add(kind)) return " ";
            if (m.Groups["a"].Success) return m.Groups["a"].Value.ToUpperInvariant();
            return "Eau de " + char.ToUpperInvariant(kind[0]) + kind[1..];
        });

        s = UpperRun().Replace(s, m => Roman().IsMatch(m.Value) ? m.Value : m.Value[0] + m.Value[1..].ToLowerInvariant());

        for (string before; ;)
        {
            before = s;
            s = EmptyParens().Replace(s, " ");
            s = Spaces().Replace(s, " ").Trim();
            s = SeparatorRuns().Replace(s, m => m.Value[0].ToString());
            s = s.Trim(Edge);
            if (s == before) break;
        }

        s = DropAdjacentRepeats(s);
        return s.Length < 2 || s.Length > original.Length ? original : s;
    }

    /// <summary>"Parfum Parfum" becomes "Parfum" (case-insensitive, adjacent only).</summary>
    private static string DropAdjacentRepeats(string s)
    {
        var words = s.Split(' ');
        var sb = new StringBuilder();
        string? last = null;
        foreach (var w in words)
        {
            if (last is not null && string.Equals(w, last, StringComparison.OrdinalIgnoreCase) && w.Equals("parfum", StringComparison.OrdinalIgnoreCase)) continue;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(w);
            last = w;
        }

        return sb.ToString();
    }
}
