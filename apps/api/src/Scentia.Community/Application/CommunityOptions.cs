namespace Scentia.Community.Application;

public sealed class CommunityOptions
{
    /// <summary>Accounts younger than this cannot rate (cheap brake on fake accounts). Tests set 0.</summary>
    public int MinAccountAgeHours { get; set; } = 24;

    /// <summary>Ratings needed before an average is shown.</summary>
    public int MinRatingsForAverage { get; set; } = 5;
}
