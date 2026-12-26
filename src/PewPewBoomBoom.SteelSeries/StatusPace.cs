namespace PewPewBoomBoom.SteelSeries;

/// <summary>
/// Decides how long to wait before asking the headset for its status. A headset that announces its changes is mostly
/// left alone, because status requests may cause crackle. One that hasn't announced anything, or that changed without
/// saying so, is asked often.
/// </summary>
public sealed class StatusPace(TimeSpan? asking = null, TimeSpan? listening = null)
{
    private readonly TimeSpan _listening = listening ?? TimeSpan.FromMinutes(1);
    private bool _announces;

    public TimeSpan Asking { get; } = asking ?? TimeSpan.FromMilliseconds(100);

    public TimeSpan Wait => _announces ? _listening : Asking;

    public void Announced() => _announces = true;

    /// <param name="isNews">Whether the reply held a change that wasn't announced first.</param>
    public void Answered(bool isNews) => _announces &= !isNews;
}
