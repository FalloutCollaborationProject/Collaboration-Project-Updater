using FCPModUpdater.Models;

namespace FCPModUpdater.Services;

public enum ModOperationStatus { Succeeded, Failed, PartiallyCompleted, Cancelled, Skipped }
public enum ModChangeKind { None, Added, Modified, Removed, Unknown }

public sealed record ModOperationResult(string Path, ModOperationStatus Status, ModChangeKind Change,
    string? Error = null, string? Warning = null, bool RequiresFullScan = false, GitOperationResult? FetchResult = null)
{
    public bool Success => Status == ModOperationStatus.Succeeded;

    public static ModOperationResult Done(string path, ModChangeKind change = ModChangeKind.Modified)
        => new(path, ModOperationStatus.Succeeded, change);

    public static ModOperationResult Failed(string path, string? error, ModChangeKind change = ModChangeKind.Unknown)
        => new(path, ModOperationStatus.Failed, change, error);

    public void Deconstruct(out bool success, out string? message)
    {
        success = Success;
        message = Error is null ? Warning : Warning is null ? Error : $"{Error} {Warning}";
    }
}
