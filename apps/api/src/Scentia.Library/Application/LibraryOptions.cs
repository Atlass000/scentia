namespace Scentia.Library.Application;

public sealed class LibraryOptions
{
    public int FreeDailySearches { get; set; } = 3;
    public int FreeMonthlySearches { get; set; } = 15;
    public int FreeFavorites { get; set; } = 5;
    /// <summary>Searches per day for visitors without an account (per address).</summary>
    public int AnonymousDailySearches { get; set; } = 3;
    public int HistoryKeep { get; set; } = 50;
    public int HistoryMonths { get; set; } = 12;
    public int ListFavoritesMax { get; set; } = 500;
}
