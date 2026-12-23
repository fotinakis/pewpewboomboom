using System.Globalization;
using System.IO;

namespace PewPewBoomBoom.App;

/// <summary>A small text file of problems. A repeated problem is written once.</summary>
public sealed class ErrorLog(string path, long maximumLength = 256 * 1024)
{
    private readonly Lock _lock = new();
    private string? _last;

    public void Write(Exception exception)
    {
        lock (_lock)
        {
            var text = exception.ToString();
            if (text == _last)
            {
                return;
            }

            _last = text;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                if (File.Exists(path) && new FileInfo(path).Length > maximumLength)
                {
                    File.Delete(path);
                }

                File.AppendAllText(path, string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}"));
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                // Nowhere left to report to.
            }
        }
    }
}
