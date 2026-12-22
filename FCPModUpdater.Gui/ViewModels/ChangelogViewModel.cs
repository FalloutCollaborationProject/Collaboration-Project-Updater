using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FCPModUpdater.Services;
using FCPModUpdater.Settings;
using static FCPModUpdater.Services.UpdateCheckService;

namespace FCPModUpdater.Gui.ViewModels;

public record ReleaseList(IReadOnlyList<ReleaseEntry> Entries, string Current, string? Target,
    string? Since, MainWindowViewModel Shell, bool History);

public partial class ChangelogViewModel : ObservableObject
{
    private readonly MainWindowViewModel _shell;
    private readonly SettingsStore _store;
    private readonly IChangelogService? _service;
    private readonly string _current = BuiltFromTag(AppVersion.SemanticVersion);
    private CancellationTokenSource? _request;
    private string? _since;

    [ObservableProperty] private bool _isNew;
    [ObservableProperty] private ReleaseList _history;
    [ObservableProperty] private ReleaseList _changes;
    [ObservableProperty] private string _message = "";

    public ChangelogViewModel(MainWindowViewModel shell, SettingsStore store, IChangelogService? service)
    {
        _shell = shell;
        _store = store;
        _service = service;
        var state = store.Current;
        var last = state.LastLaunchedVersion;
        bool known = last != null && Version.TryParse(last.Split('-')[0], out _);
        bool upgrade = known && CompareVersions(_current, last!) > 0;
        bool reset = !known || (upgrade && state.PendingUpdateVersion == _current)
            || (known && CompareVersions(_current, last!) < 0);
        var seen = reset ? _current : state.LastViewedChangelogVersion ?? last;
        if (seen == null || !Version.TryParse(seen.Split('-')[0], out _)) seen = _current;
        _isNew = CompareVersions(_current, seen) > 0;
        if (last != _current || state.PendingUpdateVersion != null || state.LastViewedChangelogVersion != seen)
            Save(s => s with { LastLaunchedVersion = _current, PendingUpdateVersion = null,
                LastViewedChangelogVersion = seen });
        _history = new(service?.History ?? [], _current, null, null, shell, true);
        _changes = new([], _current, null, null, shell, false);
    }

    private void Save(Func<AppSettings, AppSettings> change)
    {
        try { _store.Update(change); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Tracking is optional on read-only installations.
        }
    }

    public void MarkPending(string? target) => Save(s => s with { PendingUpdateVersion = target });

    public void Open()
    {
        _since = IsNew ? _store.Current.LastViewedChangelogVersion : null;
        History = History with { Since = _since };
        if (!IsNew) return;
        IsNew = false;
        Save(s => s with { LastViewedChangelogVersion = _current });
    }

    public async Task LoadAsync(UpdateCheckResult? update)
    {
        _request?.Cancel();
        _request?.Dispose();
        _request = new();
        var token = _request.Token;
        var bundled = _service?.History ?? [];
        History = History with { Entries = bundled, Target = null };
        Changes = Changes with { Entries = [], Target = update?.LatestVersion };
        Message = "";
        if (update == null || _service == null) return;
        Message = "Loading release notes…";
        IReadOnlyList<ReleaseEntry> entries;
        try { entries = await _service.NewerAsync(update, token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        if (token.IsCancellationRequested) return;
        Message = entries.Count == 0 ? "Release notes unavailable. See the release page on GitHub." : "";
        Changes = Changes with { Entries = entries };
        History = History with { Entries = entries.Concat(bundled).DistinctBy(e => e.Version).ToList(),
            Target = update.LatestVersion };
    }

    [RelayCommand]
    private void Older() => _shell.Platform.OpenUrl(RepoUrl + "/releases");
}

public partial class UpdateConfirmation(MainWindowViewModel shell, bool installer, Func<Task> apply) : ObservableObject
{
    private readonly UpdateCheckResult? _target = shell.Updates.AppUpdate;
    public UpdatesViewModel Updates => shell.Updates;
    public string Label => installer ? "Get installer" : "Update now";

    [RelayCommand]
    private void Cancel() => shell.CloseDialog(false);

    [RelayCommand]
    private async Task ConfirmAsync()
    {
        Cancel();
        if (Updates.AppUpdate == _target) await apply();
    }
}
