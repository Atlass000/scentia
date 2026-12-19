using Scentia.Community.Domain;

namespace Scentia.Community.Application;

public sealed class CommunityOptions
{
    /// <summary>Accounts younger than this cannot rate (cheap brake on fake accounts). Tests set 0.</summary>
    public int MinAccountAgeHours { get; set; } = 24;

    /// <summary>Ratings needed before an average is shown.</summary>
    public int MinRatingsForAverage { get; set; } = 5;

    /// <summary>Days before a nickname can be changed again.</summary>
    public int NicknameChangeDays { get; set; } = 30;

    /// <summary>How many approved reviews an author needs before new reviews publish at once. Tests lower it.</summary>
    public int HeldReviews { get; set; } = ReviewRules.HeldReviews;

    /// <summary>New reviews one account may write in 24 hours.</summary>
    public int MaxNewReviewsPerDay { get; set; } = ReviewRules.MaxNewReviewsPerDay;

    /// <summary>Reports from this many different, established accounts hide a review or collection until a moderator decides. 0 switches it off.</summary>
    public int AutoHideReports { get; set; } = 3;

    /// <summary>A report counts towards hiding only when the reporter's account is at least this many days old (brigading brake).</summary>
    public int ReporterMinAgeDays { get; set; } = 7;
}
