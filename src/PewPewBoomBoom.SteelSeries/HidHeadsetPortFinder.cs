using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using Microsoft.Win32.SafeHandles;

namespace PewPewBoomBoom.SteelSeries;

/// <summary>Finds a supported dongle among the USB HID devices.</summary>
public sealed partial class HidHeadsetPortFinder : IHeadsetPortFinder
{
    private const int VendorId = 0x1038;

    /// <summary>Takes requests and gives replies.</summary>
    private static readonly HidInterface Status = new("mi_03", 0xFFC0, 0xC0000000);

    /// <summary>Tells about changes without being asked. It is opened for reading only.</summary>
    private static readonly HidInterface Announcements = new("mi_05", 0xFF00, 0x80000000);

    /// <summary>Add a model only after checking that it uses <see cref="Nova5Protocol"/>.</summary>
    private static readonly int[] ProductIds =
    [
        0x2264, // Arctis Nova 5X
    ];

    public IHeadsetPort? Open()
    {
        var interfaces = Interfaces();
        if (Open(interfaces, Status) is not { } status)
        {
            return null;
        }

        if (ContainerOf(status.Instance) is { } container && Open(interfaces, Announcements, container) is { } announcements)
        {
            return new HidPort(status.Handle, announcements.Handle, container);
        }

        status.Handle.Dispose();
        return null;
    }

    private static (SafeFileHandle Handle, uint Instance)? Open(List<(string Path, uint Instance)> interfaces, HidInterface wanted, Guid? container = null)
    {
        foreach (var (path, instance) in interfaces)
        {
            if (!path.Contains(wanted.Name, StringComparison.OrdinalIgnoreCase)
                || !path.Contains($"vid_{VendorId:x4}", StringComparison.OrdinalIgnoreCase)
                || !ProductIds.Any(id => path.Contains($"pid_{id:x4}", StringComparison.OrdinalIgnoreCase))
                || (container is { } required && ContainerOf(instance) != required))
            {
                continue;
            }

            var handle = CreateFile(path, wanted.Access, 3, 0, 3, 0x40000000, 0);
            if (!handle.IsInvalid && Matches(handle, wanted.UsagePage))
            {
                return (handle, instance);
            }

            handle.Dispose();
        }

        return null;
    }

    private static bool Matches(SafeFileHandle handle, ushort usagePage)
    {
        if (!HidD_GetPreparsedData(handle, out var data))
        {
            return false;
        }

        try
        {
            return HidP_GetCaps(data, out var caps) >= 0
                && caps.UsagePage == usagePage
                && caps is { OutputReportLength: Nova5Protocol.ReportLength, InputReportLength: Nova5Protocol.ReportLength };
        }
        finally
        {
            HidD_FreePreparsedData(data);
        }
    }

    private static Guid? ContainerOf(uint instance)
    {
        const uint DevPropTypeGuid = 0x0D;
        var key = new DevicePropertyKey { FormatId = new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), PropertyId = 2 };
        var size = 16;
        return CM_Get_DevNode_Property(instance, key, out var type, out var container, ref size, 0) == 0 && type == DevPropTypeGuid && size == 16
            ? container
            : null;
    }

    private static List<(string Path, uint Instance)> Interfaces()
    {
        const int PresentInterfaces = 0x12;
        var headerSize = IntPtr.Size == 8 ? 8 : 6;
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
                if (length <= headerSize)
                {
                    continue; // Unplugged while the list is being read.
                }

                var detail = Marshal.AllocHGlobal(length);
                try
                {
                    // cbSize of SP_DEVICE_INTERFACE_DETAIL_DATA_W; the path follows it.
                    Marshal.WriteInt32(detail, headerSize);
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

    private sealed record HidInterface(string Name, ushort UsagePage, uint Access);

    internal sealed class HidPort : IHeadsetPort
    {
        private const int ReportQueueCapacity = 64;
        private readonly Channel<byte[]> _reports = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(ReportQueueCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });
        private readonly CancellationTokenSource _stop = new();
        private readonly Stream _status;
        private readonly Stream _announcements;
        private int _disposed;

        // No buffering: one read or write is exactly one report.
        public HidPort(SafeFileHandle status, SafeFileHandle announcements, Guid containerId)
            : this(new FileStream(status, FileAccess.ReadWrite, bufferSize: 0, isAsync: true), new FileStream(announcements, FileAccess.Read, bufferSize: 0, isAsync: true), containerId)
        {
        }

        internal HidPort(Stream status, Stream announcements, Guid containerId)
        {
            _status = status;
            _announcements = announcements;
            ContainerId = containerId;
            _ = CollectAsync(_status);
            _ = CollectAsync(_announcements);
        }

        public Guid ContainerId { get; }

        public Task WriteAsync(ReadOnlyMemory<byte> report, CancellationToken cancellation) => _status.WriteAsync(report, cancellation).AsTask();

        public ValueTask<byte[]> ReadAsync(CancellationToken cancellation) => _reports.Reader.ReadAsync(cancellation);

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _stop.Cancel();
            _status.Dispose();
            _announcements.Dispose();
            _stop.Dispose();
        }

        private async Task CollectAsync(Stream stream)
        {
            try
            {
                while (true)
                {
                    var buffer = new byte[Nova5Protocol.ReportLength];
                    var length = await stream.ReadAsync(buffer, _stop.Token).ConfigureAwait(false);
                    if (length == 0)
                    {
                        _reports.Writer.TryComplete();
                        return;
                    }

                    _reports.Writer.TryWrite(buffer[..length]);
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // Unplugged or closed. The reader gets the error after the last report.
                _reports.Writer.TryComplete(exception);
            }
        }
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

    [LibraryImport("hid.dll")]
    private static partial void HidD_GetHidGuid(out Guid hid);

    [LibraryImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool HidD_GetPreparsedData(SafeFileHandle device, out IntPtr data);

    [LibraryImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool HidD_FreePreparsedData(IntPtr data);

    [LibraryImport("hid.dll")]
    private static partial int HidP_GetCaps(IntPtr data, out Capabilities capabilities);

    [LibraryImport("setupapi.dll", EntryPoint = "SetupDiGetClassDevsW", SetLastError = true)]
    private static partial IntPtr SetupDiGetClassDevs(in Guid deviceClass, IntPtr enumerator, IntPtr window, int flags);

    [LibraryImport("setupapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr device, in Guid deviceClass, int index, ref InterfaceData data);

    [LibraryImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInterfaceDetailW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetupDiGetDeviceInterfaceDetail(IntPtr set, in InterfaceData data, IntPtr detail, int length, out int required, IntPtr device);

    [LibraryImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInterfaceDetailW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetupDiGetDeviceInterfaceDetail(IntPtr set, in InterfaceData data, IntPtr detail, int length, out int required, ref DeviceInfo device);

    [LibraryImport("setupapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetupDiDestroyDeviceInfoList(IntPtr set);

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_DevNode_PropertyW")]
    private static partial int CM_Get_DevNode_Property(uint instance, in DevicePropertyKey key, out uint type, out Guid value, ref int size, int flags);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFile(string path, uint access, int share, IntPtr security, int creation, int flags, IntPtr template);
}
