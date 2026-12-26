using PewPewBoomBoom.Core;
using PewPewBoomBoom.Core.Updates;

namespace PewPewBoomBoom.App.ViewModels;

/// <summary>The main screen. It shows the latest <see cref="MixerView"/> and turns input into settings changes.</summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly Action<Func<MixerSettings, MixerSettings>> _edit;
    private readonly IStartupRegistration _startup;
    private bool _showAux = true;
    private bool _routingAvailable = true;
    private BalanceView? _balance;
    private IReadOnlyList<BatteryView> _batteries = [];
    private UpdateStatus _update = UpdateStatus.None;

    public MainViewModel(Action<Func<MixerSettings, MixerSettings>> edit, IStartupRegistration startup, Action installUpdate, Action checkForUpdates, bool canCheckForUpdates)
    {
        _edit = edit;
        _startup = startup;
        InstallUpdate = new Command(installUpdate);
        CheckForUpdates = new Command(checkForUpdates);
        CanCheckForUpdates = canCheckForUpdates;
        Channels = [.. Core.Channels.All.Select(id => new ChannelViewModel(id, edit))];
        foreach (var channel in Channels)
        {
            channel.PropertyChanged += (_, e) => CloseOthers(channel, e.PropertyName);
        }
    }

    public IReadOnlyList<ChannelViewModel> Channels { get; }

    public ChannelViewModel Master => Channels[(int)ChannelId.Master];

    public ChannelViewModel Game => Channels[(int)ChannelId.Game];

    public ChannelViewModel Chat => Channels[(int)ChannelId.Chat];

    public ChannelViewModel Mic => Channels[(int)ChannelId.Mic];

    public ChannelViewModel Aux => Channels[(int)ChannelId.Aux];

    public bool ShowAux
    {
        get => _showAux;
        set
        {
            if (Set(ref _showAux, value))
            {
                _edit(s => SettingsEditor.SetShowAux(s, value));
            }
        }
    }

    public bool StartWithWindows
    {
        get => _startup.IsEnabled;
        set
        {
            _startup.IsEnabled = value;
            Notify();
        }
    }

    public bool RoutingAvailable
    {
        get => _routingAvailable;
        private set => Set(ref _routingAvailable, value);
    }

    public bool HasBalance => _balance is not null;

    public bool IsBalanceActive => _balance?.IsActive == true;

    /// <summary>0 is all game, 100 is all chat.</summary>
    public double BalancePosition => (_balance?.Position ?? 0.5) * 100;

    public IReadOnlyList<BatteryView> Batteries
    {
        get => _batteries;
        private set
        {
            if (!_batteries.SequenceEqual(value))
            {
                _batteries = value;
                Notify();
            }
        }
    }

    public Command InstallUpdate { get; }

    public Command CheckForUpdates { get; }

    /// <summary>False for a copy that wasn't installed, because it can't update itself.</summary>
    public bool CanCheckForUpdates { get; }

    public bool IsCheckingForUpdates => _update.Stage == UpdateStage.Checking;

    public bool IsUpToDate => _update.Stage == UpdateStage.UpToDate;

    public bool UpdateCheckFailed => _update.Stage == UpdateStage.CheckFailed;

    public bool HasUpdate => _update.HasUpdate;

    public bool CanInstallUpdate => _update.Stage is UpdateStage.Available or UpdateStage.Failed;

    public bool IsDownloadingUpdate => _update.Stage == UpdateStage.Downloading;

    public bool UpdateFailed => _update.Stage == UpdateStage.Failed;

    public double UpdateProgress => _update.Progress;

    public void ShowUpdate(UpdateStatus status)
    {
        _update = status;
        Notify(nameof(IsCheckingForUpdates));
        Notify(nameof(IsUpToDate));
        Notify(nameof(UpdateCheckFailed));
        Notify(nameof(HasUpdate));
        Notify(nameof(CanInstallUpdate));
        Notify(nameof(IsDownloadingUpdate));
        Notify(nameof(UpdateFailed));
        Notify(nameof(UpdateProgress));
    }

    public void Update(MixerView view)
    {
        foreach (var channel in view.Channels)
        {
            Channels[(int)channel.Id].Update(channel);
        }

        Set(ref _showAux, view.ShowAux, nameof(ShowAux));
        RoutingAvailable = view.RoutingAvailable;
        Batteries = view.Batteries;
        if (_balance != view.Balance)
        {
            _balance = view.Balance;
            Notify(nameof(HasBalance));
            Notify(nameof(IsBalanceActive));
            Notify(nameof(BalancePosition));
        }
    }

    /// <summary>Only one list of devices is open at a time.</summary>
    private void CloseOthers(ChannelViewModel channel, string? changed)
    {
        if (changed == nameof(ChannelViewModel.IsChoosing) && channel.IsChoosing)
        {
            foreach (var other in Channels.Where(c => c != channel))
            {
                other.IsChoosing = false;
            }
        }
    }
}
