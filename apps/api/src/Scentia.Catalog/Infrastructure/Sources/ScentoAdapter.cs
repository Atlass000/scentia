using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scentia.Catalog.Application;

namespace Scentia.Catalog.Infrastructure.Sources;

public sealed class SourcesOptions
{
    public bool Enabled { get; set; } = true;
    public string BaseUrl { get; set; } = "https://www.scento.com/api/perfume/v1";
    public string[] AllowedHosts { get; set; } = ["scento.com"];
    /// <summary>Politeness: at most one request per interval to the source.</summary>
    public int MinIntervalMs { get; set; } = 1000;
    /// <summary>Hard cap on requests to all sources per minute, whatever visitors do.</summary>
    public int MaxCallsPerMinute { get; set; } = 30;
    public int MaxResponseBytes { get; set; } = 1_048_576;
}

public sealed class SourceBudgetExceededException() : Exception("Source request budget for this minute is used up.");

public sealed class SourceException(string message) : Exception(message);

/// <summary>Scento Perfume API (free, no key). Read on demand for what a visitor searched; never copied wholesale.</summary>
public sealed class ScentoAdapter : ISourceAdapter
{
    public const string UserAgent = "ScentiaBot/1.0 (+https://github.com/Atlass000/scentia; fragrance finder app)";
    /// <summary>The API accepts 1 to 4 materials and returns perfumes containing all of them.</summary>
    public const int MaxMaterials = 4;

    private readonly HttpClient _http;
    private readonly SourcesOptions _options;
    private readonly SourceGate _gate;
    private readonly SourceExtractor _extractor;
    private readonly ILogger<ScentoAdapter> _logger;

    public ScentoAdapter(HttpClient http, IOptions<SourcesOptions> options, SourceGate gate, ILogger<ScentoAdapter> logger)
    {
        _http = http;
        _options = options.Value;
        _gate = gate;
        _logger = logger;
        _extractor = new SourceExtractor(SourceTerms.Scento, _options.AllowedHosts);
    }

    public string Id => SourceTerms.Scento;

    public async Task<IReadOnlyList<RawFragrance>> SearchByNotesAsync(IReadOnlyList<string> noteNames, int limit, CancellationToken ct)
    {
        if (!_options.Enabled) return [];
        var materials = noteNames.Take(MaxMaterials).ToList();
        if (materials.Count == 0) return [];

        using var folio = await GetAsync("/materials/match", $"materials={Uri.EscapeDataString(string.Join(',', materials))}", ct);
        var list = _extractor.ExtractAll(Detail(folio.RootElement));
        var result = new List<RawFragrance>();
        foreach (var item in list.Take(limit))
        {
            result.Add(item.Top.Count + item.Heart.Count + item.Base.Count + item.Untiered.Count > 0
                ? item
                : await CompleteAsync(item, ct) ?? item);
        }

        return result;
    }

    private static JsonElement Detail(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty("detail", out var d) ? d : default;

    /// <summary>List answers often omit the pyramid: fetch the single perfume to complete it.</summary>
    private async Task<RawFragrance?> CompleteAsync(RawFragrance item, CancellationToken ct)
    {
        try
        {
            using var folio = await GetAsync($"/perfumes/{Uri.EscapeDataString(item.SourceId)}", null, ct);
            var detail = Detail(folio.RootElement);
            string? pageUrl = null;
            if (folio.RootElement.TryGetProperty("scento_page", out var page) && page.ValueKind == JsonValueKind.Object
                && page.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String)
            {
                pageUrl = u.GetString();
            }

            return _extractor.Extract(detail, pageUrl, item.SourceId) ?? _extractor.ExtractAll(detail).FirstOrDefault();
        }
        catch (SourceBudgetExceededException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // One perfume failing to load must not lose the others.
            _logger.LogInformation("Scento detail request failed: {Error}", ex.GetType().Name);
            return null;
        }
    }

    private async Task<JsonDocument> GetAsync(string path, string? query, CancellationToken ct)
    {
        await _gate.WaitTurnAsync(ct);
        var url = $"{_options.BaseUrl.TrimEnd('/')}{path}?lang=en{(query is null ? "" : "&" + query)}";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        request.Headers.TryAddWithoutValidation("Accept", "application/json");
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new SourceException($"HTTP {(int)response.StatusCode}");
        }

        var max = _options.MaxResponseBytes;
        if (response.Content.Headers.ContentLength > max)
        {
            throw new SourceException("Answer too large.");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > max) throw new SourceException("Answer too large.");
            buffer.Write(chunk, 0, read);
        }

        buffer.Position = 0;
        try
        {
            return await JsonDocument.ParseAsync(buffer, new JsonDocumentOptions { MaxDepth = 32 }, ct);
        }
        catch (JsonException)
        {
            throw new SourceException("Answer is not JSON.");
        }
    }
}

/// <summary>Spaces out requests to the source and enforces a global per-minute budget.</summary>
public sealed class SourceGate(IOptions<SourcesOptions> options, TimeProvider clock)
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private DateTimeOffset _last = DateTimeOffset.MinValue;
    private DateTimeOffset _windowStart = DateTimeOffset.MinValue;
    private int _count;

    public async Task WaitTurnAsync(CancellationToken ct)
    {
        var o = options.Value;
        await _lock.WaitAsync(ct);
        try
        {
            var now = clock.GetUtcNow();
            if (now - _windowStart >= TimeSpan.FromMinutes(1))
            {
                _windowStart = now;
                _count = 0;
            }

            if (_count >= o.MaxCallsPerMinute) throw new SourceBudgetExceededException();
            _count++;

            var wait = _last + TimeSpan.FromMilliseconds(o.MinIntervalMs) - now;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            _last = clock.GetUtcNow();
        }
        finally
        {
            _lock.Release();
        }
    }
}
