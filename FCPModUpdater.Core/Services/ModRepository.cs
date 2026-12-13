using FCPModUpdater.Models;

namespace FCPModUpdater.Services;

public static class ModRepository
{
    public static string? GetWebUrl(InstalledMod mod, ModCategory? category)
    {
        var remote = mod.RemoteUrl?.Trim();
        const string sshPrefix = "git@github.com:";
        if (remote?.StartsWith(sshPrefix, StringComparison.OrdinalIgnoreCase) == true)
            remote = "https://github.com/" + remote[sshPrefix.Length..];

        if (Uri.TryCreate(remote, UriKind.Absolute, out var uri)
            && uri.Scheme is "http" or "https" or "ssh"
            && uri.Host == "github.com"
            && uri.AbsolutePath.Trim('/').Split('/') is [var owner, var repo])
        {
            if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
                repo = repo[..^4];
            if (owner.Length > 0 && repo.Length > 0)
                return $"https://github.com/{owner}/{repo}";
        }

        category ??= ModCategories.Find(ModCategories.BuiltIn, mod.CategoryId);
        if (mod.CategoryId is null)
            category ??= ModCategories.Fcp;
        return category != null && !string.IsNullOrWhiteSpace(mod.MatchedRepoName)
            ? $"{category.OrgUrl}/{mod.MatchedRepoName}" : null;
    }
}
