namespace PewPewBoomBoom.App.ViewModels;

/// <summary>A device held above its channel's list. The other devices make room for it.</summary>
public sealed class DeviceDrag : IDrag
{
    private readonly ChannelViewModel _channel;
    private readonly DeviceRow _row;
    private (string TargetId, bool Below)? _place;

    public DeviceDrag(ChannelViewModel channel, DeviceRow row)
    {
        _channel = channel;
        _row = row;
        row.IsHeld = true;
    }

    public object Slot => _row;

    /// <summary>Opens the slot at a place among the channel's visible devices, or back where it was for null.</summary>
    public void MoveTo(int? index)
    {
        _place = PlaceAt(index);
        _channel.PreviewMove(_row.Id, _place);
    }

    /// <summary>Whether <see cref="MoveTo"/> would move the slot.</summary>
    public bool WouldMove(int? index) => PlaceAt(index) != _place;

    public void Drop()
    {
        _channel.Preview(null);
        if (_place is { } place)
        {
            _channel.MoveDevice(_row.Id, place.TargetId, place.Below);
        }
    }

    public void Cancel() => _channel.Preview(null);

    public void Settle() => _row.IsHeld = false;

    private (string TargetId, bool Below)? PlaceAt(int? index)
    {
        var order = _channel.VisibleIds.ToList();
        var others = order.Where(id => id != _row.Id).ToList();
        return index is not { } i || i == order.IndexOf(_row.Id) || others.Count == 0 ? null
            : i <= 0 ? (others[0], false)
            : (others[Math.Min(i, others.Count) - 1], true);
    }
}
