using Microsoft.Win32;

namespace PewPewBoomBoom.App;

public interface IStartupRegistration
{
    bool IsEnabled { get; set; }
}

/// <summary>Starts the app in the tray when the user signs in.</summary>
public sealed class StartupRegistration(string executable, string valueName = "PewPewBoomBoom", string keyPath = @"Software\Microsoft\Windows\CurrentVersion\Run") : IStartupRegistration
{
    public static StartupRegistration ForThisApp() => new(Environment.ProcessPath!, AppIdentity.Current.Id);

    public bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath);
            return key?.GetValue(valueName) is not null;
        }

        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(keyPath);
            if (value)
            {
                key.SetValue(valueName, $"\"{executable}\" {LaunchOptions.BackgroundArgument}");
            }
            else
            {
                key.DeleteValue(valueName, throwOnMissingValue: false);
            }
        }
    }

    /// <summary>Points an existing entry at this copy of the app, such as after installing it.</summary>
    public void Refresh()
    {
        if (IsEnabled)
        {
            IsEnabled = true;
        }
    }
}
