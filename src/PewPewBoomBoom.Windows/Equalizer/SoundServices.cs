using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PewPewBoomBoom.Windows.Equalizer;

public interface ISoundServices
{
    /// <summary>Stops all sound on the PC, until the result is disposed.</summary>
    IDisposable Pause();
}

/// <summary>Stops and starts Windows' sound services. Needs an administrator.</summary>
public sealed class SoundServices : ISoundServices
{
    private const string EndpointBuilder = "AudioEndpointBuilder";
    private const int Connect = 1;
    private const int ListRights = 0x8;
    private const int ControlRights = 0x4 | 0x10 | 0x20; // Read the status, start and stop.
    private const int StopControl = 1;
    private const int ActiveServices = 1;
    private const int Win32Services = 0x30;
    private const int Stopped = 1;
    private const int Running = 4;
    private const int AlreadyRunning = 1056;
    private const int NotActive = 1062;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    public IDisposable Pause()
    {
        var manager = Check(OpenSCManager(null, null, Connect));
        List<string> names;
        try
        {
            names = [.. Dependents(manager, EndpointBuilder), EndpointBuilder];
        }
        catch
        {
            CloseServiceHandle(manager);
            throw;
        }

        // Windows lists them in the order in which they can stop.
        var restart = new Restart(manager, [.. names.AsEnumerable().Reverse()]);
        try
        {
            names.ForEach(name => StopOne(manager, name));
            return restart;
        }
        catch
        {
            restart.Dispose();
            throw;
        }
    }

    /// <summary>The running services that need this one, directly or not.</summary>
    internal static IReadOnlyList<string> Dependents(IntPtr manager, string name)
    {
        var service = Check(OpenService(manager, name, ListRights));
        try
        {
            _ = EnumDependentServices(service, ActiveServices, 0, 0, out var size, out _);
            if (size == 0)
            {
                return [];
            }

            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                Check(EnumDependentServices(service, ActiveServices, buffer, size, out _, out var count) ? 1 : 0);
                return
                [
                    .. Enumerable.Range(0, count).Select(i => Marshal.PtrToStructure<DependentService>(buffer + (i * Marshal.SizeOf<DependentService>())))
                        .Where(s => (s.Status.Type & Win32Services) != 0)
                        .Select(s => Marshal.PtrToStringUni(s.Name)!),
                ];
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            CloseServiceHandle(service);
        }
    }

    private static void StopOne(IntPtr manager, string name) => With(manager, name, service =>
    {
        if (!ControlService(service, StopControl, out _) && Marshal.GetLastPInvokeError() is not NotActive and var error)
        {
            throw new Win32Exception(error);
        }

        WaitFor(service, Stopped);
    });

    private static void StartOne(IntPtr manager, string name) => With(manager, name, service =>
    {
        if (!StartService(service, 0, 0) && Marshal.GetLastPInvokeError() is not AlreadyRunning and var error)
        {
            throw new Win32Exception(error);
        }

        WaitFor(service, Running);
    });

    private static void With(IntPtr manager, string name, Action<IntPtr> work)
    {
        var service = Check(OpenService(manager, name, ControlRights));
        try
        {
            work(service);
        }
        finally
        {
            CloseServiceHandle(service);
        }
    }

    private static void WaitFor(IntPtr service, int state)
    {
        var watch = Stopwatch.StartNew();
        while (QueryServiceStatus(service, out var status) && status.State != state)
        {
            if (watch.Elapsed > Patience)
            {
                throw new TimeoutException("A sound service didn't answer.");
            }

            Thread.Sleep(20);
        }
    }

    private static IntPtr Check(IntPtr result) => result == 0 ? throw new Win32Exception(Marshal.GetLastPInvokeError()) : result;

    [DllImport("advapi32.dll", EntryPoint = "OpenSCManagerW", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern IntPtr OpenSCManager(string? machine, string? database, int rights);

    [DllImport("advapi32.dll", EntryPoint = "OpenServiceW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenService(IntPtr manager, string name, int rights);

    [DllImport("advapi32.dll", EntryPoint = "EnumDependentServicesW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDependentServices(IntPtr service, int state, IntPtr services, int size, out int needed, out int count);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ControlService(IntPtr service, int control, out ServiceStatus status);

    [DllImport("advapi32.dll", EntryPoint = "StartServiceW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool StartService(IntPtr service, int count, IntPtr arguments);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryServiceStatus(IntPtr service, out ServiceStatus status);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CloseServiceHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus
    {
        public int Type;
        public int State;
        public int Accepts;
        public int ExitCode;
        public int ServiceExitCode;
        public int CheckPoint;
        public int WaitHint;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DependentService
    {
        public IntPtr Name;
        public IntPtr DisplayName;
        public ServiceStatus Status;
    }

    private sealed class Restart(IntPtr manager, IReadOnlyList<string> names) : IDisposable
    {
        /// <summary>Starts everything that can start, even when one service fails.</summary>
        public void Dispose()
        {
            var failures = new List<Exception>();
            foreach (var name in names)
            {
                try
                {
                    StartOne(manager, name);
                }
                catch (Exception exception) when (exception is Win32Exception or TimeoutException)
                {
                    failures.Add(exception);
                }
            }

            CloseServiceHandle(manager);
            if (failures.Count > 0)
            {
                throw new AggregateException("Some sound services didn't start again. Restarting the PC starts them.", failures);
            }
        }
    }
}
