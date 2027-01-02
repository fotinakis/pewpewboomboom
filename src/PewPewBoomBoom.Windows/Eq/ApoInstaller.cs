using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32;

namespace PewPewBoomBoom.Windows;

public sealed record ApoInstallStatus(
    bool IsComRegistered,
    bool IsDllPresent,
    bool IsShmPresent,
    IReadOnlyList<string> InstalledEndpointGuids,
    IReadOnlyList<string> PendingEndpointGuids)
{
    public bool IsReady => IsComRegistered && IsDllPresent && IsShmPresent && InstalledEndpointGuids.Count > 0;
}

/// <summary>
/// Manages one-time elevated installation, multi-endpoint FxProperties chaining, backup, and rollback for the EQ APO.
/// </summary>
public static partial class ApoInstaller
{
    private const string RenderDevicesKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render";
    private const string ComClsidKeyPath = @"SOFTWARE\Classes\CLSID\" + EqApoConstants.ApoClsidBraced;
    private const string ApoRegKeyPath = @"SOFTWARE\Classes\AudioEngine\AudioProcessingObjects\" + EqApoConstants.ApoClsidBraced;
    private const string FriendlyNameProperty = "{a45c254e-df1c-4efd-8020-67d146a850e0},2";
    private const string DeviceDescProperty = "{b3f8fa53-0004-438e-9003-51a46e139bfc},6";

    private const uint TokenAdjustPrivileges = 0x0020;
    private const uint TokenQuery = 0x0008;
    private const uint SePrivilegeEnabled = 0x00000002;
    private const uint ScManagerAllAccess = 0x000F003F;
    private const uint ServiceStop = 0x0020;
    private const uint ServiceStart = 0x0010;
    private const uint ServiceQueryStatus = 0x0004;
    private const uint ServiceControlStop = 0x00000001;
    private const uint ServiceStopped = 1;
    private const uint ServiceRunning = 4;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static ApoInstallStatus InspectStatus(string? dllPath = null, string? shmPath = null)
    {
        dllPath ??= EqApoConstants.DefaultDllPath;
        shmPath ??= EqApoConstants.DefaultShmPath;

        var isComRegistered = false;
        using (var clsid = Registry.LocalMachine.OpenSubKey(ComClsidKeyPath))
        using (var apo = Registry.LocalMachine.OpenSubKey(ApoRegKeyPath))
        {
            isComRegistered = clsid is not null && apo is not null;
        }

        var endpoints = ReadRenderEndpoints();
        List<string> installed = [];
        List<string> pending = [];
        foreach (var ep in endpoints)
        {
            if (!FxPropertiesPlanner.IsEligible(ep))
            {
                continue;
            }

            if (FxPropertiesPlanner.IsInstalledOn(ep, EqApoConstants.ApoClsidBraced))
            {
                installed.Add(ep.EndpointGuid);
            }
            else
            {
                pending.Add(ep.EndpointGuid);
            }
        }

        return new ApoInstallStatus(isComRegistered, File.Exists(dllPath), File.Exists(shmPath), installed, pending);
    }

    public static void Install(string sourceDllPath, string? dllPath = null, string? shmPath = null, string? backupPath = null)
    {
        dllPath ??= EqApoConstants.DefaultDllPath;
        shmPath ??= EqApoConstants.DefaultShmPath;
        backupPath ??= EqApoConstants.DefaultBackupPath;

        Directory.CreateDirectory(Path.GetDirectoryName(dllPath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(shmPath)!);

        File.Copy(sourceDllPath, dllPath, overwrite: true);
        ApplyDllAcl(dllPath);

        using (var shm = EqSharedMemory.CreateOrOpen(shmPath, createIfMissing: true))
        {
            shm.SetGlobalEnabled(false);
        }

        ApplyShmAcl(shmPath);
        RegisterComAndApo(dllPath);

        var endpoints = ReadRenderEndpoints();
        var plan = FxPropertiesPlanner.PlanInstall(endpoints, EqApoConstants.ApoClsidBraced);
        if (plan.Backups.Count > 0)
        {
            var merged = LoadBackups(backupPath);
            var existingGuids = merged.Select(b => b.EndpointGuid).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var backup in plan.Backups)
            {
                if (existingGuids.Add(backup.EndpointGuid))
                {
                    merged.Add(backup);
                }
            }

            SaveBackups(backupPath, merged);
            EnableRegistryPrivilege("SeTakeOwnershipPrivilege");
            EnableRegistryPrivilege("SeRestorePrivilege");
            ApplyEdits(plan.Edits);
        }

        RestartAudioService();
    }

