using System.Collections.Immutable;

namespace PewPewBoomBoom.Core;

public sealed record EqPreset(string Id, string Name, ImmutableArray<EqBand> Bands);

/// <summary>Built-in static EQ presets for render channels.</summary>
public static class EqPresets
{
    public const string OffId = "off";
    public const string CustomId = "custom";
    public const string OverwatchId = "overwatch";
    public const string BattlefieldId = "battlefield";
    public const string ChatId = "chat";
    public const string WarmId = "warm";

    public static ImmutableArray<EqBand> DefaultCustomBands { get; } =
    [
        new(EqFilterType.LowShelf, 80, 0, 0.71),
        new(EqFilterType.Peaking, 250, 0, 1.0),
        new(EqFilterType.Peaking, 800, 0, 1.0),
        new(EqFilterType.Peaking, 2400, 0, 1.2),
        new(EqFilterType.Peaking, 4500, 0, 1.4),
        new(EqFilterType.HighShelf, 8000, 0, 0.71),
    ];

    public static EqPreset Off { get; } = new(OffId, "Off", DefaultCustomBands);

    public static EqPreset Overwatch { get; } = new(
        OverwatchId,
        "Overwatch",
        [
            new(EqFilterType.LowShelf, 80, -2.5, 0.71),
            new(EqFilterType.Peaking, 250, -1.5, 1.0),
            new(EqFilterType.Peaking, 900, 0.5, 1.0),
            new(EqFilterType.Peaking, 2400, 2.5, 1.2),
            new(EqFilterType.Peaking, 4200, 2.0, 1.4),
            new(EqFilterType.HighShelf, 8000, -1.5, 0.71),
        ]);

    public static EqPreset Battlefield { get; } = new(
        BattlefieldId,
        "Battlefield",
        [
            new(EqFilterType.LowShelf, 75, -4.5, 0.71),
            new(EqFilterType.Peaking, 200, -2.0, 1.1),
            new(EqFilterType.Peaking, 800, 0.5, 1.0),
            new(EqFilterType.Peaking, 2000, 2.5, 1.2),
            new(EqFilterType.Peaking, 3800, 2.5, 1.4),
            new(EqFilterType.HighShelf, 7500, -1.0, 0.71),
        ]);

    public static EqPreset Chat { get; } = new(
        ChatId,
        "Chat",
        [
            new(EqFilterType.LowShelf, 110, -5.0, 0.71),
            new(EqFilterType.Peaking, 300, -1.5, 1.2),
            new(EqFilterType.Peaking, 1200, 0.5, 1.0),
            new(EqFilterType.Peaking, 2800, 2.5, 1.2),
            new(EqFilterType.Peaking, 5500, -1.5, 1.6),
            new(EqFilterType.HighShelf, 9500, -2.0, 0.71),
        ]);

    public static EqPreset Warm { get; } = new(
        WarmId,
        "Warm",
        [
            new(EqFilterType.LowShelf, 90, 2.0, 0.71),
            new(EqFilterType.Peaking, 250, 0.5, 0.9),
            new(EqFilterType.Peaking, 1000, 0.0, 1.0),
            new(EqFilterType.Peaking, 3000, -0.5, 1.0),
            new(EqFilterType.Peaking, 5500, 0.5, 1.1),
            new(EqFilterType.HighShelf, 10000, 1.5, 0.71),
        ]);

    public static ImmutableArray<EqPreset> All { get; } = [Off, Overwatch, Battlefield, Chat, Warm];

    public static EqPreset? Find(string? id) =>
        id is null ? null : All.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
}
