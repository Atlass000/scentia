using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Scentia.Catalog.Infrastructure.Sources;

/// <summary>Where approved photos live on disk: <c>Catalog:Photos:Directory</c>. In production this is a mounted volume.</summary>
public sealed class PhotoOptions
{
    public string Directory { get; set; } = "catalog-photos";

    /// <summary>Largest file we accept, in bytes.</summary>
    public int MaxBytes { get; set; } = 8 * 1024 * 1024;
}

/// <summary>Our own copy of a photo, one file per fragrance. The fragrance id is a URL-safe slug; anything else is refused so a path can never escape the directory.</summary>
public sealed class PhotoStore(IOptions<PhotoOptions> options)
{
    private static readonly (string Extension, string ContentType)[] Kinds = [(".jpg", "image/jpeg"), (".png", "image/png"), (".webp", "image/webp")];

    public static bool IsSafeId(string id) => id.Length is > 0 and <= 200 && id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    private string Dir => Path.GetFullPath(options.Value.Directory);

    public static string? ContentTypeToExtension(string contentType) =>
        Kinds.FirstOrDefault(k => string.Equals(k.ContentType, contentType, StringComparison.OrdinalIgnoreCase)).Extension;

    /// <summary>Finds the stored file. Null when there is none or the id is not a safe slug.</summary>
    public (string Path, string ContentType)? Find(string fragranceId)
    {
        if (!IsSafeId(fragranceId)) return null;
        foreach (var (extension, contentType) in Kinds)
        {
            var path = Path.Combine(Dir, fragranceId + extension);
            if (File.Exists(path)) return (path, contentType);
        }
        return null;
    }

    public bool Exists(string fragranceId) => Find(fragranceId) is not null;

    /// <summary>Writes through a temporary name, then renames, so a reader never sees half a file.</summary>
    public async Task SaveAsync(string fragranceId, string extension, byte[] bytes, CancellationToken ct)
    {
        if (!IsSafeId(fragranceId) || Kinds.All(k => k.Extension != extension)) throw new ArgumentException("Unsafe photo name.");
        Directory.CreateDirectory(Dir);
        var final = Path.Combine(Dir, fragranceId + extension);
        var temp = Path.Combine(Dir, fragranceId + "." + Guid.NewGuid().ToString("N") + ".tmp");
        await File.WriteAllBytesAsync(temp, bytes, ct);
        File.Move(temp, final, overwrite: true);
    }

    /// <summary>Removes the stored copy (takedown).</summary>
    public void Delete(string fragranceId)
    {
        if (!IsSafeId(fragranceId)) return;
        foreach (var (extension, _) in Kinds)
        {
            var path = Path.Combine(Dir, fragranceId + extension);
            if (File.Exists(path)) File.Delete(path);
        }
    }
}

/// <summary>
/// Copies one approved photo to our own storage. Only https on <c>upload.wikimedia.org</c> (port 443, no user info); a redirect is followed only
/// inside that host and at most three times; the type must be jpeg, png or webp and the first bytes must agree; the size is capped.
/// It never throws for a bad answer: it returns false and logs, so approving a record never depends on the download.
/// </summary>
public sealed class PhotoDownloader(HttpClient http, PhotoStore store, IOptions<PhotoOptions> options, ILogger<PhotoDownloader> log)
{
    public const string AllowedHost = "upload.wikimedia.org";
    private const int MaxRedirects = 3;

    public static bool IsAllowedUrl(Uri? uri) =>
        uri is { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true, UserInfo: "" }
        && string.Equals(uri.Host, AllowedHost, StringComparison.OrdinalIgnoreCase);

    public async Task<bool> DownloadAsync(string fragranceId, string url, CancellationToken ct)
    {
        try
        {
            if (!PhotoStore.IsSafeId(fragranceId) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || !IsAllowedUrl(uri))
            {
                log.LogWarning("Photo for {FragranceId} not downloaded: address is not on the allow list", fragranceId);
                return false;
            }

            for (var hop = 0; hop <= MaxRedirects; hop++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                request.Headers.Accept.ParseAdd("image/jpeg, image/png, image/webp");
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
                if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
                {
                    var next = response.Headers.Location is { } l ? (l.IsAbsoluteUri ? l : new Uri(uri, l)) : null;
                    if (!IsAllowedUrl(next)) { log.LogWarning("Photo for {FragranceId} not downloaded: redirect leaves the allowed host", fragranceId); return false; }
                    uri = next!;
                    continue;
                }
                if (!response.IsSuccessStatusCode) { log.LogWarning("Photo for {FragranceId} not downloaded: status {Status}", fragranceId, (int)response.StatusCode); return false; }

                var contentType = response.Content.Headers.ContentType?.MediaType ?? "";
                var extension = PhotoStore.ContentTypeToExtension(contentType);
                if (extension is null) { log.LogWarning("Photo for {FragranceId} not downloaded: content type {Type} not allowed", fragranceId, contentType); return false; }
                var max = options.Value.MaxBytes;
                if (response.Content.Headers.ContentLength is > 0 and var length && length > max) { log.LogWarning("Photo for {FragranceId} not downloaded: too large", fragranceId); return false; }

                var bytes = await ReadLimitedAsync(response, max, ct);
                if (bytes is null) { log.LogWarning("Photo for {FragranceId} not downloaded: too large", fragranceId); return false; }
                if (!MatchesType(bytes, extension)) { log.LogWarning("Photo for {FragranceId} not downloaded: file does not match its content type", fragranceId); return false; }

                await store.SaveAsync(fragranceId, extension, bytes, ct);
                return true;
            }
            log.LogWarning("Photo for {FragranceId} not downloaded: too many redirects", fragranceId);
            return false;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            log.LogWarning(e, "Photo for {FragranceId} not downloaded", fragranceId);
            return false;
        }
    }

    private static async Task<byte[]?> ReadLimitedAsync(HttpResponseMessage response, int max, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > max) return null;
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    private static bool MatchesType(byte[] b, string extension) => extension switch
    {
        ".jpg" => b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF,
        ".png" => b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47,
        ".webp" => b.Length > 12 && b[0] == (byte)'R' && b[1] == (byte)'I' && b[2] == (byte)'F' && b[3] == (byte)'F' && b[8] == (byte)'W' && b[9] == (byte)'E' && b[10] == (byte)'B' && b[11] == (byte)'P',
        _ => false,
    };
}
