namespace PewPewBoomBoom.Windows;

/// <summary>Shared constants matching the native Rust APO (`src/PewPewBoomBoom.Apo`).</summary>
public static class EqApoConstants
{
    public const string ApoClsidBraced = "{7E4C9A12-8B35-4F1D-9C64-2A8D5E1F3B09}";
    public static readonly Guid ApoClsid = new("7E4C9A12-8B35-4F1D-9C64-2A8D5E1F3B09");

    public const string PkeyFxAssociation = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},0";
    public const string PkeyFxStreamEffectClsid = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},5";
    public const string PkeyFxEndpointEffectClsid = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},7";
    public const string PkeyCompositeFxStreamEffectClsidList = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},13";
    public const string PkeySfxProcessingModes = "{d3993a3f-99c2-4402-b5ec-a92a0367664b},5";
    public const string DefaultProcessingModeGuid = "{C18E2F7E-933D-4965-B7D1-1EEF228D2AF3}";

    public const string ShmPathEnvironmentVariable = "PEWPEWBOOMBOOM_EQ_SHM_PATH";

    public static string ProgramDataFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PewPewBoomBoom");

    public static string DefaultDllPath => Path.Combine(ProgramDataFolder, "PewPewBoomBoom.Apo.dll");

    public static string DefaultShmPath => Path.Combine(ProgramDataFolder, "ipc", "eq-shm.bin");

    public static string DefaultBackupPath => Path.Combine(ProgramDataFolder, "fx-backup.json");

    /// <summary>FNV-1a 64-bit hash over ASCII-lowercased UTF-8 bytes, matching `shm::fnv1a_64_lowercase`.</summary>
    public static ulong Fnv1a64Lowercase(string text)
    {
        var hash = 0xcbf29ce484222325UL;
        var bytes = System.Text.Encoding.UTF8.GetBytes(text);
        foreach (var b in bytes)
        {
            var lower = b is >= (byte)'A' and <= (byte)'Z' ? (byte)(b + 32) : b;
            hash ^= lower;
            hash *= 0x0100000001b3UL;
        }

        return hash;
    }
}
