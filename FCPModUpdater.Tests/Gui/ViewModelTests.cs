using FCPModUpdater.Gui.Services;
using FCPModUpdater.Gui.ViewModels;
using FCPModUpdater.Settings;
using NSubstitute;

namespace FCPModUpdater.Tests.Gui;

/// <summary>
/// Builds a shell over substituted services; everything "posted to the UI thread" runs inline.
/// </summary>
internal sealed class ShellFixture
{
    public IGitService Git { get; } = Substitute.For<IGitService>();
    public IGitHubApiService GitHub { get; } = Substitute.For<IGitHubApiService>();
    public IModDiscoveryService Discovery { get; } = Substitute.For<IModDiscoveryService>();
    public GitOutputLog Log { get; } = new(action => action());
    public List<InstalledMod> Mods { get; } = [];
    public List<RemoteRepo> Repos { get; } = [];
    public MainWindowViewModel Shell { get; }

    public FCPModUpdater.Settings.SettingsStore Settings { get; }

    public ShellFixture(string? modsDirectory, FCPModUpdater.Settings.SettingsStore? settings = null,
        IAppUpdater? appUpdater = null, IChangelogService? changelog = null)
    {
        Settings = settings ?? FCPModUpdater.Settings.SettingsStore.InMemory();
        Discovery.DiscoverModsAsync(Arg.Any<string>(), Arg.Any<IProgress<string>?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                string directory = call.Arg<string>();
                var (version, source) = GameVersionService.Resolve(directory, Settings.Current);
                return new ModScanResult(directory, version, source, Mods.ToArray(),
                    new RepositoryCatalog(Repos.ToArray()), DateTimeOffset.UtcNow);
            });
        Discovery.RefreshModsAsync(Arg.Any<ModScanResult>(), Arg.Any<IReadOnlyList<ModOperationResult>>(),
            Arg.Any<CancellationToken>()).Returns(call => call.Arg<ModScanResult>() with { Mods = Mods.ToArray() });
        GitHub.GetOrganizationReposAsync(Arg.Any<CancellationToken>()).Returns(_ => Repos.ToList());
        GitHub.Categories.Returns(ModCategories.BuiltIn);
        Git.GetIncomingCommitsAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([]);

        var updateCheck = new UpdateCheckService(new HttpClient(new OfflineHandler())
            { BaseAddress = new Uri("https://api.github.invalid") });

        Shell = new MainWindowViewModel(new ModOperationService(Git, GitHub), Git, GitHub, Discovery, updateCheck, new PathDiscoveryService(), Log,
            new StartupOptions(modsDirectory), action => action(), () => Task.FromResult(true),
            settings: Settings, gitInfo: () => Task.FromResult<(string?, string?)>(("git version 2.47.1", "/usr/bin/git")),
            appUpdater: appUpdater, changelog: changelog);
    }

    public static InstalledMod GitMod(string name, ModStatus status, string directory, int behind = 0,
        bool dirty = false) => new()
    {
        Name = name,
        Path = Path.Combine(directory, name),
        Source = ModSource.Git,
        Branch = "main",
        CurrentCommit = new GitCommitInfo("aaaaaaa1111", "aaaaaaa", "msg", "kaz", DateTimeOffset.UtcNow),
        Status = status,
        CommitsBehind = behind,
        HasLocalChanges = dirty
    };

    public static InstalledMod LocalMod(string name, string repo, string directory) => new()
    {
        Name = name,
        Path = Path.Combine(directory, name),
        Source = ModSource.Local,
        Status = ModStatus.NonGit,
        MatchedRepoName = repo
    };

    private sealed class OfflineHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new HttpRequestException("offline");
    }
}

