using System.Runtime.InteropServices;
using PewPewBoomBoom.Core;
using PewPewBoomBoom.Windows;

namespace PewPewBoomBoom.Windows.Tests;

public sealed unsafe class RustApoInteropTests : IDisposable
{
    private static readonly Guid IidIClassFactory = new("00000001-0000-0000-C000-000000000046");
    private static readonly Guid IidIUnknown = new("00000000-0000-0000-C000-000000000046");
    private static readonly Guid IidApo = new("FD7F2B29-24D0-4B5C-B177-592C39F9CA10");
    private static readonly Guid IidApoRt = new("9E1D6A6D-DDBC-4E95-A4C7-AD64BA37846C");
    private static readonly Guid IidApoCfg = new("0E5ED805-ABA6-49C3-8F9A-2B8C889C4FA8");
    private static readonly Guid IidSysFx = new("5FA00F27-ADD6-499A-8A9D-6B98521FA75B");
    private static readonly Guid IidSysFx2 = new("BAFE99D2-7436-44CE-9E0E-4D89AFBFFF56");

    private readonly string _shmPath = Path.Combine(Path.GetTempPath(), $"ppbb-interop-{Guid.NewGuid():N}.bin");

    [Fact]
    public void Compiled_rust_apo_processes_stereo_and_surround_and_fails_open_on_stale_heartbeat()
    {
        var dllPath = FindApoDll();
        Assert.True(File.Exists(dllPath), $"Expected compiled Rust APO DLL at {dllPath}");

        using var shm = EqSharedMemory.CreateOrOpen(_shmPath, createIfMissing: true);
        var previousEnv = Environment.GetEnvironmentVariable(EqApoConstants.ShmPathEnvironmentVariable);
        Environment.SetEnvironmentVariable(EqApoConstants.ShmPathEnvironmentVariable, _shmPath);

        var lib = NativeLibrary.Load(dllPath);
        try
        {
            var getClassObject = (delegate* unmanaged[Stdcall]<Guid*, Guid*, void**, int>)NativeLibrary.GetExport(lib, "DllGetClassObject");
            var canUnloadNow = (delegate* unmanaged[Stdcall]<int>)NativeLibrary.GetExport(lib, "DllCanUnloadNow");

            var clsid = EqApoConstants.ApoClsid;
            var iidFactory = IidIClassFactory;
            void* factory = null;
            Assert.Equal(0, getClassObject(&clsid, &iidFactory, &factory));
            Assert.True(factory != null);

            var factoryVtbl = *(void***)factory;
            var createInstance = (delegate* unmanaged[Stdcall]<void*, void*, Guid*, void**, int>)factoryVtbl[3];
            var iidApo = IidApo;
            void* apo = null;
            Assert.Equal(0, createInstance(factory, null, &iidApo, &apo));
            Assert.True(apo != null);
            Assert.Equal(1, canUnloadNow()); // S_FALSE while instance is alive

            // Query all 5 interfaces
            void* apoRt = QueryInterface(apo, IidApoRt);
            void* apoCfg = QueryInterface(apo, IidApoCfg);
            void* sysFx = QueryInterface(apo, IidSysFx);
            void* sysFx2 = QueryInterface(apo, IidSysFx2);
            try
            {
                var apoVtbl = *(void***)apo;
                var rtVtbl = *(void***)apoRt;
                var cfgVtbl = *(void***)apoCfg;
                var sysFx2Vtbl = *(void***)sysFx2;

                // GetLatency == 0
                var getLatency = (delegate* unmanaged[Stdcall]<void*, long*, int>)apoVtbl[4];
                long latency = -1;
                Assert.Equal(0, getLatency(apo, &latency));
                Assert.Equal(0L, latency);

                // GetRegistrationProperties
                var getRegProps = (delegate* unmanaged[Stdcall]<void*, void**, int>)apoVtbl[5];
                void* regProps = null;
                Assert.Equal(0, getRegProps(apo, &regProps));
                Assert.True(regProps != null);
                Assert.Equal(clsid, *(Guid*)regProps);
                Marshal.FreeCoTaskMem((IntPtr)regProps);

                // GetEffectsList == 0 effects
                var getEffects = (delegate* unmanaged[Stdcall]<void*, void**, uint*, void*, int>)sysFx2Vtbl[3];
                void* effects = null;
                uint effectCount = 99;
                Assert.Equal(0, getEffects(sysFx2, &effects, &effectCount, null));
                Assert.Equal(0u, effectCount);

                // Initialize
                var initialize = (delegate* unmanaged[Stdcall]<void*, uint, byte*, int>)apoVtbl[6];
                var initData = new ApoInitBase { CbSize = (uint)sizeof(ApoInitBase), Clsid = clsid };
                Assert.Equal(0, initialize(apo, (uint)sizeof(ApoInitBase), (byte*)&initData));

                // Test stereo (2 ch) and surround (6 ch)
                foreach (var channels in new[] { 2, 6 })
                {
                    using var mediaType = FakeAudioMediaType.CreateFloat32(48000, (ushort)channels);

                    var isInputSupported = (delegate* unmanaged[Stdcall]<void*, void*, void*, void**, int>)apoVtbl[7];
                    void* supported = null;
                    Assert.Equal(0, isInputSupported(apo, null, mediaType.Pointer, &supported));
                    Assert.True(supported != null);
                    Release(supported);

                    var inDesc = new ApoConnectionDescriptor { Type = 1, MaxFrameCount = 48000, Format = mediaType.Pointer };
                    var outDesc = new ApoConnectionDescriptor { Type = 1, MaxFrameCount = 48000, Format = mediaType.Pointer };
                    var inDescPtr = &inDesc;
                    var outDescPtr = &outDesc;

                    var lockForProcess = (delegate* unmanaged[Stdcall]<void*, uint, ApoConnectionDescriptor**, uint, ApoConnectionDescriptor**, int>)cfgVtbl[3];
                    Assert.Equal(0, lockForProcess(apoCfg, 1, &inDescPtr, 1, &outDescPtr));

                    var streams = shm.ReadStreams();
                    var stream = Assert.Single(streams);
                    Assert.Equal((uint)channels, stream.ChannelCount);
                    Assert.Equal(48000u, stream.SampleRate);

                    var eq = EqResolver.Resolve(
                        ChannelId.Game,
                        new ChannelEqSettings
                        {
                            Enabled = true,
                            PresetId = channels == 2 ? EqPresets.OverwatchId : EqPresets.BattlefieldId,
                            Tilt = new EqTilt(BassDb: -1.0, ClarityDb: 1.5, TrebleDb: 0.0),
                        },
                        []);
                    shm.SetGlobalEnabled(true);
                    shm.WriteHeartbeat((ulong)Environment.TickCount64);
                    shm.WriteChannel(ChannelId.Game, eq);
                    shm.AssignStreamChannel(stream.SlotIndex, ChannelId.Game);

                    var apoProcess = (delegate* unmanaged[Stdcall]<void*, uint, ApoConnectionProperty**, uint, ApoConnectionProperty**, void>)rtVtbl[3];
                    foreach (var probeHz in new[] { 70.0, 2500.0, 8000.0 })
                    {
                        var expectedDb = BiquadMath.TotalResponseDb(eq.EffectiveBands, eq.PreampDb, probeHz, 48000.0);
                        var measuredDb = RunSineThroughApo(apoProcess, apoRt, channels, probeHz);
                        Assert.InRange(Math.Abs(measuredDb - expectedDb), 0, 0.05);
                    }

                    // Fail-open when heartbeat is stale (>3 s)
                    shm.WriteHeartbeat((ulong)Environment.TickCount64 - 5000UL);
                    var warmup = new float[2000 * channels];
                    ProcessBuffer(apoProcess, apoRt, warmup, channels);
                    var passthrough = new float[256 * channels];
                    for (var i = 0; i < passthrough.Length; i++)
                    {
                        passthrough[i] = MathF.Sin(i * 0.1f) * 0.3f;
                    }

                    var expected = (float[])passthrough.Clone();
                    ProcessBuffer(apoProcess, apoRt, passthrough, channels);
                    Assert.Equal(expected, passthrough);

                    var unlock = (delegate* unmanaged[Stdcall]<void*, int>)cfgVtbl[4];
                    Assert.Equal(0, unlock(apoCfg));
                    Assert.Empty(shm.ReadStreams());
                }
            }
            finally
            {
                Release(sysFx2);
                Release(sysFx);
                Release(apoCfg);
                Release(apoRt);
                Release(apo);
            }

            Assert.Equal(0, canUnloadNow()); // S_OK once all instances released
        }
        finally
        {
            NativeLibrary.Free(lib);
            Environment.SetEnvironmentVariable(EqApoConstants.ShmPathEnvironmentVariable, previousEnv);
        }
    }

