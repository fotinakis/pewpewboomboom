namespace PewPewBoomBoom.Core;

public enum EqSystemStatus
{
    Disabled,
    Ready,
    NeedsSetup,
    Unavailable,
}

public sealed record EqSnapshot(EqSystemStatus Status, IReadOnlyDictionary<ChannelId, bool> ChannelActive);

/// <summary>Applies per-channel static EQ to Windows render streams.</summary>
public interface IEqEngine : IDisposable
{
    EqSnapshot Status { get; }

    void Sync(
        IReadOnlyDictionary<ChannelId, ResolvedChannelEq> channels,
        IReadOnlyDictionary<ChannelId, string?> targets,
        IReadOnlyDictionary<string, ChannelId> appChannels);
}
