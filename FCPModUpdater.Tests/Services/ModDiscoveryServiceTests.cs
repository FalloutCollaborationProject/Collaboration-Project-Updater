using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FCPModUpdater.Tests.Services;

public class DetermineStatusTests
{
    [Fact]
    public void DetachedHead_ReturnsUnknown()
    {
        Assert.Equal(ModStatus.Unknown, ModDiscoveryService.DetermineStatus(0, 0, false, null));
    }

    [Fact]
    public void UpToDate_ReturnsUpToDate()
    {
        Assert.Equal(ModStatus.UpToDate, ModDiscoveryService.DetermineStatus(0, 0, false, "main"));
    }

    [Fact]
    public void LocalChanges_TrumpsEverything()
    {
        Assert.Equal(ModStatus.LocalChanges, ModDiscoveryService.DetermineStatus(5, 3, true, "main"));
    }

    [Fact]
    public void BehindOnly_ReturnsBehind()
    {
        Assert.Equal(ModStatus.Behind, ModDiscoveryService.DetermineStatus(3, 0, false, "main"));
    }

    [Fact]
    public void AheadOnly_ReturnsAhead()
    {
        Assert.Equal(ModStatus.Ahead, ModDiscoveryService.DetermineStatus(0, 2, false, "main"));
    }

    [Fact]
    public void Diverged_ReturnsDiverged()
    {
        Assert.Equal(ModStatus.Diverged, ModDiscoveryService.DetermineStatus(3, 2, false, "main"));
    }

    [Fact]
    public void LocalChangesAndBehind_ReturnsLocalChanges()
    {
        Assert.Equal(ModStatus.LocalChanges, ModDiscoveryService.DetermineStatus(3, 0, true, "main"));
    }

    [Fact]
    public void LocalChangesAndDiverged_ReturnsLocalChanges()
    {
        Assert.Equal(ModStatus.LocalChanges, ModDiscoveryService.DetermineStatus(3, 2, true, "main"));
    }

    [Fact]
    public void DetachedHeadWithChanges_ReturnsUnknown()
    {
        // null branch check comes first
        Assert.Equal(ModStatus.Unknown, ModDiscoveryService.DetermineStatus(0, 0, true, null));
    }
}

public class DiscoverModsAsyncTests : IDisposable
{
    private readonly string _tempDir;
    private readonly IGitService _gitService;
    private readonly IGitHubApiService _gitHubApiService;
    private readonly ModDiscoveryService _service;

