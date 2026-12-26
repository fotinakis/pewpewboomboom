using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using Microsoft.Win32;
using PewPewBoomBoom.Core;
using PewPewBoomBoom.Core.Eq;
using PewPewBoomBoom.Windows.Equalizer;

namespace PewPewBoomBoom.Tests;

/// <summary>A place in this user's registry that stands in for the whole PC's, and a folder for the plug-in.</summary>
public sealed class FakeMachine : ISoundServices, IDisposable
{
    public const string Speakers = "{0.0.0.00000000}.{fa18b265-5e79-4272-b986-1c2ab911c95d}";
    public const string Headset = "{0.0.0.00000000}.{0b2f1f3e-91b6-4d43-a3a5-4b1cf0f2a4c1}";

    private readonly string _path = $@"Software\PewPewBoomBoom.Tests\{Guid.NewGuid():N}";

    public FakeMachine() => Root = Registry.CurrentUser.CreateSubKey(_path);

    public RegistryKey Root { get; }

    public string Folder { get; } = Path.Combine(Path.GetTempPath(), "ppbb-" + Guid.NewGuid().ToString("N"));

    /// <summary>What happened to the sound services.</summary>
    public List<string> Log { get; } = [];

    public EqInstaller Installer => new(Root, Folder, this, () => [1, 2, 3]);

    public void AddOutput(string id, params (string Name, object Value)[] effects)
    {
        using var key = Root.CreateSubKey(OutputEffects.PathOf(id)!);
        foreach (var (name, value) in effects)
        {
            key.SetValue(name, value);
        }
    }

    public IReadOnlyList<string> Dump(string id)
    {
        using var key = Root.OpenSubKey(OutputEffects.PathOf(id)!)!;
        return [.. key.GetValueNames().Order(StringComparer.Ordinal).Select(n => $"{n} {key.GetValueKind(n)} {(key.GetValue(n) is string[] list ? string.Join('|', list) : key.GetValue(n))}")];
    }

    public EqSupport Support(string id) => OutputEffects.Read(Root, id)?.Support(EqInstaller.InstalledVersion(Root)) ?? EqSupport.Unavailable;

    public IDisposable Pause()
    {
        Log.Add("stop");
        return new Resume(Log);
    }

    public void Dispose()
    {
        Root.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_path);
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }
    }

    private sealed class Resume(List<string> log) : IDisposable
    {
        public void Dispose() => log.Add("start");
    }
}

public sealed class OutputEffectsTests : IDisposable
{
    private readonly FakeMachine _machine = new();

    [Theory]
    [InlineData(null, false, false, 1, EqSupport.NotInstalled)]
    [InlineData("{62DC1A93-AE24-464C-A43E-452F824C4250}", false, true, null, EqSupport.NotInstalled)]
    [InlineData("{11111111-2222-3333-4444-555555555555}", false, false, 1, EqSupport.Unavailable)]
    [InlineData(null, true, false, 1, EqSupport.Unavailable)]
    [InlineData(EqPlugin.ClassId, true, false, 1, EqSupport.Unavailable)]
    [InlineData(EqPlugin.ClassId, false, false, EqPlugin.Version, EqSupport.Ready)]
    [InlineData(EqPlugin.ClassId, false, true, EqPlugin.Version, EqSupport.NotInstalled)]
    [InlineData(EqPlugin.ClassId, false, false, EqPlugin.Version + 1, EqSupport.NotInstalled)]
    [InlineData(EqPlugin.ClassId, false, false, null, EqSupport.NotInstalled)]
    public void Only_outputs_without_a_makers_effect_can_have_it(string? effect, bool hasList, bool isOff, int? installed, EqSupport expected) =>
        Assert.Equal(expected, new OutputEffects(effect, hasList, isOff).Support(installed));

