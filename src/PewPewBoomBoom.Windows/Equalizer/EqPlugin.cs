namespace PewPewBoomBoom.Windows.Equalizer;

/// <summary>The effect that Windows' audio engine runs, and where it lives. Its source is in PewPewBoomBoom.EqPlugin.</summary>
public static class EqPlugin
{
    /// <summary>
    /// Raise this with every change to the plug-in's code. Installed copies of another version count as not installed,
    /// so the user is asked to install it again.
    /// </summary>
    public const int Version = 1;

    /// <summary>The same as in the plug-in.</summary>
    public const string ClassId = "{5D0F3C52-7B1E-4A0C-9F64-2E8A61C7B390}";

    public const string FileName = "ppbb_eq.dll";

    /// <summary>Holds the memory that the app and the plug-in share. The same name as in the plug-in.</summary>
    public const string LinkName = "eq-link-1.bin";

    private const string Resource = "eq-plugin.dll";

    /// <summary>Below Program Files, where only an administrator can replace what Windows' audio engine loads.</summary>
    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PewPewBoomBoom");

    /// <summary>False for a build made without the plug-in, and on PCs whose audio engine can't load it.</summary>
    public static bool IsAvailable { get; } =
        System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.X64
        && typeof(EqPlugin).Assembly.GetManifestResourceInfo(Resource) is not null;

    public static byte[] Read()
    {
        using var resource = typeof(EqPlugin).Assembly.GetManifestResourceStream(Resource) ?? throw new InvalidOperationException("This build has no equalizer.");
        using var bytes = new MemoryStream();
        resource.CopyTo(bytes);
        return bytes.ToArray();
    }
}
