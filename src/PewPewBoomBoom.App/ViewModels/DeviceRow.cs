using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.App.ViewModels;

/// <summary>One device in one channel's list.</summary>
public sealed class DeviceRow : ObservableObject
{
    private readonly ChannelId _channel;
    private DeviceView _view;
    private int _number;
    private bool _isHeld;

    public DeviceRow(ChannelId channel, DeviceView view, Action<string, bool> setEnabled)
    {
        _channel = channel;
        _view = view;
        Add = new Command(() => setEnabled(Id, true));
        Remove = new Command(() => setEnabled(Id, false));
    }

    public string Id => _view.Id;

    public string Name => _view.Name;

    public string FullName => _view.FullName;

    public string AutomationName => $"{_channel}: {Name}";

    public string AddName => $"Add {AutomationName}";

    public string RemoveName => $"Remove {AutomationName}";

    /// <summary>The place in the channel's order, from 1. The first device that is on is the one in use.</summary>
    public int Number
    {
        get => _number;
        set => Set(ref _number, value);
    }

    public bool IsAvailable => _view.IsAvailable;

    public bool IsInUse => _view.IsInUse;

    /// <summary>The user is holding this device, and its row is an empty slot.</summary>
    public bool IsHeld
    {
        get => _isHeld;
        set => Set(ref _isHeld, value);
    }

    public Command Add { get; }

    public Command Remove { get; }

    public void Update(DeviceView view)
    {
        if (view != _view)
        {
            _view = view;
            Notify(string.Empty);
        }
    }
}