    public static void Uninstall(string? dllPath = null, string? shmPath = null, string? backupPath = null)
    {
        dllPath ??= EqApoConstants.DefaultDllPath;
        shmPath ??= EqApoConstants.DefaultShmPath;
        backupPath ??= EqApoConstants.DefaultBackupPath;

        var backups = LoadBackups(backupPath);
        if (backups.Count > 0)
        {
            EnableRegistryPrivilege("SeTakeOwnershipPrivilege");
            EnableRegistryPrivilege("SeRestorePrivilege");
            ApplyEdits(FxPropertiesPlanner.PlanRestore(backups));
        }

        Registry.LocalMachine.DeleteSubKeyTree(ComClsidKeyPath, throwOnMissingSubKey: false);
        Registry.LocalMachine.DeleteSubKeyTree(ApoRegKeyPath, throwOnMissingSubKey: false);

        RestartAudioService();

        DeleteIfExists(backupPath);
        DeleteIfExists(shmPath);
        DeleteIfExists(dllPath);
    }

    private static List<EndpointFxSnapshot> ReadRenderEndpoints()
    {
        List<EndpointFxSnapshot> list = [];
        using var render = Registry.LocalMachine.OpenSubKey(RenderDevicesKeyPath);
        if (render is null)
        {
            return list;
        }

        foreach (var guid in render.GetSubKeyNames())
        {
            using var dev = render.OpenSubKey(guid);
            if (dev is null)
            {
                continue;
            }

            var state = dev.GetValue("DeviceState") is int s ? s : 0;
            string name = guid, desc = string.Empty;
            using (var props = dev.OpenSubKey("Properties"))
            {
                if (props is not null)
                {
                    name = props.GetValue(FriendlyNameProperty) as string ?? guid;
                    desc = props.GetValue(DeviceDescProperty) as string ?? string.Empty;
                }
            }

            Dictionary<string, FxPropertyValue> fxValues = new(StringComparer.OrdinalIgnoreCase);
            using var fx = dev.OpenSubKey("FxProperties");
            if (fx is not null)
            {
                foreach (var valName in fx.GetValueNames())
                {
                    var kind = fx.GetValueKind(valName);
                    if (kind == RegistryValueKind.String && fx.GetValue(valName) is string str)
                    {
                        fxValues[valName] = FxPropertyValue.Text(str);
                    }
                    else if (kind == RegistryValueKind.MultiString && fx.GetValue(valName) is string[] multi)
                    {
                        fxValues[valName] = FxPropertyValue.MultiString(multi);
                    }
                }
            }

            list.Add(new EndpointFxSnapshot(guid, state, name, desc, fx is not null, fxValues));
        }

        return list;
    }

