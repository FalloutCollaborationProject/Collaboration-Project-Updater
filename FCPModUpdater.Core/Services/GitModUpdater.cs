using FCPModUpdater.Models;

namespace FCPModUpdater.Services;

public static class GitModUpdater
{
    public static async Task<ModOperationResult> UpdateAsync(
        IGitService gitService,
        InstalledMod mod,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        progress?.Report(25);
        GitOperationResult fetchResult = await gitService.FetchAsync(mod.Path, ct: ct);
        if (!fetchResult.Success)
        {
            var result = await VerifyOrFailAsync(gitService, mod, "Fetch", fetchResult, ct);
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

    private static async Task<ModOperationResult> VerifyOrFailAsync(
        IGitService gitService,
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