    public DiscoverModsAsyncTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"fcp_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _gitService = Substitute.For<IGitService>();
        _gitHubApiService = Substitute.For<IGitHubApiService>();
        _service = new ModDiscoveryService(_gitService, _gitHubApiService);
    }

    void IDisposable.Dispose()
    {
        GC.SuppressFinalize(this);
        
        if (Directory.Exists(_tempDir))
            GitService.DeleteDirectory(_tempDir);
    }

    private void CreateModFolder(string name)
    {
        Directory.CreateDirectory(Path.Combine(_tempDir, name));
    }

    private static RemoteRepo MakeRepo(string name)
    {
        return new RemoteRepo(
            Name: name, 
            CloneUrl: $"https://github.com/FalloutCollaborationProject/{name}.git",
            DefaultBranch: "main", 
            Description: null, 
            HtmlUrl: $"https://github.com/FalloutCollaborationProject/{name}",
            Topics: ["rimworld-mod"]);
    }

    [Fact]
    public async Task RefreshInspectsOnlyExistingChangedTargetsAndReusesCatalog()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        CreateModFolder("Keep");
        CreateModFolder("Remove");
        var catalog = new RepositoryCatalog([MakeRepo("Keep"), MakeRepo("Remove"), MakeRepo("Added")]);
        _gitHubApiService.GetCatalogAsync(false, ct).Returns(catalog);
        ModScanResult original = await _service.DiscoverModsAsync(_tempDir, ct: ct);
        _gitService.ClearReceivedCalls();
        string added = Path.Combine(_tempDir, "Added");
        string removed = Path.Combine(_tempDir, "Remove");
        Directory.Delete(removed);
        CreateModFolder("Added");
        ModScanResult next = await _service.RefreshModsAsync(original,
        [
            ModOperationResult.Done(added, ModChangeKind.Added),
            ModOperationResult.Done(added),
            ModOperationResult.Done(removed, ModChangeKind.Removed),
            ModOperationResult.Failed(original.Mods[0].Path, "cancelled", ModChangeKind.None)
        ], ct);
        Assert.Equal(["Added", "Keep"], next.Mods.Select(m => m.Name));
        Assert.Same(original.Mods[0], next.Mods[1]);
        Assert.Same(catalog, next.Catalog);
        Assert.Equal(original.CompletedAt, next.CompletedAt);
        await _gitHubApiService.Received(1).GetCatalogAsync(false, ct);
        await _gitService.Received(1).IsGitRepositoryAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _gitService.Received().IsGitRepositoryAsync(added, Arg.Any<CancellationToken>());
        Assert.Same(next, await _service.RefreshModsAsync(next, [], ct));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RefreshFallsBackForUnknownScopeOrOutsidePath(bool outside)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        _gitHubApiService.GetCatalogAsync(false, ct).Returns(new RepositoryCatalog([]));
        ModScanResult snapshot = await _service.DiscoverModsAsync(_tempDir, ct: ct);
        var change = ModOperationResult.Done(outside ? Path.GetTempPath() : Path.Combine(_tempDir, "mod"))
            with { RequiresFullScan = !outside };
        await _service.RefreshModsAsync(snapshot, [change], ct);
        await _gitHubApiService.Received(2).GetCatalogAsync(false, ct);
        await _gitService.DidNotReceiveWithAnyArgs().IsGitRepositoryAsync(default!, ct);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RefreshAfterUpdateRechecksLocalStateWithoutAnotherFetch(bool online)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        CreateModFolder("Weapons");
        CreateModFolder("Other");
        _gitHubApiService.GetCatalogAsync(false, ct).Returns(new RepositoryCatalog([]));
        _gitService.IsGitRepositoryAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        _gitService.GetRemoteUrlAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("https://github.com/FalloutCollaborationProject/Weapons.git");
        _gitService.GetCurrentBranchAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("main");
        _gitService.FetchAsync(Arg.Any<string>(), ct: Arg.Any<CancellationToken>())
            .Returns(new GitOperationResult(false, 128, "old error"));
        _gitService.GetCommitDifferenceAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new CommitDifferenceResult(1, 0));
        ModScanResult initial = await _service.DiscoverModsAsync(_tempDir, ct: ct);
        await _gitService.Received(2).FetchAsync(Arg.Any<string>(), ct: Arg.Any<CancellationToken>());
        InstalledMod target = initial.Mods.Single(m => m.Name == "Weapons");
        var fetch = new GitOperationResult(online, online ? 0 : 128, online ? null : "offline");
        _gitService.FetchAsync(target.Path, ct: ct).Returns(fetch);
        _gitService.PullAsync(target.Path, ct: ct).Returns(new GitOperationResult(true, 0, null));
        _gitService.GetCommitDifferenceAsync(target.Path, Arg.Any<CancellationToken>())
            .Returns(new CommitDifferenceResult(online ? 0 : 1, 0));
        _gitService.ClearReceivedCalls();

        var operations = new ModOperationService(_gitService, _gitHubApiService);
        ModOperationResult update = await operations.UpdateAsync(target, ct: ct);
        ModScanResult next = await _service.RefreshModsAsync(initial, [update], ct);
        InstalledMod inspected = next.Mods.Single(m => m.Name == "Weapons");
        Assert.Equal(online ? ModStatus.UpToDate : ModStatus.Behind, inspected.Status);
        Assert.Equal(fetch.Error, inspected.FetchError?.Error);
        Assert.Same(initial.Mods[0], next.Mods[0]);
        await _gitService.Received(1).FetchAsync(Arg.Any<string>(), ct: Arg.Any<CancellationToken>());
        await _gitService.Received(1).IsGitRepositoryAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _gitService.Received(1).IsGitRepositoryAsync(target.Path, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NonExistentDirectory_ReturnsEmpty()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        IReadOnlyList<InstalledMod> result = (await _service.DiscoverModsAsync("/nonexistent/path/xyz", ct: token)).Mods;
        Assert.Empty(result);
    }

    [Fact]
    public async Task NonGitFolderMatchingOrg_ReturnsNonGitMod()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        CreateModFolder("FCP-Weapons");
        _gitHubApiService.GetCatalogAsync(false, Arg.Any<CancellationToken>())
            .Returns(new RepositoryCatalog([MakeRepo("FCP-Weapons")]));
        _gitService.IsGitRepositoryAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);

        IReadOnlyList<InstalledMod> result = (await _service.DiscoverModsAsync(_tempDir, ct: token)).Mods;

        Assert.Single(result);
        Assert.Equal("FCP-Weapons", result[0].Name);
        Assert.Equal(ModSource.Local, result[0].Source);
        Assert.Equal(ModStatus.NonGit, result[0].Status);
    }

    [Fact]
    public async Task MatchedRepoTopics_AreCarriedOntoTheMod()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        CreateModFolder("FCP-Weapons-main");
        _gitHubApiService.GetCatalogAsync(false, Arg.Any<CancellationToken>())
            .Returns(new RepositoryCatalog([MakeRepo("FCP-Weapons") with { Topics = ["rimworld-mod", ModCatalog.NotRecommendedTopic] }]));
        _gitService.IsGitRepositoryAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);

        IReadOnlyList<InstalledMod> result = (await _service.DiscoverModsAsync(_tempDir, ct: token)).Mods;

        Assert.Contains(ModCatalog.NotRecommendedTopic, Assert.Single(result).Topics);
    }

    [Fact]
    public async Task NonGitFolderNotMatching_ReturnsEmpty()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        CreateModFolder("SomeRandomMod");
        _gitHubApiService.GetCatalogAsync(false, Arg.Any<CancellationToken>())
            .Returns(new RepositoryCatalog([MakeRepo("FCP-Weapons")]));
        _gitService.IsGitRepositoryAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);

        IReadOnlyList<InstalledMod> result = (await _service.DiscoverModsAsync(_tempDir, ct: token)).Mods;
        Assert.Empty(result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("missing origin/main")]
    public async Task GitRepoWithFcpRemote_ReturnsFullMod(string? diagnostic)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        CreateModFolder("FCP-Weapons");
        _gitHubApiService.GetCatalogAsync(false, Arg.Any<CancellationToken>())
            .Returns(new RepositoryCatalog([MakeRepo("FCP-Weapons")]));
        _gitService.IsGitRepositoryAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        _gitService.GetRemoteUrlAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("https://github.com/FalloutCollaborationProject/FCP-Weapons.git");
        _gitService.GetCurrentBranchAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("main");
        _gitService.GetCurrentCommitAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new GitCommitInfo("abc123", "abc1", "Init", "Author", DateTimeOffset.UtcNow));
        _gitService.HasLocalChangesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        _gitService.FetchAsync(Arg.Any<string>(), Arg.Any<IProgress<string>>(), Arg.Any<CancellationToken>())
            .Returns(new GitOperationResult(true, 0, null));
        _gitService.GetCommitDifferenceAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new CommitDifferenceResult(0, 0) { Error = diagnostic });

        IReadOnlyList<InstalledMod> result = (await _service.DiscoverModsAsync(_tempDir, ct: token)).Mods;

        Assert.Single(result);
        Assert.Equal(ModSource.Git, result[0].Source);
        Assert.Equal(diagnostic is null ? ModStatus.UpToDate : ModStatus.Error, result[0].Status);
        Assert.Equal(diagnostic, result[0].ErrorMessage);
        Assert.Null(result[0].FetchError);
    }

    [Fact]
    public async Task GitRepoWhoseFetchFails_KeepsStatusAndRecordsFetchError()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        CreateModFolder("FCP-Weapons");
        _gitHubApiService.GetCatalogAsync(false, Arg.Any<CancellationToken>())
            .Returns(new RepositoryCatalog([MakeRepo("FCP-Weapons")]));
        _gitService.IsGitRepositoryAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        _gitService.GetRemoteUrlAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("https://github.com/FalloutCollaborationProject/FCP-Weapons.git");
        _gitService.GetCurrentBranchAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("main");
        _gitService.FetchAsync(Arg.Any<string>(), Arg.Any<IProgress<string>>(), Arg.Any<CancellationToken>())
            .Returns(new GitOperationResult(false, 128, "fatal: Could not resolve host: github.com"));
        _gitService.GetCommitDifferenceAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new CommitDifferenceResult(0, 0));

        IReadOnlyList<InstalledMod> result = (await _service.DiscoverModsAsync(_tempDir, ct: token)).Mods;

        InstalledMod mod = Assert.Single(result);
        Assert.Equal(ModStatus.UpToDate, mod.Status);
        Assert.Equal(128, mod.FetchError?.ExitCode);
        Assert.Equal("fatal: Could not resolve host: github.com", mod.FetchError?.Error);
    }

    [Fact]
    public async Task GitRepoWithNoRemote_MatchesOrg_ReturnsError()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        CreateModFolder("FCP-Weapons");
        _gitHubApiService.GetCatalogAsync(false, Arg.Any<CancellationToken>())
            .Returns(new RepositoryCatalog([MakeRepo("FCP-Weapons")]));
        _gitService.IsGitRepositoryAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        _gitService.GetRemoteUrlAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((string?)null);

        IReadOnlyList<InstalledMod> result = (await _service.DiscoverModsAsync(_tempDir, ct: token)).Mods;

        Assert.Single(result);
        Assert.Equal(ModStatus.Error, result[0].Status);
        Assert.Contains("no remote", result[0].ErrorMessage!);
    }

    [Fact]
    public async Task GitRepoNonFcpRemote_FolderMatchesOrg_ReturnsFullMod()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        CreateModFolder("FCP-Weapons");
        _gitHubApiService.GetCatalogAsync(false, Arg.Any<CancellationToken>())
            .Returns(new RepositoryCatalog([MakeRepo("FCP-Weapons")]));
        _gitService.IsGitRepositoryAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        _gitService.GetRemoteUrlAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("https://github.com/SomeUser/FCP-Weapons.git");
        _gitService.GetCurrentBranchAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("main");
        _gitService.GetCurrentCommitAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new GitCommitInfo("abc123", "abc1", "Init", "Author", DateTimeOffset.UtcNow));
        _gitService.HasLocalChangesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        _gitService.FetchAsync(Arg.Any<string>(), Arg.Any<IProgress<string>>(), Arg.Any<CancellationToken>())
            .Returns(new GitOperationResult(true, 0, null));
        _gitService.GetCommitDifferenceAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new CommitDifferenceResult(0, 0));

        IReadOnlyList<InstalledMod> result = (await _service.DiscoverModsAsync(_tempDir, ct: token)).Mods;
        Assert.Single(result);
        Assert.Equal(ModSource.Git, result[0].Source);
    }

    [Fact]
    public async Task GitRepoNonFcpRemote_NoMatch_ReturnsEmpty()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        CreateModFolder("SomeRandomMod");
        _gitHubApiService.GetCatalogAsync(false, Arg.Any<CancellationToken>())
            .Returns(new RepositoryCatalog([MakeRepo("FCP-Weapons")]));
        _gitService.IsGitRepositoryAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        _gitService.GetRemoteUrlAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("https://github.com/SomeUser/SomeRandomMod.git");

        IReadOnlyList<InstalledMod> result = (await _service.DiscoverModsAsync(_tempDir, ct: token)).Mods;
        Assert.Empty(result);
    }

    [Fact]
    public async Task GitOperationThrows_ReturnsErrorMod()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        CreateModFolder("FCP-Weapons");
        _gitHubApiService.GetCatalogAsync(false, Arg.Any<CancellationToken>())
            .Returns(new RepositoryCatalog([MakeRepo("FCP-Weapons")]));
        _gitService.IsGitRepositoryAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        _gitService.GetRemoteUrlAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("https://github.com/FalloutCollaborationProject/FCP-Weapons.git");
        _gitService.GetCurrentBranchAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("git broke"));
        _gitService.GetCurrentCommitAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new GitCommitInfo("abc123", "abc1", "Init", "Author", DateTimeOffset.UtcNow));
        _gitService.HasLocalChangesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        _gitService.FetchAsync(Arg.Any<string>(), Arg.Any<IProgress<string>>(), Arg.Any<CancellationToken>())
            .Returns(new GitOperationResult(true, 0, null));

        IReadOnlyList<InstalledMod> result = (await _service.DiscoverModsAsync(_tempDir, ct: token)).Mods;

        Assert.Single(result);
        Assert.Equal(ModStatus.Error, result[0].Status);
        Assert.Contains("git broke", result[0].ErrorMessage!);
    }

    [Fact]
    public async Task MultipleMods_SortedByName()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        CreateModFolder("FCP-Zebra");
        CreateModFolder("FCP-Alpha");
        CreateModFolder("FCP-Middle");
        _gitHubApiService.GetCatalogAsync(false, Arg.Any<CancellationToken>())
            .Returns(new RepositoryCatalog([MakeRepo("FCP-Zebra"), MakeRepo("FCP-Alpha"), MakeRepo("FCP-Middle")]));
        _gitService.IsGitRepositoryAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);

        IReadOnlyList<InstalledMod> result = (await _service.DiscoverModsAsync(_tempDir, ct: token)).Mods;

        Assert.Equal(3, result.Count);
        Assert.Equal("FCP-Alpha", result[0].Name);
        Assert.Equal("FCP-Middle", result[1].Name);
        Assert.Equal("FCP-Zebra", result[2].Name);
    }

    [Fact]
    public async Task StatusCorrectlyComputed_Behind()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        CreateModFolder("FCP-Weapons");
        _gitHubApiService.GetCatalogAsync(false, Arg.Any<CancellationToken>())
            .Returns(new RepositoryCatalog([MakeRepo("FCP-Weapons")]));
        _gitService.IsGitRepositoryAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        _gitService.GetRemoteUrlAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("https://github.com/FalloutCollaborationProject/FCP-Weapons.git");
        _gitService.GetCurrentBranchAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("main");
        _gitService.GetCurrentCommitAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new GitCommitInfo("abc123", "abc1", "Init", "Author", DateTimeOffset.UtcNow));
        _gitService.HasLocalChangesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        _gitService.FetchAsync(Arg.Any<string>(), Arg.Any<IProgress<string>>(), Arg.Any<CancellationToken>())
            .Returns(new GitOperationResult(true, 0, null));
        _gitService.GetCommitDifferenceAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new CommitDifferenceResult(3, 0));

        IReadOnlyList<InstalledMod> result = (await _service.DiscoverModsAsync(_tempDir, ct: token)).Mods;

        Assert.Single(result);
        Assert.Equal(ModStatus.Behind, result[0].Status);
        Assert.Equal(3, result[0].CommitsBehind);
    }
}

public class RepoNameFromUrlTests
{
    [Theory]
    [InlineData("https://github.com/FalloutCollaborationProject/FCP-Core.git", "FCP-Core")]
    [InlineData("https://github.com/FalloutCollaborationProject/FCP-Core/", "FCP-Core")]
    [InlineData("git@github.com:FalloutCollaborationProject/FCP-Core.git", "FCP-Core")]
    [InlineData("", null)]
    public void ExtractsRepoName(string url, string? expected) =>
        Assert.Equal(expected, ModDiscoveryService.RepoNameFromUrl(url));
}
