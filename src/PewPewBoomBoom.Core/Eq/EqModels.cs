using System.Collections.Immutable;

namespace PewPewBoomBoom.Core;

public enum EqFilterType
{
    LowShelf,
    Peaking,
    HighShelf,
}

/// <summary>One static parametric EQ filter band.</summary>
public sealed record EqBand(EqFilterType Type, double FrequencyHz, double GainDb, double Q, bool Enabled = true)
{
    public const double MinFrequencyHz = 20.0;
    public const double MaxFrequencyHz = 20000.0;
    public const double MinGainDb = -12.0;
    public const double MaxGainDb = 12.0;
    public const double MinQ = 0.3;
    public const double MaxQ = 10.0;

    public EqBand Clamp() => this with
    {
        FrequencyHz = double.IsFinite(FrequencyHz) ? Math.Clamp(FrequencyHz, MinFrequencyHz, MaxFrequencyHz) : 1000.0,
        GainDb = double.IsFinite(GainDb) ? Math.Clamp(GainDb, MinGainDb, MaxGainDb) : 0.0,
        Q = double.IsFinite(Q) ? Math.Clamp(Q, MinQ, MaxQ) : 1.0,
    };
}

/// <summary>Simple macro tilt applied on top of a channel's selected preset or custom bands.</summary>
public sealed record EqTilt(double BassDb = 0, double ClarityDb = 0, double TrebleDb = 0)
{
    public const double MinDb = -6.0;
    public const double MaxDb = 6.0;
    private const double Epsilon = 1e-4;

    public static EqTilt Neutral { get; } = new();

    public bool IsNeutral =>
        Math.Abs(BassDb) < Epsilon
        && Math.Abs(ClarityDb) < Epsilon
        && Math.Abs(TrebleDb) < Epsilon;

    public EqTilt Clamp() => new(
        double.IsFinite(BassDb) ? Math.Clamp(BassDb, MinDb, MaxDb) : 0.0,
        double.IsFinite(ClarityDb) ? Math.Clamp(ClarityDb, MinDb, MaxDb) : 0.0,
        double.IsFinite(TrebleDb) ? Math.Clamp(TrebleDb, MinDb, MaxDb) : 0.0);

    public ImmutableArray<EqBand> ToBands()
    {
        var builder = ImmutableArray.CreateBuilder<EqBand>(3);
        if (Math.Abs(BassDb) >= Epsilon)
        {
            builder.Add(new EqBand(EqFilterType.LowShelf, 120.0, BassDb, 0.707));
        }

        if (Math.Abs(ClarityDb) >= Epsilon)
        {
            builder.Add(new EqBand(EqFilterType.Peaking, 2500.0, ClarityDb, 0.85));
        }

        if (Math.Abs(TrebleDb) >= Epsilon)
        {
            builder.Add(new EqBand(EqFilterType.HighShelf, 7500.0, TrebleDb, 0.707));
        }

        return builder.ToImmutable();
    }
}

/// <summary>Persisted EQ configuration for one render channel.</summary>
public sealed record ChannelEqSettings
{
    public bool Enabled { get; init; }

    public string PresetId { get; init; } = EqPresets.OffId;

    public bool AutoSwitchGames { get; init; } = true;

    public EqTilt Tilt { get; init; } = EqTilt.Neutral;

    public ImmutableArray<EqBand> CustomBands { get; init; } = [];

    /// <summary>Per-game preset overrides keyed by <see cref="AudioSession.AppKey"/>.</summary>
    public ImmutableDictionary<string, string> GamePresets { get; init; } =
        ImmutableDictionary.Create<string, string>(StringComparer.OrdinalIgnoreCase);

    public static ChannelEqSettings Off { get; } = new();

    public bool IsDefault =>
        !Enabled
        && PresetId == EqPresets.OffId
        && AutoSwitchGames
        && Tilt.IsNeutral
        && CustomBands.IsDefaultOrEmpty
        && GamePresets.IsEmpty;
}

/// <summary>Effective static EQ for a channel after game auto-switching and quick tilt.</summary>
public sealed record ResolvedChannelEq(
    bool IsActive,
    string PresetId,
    string PresetName,
    string? AutoMatchedGameKey,
    string? AutoMatchedGameName,
    ImmutableArray<EqBand> BaseBands,
    ImmutableArray<EqBand> EffectiveBands,
    double PreampDb);

/// <summary>Biquad filter stages compiled for a specific sample rate.</summary>
public sealed record CompiledChannelEq(
    bool IsActive,
    float PreampLinear,
    ImmutableArray<BiquadCoefficients> Stages);
