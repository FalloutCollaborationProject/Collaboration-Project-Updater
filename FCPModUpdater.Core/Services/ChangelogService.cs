using System.Text.RegularExpressions;
using static FCPModUpdater.Services.UpdateCheckService;

namespace FCPModUpdater.Services;

public record ChangeLine(string Text, bool Bullet, bool Heading);
public record ReleaseEntry(string Version, string Date, IReadOnlyList<ChangeLine> Lines)
{
    public string Family => Version.Split('-')[0];
    public bool IsPreview => Family != Version;
}

public interface IChangelogService
{
    IReadOnlyList<ReleaseEntry> History { get; }
    Task<IReadOnlyList<ReleaseEntry>> NewerAsync(UpdateCheckResult update, CancellationToken token);
}

public sealed class ChangelogService(HttpClient client) : IChangelogService
{
    internal string CacheDirectory { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "fcp-mod-manager", "changelogs");

    public IReadOnlyList<ReleaseEntry> History { get; } = ReadHistory();

    private static List<ReleaseEntry> ReadHistory()
    {
        using var reader = new StreamReader(typeof(ChangelogService).Assembly.GetManifestResourceStream("CHANGELOG.md")!);
        return Parse(reader.ReadToEnd());
    }

    internal static List<ReleaseEntry> Parse(string markdown)
    {
        var entries = new List<ReleaseEntry>();
        List<ChangeLine>? lines = null;
        foreach (var raw in markdown.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("## "))
            {
                lines = null;
                var match = Regex.Match(line, @"^## \[(\d+\.\d+\.\d+(?:-[\w.-]+)?)\] - (\d{4}-\d{2}-\d{2})$");
                var version = match.Groups[1].Value;
                if (match.Success && Version.TryParse(version.Split('-')[0], out _) &&
                    CompareVersions(version, "1.0.0-beta.1") >= 0)
                    entries.Add(new(version, match.Groups[2].Value, lines = []));
            }
            else if (line == "---") lines = null;
            else if (lines != null && line.Length > 0)
            {
                bool bullet = line.StartsWith("- ");
                bool heading = line.StartsWith("###");
                lines.Add(new(bullet ? line[2..] : line.TrimStart('#', ' '), bullet, heading));
            }
        }
        return entries.Where(e => e.Lines.Count > 0).DistinctBy(e => e.Version).ToList();
    }

    public async Task<IReadOnlyList<ReleaseEntry>> NewerAsync(UpdateCheckResult update, CancellationToken token)
    {
        string tag = update.LatestVersion;
        if (!Regex.IsMatch(tag, @"^\d+\.\d+\.\d+(?:-[\w.-]+)?$")) return [];
        string file = Path.Combine(CacheDirectory, tag + ".md");
        List<ReleaseEntry> Select(string body) => Parse(body).Where(e =>
            CompareVersions(e.Version, BuiltFromTag(AppVersion.SemanticVersion)) > 0 &&
            CompareVersions(e.Version, tag) <= 0).ToList();

        foreach (bool cached in new[] { true, false })
        {
            try
            {
                if (cached && !File.Exists(file)) continue;
                string body = cached ? await File.ReadAllTextAsync(file, token) :
                    await client.GetStringAsync($"https://raw.githubusercontent.com/FalloutCollaborationProject/FCP-Mod-Updater/v{tag}/CHANGELOG.md", token);
                var entries = Select(body);
                if (!entries.Any(e => e.Version == tag)) continue;
                if (!cached)
                {
                    try
                    {
                        Directory.CreateDirectory(CacheDirectory);
                        await File.WriteAllTextAsync(file, body, token);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
                return entries;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException)
            {
                token.ThrowIfCancellationRequested();
            }
        }
        return string.IsNullOrWhiteSpace(update.ReleaseNotes) ? [] :
            Parse($"## [{tag}] - 0000-00-00\n{update.ReleaseNotes}")
                .Select(e => e with { Date = "" }).ToList();
    }
}
