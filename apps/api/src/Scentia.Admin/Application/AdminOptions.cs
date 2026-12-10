namespace Scentia.Admin.Application;

public sealed class AdminOptions
{
    /// <summary>
    /// The only source of admin rights. At startup exactly the confirmed accounts with these addresses are admins
    /// and everybody else loses the role. Nothing in the app can grant it.
    /// </summary>
    public List<string> Emails { get; set; } = [];
}
