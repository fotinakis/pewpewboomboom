using System.Diagnostics;
using System.Security.AccessControl;
using Microsoft.Win32;
using PewPewBoomBoom.Core.Eq;

namespace PewPewBoomBoom.Windows.Equalizer;

/// <summary>
/// Puts the plug-in on outputs and takes it off again. Needs an administrator, and stops all sound for a few seconds.
/// What an output had before is kept and comes back when the plug-in goes.
/// </summary>
/// <param name="machine">HKEY_LOCAL_MACHINE.</param>
public sealed class EqInstaller(RegistryKey machine, string folder, ISoundServices services, Func<byte[]> plugin)
{
    private const string Home = @"SOFTWARE\PewPewBoomBoom\Equalizer";
    private const string Before = Home + @"\Before";
    private const string Class = @"SOFTWARE\Classes\CLSID\" + EqPlugin.ClassId;
    private const string Effect = @"SOFTWARE\Classes\AudioEngine\AudioProcessingObjects\" + EqPlugin.ClassId;
    private const string VersionName = "Version";

    /// <summary>The kinds of sound that the effect is for. The one here is ordinary playback, which every app uses unless it asks for another.</summary>
    private const string ModesName = "{d3993a3f-99c2-4402-b5ec-a92a0367664b},5";
    private const string DefaultMode = "{C18E2F7E-933D-4965-B7D1-1EEF228D2AF3}";

    /// <summary>Windows' audio engine and the logged-in user may read and write the shared memory. Only administrators may replace it.</summary>
    private const string LinkAccess = "D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;0x12019f;;;LS)(A;;0x12019f;;;IU)";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    /// <summary>In the order in which they are written. The first one marks an output as ours, so it is the last to go back.</summary>
    private static readonly string[] Names = [OutputEffects.StreamEffectName, ModesName, OutputEffects.OffName];

    public static EqInstaller ForThisPc() => new(Registry.LocalMachine, EqPlugin.Folder, new SoundServices(), EqPlugin.Read);

    /// <returns>Null when the plug-in isn't on this PC.</returns>
    public static int? InstalledVersion(RegistryKey machine)
    {
        using var key = machine.OpenSubKey(Home);
        return key?.GetValue(VersionName) as int?;
    }

    /// <summary>Puts the plug-in on every one of these outputs that can have it, or on none if something fails.</summary>
    public void Install(IReadOnlyList<string> deviceIds)
    {
        var installed = InstalledVersion(machine);
        var outputs = deviceIds.Where(id => OutputEffects.Read(machine, id)?.Support(installed) == EqSupport.NotInstalled).Distinct().ToList();
        if (outputs.Count == 0)
        {
            return;
        }

        var file = plugin();
        using (services.Pause())
        {
            var done = new List<string>();
            try
            {
                WriteFiles(file);
                Register();
                foreach (var output in outputs)
                {
                    done.Add(OutputEffects.KeyOf(output)!);
                    PutOn(output);
                }
            }
            catch
            {
                done.ForEach(TakeOff);
                throw;
            }
        }
    }

