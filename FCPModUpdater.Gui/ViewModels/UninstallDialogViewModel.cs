using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FCPModUpdater.Gui.Services;
using FCPModUpdater.Models;
using FCPModUpdater.Services;

namespace FCPModUpdater.Gui.ViewModels;

public partial class UninstallDialogViewModel(MainWindowViewModel shell, IReadOnlyList<InstalledMod> mods)
    : ObservableObject
{
    public const string ConfirmWord = "DELETE";

    public IReadOnlyList<InstalledMod> Mods { get; } = mods.OrderByDescending(m => m.IsTools).ToList();

    public string Title => $"Uninstall {Humanize.Count(Mods.Count, "mod")}?";
    public string DeleteLabel => $"Delete {Humanize.Count(Mods.Count, "mod")}";

    public string Description => Mods.Count == 1
        ? "This folder will be permanently deleted from your Mods directory. This can't be undone."
        : "These folders will be permanently deleted from your Mods directory. This can't be undone.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirmed))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    private string _confirmText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _error;

    public bool IsConfirmed => ConfirmText == ConfirmWord;
    public bool HasError => !string.IsNullOrEmpty(Error);

    [RelayCommand(CanExecute = nameof(IsConfirmed))]
    private void Delete()
    {
        var results = Mods.Select(shell.Operations.Uninstall).ToList();
        var failures = results.Where(r => !r.Success)
            .Select(r => $"{Path.GetFileName(r.Path)}: {r.Error}").ToList();

        if (failures.Count > 0)
        {
            // Stay open so the failure is visible; whatever was deleted shows up on the next scan.
            Error = string.Join("\n", failures);
            ConfirmText = "";
            _ = shell.RefreshModsAsync(results);
            return;
        }

        shell.CloseDialog(results);
    }

    [RelayCommand]
    private void Cancel() => shell.CloseDialog();
}
