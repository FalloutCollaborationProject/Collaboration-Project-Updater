using FCPModUpdater.Models;

namespace FCPModUpdater.Services;

public interface IModDiscoveryService
{
    Task<ModScanResult> DiscoverModsAsync(
        string modsDirectory,
        IProgress<string>? progress = null,
        bool refresh = false,
        CancellationToken ct = default);
}
