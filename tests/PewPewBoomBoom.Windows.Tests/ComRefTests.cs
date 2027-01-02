using System.Runtime.InteropServices;
using PewPewBoomBoom.Windows.Interop;

namespace PewPewBoomBoom.Tests;

public class ComRefTests
{
    [Fact]
    public void Gives_access_until_detached_or_disposed()
    {
        var item = new object();
        using var owned = new ComRef<object>(item);
        Assert.Same(item, owned.Value);
        Assert.Same(item, owned.Detach());
        Assert.Throws<ObjectDisposedException>(() => _ = owned.Value);
        owned.Dispose();
        owned.Dispose();
    }

    [Fact]
    public void Reads_typed_values_and_ignores_missing_or_null_variants()
    {
        var key = PropertyKey.Container;
        var guid = Guid.NewGuid();
        var guidPointer = Marshal.AllocCoTaskMem(Marshal.SizeOf<Guid>());
        var textPointer = Marshal.StringToCoTaskMemUni("Headset");
        try
        {
            Marshal.StructureToPtr(guid, guidPointer, false);

            var store = new FakePropertyStore();
            Assert.Null(PropertyStoreReader.ReadString(store, key));
            Assert.Null(PropertyStoreReader.ReadUInt(store, key));
            Assert.Null(PropertyStoreReader.ReadGuid(store, key));

            store.Value = new PropVariant { Type = 19, UInt = 5 };
            Assert.Equal(5u, PropertyStoreReader.ReadUInt(store, key));
            Assert.Null(PropertyStoreReader.ReadString(store, key));

            store.Value = new PropVariant { Type = 31, Pointer = 0 };
            Assert.Null(PropertyStoreReader.ReadString(store, key));

            store.Value = new PropVariant { Type = 72, Pointer = 0 };
            Assert.Null(PropertyStoreReader.ReadGuid(store, key));

            store.Value = new PropVariant { Type = 31, Pointer = textPointer };
            textPointer = 0; // PropVariantClear frees it.
            Assert.Equal("Headset", PropertyStoreReader.ReadString(store, key));

            store.Value = new PropVariant { Type = 72, Pointer = guidPointer };
            guidPointer = 0; // PropVariantClear frees it.
            Assert.Equal(guid, PropertyStoreReader.ReadGuid(store, key));
        }
        finally
        {
            if (guidPointer != 0)
            {
                Marshal.FreeCoTaskMem(guidPointer);
            }

            if (textPointer != 0)
            {
                Marshal.FreeCoTaskMem(textPointer);
            }
        }
    }

    private sealed class FakePropertyStore : IPropertyStore
    {
        public PropVariant? Value { get; set; }

        public int GetCount(out int count)
        {
            count = Value is null ? 0 : 1;
            return 0;
        }

        public int GetAt(int index, out PropertyKey key)
        {
            key = PropertyKey.Container;
            return Value is null ? -1 : 0;
        }

        public int GetValue(in PropertyKey key, out PropVariant value)
        {
            if (Value is { } current)
            {
                value = current;
                return 0;
            }

            value = default;
            return -1;
        }
    }
}
