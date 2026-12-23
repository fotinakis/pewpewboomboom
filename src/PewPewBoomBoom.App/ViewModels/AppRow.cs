using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.App.ViewModels;

/// <summary>One app on a channel.</summary>
public sealed class AppRow : ObservableObject
{
    private readonly Action<Func<MixerSettings, MixerSettings>> _edit;
    private AppView _view;

    public AppRow(AppView view, Action<Func<MixerSettings, MixerSettings>> edit)
    {
        _view = view;
        _edit = edit;
        ToMaster = new Command(() => PinTo(ChannelId.Master));
        ToGame = new Command(() => PinTo(ChannelId.Game));
        ToChat = new Command(() => PinTo(ChannelId.Chat));
        ToAux = new Command(() => PinTo(ChannelId.Aux));
    }

    public string Key => _view.Key;

    public string Name => _view.Name;

    public bool IsRunning => _view.IsRunning;

    public bool NeedsRestart => _view.NeedsRestart;

    public Command ToMaster { get; }

    public Command ToGame { get; }

    public Command ToChat { get; }

    public Command ToAux { get; }

    public void PinTo(ChannelId channel)
    {
        var (key, name) = (Key, Name);
        _edit(s => SettingsEditor.PinApp(s, key, name, channel));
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
