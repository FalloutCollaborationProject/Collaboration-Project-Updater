using System.Xml.Linq;
using FCPModUpdater.Gui.Services;
using FCPModUpdater.Gui.ViewModels;
using NSubstitute;

namespace FCPModUpdater.Tests.Gui;

public sealed class AttributionTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("Mods")]
    public void AttributionIsAvailableWithOrWithoutMods(string? mods)
    {
        var shell = new ShellFixture(mods).Shell;
        shell.Platform = Substitute.For<IPlatformServices>();
        shell.AttributionNav.GoCommand.Execute(null);
        Assert.Same(shell.Attribution, shell.CurrentPage);
        Assert.True(shell.ShowPage);
        Assert.False(shell.ShowChooseFolder);
        Assert.True(shell.AttributionNav.IsActive);
        shell.Attribution.OpenProjectCommand.Execute(null);
        shell.Platform.Received().OpenUrl("https://github.com/FalloutCollaborationProject/FCP-Tools#credits");
        shell.Navigate(Page.Installed);
        Assert.False(shell.AttributionNav.IsActive);
    }

    [Fact]
    public void CatalogueMatchesDirectProductionReferences()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "FCPModUpdater.slnx")))
            root = root.Parent;
        Assert.NotNull(root);
        string[] projects = ["FCPModUpdater.csproj", "FCPModUpdater.Gui/FCPModUpdater.Gui.csproj",
            "FCPModUpdater.Core/FCPModUpdater.Core.csproj"];
        var expected = projects.SelectMany(path => XDocument.Load(Path.Combine(root.FullName, path))
                .Descendants("PackageReference"))
            .Select(p => ((string)p.Attribute("Include")!, (string)p.Attribute("Version")!))
            .Distinct().Order();
        var page = new AttributionViewModel(_ => { });
        Assert.Equal(expected, page.Packages.Select(p => (p.Name, p.Version)).Order());
    }

    [Fact]
    public void AllNoticesAreEmbeddedAndEntriesExpandIndependently()
    {
        var links = new List<string>();
        var page = new AttributionViewModel(links.Add);
        Assert.Equal(["JetBrains Mono", "Noto Sans"], page.Fonts.Select(f => f.Name));
        foreach (var entry in page.Packages.Concat(page.Fonts))
        {
            Assert.False(entry.IsExpanded);
            Assert.Contains("Copyright", entry.Text, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(entry.License == "MIT" ? "Permission is hereby granted" : "SIL OPEN FONT LICENSE",
                entry.Text, StringComparison.OrdinalIgnoreCase);
            entry.OpenSourceCommand.Execute(null);
            Assert.StartsWith("https://github.com/", links[^1]);
        }

        page.Packages[0].IsExpanded = true;
        page.Fonts[0].IsExpanded = true;
        page.Packages[0].IsExpanded = false;
        Assert.True(page.Fonts[0].IsExpanded);
    }
}