    [Fact]
    public void Reads_what_windows_has_stored()
    {
        _machine.AddOutput(FakeMachine.Speakers, (OutputEffects.StreamEffectName, "x"), (OutputEffects.EffectListName, new[] { "y" }), (OutputEffects.OffName, 1));
        _machine.AddOutput(FakeMachine.Headset);
        Assert.Equal(new OutputEffects("x", true, true), OutputEffects.Read(_machine.Root, FakeMachine.Speakers));
        Assert.Equal(new OutputEffects(null, false, false), OutputEffects.Read(_machine.Root, FakeMachine.Headset));
    }

    [Theory]
    [InlineData("")]
    [InlineData("speakers")]
    [InlineData(@"{0.0.0.00000000}.{..\..\..\Run}")]
    [InlineData("{0.0.1.00000000}.{fa18b265-5e79-4272-b986-1c2ab911c95d}")]
    [InlineData("{0.0.0.00000000}.{fa18b265-5e79-4272-b986-000000000000}")]
    public void Anything_but_a_known_output_is_unavailable(string id) => Assert.Equal(EqSupport.Unavailable, _machine.Support(id));

    public void Dispose() => _machine.Dispose();
}

public sealed class EqInstallerTests : IDisposable
{
    private readonly FakeMachine _machine = new();

    public EqInstallerTests()
    {
        _machine.AddOutput(FakeMachine.Speakers);
        _machine.AddOutput(FakeMachine.Headset, (OutputEffects.StreamEffectName, OutputEffects.WindowsEffect), (OutputEffects.OffName, 1), ("other,1", 7));
    }

    [Fact]
    public void Removing_puts_back_exactly_what_was_there()
    {
        var before = (_machine.Dump(FakeMachine.Speakers), _machine.Dump(FakeMachine.Headset));
        _machine.Installer.Install([FakeMachine.Speakers, FakeMachine.Headset]);
        Assert.Equal((EqSupport.Ready, EqSupport.Ready), (_machine.Support(FakeMachine.Speakers), _machine.Support(FakeMachine.Headset)));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Path.Combine(_machine.Folder, EqPlugin.FileName)));
        Assert.Equal(EqLink.Size, new FileInfo(Path.Combine(_machine.Folder, EqPlugin.LinkName)).Length);

        _machine.Installer.Remove();
        Assert.Equal(before.Item1, _machine.Dump(FakeMachine.Speakers));
        Assert.Equal(before.Item2, _machine.Dump(FakeMachine.Headset));
        Assert.False(Directory.Exists(_machine.Folder));
        Assert.Null(EqInstaller.InstalledVersion(_machine.Root));
        using var classes = _machine.Root.OpenSubKey(@"SOFTWARE\Classes\CLSID");
        Assert.Empty(classes!.GetSubKeyNames());
        Assert.Equal(["stop", "start", "stop", "start"], _machine.Log);
    }

    [Fact]
    public void Windows_finds_the_plugin()
    {
        _machine.Installer.Install([FakeMachine.Speakers]);
        using var server = _machine.Root.OpenSubKey($@"SOFTWARE\Classes\CLSID\{EqPlugin.ClassId}\InprocServer32");
        Assert.Equal(Path.Combine(_machine.Folder, EqPlugin.FileName), server!.GetValue(""));
        using var effect = _machine.Root.OpenSubKey($@"SOFTWARE\Classes\AudioEngine\AudioProcessingObjects\{EqPlugin.ClassId}");
        Assert.Equal(15, effect!.GetValue("Flags"));
    }

    [Fact]
    public void Installing_again_keeps_the_values_from_before()
    {
        var before = _machine.Dump(FakeMachine.Headset);
        _machine.Installer.Install([FakeMachine.Headset]);
        using (var key = _machine.Root.OpenSubKey(OutputEffects.PathOf(FakeMachine.Headset)!, writable: true))
        {
            key!.SetValue(OutputEffects.OffName, 1);
        }

        _machine.Installer.Install([FakeMachine.Headset]);
        Assert.Equal(EqSupport.Ready, _machine.Support(FakeMachine.Headset));
        _machine.Installer.Remove();
        Assert.Equal(before, _machine.Dump(FakeMachine.Headset));
    }

    [Fact]
    public void An_output_with_a_new_effect_is_left_alone()
    {
        _machine.Installer.Install([FakeMachine.Speakers]);
        _machine.AddOutput(FakeMachine.Speakers, (OutputEffects.StreamEffectName, "{11111111-2222-3333-4444-555555555555}"));
        var changed = _machine.Dump(FakeMachine.Speakers);
        _machine.Installer.Remove();
        Assert.Equal(changed, _machine.Dump(FakeMachine.Speakers));
    }

    [Fact]
    public void Sound_never_stops_for_nothing()
    {
        _machine.Installer.Remove();
        _machine.AddOutput(FakeMachine.Speakers, (OutputEffects.EffectListName, new[] { "y" }));
        _machine.Installer.Install([FakeMachine.Speakers, "nonsense"]);
        Assert.Empty(_machine.Log);
        Assert.False(Directory.Exists(_machine.Folder));
    }

    [Fact]
    public void A_failure_changes_no_output_and_brings_sound_back()
    {
        var before = _machine.Dump(FakeMachine.Headset);

        // A file where the folder should be.
        File.WriteAllText(_machine.Folder, "");
        Assert.ThrowsAny<IOException>(() => _machine.Installer.Install([FakeMachine.Headset]));
        File.Delete(_machine.Folder);
        Assert.Equal(before, _machine.Dump(FakeMachine.Headset));
        Assert.Equal(["stop", "start"], _machine.Log);
    }

    [Fact]
    public void Only_administrators_can_replace_the_shared_memory()
    {
        _machine.Installer.Install([FakeMachine.Speakers]);
        var access = new FileInfo(Path.Combine(_machine.Folder, EqPlugin.LinkName)).GetAccessControl();
        Assert.True(access.AreAccessRulesProtected);
        Assert.Equal(4, access.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)).Count);
    }

    public void Dispose() => _machine.Dispose();
}

