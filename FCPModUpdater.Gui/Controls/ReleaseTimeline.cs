using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using FCPModUpdater.Gui.ViewModels;
using FCPModUpdater.Services;
using static FCPModUpdater.Services.UpdateCheckService;

namespace FCPModUpdater.Gui.Controls;

public sealed class ReleaseTimeline : StackPanel
{
    public ReleaseTimeline()
    {
        Spacing = 14;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Children.Clear();
        if (DataContext is not ReleaseList list) return;
        foreach (var family in list.Entries.GroupBy(r => r.Family)
                     .OrderByDescending(g => Version.Parse(g.Key)))
        {
            var stable = family.FirstOrDefault(r => !r.IsPreview);
            var previews = family.Where(r => r.IsPreview).ToArray();
            if (stable == null)
            {
                if (list.History && !list.Shell.Updates.IncludePrereleases &&
                    previews.All(p => p.Version != list.Current && p.Version != list.Target))
                    continue;
                foreach (var preview in previews)
                    Children.Add(Card(preview, list, []));
            }
            else Children.Add(Card(stable, list, previews));
        }
        if (list.History && list.Target != null && list.Entries.All(r => r.Version != list.Target))
        {
            var link = new Button { Content = $"v{list.Target} · Go to Updates", Classes = { "outline" } };
            link.Click += (_, _) => list.Shell.Navigate(ViewModels.Page.Updates);
            Children.Insert(0, link);
        }
    }

    private static bool Expanded(ReleaseEntry entry, ReleaseList list) =>
        !list.History || entry.Version == list.Current || entry.Version == list.Target ||
        (list.Since != null && CompareVersions(entry.Version, list.Since) > 0 &&
         CompareVersions(entry.Version, list.Current) <= 0);

    private static Control Card(ReleaseEntry release, ReleaseList list, ReleaseEntry[] previews, bool isNested = false)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(new TextBlock { Text = "v" + release.Version, Classes = { "h2" }, Margin = new(0, 3, 12, 3) });
        bool available = release.Version == list.Target;
        if (available || release.Version == list.Current)
            header.Children.Add(new Border
            {
                Classes = { "pill" }, Background = Brush("Sunken"),
                VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0),
                Child = new TextBlock { Text = available ? "Update available" : "Installed",
                    FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Brush(available ? "Info" : "Ok") }
            });

        var body = new StackPanel { Spacing = 6, Margin = new(26, 4, 12, 8), MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Left };
        if (available && list.History)
        {
            var go = new Button { Classes = { "outline" }, Content = "Go to Updates" };
            go.Click += (_, _) => list.Shell.Navigate(ViewModels.Page.Updates);
            body.Children.Add(go);
        }
        foreach (var line in release.Lines)
        {
            if (line.Heading)
            {
                var (icon, color) = line.Text switch
                {
                    "Added" => ("IconAdded", "Ok"),
                    "Changed" => ("IconRefresh", "Info"),
                    "Fixed" => ("IconCheck", "Warn"),
                    "Removed" => ("IconRemoved", "Danger"),
                    _ => ("IconChangelog", "TextDim")
                };
                body.Children.Add(new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 7, Margin = new(0, 6, 0, 2),
                    Children =
                    {
                        new Icon { Data = GeometryResource(icon), Foreground = Brush(color), Size = 14,
                            VerticalAlignment = VerticalAlignment.Center },
                        new TextBlock { Text = line.Text, Classes = { "strong" }, FontSize = 13, Foreground = Brush(color) }
                    }
                });
            }
            else body.Children.Add(Paragraph(line, list));
        }
        bool showChildren = previews.Any(p => Expanded(p, list));
        if (previews.Length > 0)
        {
            var nested = new StackPanel { Spacing = 8 };
            foreach (var preview in previews) nested.Children.Add(Card(preview, list, [], isNested: true));
            var label = new TextBlock { Classes = { "strong" }, Text = $"Prerelease history ({previews.Length})" };
            body.Children.Add(Group(label, nested, showChildren, ""));
        }
        var group = Group(header, body, Expanded(release, list) || showChildren, release.Date);
        return list.History && !isNested
            ? new Border { Classes = { "section" }, Padding = new(14, 10), Child = group }
            : group;
    }

    private static StackPanel Group(Control title, StackPanel body, bool expanded, string date)
    {
        var arrow = new Icon { Classes = { "chevron" }, Data = GeometryResource("IconChevronDown"), Size = 14 };
        var row = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 8 };
        var stamp = new TextBlock { Classes = { "sub" }, Text = date, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(title, 1);
        Grid.SetColumn(stamp, 2);
        row.Children.Add(arrow);
        row.Children.Add(title);
        row.Children.Add(stamp);
        var button = new Button { Classes = { "groupHeader" }, Content = row,
            HorizontalContentAlignment = HorizontalAlignment.Stretch };
        void SetExpanded(bool open)
        {
            body.IsVisible = open;
            arrow.Classes.Set("collapsed", !open);
        }
        SetExpanded(expanded);
        button.Click += (_, _) => SetExpanded(!body.IsVisible);
        return new StackPanel { Children = { button, body } };
    }

    private static Geometry GeometryResource(string key) => (Geometry)Application.Current!.FindResource(key)!;

    private static IBrush Brush(string name) => (IBrush)Application.Current!.FindResource(name)!;

    private static TextBlock Paragraph(ChangeLine line, ReleaseList list)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13, LineHeight = 19 };
        if (line.Bullet) text.Inlines!.Add(new Run("•  "));
        foreach (var part in Regex.Split(line.Text, @"(\*\*.+?\*\*|`[^`]+`|\[[^\]]+\]\(https?://[^)]+\))"))
        {
            if (part.Length == 0) continue;
            int split = part.IndexOf("](", StringComparison.Ordinal);
            if (part.StartsWith('[') && split > 0 && part.EndsWith(')') &&
                Uri.TryCreate(part[(split + 2)..^1], UriKind.Absolute, out var url) && url.Scheme is "https" or "http")
            {
                var link = new Button { Content = part[1..split], Classes = { "ghost" }, Foreground = Brush("Info"), Padding = new(0) };
                link.Click += (_, _) => list.Shell.Platform.OpenUrl(url.AbsoluteUri);
                text.Inlines!.Add(new InlineUIContainer(link));
            }
            else if (part.Length > 4 && part.StartsWith("**") && part.EndsWith("**"))
                text.Inlines!.Add(new Run(part[2..^2]) { FontWeight = FontWeight.Bold });
            else if (part.Length > 2 && part.StartsWith('`') && part.EndsWith('`'))
                text.Inlines!.Add(new Run(part[1..^1]) { FontFamily = new FontFamily("monospace"), Foreground = Brush("Info") });
            else text.Inlines!.Add(new Run(part));
        }
        return text;
    }
}
