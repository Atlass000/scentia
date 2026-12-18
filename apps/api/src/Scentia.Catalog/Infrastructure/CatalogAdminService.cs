using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Scentia.Catalog.Domain;
using Scentia.Contracts;

namespace Scentia.Catalog.Infrastructure;

/// <summary>Catalog's side of the admin area: look at everything (hidden too), hide or publish, correct fields.</summary>
public sealed class CatalogAdminService(CatalogDb db, TimeProvider clock) : ICatalogAdmin, IModuleHealth
{
    public const int MaxPageSize = 25;

    public async Task<PageOf<AdminFragranceRow>> SearchAsync(string? query, string? status, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 10_000);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        var q = db.Fragrances.AsNoTracking().AsQueryable();
        if (status is "published") q = q.Where(f => f.Status == FragranceStatus.Published);
        else if (status is "hidden") q = q.Where(f => f.Status == FragranceStatus.Hidden);

        if (!string.IsNullOrWhiteSpace(query))
        {
            var pattern = "%" + Escape(query.Trim()[..Math.Min(query.Trim().Length, 100)]) + "%";
            q = q.Where(f => EF.Functions.ILike(f.Name, pattern, "\\") || EF.Functions.ILike(f.House, pattern, "\\") || f.Id == query.Trim());
        }

        var total = await q.CountAsync(ct);
        var items = await q.OrderBy(f => f.House).ThenBy(f => f.Name).ThenBy(f => f.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(f => new { f.Id, f.Name, f.House, f.Status, f.UpdatedAt }).ToListAsync(ct);
        return new PageOf<AdminFragranceRow>(
            items.Select(f => new AdminFragranceRow(f.Id, f.Name, f.House, f.Status.ToString().ToLowerInvariant(), f.UpdatedAt)).ToList(),
            page, pageSize, total);
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    public async Task<AdminFragranceDetail?> GetAsync(string id, CancellationToken ct)
    {
        var f = await db.Fragrances.AsNoTracking().Include(x => x.Sources).SingleOrDefaultAsync(x => x.Id == id, ct);
        return f is null ? null : new AdminFragranceDetail(
            f.Id, f.Name, f.House, f.Year, f.Concentration, f.Gender?.ToString().ToLowerInvariant(), f.Category?.ToString().ToLowerInvariant(),
            f.Family, f.Description, f.Status.ToString().ToLowerInvariant(), f.UpdatedAt, f.Sources.Select(s => s.Source).Distinct().Order().ToList());
    }

    public async Task<bool> SetHiddenAsync(string id, bool hidden, CancellationToken ct)
    {
        var f = await db.Fragrances.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (f is null) return false;
        var target = hidden ? FragranceStatus.Hidden : FragranceStatus.Published;
        if (f.Status != target)
        {
            f.Status = target;
            f.UpdatedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
        }

        return true;
    }

    public async Task<EditResult> UpdateAsync(string id, FragranceEdit edit, CancellationToken ct)
    {
        var f = await db.Fragrances.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (f is null) return new EditResult(false, [], []);

        var errors = new List<string>();
        var name = Clean(edit.Name, "name", 200, true, errors);
        var house = Clean(edit.House, "house", 200, true, errors);
        var concentration = Clean(edit.Concentration, "concentration", 64, false, errors);
        var family = Clean(edit.Family, "family", 64, false, errors);
        var description = Clean(edit.Description, "description", 4000, false, errors, allowNewlines: true);
        if (edit.Year is { } y && (y < 1700 || y > clock.GetUtcNow().Year + 1)) errors.Add("year is out of range.");
        var gender = ParseEnum<Gender>(edit.Gender, "gender must be feminine, masculine or unisex.", errors);
        var category = ParseEnum<Category>(edit.Category, "category must be niche or designer.", errors);
        if (errors.Count > 0) return new EditResult(true, errors, []);

        var changes = new List<FieldChange>();
        void Set<T>(string field, T oldValue, T newValue, Action apply)
        {
            if (EqualityComparer<T>.Default.Equals(oldValue, newValue)) return;
            changes.Add(new FieldChange(field, Show(oldValue), Show(newValue)));
            apply();
        }

        Set("name", f.Name, name!, () => f.Name = name!);
        Set("house", f.House, house!, () => f.House = house!);
        Set("year", f.Year, edit.Year, () => f.Year = edit.Year);
        Set("concentration", f.Concentration, concentration, () => f.Concentration = concentration);
        Set("gender", f.Gender, gender, () => f.Gender = gender);
        Set("category", f.Category, category, () => f.Category = category);
        Set("family", f.Family, family, () => f.Family = family);
        Set("description", f.Description, description, () => f.Description = description);

        if (changes.Count > 0)
        {
            f.UpdatedAt = clock.GetUtcNow();

            // Keep the v2 copy in step so the edit is not hidden when Catalog:ModelV2 is on.
            var v2 = await db.FragrancesV2.SingleOrDefaultAsync(x => x.Id == f.Id, ct);
            if (v2 is not null)
            {
                v2.Name = f.Name;
                v2.Year = f.Year;
                v2.Family = f.Family;
                v2.Gender = f.Gender;
                v2.Category = f.Category;
                v2.Description = f.Description;
                v2.SearchKey = Scentia.Catalog.Application.TextNormalizer.Normalize(f.House + " " + f.Name);
                v2.UpdatedAt = f.UpdatedAt;
                if (await db.Brands.SingleOrDefaultAsync(b => b.Id == v2.BrandId, ct) is { } brand) brand.Name = f.House;
                var variant = await db.Variants.Where(v => v.FragranceId == f.Id).OrderBy(v => v.Id).FirstOrDefaultAsync(ct);
                if (variant is not null) variant.Concentration = f.Concentration;
            }

            await db.SaveChangesAsync(ct);
        }

        return new EditResult(true, [], changes);
    }

    // Names only: Enum.TryParse would also accept "1" or "0,1".
    private static T? ParseEnum<T>(string? value, string error, List<string> errors) where T : struct, Enum
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (text.All(char.IsLetter) && Enum.TryParse<T>(text, true, out var parsed) && Enum.IsDefined(parsed)) return parsed;
        errors.Add(error);
        return null;
    }

    // Long text is cut in the audit trail so a huge description cannot bloat it.
    private static string? Show<T>(T value) => value switch
    {
        null => null,
        string s => s.Length > 120 ? s[..120] + "…" : s,
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture)?.ToLowerInvariant(),
        _ => value.ToString()?.ToLowerInvariant(),
    };

    private static string? Clean(string? value, string field, int max, bool required, List<string> errors, bool allowNewlines = false)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            if (required) errors.Add($"{field} is required.");
            return null;
        }

        if (text.Length > max) errors.Add($"{field} must be at most {max} characters.");
        if (text.Any(ch => char.IsControl(ch) && !(allowNewlines && ch is '\n' or '\r' or '\t'))) errors.Add($"{field} contains characters that are not allowed.");
        return text;
    }

    public async Task<ModuleHealth> CheckAsync(CancellationToken ct) => await ModuleHealthCheck.RunAsync("catalog", db, ct);

    public async Task<CatalogStats> GetStatsAsync(CancellationToken ct) => new(
        await db.Fragrances.CountAsync(f => f.Status == FragranceStatus.Published, ct),
        await db.Fragrances.CountAsync(f => f.Status == FragranceStatus.Hidden, ct));
}
