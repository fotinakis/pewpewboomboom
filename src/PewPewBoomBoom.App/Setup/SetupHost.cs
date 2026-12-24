using System.IO;
using System.Reflection;
using PewPewBoomBoom.Core.Updates;

namespace PewPewBoomBoom.App.Setup;

/// <summary>Setup's view of the real Windows.</summary>
public sealed class SetupHost(string id, string app, AppRegistration registration) : ISetupHost
{
    /// <summary>The first start of a new version can be slow, because virus scanners read all of it.</summary>
    private static readonly TimeSpan StartPatience = TimeSpan.FromSeconds(90);

    private static readonly TimeSpan QuitPatience = TimeSpan.FromSeconds(15);

    public bool StopRunningApp() => SingleInstance.Stop(id, QuitPatience);

    public bool StartAndConfirm(IReadOnlyList<string> arguments) =>
        SignaledProcess.Start(app, name => [LaunchOptions.StartedArgument, name, .. arguments], StartPatience, settle: TimeSpan.FromSeconds(3));

    public void Start(IReadOnlyList<string> arguments) => SignaledProcess.Launch(app, arguments).Dispose();

    public void Register(Version version, bool addShortcut)
    {
        registration.Add(version, addShortcut);
        Licenses.Write(Licenses.FolderFor(app));
    }
}

/// <summary>The license texts of what is inside a release.</summary>
public static class Licenses
{
    private const string Prefix = "licenses/";

    public static string FolderFor(string app) => Path.Combine(Path.GetDirectoryName(app)!, "licenses");

    public static void Write(string folder)
    {
        var assembly = Assembly.GetExecutingAssembly();
        Directory.CreateDirectory(folder);
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)))
        {
            using var text = assembly.GetManifestResourceStream(name)!;
            using var file = File.Create(Path.Combine(folder, name[Prefix.Length..]));
            text.CopyTo(file);
        }
    }
}
