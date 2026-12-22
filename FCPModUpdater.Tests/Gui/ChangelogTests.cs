using FCPModUpdater.Gui.Services;
using NSubstitute;
using FCPModUpdater.Gui.ViewModels;
using FCPModUpdater.Settings;

namespace FCPModUpdater.Tests.Gui;

public class ChangelogTests
{
    private static readonly UpdateCheckResult Release = new("1.0.0", "99.0.0", "https://example.org",
        "v99.0.0", DateTimeOffset.UtcNow, false, ReleaseNotes: "### Fixed\n- Fallback");

    private sealed class Handler : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage
            {
                Content = new StringContent("## [99.0.0] - 2026-12-23\n### Added\n- New\n## [98.0.0] - 2026-12-22\nEarlier")
            });
        }
    }

    [Fact]
    public async Task HistoryIncludesSkippedReleasesAndWorksOffline()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var handler = new Handler();
            using var client = new HttpClient(handler);
            var service = new ChangelogService(client) { CacheDirectory = dir.FullName };
            Assert.Equal("1.0.0-beta.1", service.History.Last().Version);
            Assert.Contains(service.History, r => r.Version == "1.3.0-betas.1-3");
            Assert.DoesNotContain(service.History, r => r.Version == "Unreleased");
            var token = TestContext.Current.CancellationToken;
            Assert.Equal(2, (await service.NewerAsync(Release, token)).Count);
            Assert.Equal(2, (await service.NewerAsync(Release, token)).Count);
            Assert.Equal(1, handler.Calls);
            var fallback = await service.NewerAsync(Release with { LatestVersion = "100.0.0" }, token);
            Assert.Equal("Fallback", Assert.Single(fallback).Lines.Last().Text);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void ExternalUpgradeStaysNewUntilOpened()
    {
        var store = SettingsStore.InMemory(new AppSettings { LastLaunchedVersion = "0.0.1" });
        Assert.True(new ShellFixture(null, store).Shell.Changelog.IsNew);
        var shell = new ShellFixture(null, store).Shell;
        shell.Navigate(Page.Changelog);
        Assert.Equal("0.0.1", shell.Changelog.History.Since);
        Assert.False(new ShellFixture(null, store).Shell.Changelog.IsNew);
    }

    [Fact]
    public void ReviewedUpgradeClearsPendingMarkerAndSuppressesBadge()
    {
        var store = SettingsStore.InMemory(new AppSettings { LastLaunchedVersion = "0.0.1",
            PendingUpdateVersion = UpdateCheckService.BuiltFromTag(AppVersion.SemanticVersion) });
        Assert.False(new ShellFixture(null, store).Shell.Changelog.IsNew);
        Assert.Null(store.Current.PendingUpdateVersion);
    }

    [Theory]
    [InlineData("BannerUpdate")]
    [InlineData("PageInstaller")]
    public async Task MissingNotesRequireConfirmation(string source)
    {
        var shell = new ShellFixture(null).Shell;
        shell.Updates.AppUpdate = Release;
        await shell.Updates.RequestUpdateCommand.ExecuteAsync(source);
        Assert.IsType<UpdateConfirmation>(shell.Dialog).CancelCommand.Execute(null);
        Assert.Null(shell.Dialog);
    }

    [Theory]
    [InlineData("BannerUpdate", true)]
    [InlineData("PageUpdate", false)]
    public async Task ReviewedUpdateRecordsOnlyThePreparedVersion(string source, bool confirm)
    {
        var service = Substitute.For<IChangelogService>();
        service.NewerAsync(Release, Arg.Any<CancellationToken>()).Returns(
            Task.FromResult<IReadOnlyList<ReleaseEntry>>([new("99.0.0", "", [new("Changes", false, false)])]));
        var updater = Substitute.For<IAppUpdater>();
        updater.IsInstalled.Returns(true);
        updater.PrepareAsync(false, Arg.Any<CancellationToken>()).Returns(Release.LatestVersion);
        var fixture = new ShellFixture(null, appUpdater: updater, changelog: service);
        var shell = fixture.Shell;
        shell.Updates.AppUpdate = Release;
        await shell.Updates.PrepareInAppUpdateAsync(false);
        await shell.Updates.RequestUpdateCommand.ExecuteAsync(source);
        if (confirm)
        {
            updater.DidNotReceive().ApplyAndRestart();
            await Assert.IsType<UpdateConfirmation>(shell.Dialog).ConfirmCommand.ExecuteAsync(null);
        }
        Assert.Null(shell.Dialog);
        updater.Received(1).ApplyAndRestart();
        Assert.Equal(Release.LatestVersion, fixture.Settings.Current.PendingUpdateVersion);
    }

    [Fact]
    public void MalformedAndDuplicateEntriesAreIgnored()
    {
        var entries = ChangelogService.Parse("""
            ## [Unreleased]
            Pending
            ## [bad] - 2026-12-01
            Invalid
            ## [1.2.0] - 2026-12-01
            - First
            ## [1.2.0] - 2026-12-01
            - Duplicate
            ## [0.4.2] - 2026-11-01
            Older
            """);
        Assert.Equal("First", Assert.Single(Assert.Single(entries).Lines).Text);
    }
}
