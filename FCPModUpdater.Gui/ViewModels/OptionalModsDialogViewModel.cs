using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FCPModUpdater.Gui.Services;

namespace FCPModUpdater.Gui.ViewModels;

public sealed partial class OptionalModChoice(RepoCardViewModel card) : ObservableObject
{
    public RepoCardViewModel Card { get; } = card;
    [ObservableProperty] private bool _isChecked = card.IsChecked;
}

public sealed partial class OptionalModsDialogViewModel : ObservableObject
{
    private readonly MainWindowViewModel _shell;

    public OptionalModsDialogViewModel(MainWindowViewModel shell, IEnumerable<RepoCardViewModel> cards)
    {
        _shell = shell;
        Choices = cards.OrderByDescending(c => c.IsTools).Select(card => new OptionalModChoice(card)).ToList();
        foreach (var choice in Choices)
            choice.PropertyChanged += (_, _) => OnPropertyChanged(nameof(SelectionText));
    }

    public IReadOnlyList<OptionalModChoice> Choices { get; }
    public string SelectionText => $"{Humanize.Count(Choices.Count(c => c.IsChecked), "optional mod")} selected";

    [RelayCommand]
    private void Apply()
    {
        foreach (var choice in Choices)
            choice.Card.IsChecked = choice.IsChecked;
        _shell.CloseDialog(false);
    }

    [RelayCommand]
    private void Cancel() => _shell.CloseDialog(false);
}
