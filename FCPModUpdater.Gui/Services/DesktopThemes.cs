using Avalonia;
using Avalonia.Markup.Xaml.Styling;
using FCPModUpdater.Settings;

namespace FCPModUpdater.Gui.Services;

internal static class DesktopThemes
{
    public static IReadOnlyList<string> Names { get; } = ["Capital", "Classic"];

    public static string Resolve(string? name) => name != null && Names.Contains(name) ? name : Names[0];

    public static void Attach(Application app, SettingsStore store)
    {
        string? active = null;
        StyleInclude? current = null;

        void Apply(AppSettings settings)
        {
            var name = Resolve(settings.DesktopTheme);
            if (active == name)
                return;

            var source = new Uri($"avares://CollabProjectUpdater/Styles/{name}.axaml");
            var next = new StyleInclude(source) { Source = source };
            if (current != null)
                app.Styles.Remove(current);
            app.Styles.Add(next);
            current = next;
            active = name;
        }

        Apply(store.Current);
        store.Changed += Apply;
    }
}
