using FCPModUpdater.UI;

namespace FCPModUpdater.Tests.Services;

public class ModRepositoryTests
{
    [Theory]
    [InlineData("https://user:secret@github.com/org/mod.git/?token=secret")]
    [InlineData("git@github.com:org/mod.git")]
    [InlineData("ssh://git@github.com/org/mod")]
    public void RemoteOpensCleanGitHubPage(string remote)
    {
        var mod = InstalledMod.Invalid with { RemoteUrl = remote };
        Assert.Equal("https://github.com/org/mod", ModRepository.GetWebUrl(mod, null));
    }

    [Fact]
    public void LocalMatchUsesProjectOrganization()
    {
        var mod = InstalledMod.Invalid with { CategoryId = "escp", MatchedRepoName = "Example" };
        Assert.Equal($"{ModCategories.Escp.OrgUrl}/Example", ModRepository.GetWebUrl(mod, null));
        Assert.Null(ModRepository.GetWebUrl(mod with { MatchedRepoName = null }, null));
        Assert.Null(ModRepository.GetWebUrl(InstalledMod.Invalid with { RemoteUrl = "https://other.example/org/mod" }, null));
    }

    [Fact]
    public void CliReportsMissingFoldersAndLaunchFailures()
    {
        var mod = InstalledMod.Invalid;
        string? opened = null;
        Assert.Contains("Folder not found", InteractiveMenu.TryOpen(mod, null, path => opened = path));
        Assert.Null(opened);
        const string url = "https://github.com/org/mod";
        Assert.Null(InteractiveMenu.TryOpen(mod, url, path => opened = path));
        Assert.Equal(url, opened);
        Assert.Contains("no handler", InteractiveMenu.TryOpen(mod, url, _ => throw new IOException("no handler")));
    }
}
