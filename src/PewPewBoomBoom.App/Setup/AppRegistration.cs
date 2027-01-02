using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using PewPewBoomBoom.Core.Updates;

namespace PewPewBoomBoom.App.Setup;

/// <summary>The app's entries in the Start menu and in Windows' list of installed apps. Both belong to this user only.</summary>
public sealed class AppRegistration(string id, string app, string? startMenu = null, string keyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall")
{
    private readonly string _shortcut = Path.Combine(startMenu ?? Environment.GetFolderPath(Environment.SpecialFolder.Programs), $"{id}.lnk");

    /// <param name="addShortcut">False for an update, which leaves the Start menu as the user arranged it.</param>
    public void Add(Version version, bool addShortcut)
    {
        using (var key = Registry.CurrentUser.CreateSubKey($@"{keyPath}\{id}"))
        {
            key.SetValue("DisplayName", id);
            key.SetValue("DisplayVersion", ReleaseManifest.Format(version));
            key.SetValue("DisplayIcon", app);
            key.SetValue("InstallLocation", Path.GetDirectoryName(app)!);
            key.SetValue("UninstallString", $"\"{app}\" {SetupCommand.UninstallArgument}");
            key.SetValue("EstimatedSize", (int)(new FileInfo(app).Length / 1024), RegistryValueKind.DWord);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }

        if (addShortcut)
        {
            var link = (IShellLinkW)(object)new ShellLink();
            try
            {
                link.SetPath(app);
                link.SetWorkingDirectory(Environment.SystemDirectory);
                ((IPersistFile)link).Save(_shortcut, true);
            }
            finally
            {
                Marshal.FinalReleaseComObject(link);
            }
        }
    }

    public void Remove()
    {
        File.Delete(_shortcut);
        Registry.CurrentUser.DeleteSubKeyTree($@"{keyPath}\{id}", throwOnMissingSubKey: false);
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private sealed class ShellLink;

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath();
        void GetIDList();
        void SetIDList();
        void GetDescription();
        void SetDescription();
        void GetWorkingDirectory();
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
        void GetArguments();
        void SetArguments();
        void GetHotkey();
        void SetHotkey();
        void GetShowCmd();
        void SetShowCmd();
        void GetIconLocation();
        void SetIconLocation();
        void SetRelativePath();
        void Resolve();
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    [ComImport, Guid("0000010B-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPersistFile
    {
        void GetClassID();
        void IsDirty();
        void Load();
        void Save([MarshalAs(UnmanagedType.LPWStr)] string file, [MarshalAs(UnmanagedType.Bool)] bool remember);
    }
}
