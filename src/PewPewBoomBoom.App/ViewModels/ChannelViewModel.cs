using System.Collections.ObjectModel;
using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.App.ViewModels;

/// <summary>One column of the mixer.</summary>
public sealed class ChannelViewModel(ChannelId id, Action<Func<MixerSettings, MixerSettings>> edit) : ObservableObject
{
    private ChannelView? _view;
    private double _volume;
    private double? _pendingVolume;
    private bool _isMuted;
    private bool _isExpanded;

    public ChannelId Id { get; } = id;

    public string Name => Id.ToString();

    public string VolumeName => $"{Name} volume";

    public string MuteName => $"Mute {Name}";

    public bool AcceptsApps => Id != ChannelId.Mic;

    public ObservableCollection<DeviceRow> Devices { get; } = [];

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

    public void Update(ChannelView view)
    {
        _view = view;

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
        UpdateDevices();
        CollectionSync.Update(Apps, view.Apps, r => r.Key, a => a.Key, a => new AppRow(a, edit), (r, a) => r.Update(a));
        Notify(nameof(CanExpand));
    }

    /// <summary>Drops a device above or below another in this channel.</summary>
    public void MoveDevice(string deviceId, string targetId, bool below)
    {
        // The order includes hidden devices, so "below" means before whatever follows the target there.
        var ids = _view?.Devices.Select(d => d.Id).ToList() ?? [];
        var index = ids.IndexOf(targetId);
        if (index < 0)
        {
            return;
        }

        var before = below ? ids.Skip(index + 1).FirstOrDefault(id => id != deviceId) : targetId;
        edit(s => SettingsEditor.MoveDevice(s, Id, deviceId, before));
    }

    /// <summary>Moves a device one visible place up or down.</summary>
    public void MoveDevice(DeviceRow row, int step)
    {
        var target = Devices.IndexOf(row) + step;
        if (Devices.Contains(row) && target >= 0 && target < Devices.Count && !Devices[target].IsHidden)
        {
            MoveDevice(row.Id, Devices[target].Id, below: step > 0);
        }
    }

    private void UpdateDevices()
    {
        if (_view is not null)
        {
            var rows = _view.Devices.Where(d => !d.IsHidden).Concat(IsExpanded ? _view.Devices.Where(d => d.IsHidden) : []).ToList();
            CollectionSync.Update(Devices, rows, r => r.Id, d => d.Id, d => new DeviceRow(Id, d, edit), (r, d) => r.Update(d));
        }
    }
}
