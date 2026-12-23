namespace PewPewBoomBoom.Core;

/// <summary>Chooses which sessions the mixer manages.</summary>
public static class AppSessions
{
    /// <summary>Windows' own audio engine. Its streams carry the output of virtual devices, not an app.</summary>
    private const string AudioEngine = "audiodg.exe";

    /// <summary>Playback sessions, without the ones that belong to Windows or to an add-on's own audio engine.</summary>
    public static IReadOnlyList<AudioSession> Managed(AudioSnapshot snapshot, IReadOnlySet<string> companions)
    {
        var outputs = snapshot.Devices.Where(d => d.Flow == DeviceFlow.Render).Select(d => d.Id).ToHashSet();
        return [.. snapshot.Sessions.Where(s => outputs.Contains(s.DeviceId) && s.AppKey != AudioEngine && (s.AppKey is null || !companions.Contains(s.AppKey)))];
    }

    /// <summary>One app can play from several processes. Discord uses two.</summary>
    public static ILookup<string, AudioSession> ByApp(IEnumerable<AudioSession> managed) =>
        managed.Where(s => s is { AppKey: not null, IsSystemSounds: false }).ToLookup(s => s.AppKey!);
}
