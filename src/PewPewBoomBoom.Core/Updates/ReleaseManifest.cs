using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace PewPewBoomBoom.Core.Updates;

/// <summary>Describes the one file that makes up a release.</summary>
/// <param name="AppId">Which app this is a release of.</param>
/// <param name="PackageFile">A plain file name, without a folder.</param>
/// <param name="Sha256">The file's hash in uppercase hexadecimal.</param>
public sealed partial record ReleaseManifest(string AppId, string Version, string PackageFile, long Size, string Sha256)
{
    /// <summary>Far above what the app needs. It stops a bad release from filling the disk.</summary>
    public const long MaximumSize = 500L * 1024 * 1024;

    public bool IsValid =>
        AppId is { Length: > 0 }
        && TryParseVersion(Version, out _)
        && PackageFile is not null && FileNamePattern().IsMatch(PackageFile)
        && Size is > 0 and <= MaximumSize
        && Sha256 is not null && HashPattern().IsMatch(Sha256);

    /// <summary>Versions are three plain numbers, such as 1.2.3.</summary>
    public static bool TryParseVersion(string? text, [NotNullWhen(true)] out Version? version)
    {
        version = null;
        return text is not null && VersionPattern().IsMatch(text) && System.Version.TryParse(text, out version);
    }

    public static string Format(Version version) => string.Create(CultureInfo.InvariantCulture, $"{version.Major}.{version.Minor}.{version.Build}");

    [GeneratedRegex(@"\A(0|[1-9][0-9]{0,5})\.(0|[1-9][0-9]{0,5})\.(0|[1-9][0-9]{0,5})\z")]
    private static partial Regex VersionPattern();

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,120}\.nupkg\z")]
    private static partial Regex FileNamePattern();

    [GeneratedRegex(@"\A[0-9A-F]{64}\z")]
    private static partial Regex HashPattern();
}