    private static double RunSineThroughApo(
        delegate* unmanaged[Stdcall]<void*, uint, ApoConnectionProperty**, uint, ApoConnectionProperty**, void> apoProcess,
        void* apoRt,
        int channels,
        double freqHz)
    {
        const int settleFrames = 24000;
        const int measureFrames = 12000;
        const int totalFrames = settleFrames + measureFrames;
        const float amplitude = 0.25f;

        var buf = new float[totalFrames * channels];
        var step = 2.0 * Math.PI * freqHz / 48000.0;
        for (var f = 0; f < totalFrames; f++)
        {
            var s = amplitude * MathF.Sin((float)(f * step));
            for (var ch = 0; ch < channels; ch++)
            {
                buf[(f * channels) + ch] = s;
            }
        }

        ProcessBuffer(apoProcess, apoRt, buf, channels);

        var inputSq = amplitude * amplitude * 0.5;
        var sumSq = 0.0;
        for (var f = settleFrames; f < totalFrames; f++)
        {
            var s = buf[f * channels];
            sumSq += s * s;
        }

        return 10.0 * Math.Log10((sumSq / measureFrames) / inputSq);
    }

    private static void ProcessBuffer(
        delegate* unmanaged[Stdcall]<void*, uint, ApoConnectionProperty**, uint, ApoConnectionProperty**, void> apoProcess,
        void* apoRt,
        float[] buffer,
        int channels)
    {
        fixed (float* pBuf = buffer)
        {
            var prop = new ApoConnectionProperty
            {
                Buffer = (nuint)pBuf,
                ValidFrameCount = (uint)(buffer.Length / channels),
                BufferFlags = 1, // BUFFER_VALID
                Signature = 0x41504F43,
            };
            var pProp = &prop;
            apoProcess(apoRt, 1, &pProp, 1, &pProp);
        }
    }

