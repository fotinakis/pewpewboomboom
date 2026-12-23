using System.IO;
using System.Reflection;
using System.Security.Cryptography;

namespace PewPewBoomBoom.App;

/// <summary>
/// Who this build is and whose updates it trusts. The values are fixed when the app is built, so nothing on the PC can
/// point it at other releases.
/// </summary>
public sealed record AppIdentity(string Id, Uri Releases, string ReleaseKey)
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
        return new AppIdentity(values["AppId"], new Uri(values["ReleasesUrl"]), reader.ReadToEnd());
    }
}
