using FCPModUpdater.Commands.Settings;
using FCPModUpdater.Settings;
using NSubstitute;

namespace FCPModUpdater.Tests.Commands;

public class UpdateCommandFilterTests
{
    private static InstalledMod MakeMod(ModSource source, ModStatus status) =>
        new InstalledMod
    {
        Name = "TestMod",
        Path = "/test",
        Source = source,
        Status = status
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ComparisonFailureReturnsNonzeroEvenWithSuccessfulUpdates(bool includeUpdate)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var git = Substitute.For<IGitService>();
        var discovery = Substitute.For<IModDiscoveryService>();
        using var client = new HttpClient();
        var store = SettingsStore.InMemory(new AppSettings { CheckForUpdatesOnLaunch = false });
        var command = new UpdateCommand(new ModOperationService(git, Substitute.For<IGitHubApiService>()), discovery, new UpdateCheckService(client), store);
        var directory = new DirectoryInfo(Path.GetTempPath());
        var mods = new List<InstalledMod>
        {
            MakeMod(ModSource.Git, ModStatus.Error) with { ErrorMessage = "missing [origin/main]" }
        };
        if (includeUpdate)
        {
            mods.Add(MakeMod(ModSource.Git, ModStatus.Behind) with { Name = "healthy", Path = "healthy" });
            git.FetchAsync("healthy", ct: ct).Returns(new GitOperationResult(true, 0, null));
            git.PullAsync("healthy", ct: ct).Returns(new GitOperationResult(true, 0, null));
            git.GetCommitDifferenceAsync("healthy", ct).Returns(new CommitDifferenceResult(0, 0));
        }

        discovery.DiscoverModsAsync(directory.FullName, ct: ct).Returns(new ModScanResult(directory.FullName,
            null, default, mods, new RepositoryCatalog([]), DateTimeOffset.UtcNow));
        int exit = await command.ExecuteAsync(null!, new UpdateSettings { ModDirectory = directory }, ct);
        Assert.Equal(1, exit);
        if (includeUpdate)
            await git.Received().PullAsync("healthy", ct: ct);
    }

    [Fact]
    public void BehindAndGit_Included()
    {
        var mods = new[] { MakeMod(ModSource.Git, ModStatus.Behind) };
        var result = UpdateCommand.GetUpdateableMods(mods);
        Assert.Single(result);
    }

    [Fact]
    public void UpToDateAndGit_Excluded()
    {
        var mods = new[] { MakeMod(ModSource.Git, ModStatus.UpToDate) };
        var result = UpdateCommand.GetUpdateableMods(mods);
        Assert.Empty(result);
    }

    [Fact]
    public void BehindAndLocal_Excluded()
    {
        var mods = new[] { MakeMod(ModSource.Local, ModStatus.Behind) };
        var result = UpdateCommand.GetUpdateableMods(mods);
        Assert.Empty(result);
    }

    [Fact]
    public void MixedStatuses_OnlyBehindGitReturned()
    {
        var mods = new[]
        {
            MakeMod(ModSource.Git, ModStatus.Behind),
            MakeMod(ModSource.Git, ModStatus.Ahead),
            MakeMod(ModSource.Git, ModStatus.Diverged),
            MakeMod(ModSource.Git, ModStatus.UpToDate),
            MakeMod(ModSource.Git, ModStatus.Error),
            MakeMod(ModSource.Git, ModStatus.LocalChanges),
            MakeMod(ModSource.Git, ModStatus.NonGit),
            MakeMod(ModSource.Git, ModStatus.Unknown),
        };

        var result = UpdateCommand.GetUpdateableMods(mods);
        Assert.Single(result);
        Assert.Equal(ModStatus.Behind, result[0].Status);
    }

    [Fact]
    public void EmptyList_ReturnsEmpty()
    {
        var result = UpdateCommand.GetUpdateableMods([]);
        Assert.Empty(result);
    }

    [Fact]
    public void MultipleBehind_AllReturned()
    {
        var mods = new[]
        {
            MakeMod(ModSource.Git, ModStatus.Behind),
            MakeMod(ModSource.Git, ModStatus.Behind),
            MakeMod(ModSource.Git, ModStatus.Behind),
        };

        var result = UpdateCommand.GetUpdateableMods(mods);
        Assert.Equal(3, result.Count);
    }

    [Fact]
    public void NonGitWithBehindStatus_Excluded()
    {
        var mods = new[] { MakeMod(ModSource.Local, ModStatus.NonGit) };
        var result = UpdateCommand.GetUpdateableMods(mods);
        Assert.Empty(result);
    }

    [Fact]
    public void ErrorMods_Excluded()
    {
        var mods = new[] { MakeMod(ModSource.Git, ModStatus.Error) };
        var result = UpdateCommand.GetUpdateableMods(mods);
        Assert.Empty(result);
    }
}
