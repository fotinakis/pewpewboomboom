using System.Runtime.InteropServices;

namespace PewPewBoomBoom.Windows.Interop;

/// <summary>Queries over the devices Windows knows. See devquery.h, devquerydef.h and devfiltr.h.</summary>
internal static unsafe class DeviceQuery
{
    // DEV_OBJECT_TYPE
    public const int Devices = 3;

    // DEVPROP_OPERATOR
    public const int Exists = 1;

    // DEVPROPTYPE
    public const int ByteType = 0x03;
    public const int GuidType = 0x0D;

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    public static extern int DevGetObjects(int objectType, int flags, int propertyCount, PropertyId* properties, int filterCount, Filter* filters, out int count, out Device* devices);

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    public static extern void DevFreeObjects(int count, Device* devices);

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

    /// <summary>DEV_OBJECT</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Device
    {
        public int ObjectType;
        public char* Id;
        public int PropertyCount;
        public Property* Properties;
    }
}
