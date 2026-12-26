using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.App.ViewModels;

/// <summary>One device in one channel's list.</summary>
public sealed class DeviceRow : ObservableObject
{
    private readonly ChannelId _channel;
    private readonly Action<Func<MixerSettings, MixerSettings>> _edit;
    private DeviceView _view;
    private bool _isHeld;

    public DeviceRow(ChannelId channel, DeviceView view, Action<Func<MixerSettings, MixerSettings>> edit)
    {
        _channel = channel;
        _view = view;
        _edit = edit;
        ToggleHidden = new Command(() => _edit(s => SettingsEditor.SetDeviceHidden(s, _channel, Id, !IsHidden)));
        ToggleHiddenEverywhere = new Command(() => _edit(s => SettingsEditor.SetDeviceHiddenEverywhere(s, Id, !IsHidden)));
    }

    public ChannelId Channel => _channel;

    public string Id => _view.Id;

    public string Name => _view.Name;

    public string FullName => _view.FullName;

    public string AutomationName => $"{_channel}: {Name}";

    public string MenuName => $"{AutomationName} menu";

    public bool IsEnabled
    {
        get => _view.IsEnabled;
        set
        {
            if (value != _view.IsEnabled)
            {
                _view = _view with { IsEnabled = value };
                Notify();
                _edit(s => SettingsEditor.SetDeviceEnabled(s, _channel, Id, value));
            }
        }
    }

    public bool IsHidden => _view.IsHidden;

    public bool IsAvailable => _view.IsAvailable;

    public bool IsInUse => _view.IsInUse;

    /// <summary>The user is holding this device, and its row is an empty slot.</summary>
    public bool IsHeld
    {
        get => _isHeld;
        set => Set(ref _isHeld, value);
    }

    public string HideText => IsHidden ? "Enable device for this channel" : "Disable device for this channel";

    public string HideEverywhereText => IsHidden ? "Enable device for all channels" : "Disable device for all channels";

    public Command ToggleHidden { get; }

    public Command ToggleHiddenEverywhere { get; }

    public void Update(DeviceView view)
    {
        if (view != _view)
        {
            _view = view;
            Notify(string.Empty);
        }
    }
}
