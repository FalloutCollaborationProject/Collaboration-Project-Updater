using NSubstitute;

namespace FCPModUpdater.Tests.Services;

public sealed class ModOperationsTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory();

    public void Dispose() => root.Delete(true);

    [Fact]
    public async Task FailedCheckoutAfterInstallationStillAddsTheClone()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var git = Substitute.For<IGitService>();
        var operations = new ModOperationService(git, Substitute.For<IGitHubApiService>());
        var repo = new RemoteRepo("mod", "url", "main", null, "", []);
        string path = Path.Combine(root.FullName, repo.Name);
        git.CloneAsync(repo.CloneUrl, path, ct: ct).Returns((true, (string?)null));
        git.GetRemoteBranchesAsync(path, ct).Returns(["rimworld-1.6"]);
        var result = await operations.InstallAsync(repo, root.FullName, gameVersion: GameVersion.Parse("1.6"), ct: ct);
        Assert.Equal(ModOperationStatus.PartiallyCompleted, result.Status);
        Assert.Equal(ModChangeKind.Added, result.Change);
        Assert.Equal(path, result.Path);
    }

    [Fact]
    public void ReplaceDirectory_RestoresOriginalOnFailure()
    {
        string path = root.CreateSubdirectory("mod").FullName;
        File.WriteAllText(Path.Combine(path, "original"), "");
        Assert.ThrowsAny<IOException>(() => ModOperationService.ReplaceDirectory(path, path + ".missing"));
        Assert.True(File.Exists(Path.Combine(path, "original")));
    }

    [Theory]
    [InlineData("branches")]
    [InlineData("fallback")]
    [InlineData("clone")]
    [InlineData("checkout")]
    [InlineData("cancel")]
    [InlineData("success")]
    public async Task ConvertToGitAsync_ReplacesOnlyAfterSuccessfulCheckout(string outcome)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        CancellationToken ct = cancellation.Token;
        string path = root.CreateSubdirectory("mod").FullName;
        File.WriteAllText(Path.Combine(path, "original"), "");
        var mod = new InstalledMod { Name = "mod", Path = path, MatchedRepoName = "mod", Source = default, Status = default };
        var git = Substitute.For<IGitService>();
        var api = Substitute.For<IGitHubApiService>();
        api.GetRepoByNameAsync("mod", mod.CategoryId, ct).Returns(new RemoteRepo("mod", "url", "main", null, "", []));
        git.CloneAsync("url", Arg.Any<string>(), null, null, ct).Returns(call =>
        {
            Directory.CreateDirectory(call.ArgAt<string>(1));
            if (outcome == "cancel")
                cancellation.Cancel();
            return (outcome != "clone", (string?)null);
        });
        git.GetRemoteBranchesAsync(Arg.Any<string>(), ct).Returns(_ => outcome switch
        {
            "branches" => throw new IOException("branch enumeration failed"),
            "fallback" => Array.Empty<string>(),
            _ => new[] { "rimworld-1.6" }
        });
        git.CheckoutAsync(Arg.Any<string>(), "rimworld-1.6", ct).Returns(outcome == "success");
        bool installed = outcome is "success" or "fallback";
        var task = new ModOperationService(git, api).ConvertToGitAsync(mod, gameVersion: GameVersion.Parse("1.6"), ct: ct);
        if (outcome == "cancel")
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        else
        {
            ModOperationResult result = await task;
            Assert.Equal(installed, result.Success);
            Assert.Equal(installed ? ModChangeKind.Modified : ModChangeKind.None, result.Change);
        }
        Assert.Equal(!installed, File.Exists(Path.Combine(path, "original")));
        Assert.Single(root.GetDirectories());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CleanupFailureReportsWhichDirectoryRemains(bool install)
    {
        string path = root.CreateSubdirectory("mod").FullName;
        File.WriteAllText(Path.Combine(path, "original"), "");
        var result = await ModOperationService.StageConversionAsync(path, staging =>
        {
            Directory.CreateDirectory(staging);
            return Task.FromResult<(bool, string?)>((install, install ? null : "checkout failed"));
        }, _ => throw new UnauthorizedAccessException("locked"), TestContext.Current.CancellationToken);

        Assert.Equal(install, result.Success);
        Assert.Equal(!install, File.Exists(Path.Combine(path, "original")));
        string retained = Assert.Single(root.GetDirectories(install ? "mod.backup-*" : "mod.clone-*")).FullName;
        Assert.True(result.RequiresFullScan);
        Assert.Contains(retained, result.Warning);
        Assert.Contains("locked", result.Warning);
        if (!install)
            Assert.Contains("checkout failed", result.Error);
    }

    [Fact]
    public async Task StagingCleanupPreservesCancellation()
    {
        string path = root.CreateSubdirectory("mod").FullName;
        var ct = new CancellationToken(canceled: true);
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ModOperationService.StageConversionAsync(path, staging =>
            {
                Directory.CreateDirectory(staging);
                throw new OperationCanceledException(ct);
            }, _ => throw new IOException("locked"), ct));
        Assert.Equal(ct, error.CancellationToken);
        Assert.Contains(Assert.Single(root.GetDirectories("mod.clone-*")).FullName, error.Message);
    }
}
