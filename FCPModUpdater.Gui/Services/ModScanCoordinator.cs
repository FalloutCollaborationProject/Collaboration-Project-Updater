using FCPModUpdater.Services;

namespace FCPModUpdater.Gui.Services;

/// <summary>Owned by the UI thread. Each request owns its cancellation source until discovery finishes.</summary>
internal sealed class ModScanCoordinator(IModDiscoveryService discovery)
{
    private CancellationTokenSource? current;

    public CancellationTokenSource Begin()
    {
        var request = new CancellationTokenSource();
        CancellationTokenSource? previous = current;
        current = request;
        previous?.Cancel();
        return request;
    }

    public Task<ModScanResult> ScanAsync(string directory, bool refresh, ModScanResult? snapshot,
        IReadOnlyList<ModOperationResult>? changes, CancellationToken ct)
    {
        // Directory enumeration and Git work must stay off the UI thread.
        return Task.Run(() => snapshot != null && changes != null
            ? discovery.RefreshModsAsync(snapshot, changes, ct)
            : discovery.DiscoverModsAsync(directory, refresh: refresh, ct: ct), ct);
    }

    public bool Finish(CancellationTokenSource request)
    {
        if (current != request)
            return false;

        current = null;
        return true;
    }
}
