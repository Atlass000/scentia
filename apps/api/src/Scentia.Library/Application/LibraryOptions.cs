namespace Scentia.Library.Application;

public sealed class LibraryOptions
{
    public int FreeDailySearches { get; set; } = 3;
    public int FreeMonthlySearches { get; set; } = 15;
    public int FreeFavorites { get; set; } = 5;
    /// <summary>Searches per calendar month (UTC) for a visitor without an account, counted per browser in a protected cookie.</summary>
    public int AnonymousMonthlySearches { get; set; } = 3;
    /// <summary>
    /// Backstop for visitors without an account: searches per day per address. Kept above the monthly allowance so that many
    /// people behind one address (mobile carriers, campus networks) are not locked out; it stops cookie clearing.
    /// </summary>
    public int AnonymousDailySearches { get; set; } = 10;
    public int HistoryKeep { get; set; } = 50;
    public int HistoryMonths { get; set; } = 12;
    /// <summary>Plan codes that may keep a stored taste profile (F4). Others can still use favorites-based recommendations.</summary>
    public string[] TasteProfilePlans { get; set; } = ["essential", "premium"];
    public int ListFavoritesMax { get; set; } = 500;
}
