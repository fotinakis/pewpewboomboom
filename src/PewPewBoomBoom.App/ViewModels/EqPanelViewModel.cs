using System.ComponentModel;

namespace PewPewBoomBoom.App.ViewModels;

public enum EqInstallState
{
    Idle,
    Installing,
    Failed,
}

/// <summary>Shows the equalizer of one channel at a time.</summary>
public sealed class EqPanelViewModel : ObservableObject
{
    private EqViewModel? _shown;
    private EqInstallState _state;

    public EqPanelViewModel(IEnumerable<EqViewModel> equalizers, Action install)
    {
        Install = new Command(install);
        foreach (var equalizer in equalizers)
        {
            equalizer.PropertyChanged += OnChanged;
        }
    }

    /// <summary>Null while the panel is closed.</summary>
    public EqViewModel? Shown
    {
        get => _shown;
        private set
        {
            if (Set(ref _shown, value))
            {
                Notify(nameof(IsOpen));
            }
        }
    }

    public bool IsOpen => _shown is not null;

    public Command Install { get; }

    public bool CanInstall => _state != EqInstallState.Installing;

    public bool InstallFailed => _state == EqInstallState.Failed;

    public void ShowInstall(EqInstallState state)
    {
        _state = state;
        Notify(nameof(CanInstall));
        Notify(nameof(InstallFailed));
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(EqViewModel.IsOpen) || sender is not EqViewModel equalizer)
        {
            return;
        }

        if (equalizer.IsOpen)
        {
            var before = _shown;
            Shown = equalizer;
            if (before is not null)
            {
                before.IsOpen = false;
            }
        }
        else if (_shown == equalizer)
        {
            Shown = null;
        }
    }
}
