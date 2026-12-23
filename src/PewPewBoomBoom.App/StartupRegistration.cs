using Microsoft.Win32;

namespace PewPewBoomBoom.App;

public interface IStartupRegistration
{
    bool IsEnabled { get; set; }
}

/// <summary>Starts the app in the tray when the user signs in.</summary>
public sealed class StartupRegistration(string executable, string keyPath = @"Software\Microsoft\Windows\CurrentVersion\Run") : IStartupRegistration
{
    private const string ValueName = "PewPewBoomBoom";

    public bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath);
            return key?.GetValue(ValueName) is not null;
        }

        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(keyPath);
            if (value)
            {
                key.SetValue(ValueName, $"\"{executable}\" {LaunchOptions.BackgroundArgument}");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
    }
}
