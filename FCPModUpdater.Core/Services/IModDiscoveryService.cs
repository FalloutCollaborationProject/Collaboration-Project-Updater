using FCPModUpdater.Models;

namespace FCPModUpdater.Services;

public interface IModDiscoveryService
{
    Task<ModScanResult> RefreshModsAsync(ModScanResult current, IReadOnlyList<ModOperationResult> operations,
        CancellationToken ct = default);

    Task<ModScanResult> DiscoverModsAsync(
        string modsDirectory,
        IProgress<string>? progress = null,
        bool refresh = false,
        CancellationToken ct = default);
}
