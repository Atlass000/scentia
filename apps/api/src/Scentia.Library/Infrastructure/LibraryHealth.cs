using Scentia.Contracts;

namespace Scentia.Library.Infrastructure;

public sealed class LibraryHealth(LibraryDb db) : IModuleHealth
{
    public async Task<ModuleHealth> CheckAsync(CancellationToken ct) => await ModuleHealthCheck.RunAsync("library", db, ct);
}
