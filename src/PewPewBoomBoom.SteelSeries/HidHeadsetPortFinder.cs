using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PewPewBoomBoom.SteelSeries;

/// <summary>Finds a supported dongle among the USB HID devices.</summary>
public sealed class HidHeadsetPortFinder : IHeadsetPortFinder
{
    private const int VendorId = 0x1038;
    private const int StatusUsagePage = 0xFFC0;
    private const string StatusInterface = "mi_03";

    /// <summary>Add a model only after checking that it uses <see cref="Nova5Protocol"/>.</summary>
    private static readonly int[] ProductIds =
    [
        0x2264, // Arctis Nova 5X
    ];

    public IHeadsetPort? Open()
    {
        foreach (var (path, instanceId) in Interfaces())
        {
            if (!path.Contains(StatusInterface, StringComparison.OrdinalIgnoreCase)
                || !path.Contains($"vid_{VendorId:x4}", StringComparison.OrdinalIgnoreCase)
                || !ProductIds.Any(id => path.Contains($"pid_{id:x4}", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var handle = CreateFile(path, 0xC0000000, 3, 0, 3, 0x40000000, 0);
            if (!handle.IsInvalid && IsStatusCollection(handle) && ContainerOf(instanceId) is { } container)
            {
                return new HidPort(handle, container);
            }

            handle.Dispose();
        }

        return null;
    }

    private static bool IsStatusCollection(SafeFileHandle handle)
    {
        if (!HidD_GetPreparsedData(handle, out var data))
        {
            return false;
        }

        try
        {
            return HidP_GetCaps(data, out var caps) >= 0
                && caps is { UsagePage: StatusUsagePage, OutputReportLength: Nova5Protocol.ReportLength, InputReportLength: Nova5Protocol.ReportLength };
        }
        finally
        {
            HidD_FreePreparsedData(data);
        }
    }

    private static Guid? ContainerOf(uint instance)
    {
        var key = new DevicePropertyKey { FormatId = new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), PropertyId = 2 };
        var size = 16;
        return CM_Get_DevNode_Property(instance, key, out _, out var container, ref size, 0) == 0 ? container : null;
    }

    private static List<(string Path, uint Instance)> Interfaces()
    {
        const int PresentInterfaces = 0x12;
        HidD_GetHidGuid(out var hid);
        var result = new List<(string, uint)>();
        var set = SetupDiGetClassDevs(hid, 0, 0, PresentInterfaces);
        if (set == -1)
        {
            throw new IOException("Can't list HID devices.", new Win32Exception());
        }

        try
        {
            var item = new InterfaceData { Size = Marshal.SizeOf<InterfaceData>() };
            for (var i = 0; SetupDiEnumDeviceInterfaces(set, 0, hid, i, ref item); i++)
            {
                SetupDiGetDeviceInterfaceDetail(set, item, 0, 0, out var length, 0);
                var detail = Marshal.AllocHGlobal(length);
                try
                {
                    // cbSize of SP_DEVICE_INTERFACE_DETAIL_DATA_W; the path follows it.
                    Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                    var device = new DeviceInfo { Size = Marshal.SizeOf<DeviceInfo>() };
                    if (SetupDiGetDeviceInterfaceDetail(set, item, detail, length, out _, ref device)
                        && Marshal.PtrToStringUni(detail + 4) is { } path)
                    {
                        result.Add((path, device.Instance));
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(detail);
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }

        return result;
    }

    private sealed class HidPort(SafeFileHandle handle, Guid containerId) : IHeadsetPort
    {
        // No buffering: one read or write is exactly one report.
        private readonly FileStream _stream = new(handle, FileAccess.ReadWrite, bufferSize: 0, isAsync: true);

        public Guid ContainerId { get; } = containerId;

        public Task WriteAsync(ReadOnlyMemory<byte> report, CancellationToken cancellation) => _stream.WriteAsync(report, cancellation).AsTask();

        public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellation) => _stream.ReadAsync(buffer, cancellation);

        public void Dispose() => _stream.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InterfaceData
    {
        public int Size;
        public Guid Class;
        public int Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfo
    {
        public int Size;
        public Guid Class;
        public uint Instance;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DevicePropertyKey
    {
        public Guid FormatId;
        public int PropertyId;
    }

    [StructLayout(LayoutKind.Sequential, Size = 64)]
    private struct Capabilities
    {
        public ushort Usage;
        public ushort UsagePage;
        public ushort InputReportLength;
        public ushort OutputReportLength;
    }

    [DllImport("hid.dll")]
    private static extern void HidD_GetHidGuid(out Guid hid);

    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle device, out IntPtr data);

    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_FreePreparsedData(IntPtr data);

    [DllImport("hid.dll")]
    private static extern int HidP_GetCaps(IntPtr data, out Capabilities capabilities);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetClassDevsW", SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(in Guid deviceClass, IntPtr enumerator, IntPtr window, int flags);

    [DllImport("setupapi.dll")]
    private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr device, in Guid deviceClass, int index, ref InterfaceData data);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInterfaceDetailW")]
    private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, in InterfaceData data, IntPtr detail, int length, out int required, IntPtr device);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInterfaceDetailW")]
    private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, in InterfaceData data, IntPtr detail, int length, out int required, ref DeviceInfo device);

    [DllImport("setupapi.dll")]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_DevNode_PropertyW")]
    private static extern int CM_Get_DevNode_Property(uint instance, in DevicePropertyKey key, out uint type, out Guid value, ref int size, int flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateFileW", SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, int share, IntPtr security, int creation, int flags, IntPtr template);
}