    /// <summary>Takes the plug-in off this PC.</summary>
    public void Remove()
    {
        if (InstalledVersion(machine) is null && !Directory.Exists(folder))
        {
            return;
        }

        using (services.Pause())
        {
            using (var before = machine.OpenSubKey(Before))
            {
                foreach (var output in before?.GetSubKeyNames() ?? [])
                {
                    TakeOff(output);
                }
            }

            foreach (var key in new[] { Class, Effect, Home })
            {
                machine.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
            }

            foreach (var file in new[] { EqPlugin.FileName, EqPlugin.FileName + ".new", EqPlugin.LinkName })
            {
                Insist(() => File.Delete(Path.Combine(folder, file)));
            }

            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
            }
        }
    }

    private static RegistryKey? OpenOutput(RegistryKey machine, string key) =>
        // Windows lets administrators do no more than this.
        machine.OpenSubKey(OutputEffects.PathOf("{0.0.0.00000000}." + key)!, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.QueryValues | RegistryRights.SetValue);

    private static void Copy(RegistryKey from, RegistryKey to, string name)
    {
        if (from.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is { } value)
        {
            to.SetValue(name, value, from.GetValueKind(name));
        }
        else
        {
            to.DeleteValue(name, throwOnMissingValue: false);
        }
    }

    /// <summary>The audio engine lets go of a file a moment after its service has stopped.</summary>
    private static void Insist(Action work)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                work();
                return;
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && watch.Elapsed < Patience)
            {
                Thread.Sleep(50);
            }
        }
    }

    private void WriteFiles(byte[] file)
    {
        Directory.CreateDirectory(folder);

        // A full disk must not leave half a plug-in in place of a working one.
        var target = Path.Combine(folder, EqPlugin.FileName);
        Insist(() => File.WriteAllBytes(target + ".new", file));
        Insist(() => File.Move(target + ".new", target, overwrite: true));

        // Not emptied, because a running app may have it open.
        var link = new FileInfo(Path.Combine(folder, EqPlugin.LinkName));
        Insist(() =>
        {
            using var stream = new FileStream(link.FullName, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
            if (stream.Length < EqLink.Size)
            {
                stream.SetLength(EqLink.Size);
            }
        });
        var access = new FileSecurity();
        access.SetSecurityDescriptorSddlForm(LinkAccess, AccessControlSections.Access);
        link.SetAccessControl(access);
    }

    private void Register()
    {
        using (var server = machine.CreateSubKey(Class + @"\InprocServer32"))
        {
            server.SetValue("", Path.Combine(folder, EqPlugin.FileName));
            server.SetValue("ThreadingModel", "Both");
        }

        using (var effect = machine.CreateSubKey(Effect))
        {
            effect.SetValue("FriendlyName", "PewPewBoomBoom EQ");
            effect.SetValue("Copyright", "MIT");
            effect.SetValue("APOInterface0", "{FD7F2B29-24D0-4B5C-B177-592C39F9CA10}");
            foreach (var name in new[] { "MajorVersion", "MinInputConnections", "MaxInputConnections", "MinOutputConnections", "MaxOutputConnections", "NumAPOInterfaces" })
            {
                effect.SetValue(name, 1);
            }

            effect.SetValue("MinorVersion", 0);
            effect.SetValue("Flags", 15);
            effect.SetValue("MaxInstances", -1);
        }

        using var home = machine.CreateSubKey(Home);
        home.SetValue(VersionName, EqPlugin.Version);
    }

    private void PutOn(string output)
    {
        using var effects = OpenOutput(machine, OutputEffects.KeyOf(output)!) ?? throw new IOException("The output is gone.");

        // Installing again must not save our own effect as the one from before.
        if (!IsOurs(effects))
        {
            var path = $@"{Before}\{OutputEffects.KeyOf(output)}";
            machine.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
            using var before = machine.CreateSubKey(path);
            foreach (var name in Names)
            {
                Copy(effects, before, name);
            }
        }

        effects.SetValue(OutputEffects.StreamEffectName, EqPlugin.ClassId);
        effects.SetValue(ModesName, new[] { DefaultMode });
        effects.SetValue(OutputEffects.OffName, 0);
    }

    /// <summary>Leaves an output alone that is gone or has been given another effect since, such as by a driver update.</summary>
    private void TakeOff(string key)
    {
        using var before = machine.OpenSubKey($@"{Before}\{key}");
        using var effects = OpenOutput(machine, key);
        if (before is not null && effects is not null && IsOurs(effects))
        {
            foreach (var name in Names.Reverse())
            {
                Copy(before, effects, name);
            }
        }
    }

    private static bool IsOurs(RegistryKey effects) =>
        string.Equals(effects.GetValue(OutputEffects.StreamEffectName) as string, EqPlugin.ClassId, StringComparison.OrdinalIgnoreCase);
}
