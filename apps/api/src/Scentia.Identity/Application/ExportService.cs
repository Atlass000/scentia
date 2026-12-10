using Scentia.Contracts;

namespace Scentia.Identity.Application;

/// <summary>"Download my data": collects what every module holds about the signed-in user (GDPR/KVKK access and portability).</summary>
public sealed class ExportService(IEnumerable<IUserDataExporter> exporters, TimeProvider clock)
{
    public async Task<IReadOnlyDictionary<string, object>> ExportAsync(Guid userId, CancellationToken ct)
    {
        var result = new Dictionary<string, object>
        {
            ["exportedAt"] = clock.GetUtcNow(),
        };
        foreach (var exporter in exporters)
        {
            result[exporter.Name] = await exporter.ExportAsync(userId, ct);
        }

        return result;
    }
}
