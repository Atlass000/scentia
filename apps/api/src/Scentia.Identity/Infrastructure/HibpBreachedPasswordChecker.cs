using System.Security.Cryptography;
using System.Text;
using Scentia.Identity.Application;

namespace Scentia.Identity.Infrastructure;

/// <summary>
/// Have I Been Pwned "Pwned Passwords" range API. Only the first five characters of the SHA-1 hash leave the server
/// (k-anonymity); the answer is padded so its size does not reveal the result.
/// </summary>
public sealed class HibpBreachedPasswordChecker(HttpClient http) : IBreachedPasswordChecker
{
    public const string Host = "https://api.pwnedpasswords.com/";

    public async Task<bool?> IsBreachedAsync(string password, CancellationToken cancellationToken)
    {
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password)));
        var prefix = hash[..5];
        var suffix = hash[5..];

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"range/{prefix}");
            request.Headers.Add("Add-Padding", "true");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var reader = new StreamReader(stream);
            var read = 0;
            while (await reader.ReadLineAsync(cancellationToken) is { } line)
            {
                // A range holds about 1000 lines; anything far bigger is not the service we expect.
                if (++read > 5000)
                {
                    return null;
                }

                var parts = line.Split(':');
                if (parts.Length == 2
                    && string.Equals(parts[0], suffix, StringComparison.OrdinalIgnoreCase)
                    && long.TryParse(parts[1], out var count)
                    && count > 0)
                {
                    return true;
                }
            }

            return false;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            return null;
        }
    }
}
