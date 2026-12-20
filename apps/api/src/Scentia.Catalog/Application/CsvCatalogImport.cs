using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Scentia.Catalog.Application;

/// <summary>One row the importer would not take, with the line in the file (the header is line 1) and a short code.</summary>
public sealed record CsvRowIssue(int Line, string Reason);

public sealed record CsvParseResult(bool Ok, string? Error, IReadOnlyList<CandidateRecord> Records, IReadOnlyList<CsvRowIssue> Issues, int Rows, int Skipped);

/// <summary>
/// Reads a CSV that Atlas or a shop sent with permission (design 2026-12-20, "Admin file import"). Columns: <c>name</c>, <c>brand</c> (required),
/// <c>year</c>, <c>licence</c>, <c>author</c>, <c>sourceUrl</c>, <c>photoUrl</c> (optional). Pure; tested without a database.
/// The whole file is refused for control characters, a missing header, too many rows or too much text. A single bad row is skipped and reported.
/// Cells that start with <c>=</c>, <c>+</c>, <c>-</c> or <c>@</c> are refused so nothing we store can run as a formula in a spreadsheet.
/// </summary>
public static partial class CsvCatalogImport
{
    public const int MaxBytes = 1024 * 1024;
    public const int MaxRows = 2000;
    public const int MaxCells = 7;
    public const int MaxReportedIssues = 25;

    /// <summary>The value an admin types in the <c>licence</c> column when the sender gave written permission instead of an open licence.</summary>
    public const string PermissionMarker = "permission";

    public static readonly string[] Columns = ["name", "brand", "year", "licence", "author", "sourceurl", "photourl"];

    [GeneratedRegex(@"^[a-z0-9][a-z0-9-]{0,27}$")]
    private static partial Regex LabelPattern();

    public static bool IsValidLabel(string? label) => label is not null && LabelPattern().IsMatch(label);

    /// <summary>The source id stored with every row of one import: <c>csv:&lt;label&gt;</c> (at most 32 characters).</summary>
    public static string SourceFor(string label) => "csv:" + label;

    public static CsvParseResult Parse(string label, string csv, DateTimeOffset now)
    {
        if (!IsValidLabel(label)) return Fail("label");
        if (string.IsNullOrWhiteSpace(csv)) return Fail("empty");
        if (Encoding.UTF8.GetByteCount(csv) > MaxBytes) return Fail("too_large");
        if (csv.Length > 0 && csv[0] == '\uFEFF') csv = csv[1..];
        // Only line breaks outside the cells' text and the cell separators are allowed to be control characters.
        foreach (var c in csv)
            if ((char.IsControl(c) && c is not ('\r' or '\n')) || char.GetUnicodeCategory(c) == UnicodeCategory.Format) return Fail("control_chars");

        var table = ReadRecords(csv);
        if (table is null) return Fail("quotes");
        if (table.Count == 0) return Fail("empty");
        var header = table[0].Cells.Select(h => h.Trim().ToLowerInvariant()).ToList();
        if (header.Count > MaxCells || header.Distinct().Count() != header.Count || header.Any(h => !Columns.Contains(h)) || !header.Contains("name") || !header.Contains("brand")) return Fail("header");
        if (table.Count - 1 > MaxRows) return Fail("too_many_rows");

        var source = SourceFor(label);
        var records = new List<CandidateRecord>();
        var issues = new List<CsvRowIssue>();
        int invalid = 0, rows = 0;
        void Issue(int line, string reason)
        {
            invalid++;
            if (issues.Count < MaxReportedIssues) issues.Add(new CsvRowIssue(line, reason));
        }

        foreach (var row in table.Skip(1))
        {
            if (row.Cells.All(string.IsNullOrWhiteSpace)) continue;
            rows++;
            if (row.Cells.Count != header.Count) { Issue(row.Line, "columns"); continue; }
            string? Get(string column) { var i = header.IndexOf(column); return i < 0 ? null : row.Cells[i].Trim(); }

            if (row.Cells.Any(IsFormula)) { Issue(row.Line, "formula"); continue; }
            var licence = Get("licence");
            if (string.IsNullOrEmpty(licence)) { Issue(row.Line, "licence"); continue; }
            int? year = null;
            if (!string.IsNullOrEmpty(Get("year")))
            {
                if (!int.TryParse(Get("year"), NumberStyles.None, CultureInfo.InvariantCulture, out var y)) { Issue(row.Line, "year"); continue; }
                year = y;
            }

            var photoUrl = Get("photourl");
            var photoOk = !string.IsNullOrEmpty(photoUrl);
            // The formula rule ran on the original cell above; the cleaned name must pass it too.
            var name = PerfumeNameCleaner.Clean(Get("name"));
            if (IsFormula(name)) { Issue(row.Line, "formula"); continue; }
            var brand = Get("brand");
            records.Add(new CandidateRecord(
                name ?? "", brand ?? "", year, source, IdFor(brand, name), licence, string.IsNullOrEmpty(Get("author")) ? null : Get("author"), now,
                photoOk ? new CandidatePhoto(photoUrl!, licence, Get("author"), Get("sourceurl")) : null,
                string.IsNullOrEmpty(Get("sourceurl")) ? null : Get("sourceurl")));
        }

        return new CsvParseResult(true, null, records, issues, rows, invalid);

        static CsvParseResult Fail(string error) => new(false, error, [], [], 0, 0);
    }

    /// <summary>A stable id for a row, so the same line in a second file is the same record. Not a secret: a hash of the normalised brand and name.</summary>
    public static string IdFor(string? brand, string? name)
    {
        var key = TextNormalizer.Normalize(brand + " " + name);
        return "c" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..24].ToLowerInvariant();
    }

    public static bool IsFormula(string cell)
    {
        var t = cell.TrimStart();
        return t.Length > 0 && t[0] is '=' or '+' or '-' or '@';
    }

    private sealed record Record(int Line, List<string> Cells);

    /// <summary>RFC 4180 reader: commas, double quotes with "" as an escaped quote, quoted line breaks, CRLF or LF. Returns null when a quote is left open.</summary>
    private static List<Record>? ReadRecords(string text)
    {
        var records = new List<Record>();
        var cells = new List<string>();
        var cell = new StringBuilder();
        var inQuotes = false;
        var line = 1;
        var startLine = 1;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                    else inQuotes = false;
                }
                else
                {
                    if (c == '\n') line++;
                    cell.Append(c is '\r' or '\n' ? ' ' : c);
                }

                continue;
            }

            switch (c)
            {
                case '"' when cell.Length == 0: inQuotes = true; break;
                case ',': cells.Add(cell.ToString()); cell.Clear(); break;
                case '\r' when i + 1 < text.Length && text[i + 1] == '\n': break;
                case '\r' or '\n':
                    cells.Add(cell.ToString()); cell.Clear();
                    records.Add(new Record(startLine, cells));
                    cells = [];
                    if (c == '\n' || text.ElementAtOrDefault(i + 1) != '\n') line++;
                    startLine = line;
                    break;
                default: cell.Append(c); break;
            }

            if (records.Count > MaxRows + 1) return records; // too long; the caller refuses it by count
        }

        if (inQuotes) return null;
        if (cell.Length > 0 || cells.Count > 0) { cells.Add(cell.ToString()); records.Add(new Record(startLine, cells)); }
        return records;
    }
}
