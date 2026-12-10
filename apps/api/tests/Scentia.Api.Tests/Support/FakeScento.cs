using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Catalog.Infrastructure.Sources;

namespace Scentia.Api.Tests.Support;

/// <summary>Stands in for the Scento service: no test ever touches the network.</summary>
public sealed class FakeScentoHandler : HttpMessageHandler
{
    private readonly ConcurrentQueue<Uri> _calls = new();

    public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; } = _ => Json("{}");

    public IReadOnlyList<Uri> Calls => _calls.ToArray();

    public void Reset()
    {
        _calls.Clear();
        Responder = _ => Json("{}");
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        _calls.Enqueue(request.RequestUri!);
        return Task.FromResult(Responder(request));
    }

    public static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    /// <summary>A realistic list answer: two perfumes, one with a full pyramid and one without (needs a detail call).</summary>
    public const string SampleList = """
    {"detail":[
      {"name":"Oud Wood","house":"Tom Ford","slug":"tom-ford-oud-wood","url":"https://www.scento.com/perfumes/tom-ford-oud-wood","year":2007,"gender":"unisex",
       "notes":{"top":["Rosewood","Cardamom"],"heart":["Agarwood (Oud)","Sandalwood"],"base":["Vanilla","Amber","Mystery Note"]}},
      {"name":"Santal Light","house":"Example House","slug":"example-santal-light","url":"https://www.scento.com/perfumes/example-santal-light"}
    ]}
    """;

    public const string SampleDetail = """
    {"detail":{"name":"Santal Light","house":"Example House","slug":"example-santal-light","description":"A soft sandalwood.",
       "notes":{"top":["Bergamot"],"heart":["Sandalwood"],"base":["Musk"]}},
     "scento_page":{"url":"https://www.scento.com/perfumes/example-santal-light"}}
    """;
}

public sealed class CatalogFixture : ApiFixture
{
    public FakeScentoHandler Scento { get; } = new();

    protected override bool SourcesEnabled => true;

    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddHttpClient<ScentoAdapter>().ConfigurePrimaryHttpMessageHandler(() => Scento);
}

/// <summary>Same as <see cref="CatalogFixture"/> but the source may be asked only twice a minute.</summary>
public sealed class TightBudgetCatalogFixture : ApiFixture
{
    public FakeScentoHandler Scento { get; } = new();

    protected override bool SourcesEnabled => true;

    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } =
        new Dictionary<string, string?> { ["Sources:Scento:MaxCallsPerMinute"] = "2" };

    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddHttpClient<ScentoAdapter>().ConfigurePrimaryHttpMessageHandler(() => Scento);
}

/// <summary>The catalog with a fake source and real (small) plan limits: 3 a day, 5 a month, 2 favorites, 2 anonymous searches.</summary>
public class LibraryFixture : ApiFixture
{
    public FakeScentoHandler Scento { get; } = new();

    protected override bool SourcesEnabled => true;

    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } = new Dictionary<string, string?>
    {
        ["Library:FreeDailySearches"] = "3",
        ["Library:FreeMonthlySearches"] = "5",
        ["Library:FreeFavorites"] = "2",
        ["Library:AnonymousDailySearches"] = "2",
        ["Library:HistoryKeep"] = "50",
    };

    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddHttpClient<ScentoAdapter>().ConfigurePrimaryHttpMessageHandler(() => Scento);
}

/// <summary>Monthly limit lower than the daily one, so the monthly rule can be tested on its own.</summary>
public sealed class MonthlyLimitFixture : LibraryFixture
{
    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } = new Dictionary<string, string?>
    {
        ["Library:FreeDailySearches"] = "100",
        ["Library:FreeMonthlySearches"] = "2",
    };
}

/// <summary>Keeps only the last two searches in history.</summary>
public sealed class ShortHistoryFixture : LibraryFixture
{
    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } = new Dictionary<string, string?>
    {
        ["Library:FreeDailySearches"] = "100",
        ["Library:FreeMonthlySearches"] = "100",
        ["Library:HistoryKeep"] = "2",
    };
}
