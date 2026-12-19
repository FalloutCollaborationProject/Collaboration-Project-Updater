using FCPModUpdater.Settings;

namespace FCPModUpdater.Tests.Gui;

public sealed class DesktopThemeTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("Unknown")]
    public void UsesClassicForMissingOrUnknownPreferences(string? name)
    {
        var store = SettingsStore.InMemory(new AppSettings { DesktopTheme = name });
        var settings = new ShellFixture(null, store).Shell.Settings;
        Assert.Equal("Classic", settings.SelectedTheme);
        Assert.Equal(name, store.Current.DesktopTheme);
    }
}