public sealed class EqLinkTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "ppbb-" + Guid.NewGuid().ToString("N"));

    private byte[] Bytes
    {
        get
        {
            using var file = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var bytes = new byte[file.Length];
            file.ReadExactly(bytes);
            return bytes;
        }
    }

    [Fact]
    public void Needs_the_file_of_the_installer()
    {
        Assert.Null(EqLink.TryOpen(_path));
        File.WriteAllBytes(_path, new byte[100]);
        Assert.Null(EqLink.TryOpen(_path));
        File.WriteAllBytes(_path, new byte[EqLink.Size]);
        using var link = EqLink.TryOpen(_path);
        Assert.NotNull(link);
    }

    /// <summary>The plug-in's tests hold the same numbers.</summary>
    [Fact]
    public void The_layout_is_the_one_the_plugin_knows()
    {
        Assert.Equal((0, 8, 16, 176), (EqLink.Alive, EqLink.FallbackCurve, EqLink.Curves, EqLink.Streams));
        Assert.Equal((0, 4, 8, 12, 16), (EqLink.Owner, EqLink.Turn, EqLink.Curve, EqLink.Blocks, EqLink.Peaks));
        Assert.Equal((144, 9392), (EqLink.StreamSize, EqLink.Size));
        Assert.Equal(EqLink.Streams, EqLink.Curves + (EqLink.CurveCount * EqCurve.Frequencies.Length * sizeof(float)));
    }

    [Fact]
    public void Writes_where_the_plugin_reads()
    {
        File.WriteAllBytes(_path, new byte[EqLink.Size]);
        using (var link = EqLink.TryOpen(_path)!)
        {
            link.SetAlive(123456789012);
            link.SetFallback(3);
            link.SetCurve(1, [.. Enumerable.Range(1, 10).Select(i => (double)i)]);
            link.SetStreamCurve(2, 1);
        }

        Assert.Equal(123456789012, BitConverter.ToInt64(Bytes, 0));
        Assert.Equal(3, BitConverter.ToInt32(Bytes, 8));
        Assert.Equal((0f, 1f, 10f, 0f), (BitConverter.ToSingle(Bytes, 52), BitConverter.ToSingle(Bytes, 56), BitConverter.ToSingle(Bytes, 92), BitConverter.ToSingle(Bytes, 96)));
        Assert.Equal(1, BitConverter.ToInt32(Bytes, 176 + (2 * 144) + 8));
    }

    [Fact]
    public void Reads_what_the_plugin_writes()
    {
        var bytes = new byte[EqLink.Size];
        var second = bytes.AsSpan(176 + 144);
        MemoryMarshal.Write(second, 77);
        MemoryMarshal.Write(second[4..], 5);
        MemoryMarshal.Write(second[12..], 9);
        MemoryMarshal.Write(second[(16 + (31 * 4))..], 0.5f);
        File.WriteAllBytes(_path, bytes);
        using var link = EqLink.TryOpen(_path)!;
        var streams = link.ReadStreams();
        Assert.Equal(64, streams.Length);
        Assert.Equal((true, 5u, 9u), (streams[1].IsOpen, streams[1].Turn, streams[1].Blocks));
        Assert.Equal((32, 0.5f), (streams[1].Peaks.Length, streams[1].Peaks[31]));
        Assert.False(streams[0].IsOpen);
    }

    public void Dispose() => File.Delete(_path);
}

