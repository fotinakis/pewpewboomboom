using System.Runtime.InteropServices;

namespace PewPewBoomBoom.Windows.Interop;

/// <summary>Reads typed values out of a Core Audio <see cref="IPropertyStore"/> and clears each native variant.</summary>
internal static partial class PropertyStoreReader
{
    private const ushort UnsignedInt = 19;
    private const ushort Text = 31;
    private const ushort ClassId = 72;

    public static string? ReadString(IPropertyStore store, PropertyKey key) =>
        Read(store, key, v => v.Type == Text && v.Pointer != 0 ? Marshal.PtrToStringUni(v.Pointer) : null);

    public static uint? ReadUInt(IPropertyStore store, PropertyKey key) =>
        Read<uint?>(store, key, v => v.Type == UnsignedInt ? v.UInt : null);

    public static Guid? ReadGuid(IPropertyStore store, PropertyKey key) =>
        Read<Guid?>(store, key, v => v.Type == ClassId && v.Pointer != 0 ? Marshal.PtrToStructure<Guid>(v.Pointer) : null);

    private static T? Read<T>(IPropertyStore store, PropertyKey key, Func<PropVariant, T?> convert)
    {
        if (store.GetValue(key, out var value) < 0)
        {
            return default;
        }

        try
        {
            return convert(value);
        }
        finally
        {
            _ = PropVariantClear(ref value);
        }
    }

    [LibraryImport("ole32.dll")]
    private static partial int PropVariantClear(ref PropVariant value);
}
