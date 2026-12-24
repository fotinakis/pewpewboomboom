using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.App.ViewModels;

/// <summary>One app on a channel.</summary>
public sealed class AppRow : ObservableObject
{
    private readonly Action<Func<MixerSettings, MixerSettings>> _edit;
    private AppView _view;
    private bool _isHeld;
    private bool _isLanding;

    public AppRow(AppView view, Action<Func<MixerSettings, MixerSettings>> edit)
    {
        _view = view;
        _edit = edit;
        ToMaster = new Command(() => PinTo(ChannelId.Master));
        ToGame = new Command(() => PinTo(ChannelId.Game));
        ToChat = new Command(() => PinTo(ChannelId.Chat));
        ToAux = new Command(() => PinTo(ChannelId.Aux));
    }

    public AppView View => _view;

    public string Key => _view.Key;

    public string Name => _view.Name;

    public bool IsRunning => _view.IsRunning;

    public bool NeedsRestart => _view.NeedsRestart;

    /// <summary>The user is holding this app, and its row is an empty slot.</summary>
    public bool IsHeld
    {
        get => _isHeld;
        set => Set(ref _isHeld, value);
    }

    /// <summary>The held app lands in this slot.</summary>
    public bool IsLanding
    {
        get => _isLanding;
        set => Set(ref _isLanding, value);
    }

    public Command ToMaster { get; }

    public Command ToGame { get; }

    public Command ToChat { get; }

    public Command ToAux { get; }

    /// <param name="applied">Called on the mixer's thread as the change is made.</param>
    public void PinTo(ChannelId channel, Action? applied = null)
    {
        var (key, name) = (Key, Name);
        _edit(s =>
        {
            applied?.Invoke();
            return SettingsEditor.PinApp(s, key, name, channel);
        });
    }

    public void Update(AppView view)
    {
        if (view != _view)
        {
            _view = view;
            Notify(string.Empty);
        }
    }
}