    private static void RegisterComAndApo(string dllPath)
    {
        using (var clsid = Registry.LocalMachine.CreateSubKey(ComClsidKeyPath))
        {
            clsid.SetValue(null, "PewPewBoomBoom EQ APO", RegistryValueKind.String);
            using var inproc = clsid.CreateSubKey("InprocServer32");
            inproc.SetValue(null, dllPath, RegistryValueKind.String);
            inproc.SetValue("ThreadingModel", "Both", RegistryValueKind.String);
        }

        using var apo = Registry.LocalMachine.CreateSubKey(ApoRegKeyPath);
        apo.SetValue("FriendlyName", "PewPewBoomBoom EQ APO", RegistryValueKind.String);
        apo.SetValue("Copyright", "PewPewBoomBoom", RegistryValueKind.String);
        apo.SetValue("MajorVersion", 1, RegistryValueKind.DWord);
        apo.SetValue("MinorVersion", 0, RegistryValueKind.DWord);
        apo.SetValue("Flags", 0x0000000F, RegistryValueKind.DWord);
        apo.SetValue("MinInputConnections", 1, RegistryValueKind.DWord);
        apo.SetValue("MaxInputConnections", 1, RegistryValueKind.DWord);
        apo.SetValue("MinOutputConnections", 1, RegistryValueKind.DWord);
        apo.SetValue("MaxOutputConnections", 1, RegistryValueKind.DWord);
        apo.SetValue("MaxInstances", unchecked((int)uint.MaxValue), RegistryValueKind.DWord);
        apo.SetValue("NumAPOInterfaces", 5, RegistryValueKind.DWord);
        apo.SetValue("APOInterface0", "{FD7F2B29-24D0-4B5C-B177-592C39F9CA10}", RegistryValueKind.String);
        apo.SetValue("APOInterface1", "{9E1D6A6D-DDBC-4E95-A4C7-AD64BA37846C}", RegistryValueKind.String);
        apo.SetValue("APOInterface2", "{0E5ED805-ABA6-49C3-8F9A-2B8C889C4FA8}", RegistryValueKind.String);
        apo.SetValue("APOInterface3", "{5FA00F27-ADD6-499A-8A9D-6B98521FA75B}", RegistryValueKind.String);
        apo.SetValue("APOInterface4", "{BAFE99D2-7436-44CE-9E0E-4D89AFBFFF56}", RegistryValueKind.String);
    }

