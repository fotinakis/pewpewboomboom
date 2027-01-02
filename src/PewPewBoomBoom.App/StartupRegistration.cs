using System.IO;
using System.Security;
using Microsoft.Win32;

namespace PewPewBoomBoom.App;

public interface IStartupRegistration
{
    bool IsEnabled { get; set; }
}

/// <summary>Starts the app in the tray when the user signs in.</summary>
public sealed class StartupRegistration(string executable, string valueName = "PewPewBoomBoom", string keyPath = @"Software\Microsoft\Windows\CurrentVersion\Run", Action<Exception>? failed = null) : IStartupRegistration
{
    public static StartupRegistration ForThisApp(Action<Exception>? failed = null) => new(Environment.ProcessPath!, AppIdentity.Current.Id, failed: failed);

    public bool IsEnabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(keyPath);
                return key?.GetValue(valueName) is not null;
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or SecurityException or IOException)
            {
                failed?.Invoke(exception);
                return false;
            }
        }

        set
        {
            try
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
            catch (Exception exception) when (exception is UnauthorizedAccessException or SecurityException or IOException)
            {
                failed?.Invoke(exception);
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