public sealed class ViewModelTests : IDisposable
{
    [Fact]
    public async Task InstallShowsScanProgressUntilRepositoriesArrive()
    {
        var pending = new TaskCompletionSource<ModScanResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _f.Discovery.DiscoverModsAsync(default!, ct: TestContext.Current.CancellationToken).ReturnsForAnyArgs(pending.Task);
        var install = _f.Shell.Install;
        var startup = _f.Shell.InitializeAsync();

        Assert.Contains("Checking", install.Subheading);
        Assert.Contains("Checking", install.EmptyText);
        pending.SetResult(new ModScanResult(_f.Shell.ModsDirectory!, null, default, [],
            new RepositoryCatalog([Repo("New")]), DateTimeOffset.UtcNow));
        await startup;

        Assert.Contains("1 not installed", install.Subheading);
        Assert.Single(install.Repos);
    }

    [Fact]
    public void PanelChoicesRoundTripAcrossLaunchesWithOlderSettings()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, """{"CheckForUpdatesOnLaunch":false}""");
        ShellFixture Launch() => new(null, new SettingsStore(path));

        var shell = Launch().Shell;
        Assert.False(shell.IsNavigationCollapsed);
        Assert.True(shell.ShowDetails);
        Assert.True(shell.Installed.IsDockOpen);
        shell.ToggleNavigationCommand.Execute(null);
        shell.ToggleDetailsCommand.Execute(null);
        shell.Installed.ToggleDockCommand.Execute(null);

        var next = Launch().Shell;
        Assert.True(next.IsNavigationCollapsed);
        Assert.False(next.ShowDetails);
        Assert.False(next.Installed.IsDockOpen);
        next.Installed.ShowProblemsTabCommand.Execute(null);
        Assert.True(next.Installed.ShowProblems);
        var reopened = Launch().Shell;
        Assert.True(reopened.Installed.IsDockOpen);
        Assert.True(reopened.IsNavigationCollapsed);
        Assert.False(reopened.ShowDetails);
        reopened.ToggleDetailsCommand.Execute(null);
        reopened.ToggleNavigationCommand.Execute(null);

        var restored = Launch();
        Assert.False(restored.Shell.IsNavigationCollapsed);
        Assert.True(restored.Shell.ShowDetails);
        Assert.False(restored.Settings.Current.CheckForUpdatesOnLaunch);
    }

    [Fact]
    public void PanelChangesRemainUsableWhenSettingsCannotBeWritten()
    {
        var file = Path.Combine(_dir, "file");
        File.WriteAllText(file, "");
        var shell = new ShellFixture(null, new SettingsStore(Path.Combine(file, "settings.json"))).Shell;
        shell.ToggleNavigationCommand.Execute(null);
        Assert.True(shell.IsNavigationCollapsed);
        Assert.Contains("Could not save panel settings", shell.ScanError);
    }

    [Fact]
    public void NarrowWindowPrioritizesTableWithoutLosingPanelChoices()
    {
        var fixture = new ShellFixture(null);
        var shell = fixture.Shell;
        shell.SetWindowWidth(980);
        Assert.False(fixture.Settings.Current.DetailsCollapsed);
        Assert.False(shell.ShowDetails);
        shell.SetWindowWidth(1280);
        Assert.True(shell.ShowDetails);
        shell.SetWindowWidth(980);
        shell.ToggleDetailsCommand.Execute(null);
        Assert.True(shell.IsNavigationCollapsed);
        Assert.True(shell.ShowDetails);
        shell.Installed.ToggleDockCommand.Execute(null);
        Assert.False(fixture.Settings.Current.NavigationCollapsed);
        Assert.False(fixture.Settings.Current.DetailsCollapsed);
        shell.ToggleDetailsCommand.Execute(null);
        Assert.True(fixture.Settings.Current.DetailsCollapsed);
        shell.SetWindowWidth(1280);
        Assert.False(shell.ShowDetails);
        Assert.False(shell.IsNavigationCollapsed);
    }

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"fcp_gui_test_{Guid.NewGuid():N}");
    private readonly ShellFixture _f;

    public ViewModelTests()
    {
        Directory.CreateDirectory(_dir);
        _f = new ShellFixture(_dir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            GitService.DeleteDirectory(_dir);
    }

    private static RemoteRepo Repo(string name, bool notRecommended = false) =>
        new(name, $"https://github.com/FalloutCollaborationProject/{name}.git", "main", "desc", "",
            notRecommended ? ["rimworld-mod", ModCatalog.NotRecommendedTopic] : ["rimworld-mod"]);

    [Theory]
    [InlineData("fcp-tools", "FCP", true)]
    [InlineData("ESCP-Tools", "escp", true)]
    [InlineData("FCP-Tools", "escp", false)]
    [InlineData("Extra-Tools", "fcp", false)]
    public void ToolsBadgeRequiresMatchingRepository(string name, string category, bool expected)
        => Assert.Equal(expected, ModCatalog.IsToolsMod(name, category));

    [Fact]
    public async Task ToolsLeadDesktopListsAfterFilteringAndRefresh()
    {
        _f.Mods.AddRange([
            ShellFixture.GitMod("A", ModStatus.UpToDate, _dir),
            ShellFixture.GitMod("Renamed", ModStatus.UpToDate, _dir) with
            {
                RemoteUrl = "https://github.com/ElderScrollsCollaborationProject/ESCP-Tools.git",
                CategoryId = "escp"
            },
            ShellFixture.LocalMod("Archive", "FCP-Tools", _dir)
        ]);
        await _f.Shell.InitializeAsync();
        var installed = _f.Shell.Installed;
        installed.SearchText = "Renamed";
        Assert.True(Assert.Single(installed.Rows).IsTools);
        installed.SearchText = "";
        installed.OnModsChanged();
        Assert.Equal(["Renamed", "Archive", "A"], installed.Rows.Select(r => r.Name));
        Assert.True(_f.Shell.Versions.Mods.First().IsTools);
        Assert.True(_f.Shell.Install.Locals.First().IsTools);
    }

    [Fact]
    public async Task ToolsLeadInstallCardsWithoutChangingRecommendation()
    {
        _f.Repos.AddRange([Repo("A"), Repo("FCP-Tools", notRecommended: true)]);
        await _f.Shell.InitializeAsync();
        var first = _f.Shell.Install.Repos.First();
        Assert.True(first.IsTools);
        Assert.True(first.NotRecommended);
    }

    [Fact]
    public async Task Initialize_WithoutGit_ShowsGitMissingAndDoesNotScan()
    {
        var shell = new MainWindowViewModel(new ModOperationService(_f.Git, _f.GitHub), _f.Git, _f.GitHub, _f.Discovery,
            new UpdateCheckService(new HttpClient()), new PathDiscoveryService(), _f.Log,
            new StartupOptions(_dir), action => action(), () => Task.FromResult(false));

        await shell.InitializeAsync();

        Assert.True(shell.GitMissing);
        Assert.IsType<GitMissingDialogViewModel>(shell.Dialog);
        Assert.False(shell.ShowPage);
        await _f.Discovery.DidNotReceiveWithAnyArgs()
            .DiscoverModsAsync(default!, default, false, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SettingsGitPath_Invalid_IsNotSaved()
    {
        _f.Shell.Settings.GitPathText = Path.Combine(_dir, "missing-git");
        await _f.Shell.Settings.CommitGitPathAsync();

        Assert.NotNull(_f.Shell.Settings.GitPathError);
        Assert.Null(_f.Settings.Current.GitPath);
    }

    [Fact]
    public async Task Scan_FillsTableChipsAndNavCounts()
    {
        _f.Mods.AddRange(
        [
            ShellFixture.GitMod("A", ModStatus.UpToDate, _dir),
            ShellFixture.GitMod("B", ModStatus.Behind, _dir, behind: 4),
            ShellFixture.GitMod("C", ModStatus.LocalChanges, _dir, dirty: true),
            ShellFixture.GitMod("D", ModStatus.Diverged, _dir, behind: 2),
            ShellFixture.LocalMod("E-main", "E", _dir)
        ]);
        _f.Repos.AddRange([Repo("A"), Repo("B"), Repo("New1"), Repo("New2")]);

        await _f.Shell.InitializeAsync();

        InstalledModsViewModel page = _f.Shell.Installed;
        Assert.Equal(5, page.Rows.Count);
        Assert.Equal([5, 1, 2, 1, 0], page.Chips.Select(c => c.Count));
        Assert.Equal(["5", "2", "1", ""], _f.Shell.NavItems.Select(n => n.Count));

        // Only the cleanly-behind mod is updateable, and it starts ticked like the CLI's pre-selection.
        Assert.Equal(1, page.CheckedCount);
        Assert.Equal("Update 1 mod", page.UpdateLabel);
        Assert.False(page.Rows.Single(r => r.Name == "D").CanUpdate);

        // The diverged mod is reported as a warning in the Problems tab.
        Assert.Equal(1, page.ProblemCount);
    }

    [Fact]
    public async Task FilterChipAndSearch_NarrowRows()
    {
        _f.Mods.AddRange(
        [
            ShellFixture.GitMod("FCP Core", ModStatus.UpToDate, _dir),
            ShellFixture.GitMod("FCP Ghouls", ModStatus.Behind, _dir, behind: 1),
            ShellFixture.GitMod("FCP Creatures", ModStatus.Behind, _dir, behind: 12)
        ]);
        await _f.Shell.InitializeAsync();
        InstalledModsViewModel page = _f.Shell.Installed;

        page.Chips[1].PickCommand.Execute(null);
        Assert.Equal(["FCP Creatures", "FCP Ghouls"], page.Rows.Select(r => r.Name).Order());

        page.SearchText = "ghoul";
        Assert.Equal("FCP Ghouls", Assert.Single(page.Rows).Name);
        Assert.Equal("FCP Ghouls", page.SelectedRow?.Name);
    }

    [Fact]
    public async Task FetchFailure_ShowsAsErrorBadge()
    {
        _f.Mods.Add(ShellFixture.GitMod("A", ModStatus.UpToDate, _dir) with
        {
            FetchError = new GitOperationResult(false, 128, "fatal: Could not resolve host")
        });
        await _f.Shell.InitializeAsync();

        ModRowViewModel row = Assert.Single(_f.Shell.Installed.Rows);
        Assert.Equal(StatusKind.Error, row.Badge.Kind);
        Assert.Equal("Fetch failed", row.Badge.Text);
        Assert.Equal("Last error · exit 128", row.ErrorTitle);
        Assert.Equal(1, _f.Shell.Installed.Chips[4].Count);
    }

    [Fact]
    public async Task OperationRefreshKeepsFullScanTimeAndSkipsUnchangedTargets()
    {
        await _f.Shell.InitializeAsync();
        var timestamp = _f.Shell.LastScanned;
        var mod = ShellFixture.GitMod("New", ModStatus.UpToDate, _dir);
        _f.Mods.Add(mod);
        await _f.Shell.RefreshModsAsync([ModOperationResult.Failed(mod.Path, "staging failed", ModChangeKind.None)]);
        Assert.Empty(_f.Shell.Mods);
        await _f.Shell.RefreshModsAsync([ModOperationResult.Done(mod.Path)]);
        Assert.Same(mod, Assert.Single(_f.Shell.Mods));
        Assert.Equal(timestamp, _f.Shell.LastScanned);
        await _f.Discovery.ReceivedWithAnyArgs(1).RefreshModsAsync(default!, default!, TestContext.Current.CancellationToken);
        await _f.Discovery.ReceivedWithAnyArgs(1).DiscoverModsAsync(default!, ct: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task UpdateDialog_RunsSelectedMods_AndSummarisesFailures()
    {
        InstalledMod good = ShellFixture.GitMod("Good", ModStatus.Behind, _dir, behind: 1);
        InstalledMod bad = ShellFixture.GitMod("Bad", ModStatus.Behind, _dir, behind: 1);
        _f.Mods.AddRange([good, bad]);
        await _f.Shell.InitializeAsync();

        var ok = new GitOperationResult(true, 0, null);
        _f.Git.FetchAsync(Arg.Any<string>(), Arg.Any<IProgress<string>?>(), Arg.Any<CancellationToken>()).Returns(ok);
        _f.Git.PullAsync(good.Path, Arg.Any<IProgress<string>?>(), Arg.Any<CancellationToken>()).Returns(ok);
        _f.Git.PullAsync(bad.Path, Arg.Any<IProgress<string>?>(), Arg.Any<CancellationToken>())
            .Returns(new GitOperationResult(false, 1, "error: local changes would be overwritten"));
        _f.Git.GetCommitDifferenceAsync(good.Path, Arg.Any<CancellationToken>()).Returns(new CommitDifferenceResult(0, 0));
        _f.Git.GetCommitDifferenceAsync(bad.Path, Arg.Any<CancellationToken>()).Returns(new CommitDifferenceResult(1, 0));
        _f.Git.GetCurrentCommitAsync(good.Path, Arg.Any<CancellationToken>())
            .Returns(new GitCommitInfo("bbbbbbb2222", "bbbbbbb", "new", "kaz", DateTimeOffset.UtcNow));

        _f.Shell.Installed.UpdateCheckedCommand.Execute(null);
        var dialog = Assert.IsType<OperationDialogViewModel>(_f.Shell.Dialog);
        Assert.True(dialog.IsReview);

        await dialog.StartAsync();

        Assert.True(dialog.IsResults);
        Assert.False(dialog.AllSucceeded);
        Assert.Equal("Updated 1 mod, 1 failed.", dialog.Summary);

        OperationItemViewModel goodItem = dialog.Items.Single(i => i.Name == "Good");
        Assert.Equal(ItemState.Done, goodItem.State);
        Assert.Equal("✓ Updated · aaaaaaa → bbbbbbb", goodItem.ResultText);

        OperationItemViewModel badItem = dialog.Items.Single(i => i.Name == "Bad");
        Assert.Equal(ItemState.Failed, badItem.State);
        Assert.Contains("local changes would be overwritten", badItem.Error);
        Assert.Equal([good.Path, bad.Path], dialog.Results.Select(r => r.Path));
        dialog.CloseCommand.Execute(null);
        for (int i = 0; i < 200 && _f.Shell.IsScanning; i++)
            await Task.Delay(10, TestContext.Current.CancellationToken);
        await _f.Discovery.Received(1).RefreshModsAsync(Arg.Any<ModScanResult>(), dialog.Results,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateDialog_CancelRemaining_SkipsQueuedMods()
    {
        // One at a time, so the second mod is still queued when the batch is cancelled.
        _f.Settings.Update(s => s with { UpdateParallelism = 1 });
        InstalledMod first = ShellFixture.GitMod("First", ModStatus.Behind, _dir, behind: 1);
        InstalledMod second = ShellFixture.GitMod("Second", ModStatus.Behind, _dir, behind: 1);
        _f.Mods.AddRange([first, second]);
        await _f.Shell.InitializeAsync();

        var gate = new TaskCompletionSource<GitOperationResult>();
        _f.Git.FetchAsync(first.Path, Arg.Any<IProgress<string>?>(), Arg.Any<CancellationToken>())
            .Returns(gate.Task);
        _f.Git.PullAsync(Arg.Any<string>(), Arg.Any<IProgress<string>?>(), Arg.Any<CancellationToken>())
            .Returns(new GitOperationResult(true, 0, null));
        _f.Git.GetCommitDifferenceAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new CommitDifferenceResult(0, 0));

        _f.Shell.ShowUpdateDialog([first, second]);
        var dialog = (OperationDialogViewModel)_f.Shell.Dialog!;

        Task run = dialog.StartAsync();
        dialog.CancelRemainingCommand.Execute(null);
        gate.SetResult(new GitOperationResult(true, 0, null));
        await run;

        Assert.Equal(ItemState.Done, dialog.Items[0].State);
        Assert.Equal(ItemState.Skipped, dialog.Items[1].State);
        Assert.Equal("Updated 1 mod, 1 skipped.", dialog.Summary);
        await _f.Git.DidNotReceive().FetchAsync(second.Path, Arg.Any<IProgress<string>?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateDialog_TwoOrMoreMods_RunInParallel_UpToTheSetting()
    {
        _f.Settings.Update(s => s with { UpdateParallelism = 2 });
        InstalledMod[] mods = Enumerable.Range(1, 4)
            .Select(i => ShellFixture.GitMod($"Mod{i}", ModStatus.Behind, _dir, behind: 1)).ToArray();
        _f.Mods.AddRange(mods);
        await _f.Shell.InitializeAsync();

        var running = 0;
        var peak = 0;
        var release = new TaskCompletionSource();
        var ok = new GitOperationResult(true, 0, null);
        _f.Git.FetchAsync(Arg.Any<string>(), Arg.Any<IProgress<string>?>(), Arg.Any<CancellationToken>())
            .Returns(async _ =>
            {
                var now = Interlocked.Increment(ref running);
                InterlockedMax(ref peak, now);
                await release.Task;
                Interlocked.Decrement(ref running);
                return ok;
            });
        _f.Git.PullAsync(Arg.Any<string>(), Arg.Any<IProgress<string>?>(), Arg.Any<CancellationToken>()).Returns(ok);
        _f.Git.GetCommitDifferenceAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new CommitDifferenceResult(0, 0));

        _f.Shell.ShowUpdateDialog(mods);
        var dialog = (OperationDialogViewModel)_f.Shell.Dialog!;
        Task run = dialog.StartAsync();

        await WaitUntilAsync(() => Volatile.Read(ref running) == 2);
        Assert.Equal(2, dialog.Items.Count(i => i.State == ItemState.Running));
        release.SetResult();
        await run;

        Assert.Equal(2, peak);
        Assert.All(dialog.Items, i => Assert.Equal(ItemState.Done, i.State));
        Assert.Equal("Updated 4 mods.", dialog.Summary);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        while ((seen = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, seen) != seen)
        {
        }
    }

    [Fact]
    public async Task OptionalMods_CancelPreservesChoices_ApplyUpdatesOnlyFilteredCards()
    {
        _f.Repos.AddRange([
            Repo("Example"),
            Repo("Extra") with { Topics = ["FCP-OPTIONAL"] },
            Repo("Hidden") with { Topics = ["fcp-optional"] },
            Repo("Excluded") with { Topics = ["fcp-optional", ModCatalog.NotRecommendedTopic] }
        ]);
        await _f.Shell.InitializeAsync();
        var page = _f.Shell.Install;
        var hidden = page.Repos.Single(c => c.Name == "Hidden");
        hidden.IsChecked = true;
        page.SearchText = "Ex";
        var excluded = page.Repos.Single(c => c.Name == "Excluded");
        Assert.True(excluded.IsOptional && excluded.NotRecommended);
        page.SelectAllRecommendedCommand.Execute(null);
        Assert.Equal(1, page.SelectedCount);
        var dialog = Assert.IsType<OptionalModsDialogViewModel>(_f.Shell.Dialog);
        var choice = Assert.Single(dialog.Choices);
        Assert.Equal("Extra", choice.Card.Name);
        Assert.False(choice.IsChecked);
        choice.IsChecked = true;
        Assert.Equal("1 optional mod selected", dialog.SelectionText);
        Assert.False(choice.Card.IsChecked);
        dialog.ApplyCommand.Execute(null);
        Assert.Null(_f.Shell.Dialog);
        Assert.Equal(2, page.SelectedCount);

        page.SelectAllRecommendedCommand.Execute(null);
        dialog = Assert.IsType<OptionalModsDialogViewModel>(_f.Shell.Dialog);
        Assert.True(Assert.Single(dialog.Choices).IsChecked);
        dialog.Choices[0].IsChecked = false;
        dialog.CancelCommand.Execute(null);
        Assert.Null(_f.Shell.Dialog);
        Assert.True(hidden.IsChecked);
        Assert.Equal(2, page.SelectedCount);
        Assert.False(excluded.IsChecked);
    }

    [Fact]
    public async Task Install_SelectAllRecommended_SkipsNotRecommended_AndClonesIntoModsFolder()
    {
        _f.Repos.AddRange([Repo("Chems"), Repo("Legacy", notRecommended: true), Repo("Vault")]);
        await _f.Shell.InitializeAsync();
        _f.Git.CloneAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IProgress<string>?>(),
            Arg.Any<IProgress<double>?>(), Arg.Any<CancellationToken>()).Returns((true, null));

        InstallViewModel page = _f.Shell.Install;
        Assert.Equal("3 mod repositories · 3 not installed", page.Subheading);
        Assert.False(page.ConfirmCommand.CanExecute(null));

        page.SelectAllRecommendedCommand.Execute(null);
        Assert.Equal("Install 2 mods", page.Cta);

        page.ConfirmCommand.Execute(null);
        var dialog = Assert.IsType<OperationDialogViewModel>(_f.Shell.Dialog);
        await WaitUntilAsync(() => dialog.IsResults);

        Assert.True(dialog.AllSucceeded);
        Assert.Equal("Installed 2 mods.", dialog.Summary);
        await _f.Git.Received(1).CloneAsync(Arg.Is<string>(u => u.EndsWith("/Chems.git")),
            Path.Combine(_dir, "Chems"), Arg.Any<IProgress<string>?>(), Arg.Any<IProgress<double>?>(),
            Arg.Any<CancellationToken>());
        await _f.Git.DidNotReceive().CloneAsync(Arg.Is<string>(u => u.Contains("Legacy")), Arg.Any<string>(),
            Arg.Any<IProgress<string>?>(), Arg.Any<IProgress<double>?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task InstallDialog_TwoOrMoreRepos_CloneInParallel_UpToTheSetting()
    {
        _f.Settings.Update(s => s with { UpdateParallelism = 2 });
        RemoteRepo[] repos = Enumerable.Range(1, 4).Select(i => Repo($"Mod{i}")).ToArray();
        _f.Repos.AddRange(repos);
        await _f.Shell.InitializeAsync();

        var running = 0;
        var peak = 0;
        var release = new TaskCompletionSource();
        _f.Git.CloneAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IProgress<string>?>(),
                Arg.Any<IProgress<double>?>(), Arg.Any<CancellationToken>())
            .Returns(async _ =>
            {
                var now = Interlocked.Increment(ref running);
                InterlockedMax(ref peak, now);
                await release.Task;
                Interlocked.Decrement(ref running);
                return (true, (string?)null);
            });

        _f.Shell.ShowInstallDialog(repos); // installs start without a review step
        var dialog = (OperationDialogViewModel)_f.Shell.Dialog!;

        await WaitUntilAsync(() => Volatile.Read(ref running) == 2);
        release.SetResult();
        await WaitUntilAsync(() => dialog.IsResults);

        Assert.Equal(2, peak);
        Assert.Equal("Installed 4 mods.", dialog.Summary);
    }

    [Fact]
    public async Task Uninstall_RequiresTypingDelete_ThenRemovesFolders()
    {
        InstalledMod mod = ShellFixture.GitMod("Doomed", ModStatus.UpToDate, _dir);
        Directory.CreateDirectory(mod.Path);
        File.WriteAllText(Path.Combine(mod.Path, "About.xml"), "<x/>");
        _f.Mods.Add(mod);
        await _f.Shell.InitializeAsync();

        _f.Shell.Installed.UninstallCommand.Execute(null);
        var dialog = Assert.IsType<UninstallDialogViewModel>(_f.Shell.Dialog);
        Assert.Equal("Uninstall 1 mod?", dialog.Title);

        dialog.ConfirmText = "delete";
        Assert.False(dialog.DeleteCommand.CanExecute(null));
        Assert.True(Directory.Exists(mod.Path));

        dialog.ConfirmText = "DELETE";
        Assert.True(dialog.DeleteCommand.CanExecute(null));
        dialog.DeleteCommand.Execute(null);

        Assert.False(Directory.Exists(mod.Path));
        Assert.Null(_f.Shell.Dialog);
    }

    [Fact]
    public async Task Versions_DirtyMod_NeedsAcknowledgement_ThenChecksOutBranch()
    {
        InstalledMod mod = ShellFixture.GitMod("Apparel", ModStatus.LocalChanges, _dir, dirty: true);
        _f.Mods.Add(mod);
        _f.Git.FetchAsync(Arg.Any<string>(), Arg.Any<IProgress<string>?>(), Arg.Any<CancellationToken>())
            .Returns(new GitOperationResult(true, 0, null));
        _f.Git.GetRemoteBranchInfoAsync(mod.Path, Arg.Any<CancellationToken>())
            .Returns([new GitBranchInfo("dev", null), new GitBranchInfo("main", null)]);
        _f.Git.CheckoutAsync(mod.Path, "dev", Arg.Any<CancellationToken>()).Returns(true);
        await _f.Shell.InitializeAsync();

        // Nothing is fetched until the page is opened.
        await _f.Git.DidNotReceive().GetRemoteBranchInfoAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());

        _f.Shell.OpenVersions(mod.Path);
        VersionsViewModel page = _f.Shell.Versions;
        await WaitUntilAsync(() => page.Branches.Count == 2);

        Assert.Equal(["main", "dev"], page.Branches.Select(b => b.Name)); // current branch first
        Assert.True(page.Branches[0].IsCurrent);

        page.SelectedBranch = page.Branches[1];
        Assert.Equal("Switch to dev", page.Cta);
        Assert.False(page.ApplyCommand.CanExecute(null));

        page.DirtyAcknowledged = true;
        Assert.True(page.ApplyCommand.CanExecute(null));
        await page.ApplyCommand.ExecuteAsync(null);

        await _f.Git.Received(1).CheckoutAsync(mod.Path, "dev", Arg.Any<CancellationToken>());
        Assert.False(page.ResultIsError);
        Assert.Equal("Switched to branch 'dev'.", page.ResultMessage);
        await _f.Git.Received(1).FetchAsync(mod.Path, ct: Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Versions_ManualHash_ChecksOutTrimmedHash_AndReportsFailure()
    {
        InstalledMod mod = ShellFixture.GitMod("Core", ModStatus.UpToDate, _dir);
        _f.Mods.Add(mod);
        _f.Git.CheckoutAsync(mod.Path, "3c7d2b8", Arg.Any<CancellationToken>()).Returns(false);
        await _f.Shell.InitializeAsync();

        _f.Shell.OpenVersions(mod.Path);
        VersionsViewModel page = _f.Shell.Versions;
        page.Tabs[2].PickCommand.Execute(null);
        Assert.False(page.ApplyCommand.CanExecute(null));

        page.ManualHash = "  3c7d2b8 ";
        await page.ApplyCommand.ExecuteAsync(null);

        await _f.Git.Received(1).CheckoutAsync(mod.Path, "3c7d2b8", Arg.Any<CancellationToken>());
        Assert.True(page.ResultIsError);
    }

    [Fact]
    public void ParseArgs_ReadsDirectoryOption()
    {
        Assert.Null(FCPModUpdater.Gui.App.ParseArgs([]).ModsDirectory);
        Assert.Equal(Path.GetFullPath("/x/Mods"), FCPModUpdater.Gui.App.ParseArgs(["-d", "/x/Mods"]).ModsDirectory);
        Assert.Equal(Path.GetFullPath("/x/Mods"),
            FCPModUpdater.Gui.App.ParseArgs(["--directory=/x/Mods"]).ModsDirectory);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(10, TestContext.Current.CancellationToken);

        Assert.True(condition(), "Timed out waiting for the view model.");
    }
}