    private static void* QueryInterface(void* unk, Guid iid)
    {
        var vtbl = *(void***)unk;
        var qi = (delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)vtbl[0];
        void* result = null;
        Assert.Equal(0, qi(unk, &iid, &result));
        Assert.True(result != null);
        return result;
    }

    private static void Release(void* unk)
    {
        if (unk == null)
        {
            return;
        }

        var vtbl = *(void***)unk;
        var release = (delegate* unmanaged[Stdcall]<void*, uint>)vtbl[2];
        release(unk);
    }

    private static string FindApoDll()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "PewPewBoomBoom.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return Path.Combine(dir.FullName, "src", "PewPewBoomBoom.Apo", "target", "release", "pewpewboomboom_apo.dll");
    }

    public void Dispose()
    {
        if (File.Exists(_shmPath))
        {
            File.Delete(_shmPath);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ApoInitBase
    {
        public uint CbSize;
        public Guid Clsid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ApoConnectionDescriptor
    {
        public uint Type;
        public nuint Buffer;
        public uint MaxFrameCount;
        public void* Format;
        public uint Signature;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ApoConnectionProperty
    {
        public nuint Buffer;
        public uint ValidFrameCount;
        public uint BufferFlags;
        public uint Signature;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveFormatEx
    {
        public ushort FormatTag;
        public ushort Channels;
        public uint SamplesPerSec;
        public uint AvgBytesPerSec;
        public ushort BlockAlign;
        public ushort BitsPerSample;
        public ushort CbSize;
    }

    private sealed class FakeAudioMediaType : IDisposable
    {
        private readonly IntPtr _vtbl;
        private readonly IntPtr _obj;
        private readonly IntPtr _format;

        private FakeAudioMediaType(uint sampleRate, ushort channels)
        {
            _format = Marshal.AllocHGlobal(sizeof(WaveFormatEx));
            *(WaveFormatEx*)_format = new WaveFormatEx
            {
                FormatTag = 3, // WAVE_FORMAT_IEEE_FLOAT
                Channels = channels,
                SamplesPerSec = sampleRate,
                BitsPerSample = 32,
                BlockAlign = (ushort)(channels * 4),
                AvgBytesPerSec = sampleRate * channels * 4,
            };

            _vtbl = Marshal.AllocHGlobal(IntPtr.Size * 7);
            var slots = (void**)_vtbl;
            slots[0] = (delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)&Qi;
            slots[1] = (delegate* unmanaged[Stdcall]<void*, uint>)&AddRef;
            slots[2] = (delegate* unmanaged[Stdcall]<void*, uint>)&Rel;
            slots[3] = (delegate* unmanaged[Stdcall]<void*, int*, int>)&IsCompressed;
            slots[4] = (delegate* unmanaged[Stdcall]<void*, void*, uint*, int>)&IsEqual;
            slots[5] = (delegate* unmanaged[Stdcall]<void*, void*>)&GetAudioFormat;
            slots[6] = (delegate* unmanaged[Stdcall]<void*, void*, int>)&GetUncompressed;

            _obj = Marshal.AllocHGlobal(IntPtr.Size * 2);
            ((void**)_obj)[0] = (void*)_vtbl;
            ((void**)_obj)[1] = (void*)_format;
        }

        public void* Pointer => (void*)_obj;

        public static FakeAudioMediaType CreateFloat32(uint sampleRate, ushort channels) => new(sampleRate, channels);

        public void Dispose()
        {
            Marshal.FreeHGlobal(_obj);
            Marshal.FreeHGlobal(_vtbl);
            Marshal.FreeHGlobal(_format);
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
        private static int Qi(void* thisPtr, Guid* riid, void** ppv)
        {
            *ppv = thisPtr;
            return 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
        private static uint AddRef(void* thisPtr) => 1;

        [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
        private static uint Rel(void* thisPtr) => 1;

        [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
        private static int IsCompressed(void* thisPtr, int* compressed)
        {
            *compressed = 0;
            return 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
        private static int IsEqual(void* thisPtr, void* other, uint* flags)
        {
            *flags = 0;
            return 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
        private static void* GetAudioFormat(void* thisPtr) => ((void**)thisPtr)[1];

        [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
        private static int GetUncompressed(void* thisPtr, void* outFmt) => 0;
    }
}
