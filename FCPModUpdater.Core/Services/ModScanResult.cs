using FCPModUpdater.Models;

namespace FCPModUpdater.Services;

public sealed record ModScanResult(
    string Directory,
    GameVersion? GameVersion,
    GameVersionSource VersionSource,
    IReadOnlyList<InstalledMod> Mods,
    RepositoryCatalog Catalog,
    DateTimeOffset CompletedAt)
{
    public IReadOnlyList<ModCategory> Categories { get; init; } = [];
}
