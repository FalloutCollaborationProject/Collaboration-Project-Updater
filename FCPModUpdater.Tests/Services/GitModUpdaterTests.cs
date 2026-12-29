using NSubstitute;

namespace FCPModUpdater.Tests.Services;

public class GitModUpdaterTests
{
    private readonly IGitService _gitService = Substitute.For<IGitService>();

    [Theory]
    [InlineData("x\t0")]
    [InlineData("0")]
    [InlineData("0\t-1")]
    public void InvalidCountsAreUnverifiable(string output) => Assert.NotNull(GitService.ParseDifference(output).Error);

    [Fact]
    public async Task FailedComparisonCannotVerifyFailedFetch()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InstalledMod mod = MakeMod();
        _gitService.FetchAsync(mod.Path, null, ct).Returns(new GitOperationResult(false, 128, "offline"));
        _gitService.GetCommitDifferenceAsync(mod.Path, ct).Returns(CommitDifferenceResult.Failed("missing remote"));
        Assert.False((await new ModOperationService(_gitService, NSubstitute.Substitute.For<IGitHubApiService>()).UpdateAsync(mod, ct: ct)).Success);
    }

    private static InstalledMod MakeMod() => new()
    {
        Name = "TestMod",
        Path = "/mods/TestMod",
        Source = ModSource.Git,
        Status = ModStatus.Behind,
        CommitsBehind = 1
    };

    [Fact]
    public async Task UpdateAsync_FetchFailure_ReturnsModSpecificError()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        InstalledMod mod = MakeMod();
        _gitService.FetchAsync(mod.Path, Arg.Any<IProgress<string>>(), token)
            .Returns(new GitOperationResult(false, 128, "fatal: fetch failed"));
        _gitService.GetCommitDifferenceAsync(mod.Path, token)
            .Returns(new CommitDifferenceResult(1, 0));

        var result = await new ModOperationService(_gitService, NSubstitute.Substitute.For<IGitHubApiService>()).UpdateAsync(mod, ct: token);

        Assert.False(result.Success);
        Assert.Equal("Fetch failed for TestMod: fatal: fetch failed", result.Error);
    }

    [Fact]
    public async Task UpdateAsync_PullFailure_ReturnsModSpecificError()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        InstalledMod mod = MakeMod();
        _gitService.FetchAsync(mod.Path, Arg.Any<IProgress<string>>(), token)
            .Returns(new GitOperationResult(true, 0, null));
        _gitService.PullAsync(mod.Path, Arg.Any<IProgress<string>>(), token)
            .Returns(new GitOperationResult(false, 128, "fatal: pull failed"));
        _gitService.GetCommitDifferenceAsync(mod.Path, token)
            .Returns(new CommitDifferenceResult(1, 0));

        var result = await new ModOperationService(_gitService, NSubstitute.Substitute.For<IGitHubApiService>()).UpdateAsync(mod, ct: token);

        Assert.False(result.Success);
        Assert.Equal("Pull failed for TestMod: fatal: pull failed", result.Error);
    }

    [Fact]
    public async Task UpdateAsync_PullFailureButNoLongerBehind_ReturnsSuccess()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        InstalledMod mod = MakeMod();
        _gitService.FetchAsync(mod.Path, Arg.Any<IProgress<string>>(), token)
            .Returns(new GitOperationResult(true, 0, null));
        _gitService.PullAsync(mod.Path, Arg.Any<IProgress<string>>(), token)
            .Returns(new GitOperationResult(false, 1, "fatal: transient failure"));
        _gitService.GetCommitDifferenceAsync(mod.Path, token)
            .Returns(new CommitDifferenceResult(0, 0));

        var result = await new ModOperationService(_gitService, NSubstitute.Substitute.For<IGitHubApiService>()).UpdateAsync(mod, ct: token);

        Assert.True(result.Success);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task UpdateAsync_ExitCodeOneFourOne_ReturnsSuccessWhenNoLongerBehind()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        InstalledMod mod = MakeMod();
        _gitService.FetchAsync(mod.Path, Arg.Any<IProgress<string>>(), token)
            .Returns(GitOperationResult.FromExitCode(141, "progress pipe closed"));
        _gitService.PullAsync(mod.Path, Arg.Any<IProgress<string>>(), token)
            .Returns(GitOperationResult.FromExitCode(141, "progress pipe closed"));
        _gitService.GetCommitDifferenceAsync(mod.Path, token)
            .Returns(new CommitDifferenceResult(0, 0));

        var result = await new ModOperationService(_gitService, NSubstitute.Substitute.For<IGitHubApiService>()).UpdateAsync(mod, ct: token);

        Assert.True(result.Success);
        Assert.Null(result.Error);
        await _gitService.Received(1).GetCommitDifferenceAsync(mod.Path, token);
    }

    [Fact]
    public async Task UpdateAsync_PullSuccessButStillBehind_ReturnsFailure()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        InstalledMod mod = MakeMod();
        _gitService.FetchAsync(mod.Path, Arg.Any<IProgress<string>>(), token)
            .Returns(new GitOperationResult(true, 0, null));
        _gitService.PullAsync(mod.Path, Arg.Any<IProgress<string>>(), token)
            .Returns(new GitOperationResult(true, 0, null));
        _gitService.GetCommitDifferenceAsync(mod.Path, token)
            .Returns(new CommitDifferenceResult(2, 0));

        var result = await new ModOperationService(_gitService, NSubstitute.Substitute.For<IGitHubApiService>()).UpdateAsync(mod, ct: token);

        Assert.False(result.Success);
        Assert.Equal("Pull completed for TestMod, but it is still 2 commit(s) behind", result.Error);
    }
}
