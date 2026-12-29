using FCPModUpdater.Models;

namespace FCPModUpdater.Services;

public enum VersionAction
{
    /// <summary>Newer commit on the current branch: <c>git merge --ff-only</c>.</summary>
    FastForward,
    /// <summary>Older commit on the current branch: <c>git reset --hard</c>.</summary>
    Reset,
    /// <summary>Commit on another branch: checkout the branch, then reset to the commit.</summary>
    SwitchBranch,
    /// <summary>Any commit or branch by name: <c>git checkout</c> (detached HEAD for a hash).</summary>
    Checkout,
}

/// <summary>
/// The file-system side of install / convert / uninstall, shared by every front end.
/// </summary>
public sealed class ModOperationService(IGitService gitService, IGitHubApiService gitHubApiService) : IModOperationService
{
    public async Task<ModOperationResult> InstallAsync(
        RemoteRepo repo,
        string modsDirectory,
        IProgress<double>? progress = null,
        GameVersion? gameVersion = null,
        CancellationToken ct = default)
    {
        var targetPath = Path.Combine(modsDirectory, repo.Name);
        var result = await gitService.CloneAsync(repo.CloneUrl, targetPath, percentProgress: progress, ct: ct);
        if (!result.Success)
            return ModOperationResult.Failed(targetPath, result.Error);

        var checkout = await UseVersionBranchAsync(gitService, repo.Name, repo.CategoryId, targetPath, gameVersion, ct);
        return checkout.Success
            ? ModOperationResult.Done(targetPath, ModChangeKind.Added)
            : new ModOperationResult(targetPath, ModOperationStatus.PartiallyCompleted, ModChangeKind.Added, checkout.Error);
    }

    /// <summary>After a clone: checks out the rimworld-X.Y branch for the game, when the repo has one.</summary>
    private static async Task<(bool Success, string? Error)> UseVersionBranchAsync(
        IGitService gitService, string repoName, string? categoryId, string path, GameVersion? gameVersion, CancellationToken ct)
    {
        if (gameVersion is null)
            return (true, null);
        var branch = ModCatalog.GetVersionBranchName(repoName, gameVersion, categoryId);
        IReadOnlyList<string> remote;
        try
        {
            remote = await gitService.GetRemoteBranchesAsync(path, ct);
        }
        catch (IOException ex)
        {
            return (false, $"{repoName}: {ex.Message}");
        }

        if (!remote.Contains(branch, StringComparer.OrdinalIgnoreCase))
            return (true, null);
        return await gitService.CheckoutAsync(path, branch, ct)
            ? (true, null)
            : (false, $"Cloned {repoName}, but checking out {branch} for RimWorld {gameVersion.Short} failed");
    }

    /// <summary>Puts a mod on its version branch at the branch tip.</summary>
    public async Task<ModOperationResult> SwitchToVersionBranchAsync(
        InstalledMod mod, CancellationToken ct = default)
    {
        if (mod.VersionBranch is not { } branch)
            return ModOperationResult.Failed(mod.Path, $"{mod.Name} has no branch for this game version");
        if (!await gitService.CheckoutAsync(mod.Path, branch, ct))
            return ModOperationResult.Failed(mod.Path, $"Checkout of {branch} failed for {mod.Name}");
        return await gitService.ResetToCommitAsync(mod.Path, $"origin/{branch}", ct)
            ? ModOperationResult.Done(mod.Path)
            : new ModOperationResult(mod.Path, ModOperationStatus.PartiallyCompleted, ModChangeKind.Modified, $"Switched to {branch}, but reset to origin/{branch} failed for {mod.Name}");
    }

    /// <summary>Replaces a local folder with a fresh clone of its matching repository.</summary>
    public async Task<ModOperationResult> ConvertToGitAsync(
        InstalledMod mod,
        IProgress<double>? progress = null,
        GameVersion? gameVersion = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(mod.MatchedRepoName))
            return ModOperationResult.Failed(mod.Path, "Repository not found", ModChangeKind.None);

