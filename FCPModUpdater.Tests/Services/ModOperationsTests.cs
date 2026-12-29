using NSubstitute;

namespace FCPModUpdater.Tests.Services;

public sealed class ModOperationsTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory();

    public void Dispose() => root.Delete(true);

    [Fact]
    public void ReplaceDirectory_RestoresOriginalOnFailure()
    {
        string path = root.CreateSubdirectory("mod").FullName;
        File.WriteAllText(Path.Combine(path, "original"), "");
        Assert.ThrowsAny<IOException>(() => ModOperations.ReplaceDirectory(path, path + ".missing"));
        Assert.True(File.Exists(Path.Combine(path, "original")));
    }

    [Theory]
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
        git.GetRemoteBranchesAsync(Arg.Any<string>(), ct).Returns(new[] { "rimworld-1.6" });
        git.CheckoutAsync(Arg.Any<string>(), "rimworld-1.6", ct).Returns(outcome == "success");
        var task = ModOperations.ConvertToGitAsync(git, api, mod, gameVersion: GameVersion.Parse("1.6"), ct: ct);
        if (outcome == "cancel")
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        else
            Assert.Equal(outcome == "success", (await task).Success);
        Assert.Equal(outcome != "success", File.Exists(Path.Combine(path, "original")));
        Assert.Single(root.GetDirectories());
    }
}
