using System.Collections.ObjectModel;
using PewPewBoomBoom.Core;
using PewPewBoomBoom.Core.Eq;

namespace PewPewBoomBoom.App.ViewModels;

/// <summary>One column of the mixer.</summary>
public sealed class ChannelViewModel(ChannelId id, Action<Func<MixerSettings, MixerSettings>> edit) : ObservableObject
{
    private readonly List<Expected> _expected = [];
    private ChannelView? _view;
    private Func<ChannelView, ChannelView>? _preview;
    private double _volume;
    private double? _pendingVolume;
    private bool _isMuted;
    private bool _isExpanded;
    private bool _isDropTarget;

    public ChannelId Id { get; } = id;

    public string Name => Id.ToString();

    public string VolumeName => $"{Name} volume";

    public string MuteName => $"Mute {Name}";

    public bool AcceptsApps => Id != ChannelId.Mic;

    public bool HasEq => Eq is not null;

    public EqViewModel? Eq { get; } = id.HasEq() ? new EqViewModel(id, edit) : null;

    /// <summary>The devices that aren't hidden, in their real order.</summary>
    public ObservableCollection<DeviceRow> Devices { get; } = [];

    /// <summary>The hidden devices while the channel is expanded, or else none.</summary>
    public ObservableCollection<DeviceRow> HiddenDevices { get; } = [];

    public ObservableCollection<AppRow> Apps { get; } = [];

    /// <summary>0 to 100.</summary>
    public double Volume
    {
        get => _volume;
        set
        {
            if (Set(ref _volume, Math.Round(value)))
            {
                Notify(nameof(VolumeText));
                var volume = _volume / 100;
                _pendingVolume = volume;
                edit(s => SettingsEditor.SetVolume(s, Id, volume));
            }
        }
    }

    public string VolumeText => $"{_volume:0}%";

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (Set(ref _isMuted, value))
            {
                edit(s => SettingsEditor.SetMuted(s, Id, value));
            }
        }
    }

    public bool CanExpand => _view?.Devices.Any(d => d.IsHidden) == true;

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (Set(ref _isExpanded, value))
            {
                Notify(nameof(ExpandText));
                UpdateDevices();
            }
        }
    }

    public string ExpandText => IsExpanded ? "Show less" : "Show all";

    /// <summary>A held app lands in this channel.</summary>
    public bool IsDropTarget
    {
        get => _isDropTarget;
        set => Set(ref _isDropTarget, value);
    }

    /// <summary>The devices that aren't hidden, in their real order.</summary>
    public IReadOnlyList<string> VisibleIds => [.. _view?.Devices.Where(d => !d.IsHidden).Select(d => d.Id) ?? []];

    public void Update(ChannelView view)
    {
        // Views made before a change are still on their way. Following them would make a dropped item jump back.
        _expected.RemoveAll(e => e.IsApplied);
        _view = _expected.Aggregate(view, (v, e) => e.Change(v));

        // While the fader is moving, older levels are still on their way back. Following them would make it jump.
        if (_pendingVolume is null || Math.Abs(_pendingVolume.Value - view.Volume) < 0.0001)
        {
            _pendingVolume = null;
            if (Set(ref _volume, Math.Round(view.Volume * 100), nameof(Volume)))
            {
                Notify(nameof(VolumeText));
            }
        }

        Set(ref _isMuted, view.IsMuted, nameof(IsMuted));
        if (view.Eq is not null)
        {
            Eq?.Update(view.Eq);
        }

        UpdateDevices();
        UpdateApps();
        Notify(nameof(CanExpand));
        if (!CanExpand)
        {
            IsExpanded = false;
        }
    }

    /// <summary>Drops a device above or below another in this channel.</summary>
    public void MoveDevice(string deviceId, string targetId, bool below)
    {
        if (_view?.Devices.Any(d => d.Id == targetId) != true)
        {
            return;
        }

        var before = Before(_view, deviceId, targetId, below);
        var applied = Expect(v => ChannelViewEditor.MoveDevice(v, deviceId, before));
        edit(s =>
        {
            applied();
            return SettingsEditor.MoveDevice(s, Id, deviceId, before);
        });
    }

    /// <summary>Shows a change without making it. Null goes back to how things are.</summary>
    public void Preview(Func<ChannelView, ChannelView>? change)
    {
        _preview = change;
        UpdateDevices();
        UpdateApps();
    }

    /// <summary>Shows a device above or below another without moving it, or where it is for null.</summary>
    public void PreviewMove(string deviceId, (string TargetId, bool Below)? place) =>
        Preview(place is { } p ? v => ChannelViewEditor.MoveDevice(v, deviceId, Before(v, deviceId, p.TargetId, p.Below)) : null);

    /// <summary>Shows a change that has been sent to the mixer, until the mixer shows it.</summary>
    /// <returns>Call this when the mixer makes the change. Any thread will do.</returns>
    public Action Expect(Func<ChannelView, ChannelView> change)
    {
        var expected = new Expected(change);
        _expected.Add(expected);
        _view = _view is null ? null : change(_view);
        UpdateDevices();
        UpdateApps();
        return expected.Apply;
    }

    /// <summary>Moves a device one visible place up or down.</summary>
    public void MoveDevice(DeviceRow row, int step)
    {
        var target = Devices.IndexOf(row) + step;
        if (Devices.Contains(row) && target >= 0 && target < Devices.Count)
        {
            MoveDevice(row.Id, Devices[target].Id, below: step > 0);
        }
    }

    /// <summary>The order includes hidden devices, so "below" means before whatever follows the target there.</summary>
    private static string? Before(ChannelView view, string deviceId, string targetId, bool below) =>
        below ? view.Devices.Select(d => d.Id).SkipWhile(id => id != targetId).Skip(1).FirstOrDefault(id => id != deviceId) : targetId;

    private void UpdateDevices()
    {
        if (Shown is { } view)
        {
            Sync(Devices, view.Devices.Where(d => !d.IsHidden));
            Sync(HiddenDevices, view.Devices.Where(d => d.IsHidden && IsExpanded));
        }
    }

    private void Sync(ObservableCollection<DeviceRow> rows, IEnumerable<DeviceView> devices) =>
        CollectionSync.Update(rows, [.. devices], r => r.Id, d => d.Id, d => new DeviceRow(Id, d, edit), (r, d) => r.Update(d));

    private void UpdateApps()
    {
        if (Shown is { } view)
        {
            CollectionSync.Update(Apps, view.Apps, r => r.Key, a => a.Key, a => new AppRow(a, edit), (r, a) => r.Update(a));
        }
    }

    private ChannelView? Shown => _view is null || _preview is null ? _view : _preview(_view);

    private sealed class Expected(Func<ChannelView, ChannelView> change)
    {
        private volatile bool _isApplied;

        public Func<ChannelView, ChannelView> Change { get; } = change;

        public bool IsApplied => _isApplied;

        public void Apply() => _isApplied = true;
    }
}