public sealed class PluginEqualizerTests : IDisposable
{
    private readonly FakeMachine _machine = new();
    private readonly List<Exception> _failures = [];

    private static EqPlan Plan(double game) => new(
        new[] { ChannelId.Master, ChannelId.Game, ChannelId.Chat, ChannelId.Aux }.ToDictionary(id => id, id => (IReadOnlyList<double>)[.. Enumerable.Repeat(id == ChannelId.Game ? game : 0, 10)]),
        []);

    private static void WaitFor(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), "Timed out.");
            Thread.Sleep(5);
        }
    }

    private float GameGain()
    {
        using var file = new FileStream(Path.Combine(_machine.Folder, EqPlugin.LinkName), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var bytes = new byte[EqLink.Size];
        file.ReadExactly(bytes);
        return BitConverter.ToInt64(bytes) == 0 ? float.NaN : BitConverter.ToSingle(bytes, 56);
    }

    [Fact]
    public void Follows_the_plan_once_it_is_installed()
    {
        _machine.AddOutput(FakeMachine.Speakers);
        using (var equalizer = new PluginEqualizer(_machine.Root, _machine.Folder, _failures.Add))
        {
            var changes = 0;
            equalizer.Changed += () => changes++;
            equalizer.Apply(Plan(3));
            Assert.Equal(EqSupport.NotInstalled, equalizer.SupportFor(FakeMachine.Speakers));

            _machine.Installer.Install([FakeMachine.Speakers]);
            equalizer.Recheck();
            Assert.Equal(1, changes);
            Assert.Equal(EqSupport.Ready, equalizer.SupportFor(FakeMachine.Speakers));
            WaitFor(() => GameGain() is 3);
            equalizer.Apply(Plan(-5));
            WaitFor(() => GameGain() is -5);
        }

        Assert.True(float.IsNaN(GameGain()), "says goodbye, so that sound is unchanged at once");
        Assert.Empty(_failures);
    }

    public void Dispose() => _machine.Dispose();
}

public class SoundServicesTests
{
    [Fact]
    public void Knows_which_services_need_the_sound_services()
    {
        const int Connect = 1;
        var manager = SoundServices.OpenSCManager(null, null, Connect);
        try
        {
            Assert.Contains("Audiosrv", SoundServices.Dependents(manager, "AudioEndpointBuilder"), StringComparer.OrdinalIgnoreCase);
        }
        catch (Win32Exception)
        {
            // This Windows has no sound services.
        }
        finally
        {
            SoundServices.CloseServiceHandle(manager);
        }
    }
}

public class AppLevelsTests
{
    [Fact]
    public void Outputs_that_are_gone_have_no_apps()
    {
        using var levels = new AppLevels();
        levels.Refresh([FakeMachine.Speakers]);
        Assert.Empty(levels.Read());
    }
}
