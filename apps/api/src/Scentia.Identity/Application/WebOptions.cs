namespace Scentia.Identity.Application;

public sealed class WebOptions
{
    /// <summary>Public base URL of the web app, used in e-mail links.</summary>
    public string BaseUrl { get; set; } = "http://localhost:3000";
}