    private static void ApplyEdits(IEnumerable<FxEndpointEdit> edits)
    {
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        foreach (var edit in edits)
        {
            var fxPath = $@"{RenderDevicesKeyPath}\{edit.EndpointGuid}\FxProperties";
            using var ownerKey = Registry.LocalMachine.CreateSubKey(fxPath, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.None);
            var security = ownerKey.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
            security.SetOwner(admins);
            security.AddAccessRule(new RegistryAccessRule(
                admins,
                RegistryRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
            ownerKey.SetAccessControl(security);

            using var fx = Registry.LocalMachine.OpenSubKey(fxPath, writable: true);
            if (fx is null)
            {
                continue;
            }

            foreach (var del in edit.DeleteValues)
            {
                fx.DeleteValue(del, throwOnMissingValue: false);
            }

            foreach (var (name, val) in edit.SetValues)
            {
                if (val.Kind == FxPropertyKind.Text)
                {
                    fx.SetValue(name, val.Values[0], RegistryValueKind.String);
                }
                else
                {
                    fx.SetValue(name, val.Values, RegistryValueKind.MultiString);
                }
            }
        }
    }

    private static void ApplyDllAcl(string dllPath)
    {
        var fileSecurity = new FileSecurity();
        fileSecurity.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        fileSecurity.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
        fileSecurity.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
        fileSecurity.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalServiceSid, null), FileSystemRights.ReadAndExecute, AccessControlType.Allow));
        fileSecurity.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute, AccessControlType.Allow));
        new FileInfo(dllPath).SetAccessControl(fileSecurity);
    }

    private static void ApplyShmAcl(string shmPath)
    {
        var fileSecurity = new FileSecurity();
        fileSecurity.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        fileSecurity.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
        fileSecurity.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
        fileSecurity.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalServiceSid, null), FileSystemRights.Read | FileSystemRights.Write, AccessControlType.Allow));
        fileSecurity.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.Read | FileSystemRights.Write, AccessControlType.Allow));
        new FileInfo(shmPath).SetAccessControl(fileSecurity);
    }

    private static List<FxEndpointBackup> LoadBackups(string backupPath)
    {
        if (!File.Exists(backupPath))
        {
            return [];
        }

        return JsonSerializer.Deserialize<List<FxEndpointBackup>>(File.ReadAllText(backupPath), JsonOptions) ?? [];
    }

    private static void SaveBackups(string backupPath, List<FxEndpointBackup> backups)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);
        var temp = backupPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(backups, JsonOptions));
        File.Move(temp, backupPath, overwrite: true);
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static void EnableRegistryPrivilege(string privilegeName)
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        if (!OpenProcessToken(process.Handle, TokenAdjustPrivileges | TokenQuery, out var token))
        {
            return;
        }

        try
        {
            if (!LookupPrivilegeValueW(null, privilegeName, out var luid))
            {
                return;
            }

            var tp = new TokenPrivileges
            {
                PrivilegeCount = 1,
                Luid = luid,
                Attributes = SePrivilegeEnabled,
            };
            _ = AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
        }
        finally
        {
            _ = CloseHandle(token);
        }
    }

    private static void RestartAudioService()
    {
        var scm = OpenSCManagerW(null, null, ScManagerAllAccess);
        if (scm == IntPtr.Zero)
        {
            throw new InvalidOperationException($"Failed to open Service Control Manager ({Marshal.GetLastWin32Error()}).");
        }

        try
        {
            var svc = OpenServiceW(scm, "Audiosrv", ServiceStop | ServiceStart | ServiceQueryStatus);
            if (svc == IntPtr.Zero)
            {
                throw new InvalidOperationException($"Failed to open Audiosrv ({Marshal.GetLastWin32Error()}).");
            }

            try
            {
                _ = ControlService(svc, ServiceControlStop, out _);
                WaitForServiceState(svc, ServiceStopped, TimeSpan.FromSeconds(15));
                if (!StartServiceW(svc, 0, IntPtr.Zero))
                {
                    var err = Marshal.GetLastWin32Error();
                    if (err != 1056) // ERROR_SERVICE_ALREADY_RUNNING
                    {
                        throw new InvalidOperationException($"Failed to start Audiosrv ({err}).");
                    }
                }

                WaitForServiceState(svc, ServiceRunning, TimeSpan.FromSeconds(15));
            }
            finally
            {
                _ = CloseServiceHandle(svc);
            }
        }
        finally
        {
            _ = CloseServiceHandle(scm);
        }
    }

    private static void WaitForServiceState(IntPtr svc, uint desiredState, TimeSpan timeout)
    {
        var deadline = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        while (Environment.TickCount64 < deadline)
        {
            if (QueryServiceStatus(svc, out var status) && status.CurrentState == desiredState)
            {
                return;
            }

            Thread.Sleep(100);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenPrivileges
    {
        public uint PrivilegeCount;
        public Luid Luid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus
    {
        public uint ServiceType;
        public uint CurrentState;
        public uint ControlsAccepted;
        public uint Win32ExitCode;
        public uint ServiceSpecificExitCode;
        public uint CheckPoint;
        public uint WaitHint;
    }

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool LookupPrivilegeValueW(string? systemName, string name, out Luid luid);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AdjustTokenPrivileges(IntPtr tokenHandle, [MarshalAs(UnmanagedType.Bool)] bool disableAll, ref TokenPrivileges newState, uint bufferLength, IntPtr previousState, IntPtr returnLength);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr OpenSCManagerW(string? machineName, string? databaseName, uint desiredAccess);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr OpenServiceW(IntPtr scManager, string serviceName, uint desiredAccess);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ControlService(IntPtr service, uint control, out ServiceStatus serviceStatus);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool StartServiceW(IntPtr service, uint numServiceArgs, IntPtr serviceArgVectors);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryServiceStatus(IntPtr service, out ServiceStatus serviceStatus);

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseServiceHandle(IntPtr scObject);
}
