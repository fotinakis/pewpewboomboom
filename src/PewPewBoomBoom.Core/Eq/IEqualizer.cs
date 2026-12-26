namespace PewPewBoomBoom.Core.Eq;

/// <summary>What a way of equalizing can do on one output.</summary>
public enum EqSupport
{
    /// <summary>This output can't have it. Sound plays normally.</summary>
    Unavailable,

    /// <summary>It would work once the user has installed it.</summary>
    NotInstalled,

    Ready,
}

/// <summary>
/// A way to change the tone of each app's sound. All methods are called from the mixer's thread.
/// <see cref="Changed"/> may be raised from any thread.
/// </summary>
public interface IEqualizer : IDisposable
{
    /// <summary>The support of an output changed.</summary>
    event Action? Changed;

    EqSupport SupportFor(string deviceId);

    /// <summary>Makes sound follow a plan. Called on every pass, usually with the same plan as before.</summary>
    void Apply(EqPlan plan);
}
