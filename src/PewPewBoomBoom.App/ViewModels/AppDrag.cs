using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.App.ViewModels;

/// <summary>An app held above the channels. The channel it is over opens a slot for it.</summary>
public sealed class AppDrag : IDrag
{
    private readonly ChannelViewModel _home;
    private readonly AppRow _row;
    private ChannelViewModel _target;
    private AppRow _slot;

    public AppDrag(ChannelViewModel home, AppRow row)
    {
        _home = home;
        _row = row;
        _target = home;
        _slot = row;
        row.IsHeld = true;
        row.IsLanding = true;
        home.IsDropTarget = true;
    }

    public object Slot => _slot;

    /// <summary>Moves the slot to a channel. Anywhere that takes no apps sends it back where it was.</summary>
    public void MoveOver(ChannelViewModel? channel)
    {
        var target = TargetFor(channel);
        if (target != _target)
        {
            ClearTarget();
            _target = target;
            target.IsDropTarget = true;
            if (target != _home)
            {
                var app = _row.View;
                target.Preview(v => ChannelViewEditor.AddApp(v, app));
                _slot = target.Apps.First(a => a.Key == app.Key);
                _slot.IsHeld = true;
            }

            _slot.IsLanding = true;
        }
    }

    /// <summary>Whether <see cref="MoveOver"/> would move the slot.</summary>
    public bool WouldMove(ChannelViewModel? channel) => TargetFor(channel) != _target;

    public void Drop()
    {
        _target.IsDropTarget = false;
        if (_target != _home)
        {
            // Both channels show the result at once. The mixer confirms it a moment later.
            var app = _row.View;
            var left = _home.Expect(v => ChannelViewEditor.RemoveApp(v, app.Key));
            var arrived = _target.Expect(v => ChannelViewEditor.AddApp(v, app));
            _target.Preview(null);
            _row.PinTo(_target.Id, () =>
            {
                left();
                arrived();
            });
        }
    }

    public void Cancel()
    {
        MoveOver(null);
        _target.IsDropTarget = false;
    }

    public void Settle()
    {
        foreach (var row in new[] { _row, _slot })
        {
            row.IsHeld = false;
            row.IsLanding = false;
        }
    }

    private ChannelViewModel TargetFor(ChannelViewModel? channel) => channel is { AcceptsApps: true } ? channel : _home;

    private void ClearTarget()
    {
        _target.IsDropTarget = false;
        _slot.IsLanding = false;
        if (_target != _home)
        {
            _target.Preview(null);
        }

        _slot = _row;
    }
}
