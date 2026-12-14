using FCPModUpdater.Gui.ViewModels;

namespace FCPModUpdater.Tests.Gui;

public class RepoCardViewModelTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static readonly RemoteRepo Repo = new("Example", "", "main", null, "", []);

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(15, true)]
    [InlineData(30, true)]
    [InlineData(31, false)]
    [InlineData(null, false)]
    public void IsNew_UsesCreationDateOnly(int? ageDays, bool expected)
    {
        var repo = Repo with { CreatedAt = ageDays is int days ? Now.AddDays(-days) : null, PushedAt = Now };
        Assert.Equal(expected, ModCatalog.IsNew(repo, Now));
    }

    [Fact]
    public void NewTopic_WorksWithoutCreationDate()
    {
        Assert.True(new RepoCardViewModel(Repo with { Topics = ["fcp-new"] }).IsNew);
    }

    [Fact]
    public void OldRepo_CanShowBothBadges()
    {
        var card = new RepoCardViewModel(Repo with
        {
            CreatedAt = DateTimeOffset.UnixEpoch,
            Topics = ["FCP-NEW", "fcp-not-recommended"]
        });
        Assert.True(card.IsNew);
        Assert.True(card.NotRecommended);
    }
}
