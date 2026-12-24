using System.IO;
using System.Reflection;
using System.Security.Cryptography;

namespace PewPewBoomBoom.App;

/// <summary>
/// Who this build is and whose updates it trusts. The values are fixed when the app is built, so nothing on the PC can
/// point it at other releases.
/// </summary>
/// <param name="IsRelease">Whether this build installs itself. Builds from source don't.</param>
/// <param name="InstallPath">The folder that the app is installed in.</param>
public sealed record AppIdentity(string Id, Uri Releases, string ReleaseKey, bool IsRelease, string InstallPath, Version Version)
{
    public static AppIdentity Current { get; } = Read(typeof(AppIdentity).Assembly);

    public ECDsa OpenReleaseKey()
    {
        var key = ECDsa.Create();
        key.ImportFromPem(ReleaseKey);
        return key;
    }

    private static AppIdentity Read(Assembly assembly)
    {
        var values = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().ToDictionary(a => a.Key, a => a.Value!);
        using var reader = new StreamReader(assembly.GetManifestResourceStream("release-key.pem")!);
        var folder = values["InstallPath"] is { Length: > 0 } path
            ? path
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", values["AppId"]);
        var version = assembly.GetName().Version!;
        return new AppIdentity(values["AppId"], new Uri(values["ReleasesUrl"]), reader.ReadToEnd(), values["IsRelease"] == "true", folder, new Version(version.Major, version.Minor, version.Build));
    }
}
