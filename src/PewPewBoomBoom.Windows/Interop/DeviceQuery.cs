using System.Runtime.InteropServices;

namespace PewPewBoomBoom.Windows.Interop;

/// <summary>Live queries over the devices Windows knows. See devquery.h, devquerydef.h and devfiltr.h.</summary>
internal static unsafe class DeviceQuery
{
    // DEV_OBJECT_TYPE
    public const int Devices = 3;

    // DEV_QUERY_FLAGS
    public const int KeepUpdating = 1;

    // DEVPROP_OPERATOR
    public const int Exists = 1;

    // DEVPROPTYPE
    public const int ByteType = 0x03;
    public const int GuidType = 0x0D;

    // DEV_QUERY_RESULT_ACTION
    public const int StateChanged = 0;
    public const int Added = 1;
    public const int Updated = 2;
    public const int Removed = 3;

    // DEV_QUERY_STATE
    public const int Initialized = 0;

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    public delegate void ResultCallback(nint query, nint context, Result* result);

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    public static extern int DevCreateObjectQuery(int objectType, int flags, int propertyCount, PropertyId* properties, int filterCount, Filter* filters, ResultCallback callback, nint context, out nint query);

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    public static extern void DevCloseObjectQuery(nint query);

    /// <summary>DEVPROPCOMPKEY</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PropertyId
    {
        public PropertyKey Key;
        public int Store;
        public char* Locale;
    }

    /// <summary>DEVPROPERTY</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Property
    {
        public PropertyId Id;
        public int Type;
        public int Size;
        public void* Value;
    }

    /// <summary>DEVPROP_FILTER_EXPRESSION</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Filter
    {
        public int Operator;
        public Property Property;
    }

    /// <summary>DEV_OBJECT. After an update it holds only the properties that changed.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Device
    {
        public int ObjectType;
        public char* Id;
        public int PropertyCount;
        public Property* Properties;
    }

    /// <summary>DEV_QUERY_RESULT_ACTION_DATA. The action decides whether it holds a state or a device.</summary>
    [StructLayout(LayoutKind.Explicit)]
    public struct Result
    {
        [FieldOffset(0)]
        public int Action;

        [FieldOffset(8)]
        public int State;

        [FieldOffset(8)]
        public Device Device;
    }
}
