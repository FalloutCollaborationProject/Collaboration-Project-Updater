using FCPModUpdater.Models;

namespace FCPModUpdater.Services;

public interface IModOperationService
{
    Task<ModOperationResult> InstallAsync(
        RemoteRepo repo,
        string modsDirectory,
        IProgress<double>? progress = null,
        GameVersion? gameVersion = null,
        CancellationToken ct = default);

    Task<ModOperationResult> SwitchToVersionBranchAsync(
        InstalledMod mod, CancellationToken ct = default);

    Task<ModOperationResult> ConvertToGitAsync(
        InstalledMod mod,
        IProgress<double>? progress = null,
        GameVersion? gameVersion = null,
        CancellationToken ct = default);

    Task<ModOperationResult> ApplyVersionAsync(
        InstalledMod mod,
        VersionAction action,
        string commit,
        string? branch = null,
        CancellationToken ct = default);

    ModOperationResult Uninstall(InstalledMod mod);

    Task<ModOperationResult> UpdateAsync(
        InstalledMod mod,
        IProgress<double>? progress = null,
        CancellationToken ct = default);
}
