using FCPModUpdater.Settings;

namespace FCPModUpdater.Tests.Gui;

public sealed class DesktopThemeTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("Unknown")]
    public void UsesCapitalForMissingOrUnknownPreferences(string? name)
    {
        var store = SettingsStore.InMemory(new AppSettings { DesktopTheme = name });
        var settings = new ShellFixture(null, store).Shell.Settings;
        Assert.Equal("Capital", settings.SelectedTheme);
        Assert.Equal(name, store.Current.DesktopTheme);
    }

    [Fact]
    public void CreditsBothBackgroundPublishers()
    {
        var credits = new FCPModUpdater.Gui.ViewModels.AttributionViewModel(_ => { }).Backgrounds;
        Assert.Collection(credits,
            c => Assert.Equal(("Capital", "Fallout 3", "Bethesda Softworks"), (c.Theme, c.Game, c.Publisher)),
            c => Assert.Equal(("Vegas", "Fallout: New Vegas", "Bethesda Softworks"), (c.Theme, c.Game, c.Publisher)));
    }

    [Theory]
    [InlineData("Vegas", "Classic")]
    [InlineData("Capital", "Vegas")]
    [InlineData("Classic", "Capital")]
    [InlineData("Capital", "Classic")]
    public void PreservesSavedThemeAndPersistsChanges(string saved, string next)
    {
        var store = SettingsStore.InMemory(new AppSettings { DesktopTheme = saved });
        var settings = new ShellFixture(null, store).Shell.Settings;

        Assert.Equal(new[] { "Capital", "Vegas", "Classic" }, settings.Themes);
        Assert.Equal(saved, settings.SelectedTheme);
        settings.SelectedTheme = next;
        Assert.Equal(next, store.Current.DesktopTheme);
        settings.SelectedTheme = "Unknown";
        Assert.Equal(next, settings.SelectedTheme);
        Assert.Equal(next, new ShellFixture(null, store).Shell.Settings.SelectedTheme);
    }
}
