using Microsoft.Win32;
using PewPewBoomBoom.Core.Eq;

namespace PewPewBoomBoom.Windows.Equalizer;

/// <summary>What Windows has stored about the effects on one output.</summary>
/// <param name="StreamEffect">The class of the effect that gets each app's sound.</param>
/// <param name="HasEffectList">Whether the driver brings a list of effects. Windows then ignores the single one.</param>
/// <param name="IsOff">Whether the user has switched off audio enhancements, which stops every effect.</param>
public sealed record OutputEffects(string? StreamEffect, bool HasEffectList, bool IsOff)
{
    public const string StreamEffectName = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},5";
    public const string EffectListName = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},13";
    public const string OffName = "{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5";

    /// <summary>Windows' own effect. It does nothing unless the user has switched on one of its enhancements.</summary>
    public const string WindowsEffect = "{62dc1a93-ae24-464c-a43e-452f824c4250}";

    private const string Outputs = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render";

    /// <param name="installedVersion">The version of the plug-in on this PC, or null for none.</param>
    public EqSupport Support(int? installedVersion) => this switch
    {
        // A maker's own effect stays, because replacing it could change how the device sounds.
        { HasEffectList: true } => EqSupport.Unavailable,
        { IsOff: false } when Is(EqPlugin.ClassId) && installedVersion == EqPlugin.Version => EqSupport.Ready,
        _ when StreamEffect is null || Is(WindowsEffect) || Is(EqPlugin.ClassId) => EqSupport.NotInstalled,
        _ => EqSupport.Unavailable,
    };

    /// <returns>Null for an output that Windows keeps no effects for.</returns>
    public static OutputEffects? Read(RegistryKey machine, string deviceId)
    {
        using var key = PathOf(deviceId) is { } path ? machine.OpenSubKey(path) : null;
        return key is null ? null : new OutputEffects(key.GetValue(StreamEffectName) as string, key.GetValue(EffectListName) is not null, key.GetValue(OffName) is 1);
    }

    /// <summary>The registry key of an output's effects. An id looks like {0.0.0.00000000}.{guid}.</summary>
    public static string? PathOf(string deviceId) => KeyOf(deviceId) is { } key ? $@"{Outputs}\{key}\FxProperties" : null;

    /// <returns>Null for anything but an output's id, because this becomes part of a path that an administrator writes to.</returns>
    public static string? KeyOf(string deviceId) =>
        deviceId.StartsWith("{0.0.0.", StringComparison.Ordinal) && Guid.TryParseExact(deviceId[(deviceId.LastIndexOf('.') + 1)..], "B", out var id) ? id.ToString("B") : null;

    private bool Is(string effect) => string.Equals(StreamEffect, effect, StringComparison.OrdinalIgnoreCase);
}