        RemoteRepo? repo = await gitHubApiService.GetRepoByNameAsync(mod.MatchedRepoName, mod.CategoryId, ct);
        if (repo == null)
            return ModOperationResult.Failed(mod.Path, "Repository not found", ModChangeKind.None);

        string path = Path.TrimEndingDirectorySeparator(mod.Path);
        return await StageConversionAsync(path, async staging =>
        {
            var result = await gitService.CloneAsync(repo.CloneUrl, staging, percentProgress: progress, ct: ct);
            ct.ThrowIfCancellationRequested();
            return result.Success
                ? await UseVersionBranchAsync(gitService, repo.Name, repo.CategoryId, staging, gameVersion, ct)
                : result;
        }, GitService.DeleteDirectory, ct);
    }

    internal static async Task<ModOperationResult> StageConversionAsync(string path,
        Func<string, Task<(bool Success, string? Error)>> prepare, Action<string> delete, CancellationToken ct)
    {
        string staging = $"{path}.clone-{Guid.NewGuid():N}";
        bool replacing = false;
        string? failure;
        try
        {
            var result = await prepare(staging);
            ct.ThrowIfCancellationRequested();
            if (result.Success)
            {
                replacing = true;
                string backup = ReplaceDirectory(path, staging);
                // The checkout is live. A cleanup warning must not invite a second conversion.
                string? warning = Cleanup(backup, delete);
                return ModOperationResult.Done(path) with { Warning = warning, RequiresFullScan = warning != null };
            }
            failure = result.Error;
        }
        catch (OperationCanceledException ex)
        {
            if (Cleanup(staging, delete) is { } warning)
                throw new OperationCanceledException($"{ex.Message} {warning}", ex, ex.CancellationToken);
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failure = ex.Message;
        }
        catch (Exception ex)
        {
            if (Cleanup(staging, delete) is { } warning)
                ex.Data["CleanupWarning"] = warning;
            throw;
        }

        string? cleanup = Cleanup(staging, delete);
        return new ModOperationResult(path, ModOperationStatus.Failed,
            replacing ? ModChangeKind.Unknown : ModChangeKind.None, failure, cleanup,
            RequiresFullScan: replacing || cleanup != null);
    }

    private static string? Cleanup(string directory, Action<string> delete)
    {
        try
        {
            delete(directory);
            return null;
        }
        catch (DirectoryNotFoundException) when (!Directory.Exists(directory))
        {
            // Clone may fail before creating its target.
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"Could not fully remove {directory}: {ex.Message}";
        }
    }

    internal static string ReplaceDirectory(string path, string staging)
    {
        string backup = $"{path}.backup-{Guid.NewGuid():N}";
        Directory.Move(path, backup);
        try
        {
            Directory.Move(staging, path);
        }
        catch (Exception replacementError)
        {
            try
            {
                Directory.Move(backup, path);
            }
            catch (Exception restoreError)
            {
                throw new IOException($"Replacement and recovery failed. Original retained at {backup}",
                    new AggregateException(replacementError, restoreError));
            }
            throw;
        }
        return backup;
    }

    /// <summary>
    /// Moves a mod to <paramref name="commit"/>. On another branch the branch is checked out first
    /// (tracking <c>origin/&lt;branch&gt;</c>), then reset to the commit when it is not the tip.
    /// </summary>
    public async Task<ModOperationResult> ApplyVersionAsync(
        InstalledMod mod,
        VersionAction action,
        string commit,
        string? branch = null,
        CancellationToken ct = default)
    {
        switch (action)
        {
            case VersionAction.FastForward:
                return await gitService.FastForwardToAsync(mod.Path, commit, ct)
                    ? ModOperationResult.Done(mod.Path)
                    : ModOperationResult.Failed(mod.Path, $"Fast-forward to {commit} failed for {mod.Name}");

            case VersionAction.Reset:
                return await gitService.ResetToCommitAsync(mod.Path, commit, ct)
                    ? ModOperationResult.Done(mod.Path)
                    : ModOperationResult.Failed(mod.Path, $"Reset to {commit} failed for {mod.Name}");

            case VersionAction.SwitchBranch:
                if (string.IsNullOrEmpty(branch))
                    return ModOperationResult.Failed(mod.Path, "No branch given", ModChangeKind.None);
                if (!await gitService.CheckoutAsync(mod.Path, branch, ct))
                    return ModOperationResult.Failed(mod.Path, $"Checkout of {branch} failed for {mod.Name}");
                GitCommitInfo? head = await gitService.GetCurrentCommitAsync(mod.Path, ct);
                if (head is not null && (head.Hash.StartsWith(commit, StringComparison.OrdinalIgnoreCase)
                                         || head.ShortHash.Equals(commit, StringComparison.OrdinalIgnoreCase)))
                    return ModOperationResult.Done(mod.Path);
                return await gitService.ResetToCommitAsync(mod.Path, commit, ct)
                    ? ModOperationResult.Done(mod.Path)
                    : new ModOperationResult(mod.Path, ModOperationStatus.PartiallyCompleted, ModChangeKind.Modified, $"Switched to {branch}, but reset to {commit} failed for {mod.Name}");

            case VersionAction.Checkout:
                return await gitService.CheckoutAsync(mod.Path, commit, ct)
                    ? ModOperationResult.Done(mod.Path)
                    : ModOperationResult.Failed(mod.Path, $"Checkout of {commit} failed for {mod.Name}");

            default:
                return ModOperationResult.Failed(mod.Path, $"Unknown action {action}");
        }
    }

    public ModOperationResult Uninstall(InstalledMod mod)
    {
        try
        {
            GitService.DeleteDirectory(mod.Path);
            return ModOperationResult.Done(mod.Path, ModChangeKind.Removed);
        }
        catch (Exception ex)
        {
            return ModOperationResult.Failed(mod.Path, ex.Message);
        }
    }


    public async Task<ModOperationResult> UpdateAsync(
        InstalledMod mod,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        progress?.Report(25);
        GitOperationResult fetchResult = await gitService.FetchAsync(mod.Path, ct: ct);
        if (!fetchResult.Success)
        {
            var result = await VerifyOrFailAsync(mod, "Fetch", fetchResult, ct);
            return result with { FetchError = fetchResult };
        }

        progress?.Report(50);
        GitOperationResult pullResult = await gitService.PullAsync(mod.Path, ct: ct);
        progress?.Report(100);

        CommitDifferenceResult comparison = await gitService.GetCommitDifferenceAsync(mod.Path, ct);
        if (comparison.Error is { } error)
            return ModOperationResult.Failed(mod.Path, $"Cannot verify {mod.Name}: {error}");
        if (comparison.Behind == 0)
        {
            return ModOperationResult.Done(mod.Path);
        }

        if (pullResult.Success)
        {
            return ModOperationResult.Failed(mod.Path, $"Pull completed for {mod.Name}, but it is still {comparison.Behind} commit(s) behind");
        }

        return ModOperationResult.Failed(mod.Path, $"Pull failed for {mod.Name}: {FormatGitFailure(pullResult)}");
    }

    private async Task<ModOperationResult> VerifyOrFailAsync(
        InstalledMod mod,
        string operation,
        GitOperationResult result,
        CancellationToken ct)
    {
        CommitDifferenceResult comparison = await gitService.GetCommitDifferenceAsync(mod.Path, ct);
        if (comparison.Error is { } error)
            return ModOperationResult.Failed(mod.Path, $"Cannot verify {mod.Name}: {error}");
        if (comparison.Behind == 0)
        {
            return ModOperationResult.Done(mod.Path);
        }

        return ModOperationResult.Failed(mod.Path, $"{operation} failed for {mod.Name}: {FormatGitFailure(result)}");
    }

    private static string FormatGitFailure(GitOperationResult result)
    {
        return result.Error ?? $"git exited with code {result.ExitCode}";
    }
}
