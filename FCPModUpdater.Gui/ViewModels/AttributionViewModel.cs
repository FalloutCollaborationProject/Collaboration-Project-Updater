using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace FCPModUpdater.Gui.ViewModels;

public sealed record BackgroundCredit(string Theme, string Game, string Publisher);

public sealed record Contributor(string Name, string Role, string Contribution);

public sealed partial class AttributionViewModel(Action<string> openUrl)
{
    public IReadOnlyList<BackgroundCredit> Backgrounds { get; } =
    [
        new("Capital", "Fallout 3", "Bethesda Softworks"),
        new("Vegas", "Fallout: New Vegas", "Bethesda Softworks")
    ];

    public IReadOnlyList<Contributor> UpdaterTeam { get; } =
    [
        new("Canon (Canonov)", "Updater developer", "Desktop app and CLI")
    ];

    public IReadOnlyList<Contributor> ProjectTeam { get; } =
    [
        new("RickGrymes / Ranger Rick", "Project lead", "C#, XML, art and writing"),
        new("Canonov", "Core team", "C#"),
        new("Vitae", "Core team", "C#"),
        new("Taranchuk", "Core team", "C#"),
        new("RickGrymes", "Core team", "C# and XML")
    ];

    public IReadOnlyList<LicenseEntry> Packages { get; } =
    [
        new("Avalonia", "12.2.2", "Avalonia", "AvaloniaUI/Avalonia", openUrl),
        new("Avalonia.Desktop", "12.2.2", "Avalonia", "AvaloniaUI/Avalonia", openUrl),
        new("Avalonia.Themes.Fluent", "12.2.2", "Avalonia", "AvaloniaUI/Avalonia", openUrl),
        new("Avalonia.Wayland", "12.2.2", "Avalonia", "AvaloniaUI/Avalonia", openUrl),
        new("CliWrap", "3.12.0", "CliWrap", "Tyrrrz/CliWrap", openUrl),
        new("CommunityToolkit.Mvvm", "8.4.2", "Toolkit", "CommunityToolkit/dotnet", openUrl),
        new("JetBrains.Annotations", "2026.2.0", "Annotations", "JetBrains/JetBrains.Annotations", openUrl),
        new("Microsoft.Extensions.DependencyInjection", "11.0.1", "DotNet", "dotnet/runtime", openUrl),
        new("Microsoft.Extensions.Http", "11.0.1", "DotNet", "dotnet/runtime", openUrl),
        new("Spectre.Console", "0.57.2", "Spectre", "spectreconsole/spectre.console", openUrl),
        new("Spectre.Console.Cli", "0.57.2", "Spectre", "spectreconsole/spectre.console.cli", openUrl),
        new("Velopack", "1.2.161", "Velopack", "velopack/velopack", openUrl)
    ];

    public IReadOnlyList<LicenseEntry> Fonts { get; } =
    [
        new("JetBrains Mono", "2.304", "JetBrainsMono-LICENSE", "JetBrains/JetBrainsMono", openUrl, "OFL 1.1"),
        new("Noto Sans", "2.015", "NotoSans-LICENSE", "notofonts/latin-greek-cyrillic", openUrl, "OFL 1.1")
    ];

    [RelayCommand]
    private void OpenProject() => openUrl("https://github.com/FalloutCollaborationProject/FCP-Tools#credits");
}

public sealed partial class LicenseEntry(string name, string version, string resource, string repository,
    Action<string> openUrl, string license = "MIT") : ObservableObject
{
    public string Name { get; } = name;
    public string Version { get; } = version;
    public string License { get; } = license;

    [ObservableProperty] private bool _isExpanded;

    public string Text => _text.Value;

    private readonly Lazy<string> _text = new(() =>
    {
        using var stream = typeof(LicenseEntry).Assembly.GetManifestResourceStream($"Licenses.{resource}.txt")
            ?? throw new InvalidOperationException($"Missing licence resource {resource}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().TrimEnd();
    });

    [RelayCommand]
    private void OpenSource() => openUrl($"https://github.com/{repository}");
}
