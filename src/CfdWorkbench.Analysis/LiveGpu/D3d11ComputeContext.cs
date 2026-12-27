using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;

namespace CfdWorkbench.Analysis.LiveGpu;

/// <summary>
/// Inbox Windows Direct3D 11 (<c>d3d11.dll</c> + <c>d3dcompiler_47.dll</c>) DirectCompute <c>cs_5_0</c> execution context.
/// Compiles HLSL compute kernels once per process into a thread-safe bytecode cache and guards all immediate-context
/// dispatches, uploads, staging readbacks, and deterministic COM disposal under an instance lock.
/// </summary>
internal sealed unsafe class D3d11ComputeContext : IDisposable
{
    private const int DriverTypeHardware = 1;
    private const int DriverTypeWarp = 5;
    private const uint FeatureLevel11_0 = 0xB000;
    private const uint SdkVersion = 7;
    private const uint CompileOptimizationLevel3 = 1u << 15;

    public const uint BindConstantBuffer = 0x4;
    public const uint BindShaderResource = 0x8;
    public const uint BindUnorderedAccess = 0x80;

    private const uint UsageDefault = 0;
    private const uint UsageStaging = 3;
    private const uint CpuAccessRead = 0x20000;
    private const uint MiscBufferStructured = 0x40;
    private const uint MapRead = 1;

    private static readonly ConcurrentDictionary<(string Entrypoint, string Source), byte[]> CompiledBytecodeCache = new();
    private static readonly object CompileGate = new();

    private readonly object gate = new();
    private readonly List<IntPtr> trackedViews = [];
    private readonly List<IntPtr> trackedShaders = [];
    private readonly List<IntPtr> trackedBuffers = [];
    private readonly Dictionary<IntPtr, (uint ByteWidth, uint BindFlags)> bufferMeta = [];
    private IntPtr device;
    private IntPtr immediateContext;
    private bool disposed;

    private D3d11ComputeContext(IntPtr device, IntPtr immediateContext, bool isHardwareGpu, string adapterName, ulong dedicatedVramBytes)
    {
        this.device = device;
        this.immediateContext = immediateContext;
        IsHardwareGpu = isHardwareGpu;
        AdapterName = adapterName;
        DedicatedVramBytes = dedicatedVramBytes;
    }

    public bool IsHardwareGpu { get; }
    public string AdapterName { get; }
    public ulong DedicatedVramBytes { get; }

    public static bool TryCreate(bool allowHardwareGpu, out D3d11ComputeContext? context, out string? failureReason)
    {
        context = null;
        failureReason = null;

        if (!OperatingSystem.IsWindows())
        {
            failureReason = "Direct3D 11 DirectCompute is only available on Windows.";
            return false;
        }

        IntPtr dev = IntPtr.Zero;
        IntPtr ctx = IntPtr.Zero;
        try
        {
            uint flIn = FeatureLevel11_0;
            uint flOut = 0;
            int hr = -1;
            bool isWarp = false;

            if (allowHardwareGpu)
            {
                hr = D3D11CreateDevice(
                    IntPtr.Zero,
                    DriverTypeHardware,
                    IntPtr.Zero,
                    0,
                    &flIn,
                    1,
                    SdkVersion,
                    out dev,
                    out flOut,
                    out ctx);
            }

            if (hr < 0 || dev == IntPtr.Zero || ctx == IntPtr.Zero)
            {
                ComRelease(ctx);
                ComRelease(dev);
                dev = IntPtr.Zero;
                ctx = IntPtr.Zero;

                hr = D3D11CreateDevice(
                    IntPtr.Zero,
                    DriverTypeWarp,
                    IntPtr.Zero,
                    0,
                    &flIn,
                    1,
                    SdkVersion,
                    out dev,
                    out flOut,
                    out ctx);
                isWarp = true;
            }

            if (hr < 0 || dev == IntPtr.Zero || ctx == IntPtr.Zero)
            {
                ComRelease(ctx);
                ComRelease(dev);
                dev = IntPtr.Zero;
                ctx = IntPtr.Zero;
                failureReason = $"D3D11CreateDevice failed with HRESULT 0x{hr:X8}.";
                return false;
            }

            _ = flOut;
            var (adapterName, vramBytes, isSoftwareAdapter) = QueryAdapterInfo(dev, isWarp);
            context = new D3d11ComputeContext(dev, ctx, isHardwareGpu: !isWarp && !isSoftwareAdapter, adapterName, vramBytes);
            return true;
        }
        catch (Exception ex)
        {
            if (context is null)
            {
                ComRelease(ctx);
                ComRelease(dev);
            }
            failureReason = ex.Message;
            return false;
        }
    }

    public IntPtr CreateComputeShader(string hlslSource, string entrypoint)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hlslSource);
        ArgumentException.ThrowIfNullOrWhiteSpace(entrypoint);

        byte[] bytecode = GetOrCompileBytecode(hlslSource, entrypoint);

        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var devVt = *(IntPtr**)device;
            IntPtr shader;
            int hr;
            fixed (byte* pCode = bytecode)
            {
                hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, nuint, IntPtr, out IntPtr, int>)devVt[18])(
                    device,
                    (IntPtr)pCode,
                    (nuint)bytecode.Length,
                    IntPtr.Zero,
                    out shader);
            }

            if (hr < 0 || shader == IntPtr.Zero)
                throw new InvalidOperationException($"ID3D11Device::CreateComputeShader({entrypoint}) failed: 0x{hr:X8}.");

            trackedShaders.Add(shader);
            return shader;
        }
    }

    public IntPtr CreateConstantBuffer(uint byteWidth)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(byteWidth, 65_536u);
        uint alignedWidth = (Math.Max(16u, byteWidth) + 15u) & ~15u;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var desc = new D3D11_BUFFER_DESC
            {
                ByteWidth = alignedWidth,
                Usage = UsageDefault,
                BindFlags = BindConstantBuffer,
                CpuAccessFlags = 0,
                MiscFlags = 0,
                StructureByteStride = 0
            };
            IntPtr buffer = CreateBufferCore(&desc);
            trackedBuffers.Add(buffer);
            bufferMeta[buffer] = (alignedWidth, BindConstantBuffer);
            return buffer;
        }
    }

    public IntPtr CreateStructuredBuffer(uint elementCount, uint elementStride, uint bindFlags)
    {
        ArgumentOutOfRangeException.ThrowIfZero(elementStride);
        uint byteWidth = checked(Math.Max(1u, elementCount) * elementStride);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var desc = new D3D11_BUFFER_DESC
            {
                ByteWidth = byteWidth,
                Usage = UsageDefault,
                BindFlags = bindFlags,
                CpuAccessFlags = 0,
                MiscFlags = MiscBufferStructured,
                StructureByteStride = elementStride
            };
            IntPtr buffer = CreateBufferCore(&desc);
            trackedBuffers.Add(buffer);
            bufferMeta[buffer] = (byteWidth, bindFlags);
            return buffer;
        }
    }

    public IntPtr CreateStagingReadBuffer(uint byteWidth)
    {
        uint effectiveWidth = Math.Max(16u, byteWidth);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var desc = new D3D11_BUFFER_DESC
            {
                ByteWidth = effectiveWidth,
                Usage = UsageStaging,
                BindFlags = 0,
                CpuAccessFlags = CpuAccessRead,
                MiscFlags = 0,
                StructureByteStride = 0
            };
            IntPtr buffer = CreateBufferCore(&desc);
            trackedBuffers.Add(buffer);
            bufferMeta[buffer] = (effectiveWidth, 0u);
            return buffer;
        }
    }

    public IntPtr CreateSrv(IntPtr buffer)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var devVt = *(IntPtr**)device;
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, out IntPtr, int>)devVt[7])(
                device,
                buffer,
                IntPtr.Zero,
                out IntPtr srv);
            if (hr < 0 || srv == IntPtr.Zero)
                throw new InvalidOperationException($"CreateShaderResourceView failed: 0x{hr:X8}.");
            trackedViews.Add(srv);
            return srv;
        }
    }

    public IntPtr CreateUav(IntPtr buffer)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var devVt = *(IntPtr**)device;
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, out IntPtr, int>)devVt[8])(
                device,
                buffer,
                IntPtr.Zero,
                out IntPtr uav);
            if (hr < 0 || uav == IntPtr.Zero)
                throw new InvalidOperationException($"CreateUnorderedAccessView failed: 0x{hr:X8}.");
            trackedViews.Add(uav);
            return uav;
        }
    }

    public void UploadValue<T>(IntPtr dstBuffer, in T value) where T : unmanaged
    {
        uint srcBytes = checked((uint)sizeof(T));
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!bufferMeta.TryGetValue(dstBuffer, out var meta))
                throw new ArgumentException("Unknown destination D3D11 buffer.", nameof(dstBuffer));
            if (srcBytes > meta.ByteWidth)
                throw new ArgumentOutOfRangeException(nameof(value), $"Payload size {srcBytes} B exceeds buffer size {meta.ByteWidth} B.");

            var ctxVt = *(IntPtr**)immediateContext;
            if (srcBytes == meta.ByteWidth)
            {
                fixed (T* pVal = &value)
                {
                    ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, IntPtr, IntPtr, uint, uint, void>)ctxVt[48])(
                        immediateContext,
                        dstBuffer,
                        0,
                        IntPtr.Zero,
                        (IntPtr)pVal,
                        0,
                        0);
                }
                return;
            }

            Span<byte> padded = meta.ByteWidth <= 1024u ? stackalloc byte[(int)meta.ByteWidth] : new byte[meta.ByteWidth];
            padded.Clear();
            MemoryMarshal.Write(padded, in value);
            fixed (byte* pPadded = padded)
            {
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, IntPtr, IntPtr, uint, uint, void>)ctxVt[48])(
                    immediateContext,
                    dstBuffer,
                    0,
                    IntPtr.Zero,
                    (IntPtr)pPadded,
                    0,
                    0);
            }
        }
    }

    public void UploadSpan<T>(IntPtr dstBuffer, ReadOnlySpan<T> data) where T : unmanaged
    {
        if (data.IsEmpty)
            return;

        uint srcBytes = checked((uint)data.Length * (uint)sizeof(T));
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!bufferMeta.TryGetValue(dstBuffer, out var meta))
                throw new ArgumentException("Unknown destination D3D11 buffer.", nameof(dstBuffer));
            if (srcBytes > meta.ByteWidth)
                throw new ArgumentOutOfRangeException(nameof(data), $"Upload span {srcBytes} B exceeds buffer size {meta.ByteWidth} B.");

            var ctxVt = *(IntPtr**)immediateContext;
            if (srcBytes == meta.ByteWidth)
            {
                fixed (T* pData = data)
                {
                    ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, IntPtr, IntPtr, uint, uint, void>)ctxVt[48])(
                        immediateContext,
                        dstBuffer,
                        0,
                        IntPtr.Zero,
                        (IntPtr)pData,
                        0,
                        0);
                }
                return;
            }

            if ((meta.BindFlags & BindConstantBuffer) != 0)
            {
                byte[] padded = new byte[meta.ByteWidth];
                MemoryMarshal.AsBytes(data).CopyTo(padded);
                fixed (byte* pPadded = padded)
                {
                    ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, IntPtr, IntPtr, uint, uint, void>)ctxVt[48])(
                        immediateContext,
                        dstBuffer,
                        0,
                        IntPtr.Zero,
                        (IntPtr)pPadded,
                        0,
                        0);
                }
                return;
            }

            var box = new D3D11_BOX { Left = 0, Top = 0, Front = 0, Right = srcBytes, Bottom = 1, Back = 1 };
            fixed (T* pSub = data)
            {
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, IntPtr, IntPtr, uint, uint, void>)ctxVt[48])(
                    immediateContext,
                    dstBuffer,
                    0,
                    (IntPtr)(&box),
                    (IntPtr)pSub,
                    0,
                    0);
            }
        }
    }

    public void DispatchKernel(
        IntPtr shader,
        IntPtr constantBuffer,
        uint srvStartSlot,
        ReadOnlySpan<IntPtr> srvs,
        uint uavStartSlot,
        ReadOnlySpan<IntPtr> uavs,
        uint groupsX,
        uint groupsY,
        uint groupsZ)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var ctxVt = *(IntPtr**)immediateContext;

            IntPtr* nullUavs = stackalloc IntPtr[8];
            IntPtr* nullSrvs = stackalloc IntPtr[8];
            for (int i = 0; i < 8; i++)
            {
                nullUavs[i] = IntPtr.Zero;
                nullSrvs[i] = IntPtr.Zero;
            }

            ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, IntPtr, void>)ctxVt[68])(
                immediateContext, 0, 7, nullUavs, IntPtr.Zero);
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)ctxVt[67])(
                immediateContext, 0, 4, nullSrvs);

            IntPtr* cbs = stackalloc IntPtr[1] { constantBuffer };
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)ctxVt[71])(
                immediateContext, 0, 1, cbs);

            if (!srvs.IsEmpty)
            {
                fixed (IntPtr* pSrvs = srvs)
                {
                    ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)ctxVt[67])(
                        immediateContext, srvStartSlot, (uint)srvs.Length, pSrvs);
                }
            }

            if (!uavs.IsEmpty)
            {
                fixed (IntPtr* pUavs = uavs)
                {
                    ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, IntPtr, void>)ctxVt[68])(
                        immediateContext, uavStartSlot, (uint)uavs.Length, pUavs, IntPtr.Zero);
                }
            }

            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)ctxVt[69])(
                immediateContext, shader, IntPtr.Zero, 0);

            ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint, void>)ctxVt[41])(
                immediateContext, groupsX, groupsY, groupsZ);

            ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, IntPtr, void>)ctxVt[68])(
                immediateContext, 0, 7, nullUavs, IntPtr.Zero);
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)ctxVt[67])(
                immediateContext, 0, 4, nullSrvs);
        }
    }

    public bool ExecuteLbmPingPong(
        IntPtr stepShader,
        IntPtr constantBuffer,
        IntPtr maskSrv,
        IntPtr fASrv,
        IntPtr fAUav,
        IntPtr fBSrv,
        IntPtr fBUav,
        IntPtr macroUav,
        int stepCount,
        bool startFromA,
        uint groupsX,
        uint groupsY,
        uint groupsZ)
    {
        if (stepCount <= 0)
            return startFromA;

        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var ctxVt = *(IntPtr**)immediateContext;

            IntPtr* nullUavs = stackalloc IntPtr[7];
            IntPtr* nullSrvs = stackalloc IntPtr[4];
            for (int i = 0; i < 7; i++) nullUavs[i] = IntPtr.Zero;
            for (int i = 0; i < 4; i++) nullSrvs[i] = IntPtr.Zero;

            IntPtr* cbs = stackalloc IntPtr[1] { constantBuffer };
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)ctxVt[71])(
                immediateContext, 0, 1, cbs);
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)ctxVt[69])(
                immediateContext, stepShader, IntPtr.Zero, 0);

            IntPtr* srvs = stackalloc IntPtr[2];
            IntPtr* uavs = stackalloc IntPtr[2];
            bool readA = startFromA;

            for (int s = 0; s < stepCount; s++)
            {
                ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, IntPtr, void>)ctxVt[68])(
                    immediateContext, 0, 2, nullUavs, IntPtr.Zero);
                ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)ctxVt[67])(
                    immediateContext, 0, 2, nullSrvs);

                srvs[0] = maskSrv;
                srvs[1] = readA ? fASrv : fBSrv;
                uavs[0] = readA ? fBUav : fAUav;
                uavs[1] = macroUav;

                ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)ctxVt[67])(
                    immediateContext, 0, 2, srvs);
                ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, IntPtr, void>)ctxVt[68])(
                    immediateContext, 0, 2, uavs, IntPtr.Zero);
                ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint, void>)ctxVt[41])(
                    immediateContext, groupsX, groupsY, groupsZ);

                readA = !readA;
            }

            ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, IntPtr, void>)ctxVt[68])(
                immediateContext, 0, 7, nullUavs, IntPtr.Zero);
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)ctxVt[67])(
                immediateContext, 0, 4, nullSrvs);

            return readA;
        }
    }

    public void CopyAndReadStaging<T>(IntPtr stagingBuffer, IntPtr gpuSourceBuffer, Span<T> destination) where T : unmanaged
    {
        if (destination.IsEmpty)
            return;

        nuint byteCount = checked((nuint)destination.Length * (nuint)sizeof(T));
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!bufferMeta.TryGetValue(stagingBuffer, out var stageMeta))
                throw new ArgumentException("Unknown staging D3D11 buffer.", nameof(stagingBuffer));
            if (!bufferMeta.TryGetValue(gpuSourceBuffer, out var srcMeta))
                throw new ArgumentException("Unknown GPU source D3D11 buffer.", nameof(gpuSourceBuffer));
            if (stageMeta.ByteWidth > srcMeta.ByteWidth || byteCount > stageMeta.ByteWidth)
                throw new ArgumentOutOfRangeException(nameof(destination), $"Staging readback {byteCount} B exceeds staging/source buffer capacity ({stageMeta.ByteWidth}/{srcMeta.ByteWidth} B).");

            var ctxVt = *(IntPtr**)immediateContext;

            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void>)ctxVt[47])(
                immediateContext, stagingBuffer, gpuSourceBuffer);

            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, out D3D11_MAPPED_SUBRESOURCE, int>)ctxVt[14])(
                immediateContext, stagingBuffer, 0, MapRead, 0, out var mapped);
            if (hr < 0 || mapped.pData == IntPtr.Zero)
                throw new InvalidOperationException($"ID3D11DeviceContext::Map failed: 0x{hr:X8}.");

            try
            {
                if (mapped.RowPitch != 0 && byteCount > mapped.RowPitch)
                    throw new InvalidOperationException($"Mapped staging row pitch {mapped.RowPitch} B is smaller than requested {byteCount} B.");
                fixed (T* pDst = destination)
                {
                    Buffer.MemoryCopy((void*)mapped.pData, pDst, byteCount, byteCount);
                }
            }
            finally
            {
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)ctxVt[15])(
                    immediateContext, stagingBuffer, 0);
            }
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed)
                return;
            disposed = true;

            if (immediateContext != IntPtr.Zero)
            {
                var ctxVt = *(IntPtr**)immediateContext;
                IntPtr* zeros = stackalloc IntPtr[8];
                for (int i = 0; i < 8; i++) zeros[i] = IntPtr.Zero;

                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)ctxVt[69])(
                    immediateContext, IntPtr.Zero, IntPtr.Zero, 0);
                ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, IntPtr, void>)ctxVt[68])(
                    immediateContext, 0, 7, zeros, IntPtr.Zero);
                ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)ctxVt[67])(
                    immediateContext, 0, 4, zeros);
                ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)ctxVt[71])(
                    immediateContext, 0, 1, zeros);
            }

            ReleaseList(trackedViews);
            ReleaseList(trackedShaders);
            ReleaseList(trackedBuffers);
            bufferMeta.Clear();

            ComRelease(immediateContext);
            immediateContext = IntPtr.Zero;

            ComRelease(device);
            device = IntPtr.Zero;
        }
    }

    private IntPtr CreateBufferCore(D3D11_BUFFER_DESC* desc)
    {
        var devVt = *(IntPtr**)device;
        int hr = ((delegate* unmanaged[Stdcall]<IntPtr, D3D11_BUFFER_DESC*, IntPtr, out IntPtr, int>)devVt[3])(
            device,
            desc,
            IntPtr.Zero,
            out IntPtr buf);
        if (hr < 0 || buf == IntPtr.Zero)
            throw new InvalidOperationException($"ID3D11Device::CreateBuffer({desc->ByteWidth} B) failed: 0x{hr:X8}.");
        return buf;
    }

    private static byte[] GetOrCompileBytecode(string hlslSource, string entrypoint)
    {
        var cacheKey = (entrypoint, hlslSource);
        if (CompiledBytecodeCache.TryGetValue(cacheKey, out byte[]? existing))
            return existing;

        lock (CompileGate)
        {
            if (CompiledBytecodeCache.TryGetValue(cacheKey, out existing))
                return existing;

            byte[] utf8 = Encoding.UTF8.GetBytes(hlslSource);
            IntPtr codeBlob;
            IntPtr errBlob;
            fixed (byte* pSrc = utf8)
            {
                int hr = D3DCompile(
                    (IntPtr)pSrc,
                    (nuint)utf8.Length,
                    "live_gpu_lbm.hlsl",
                    IntPtr.Zero,
                    IntPtr.Zero,
                    entrypoint,
                    "cs_5_0",
                    CompileOptimizationLevel3,
                    0,
                    out codeBlob,
                    out errBlob);

                if (hr < 0 || codeBlob == IntPtr.Zero)
                {
                    string message = BlobToAnsiString(errBlob);
                    ComRelease(errBlob);
                    ComRelease(codeBlob);
                    throw new InvalidOperationException($"D3DCompile({entrypoint}) failed 0x{hr:X8}: {message}");
                }
            }

            ComRelease(errBlob);
            try
            {
                var blobVt = *(IntPtr**)codeBlob;
                IntPtr ptr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)blobVt[3])(codeBlob);
                nuint len = ((delegate* unmanaged[Stdcall]<IntPtr, nuint>)blobVt[4])(codeBlob);
                byte[] managed = new byte[checked((int)len)];
                Marshal.Copy(ptr, managed, 0, managed.Length);
                CompiledBytecodeCache[cacheKey] = managed;
                return managed;
            }
            finally
            {
                ComRelease(codeBlob);
            }
        }
    }

    private static (string AdapterName, ulong DedicatedVramBytes, bool IsSoftwareAdapter) QueryAdapterInfo(IntPtr dev, bool isWarp)
    {
        string fallback = isWarp ? "Microsoft Basic Render Driver (WARP)" : "Direct3D 11 Hardware GPU";
        ulong vram = 0;
        bool softwareAdapter = isWarp;

        Guid iidDxgiDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
        var devVt = *(IntPtr**)dev;
        int hrQi = ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, out IntPtr, int>)devVt[0])(dev, &iidDxgiDevice, out IntPtr dxgiDev);
        if (hrQi >= 0 && dxgiDev != IntPtr.Zero)
        {
            try
            {
                var dxgiVt = *(IntPtr**)dxgiDev;
                if (((delegate* unmanaged[Stdcall]<IntPtr, out IntPtr, int>)dxgiVt[7])(dxgiDev, out IntPtr adapter) >= 0 && adapter != IntPtr.Zero)
                {
                    try
                    {
                        var adVt = *(IntPtr**)adapter;
                        if (((delegate* unmanaged[Stdcall]<IntPtr, out DXGI_ADAPTER_DESC, int>)adVt[8])(adapter, out var desc) >= 0)
                        {
                            vram = desc.DedicatedVideoMemory;
                            string raw = (desc.Description ?? string.Empty).Trim('\0', ' ', '\t');
                            if ((desc.VendorId == 0x1414 && desc.DeviceId == 0x008C) ||
                                raw.Contains("Microsoft Basic Render Driver", StringComparison.OrdinalIgnoreCase))
                            {
                                softwareAdapter = true;
                            }
                            if (!string.IsNullOrWhiteSpace(raw))
                            {
                                fallback = softwareAdapter && !raw.Contains("WARP", StringComparison.OrdinalIgnoreCase)
                                    ? raw + " (WARP)"
                                    : raw;
                            }
                        }
                    }
                    finally
                    {
                        ComRelease(adapter);
                    }
                }
            }
            finally
            {
                ComRelease(dxgiDev);
            }
        }

        return (fallback, vram, softwareAdapter);
    }

    private static string BlobToAnsiString(IntPtr blob)
    {
        if (blob == IntPtr.Zero)
            return string.Empty;
        var vt = *(IntPtr**)blob;
        IntPtr ptr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)vt[3])(blob);
        nuint len = ((delegate* unmanaged[Stdcall]<IntPtr, nuint>)vt[4])(blob);
        return ptr == IntPtr.Zero || len == 0 ? string.Empty : (Marshal.PtrToStringAnsi(ptr, (int)len) ?? string.Empty);
    }

    private static void ReleaseList(List<IntPtr> handles)
    {
        for (int i = handles.Count - 1; i >= 0; i--)
        {
            ComRelease(handles[i]);
        }
        handles.Clear();
    }

    private static void ComRelease(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero)
            return;
        var vt = *(IntPtr**)ptr;
        ((delegate* unmanaged[Stdcall]<IntPtr, uint>)vt[2])(ptr);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_BUFFER_DESC
    {
        public uint ByteWidth;
        public uint Usage;
        public uint BindFlags;
        public uint CpuAccessFlags;
        public uint MiscFlags;
        public uint StructureByteStride;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_MAPPED_SUBRESOURCE
    {
        public IntPtr pData;
        public uint RowPitch;
        public uint DepthPitch;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_BOX
    {
        public uint Left;
        public uint Top;
        public uint Front;
        public uint Right;
        public uint Bottom;
        public uint Back;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DXGI_ADAPTER_DESC
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public nuint DedicatedVideoMemory;
        public nuint DedicatedSystemMemory;
        public nuint SharedSystemMemory;
        public long AdapterLuid;
    }

    [DllImport("d3d11.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int D3D11CreateDevice(
        IntPtr pAdapter,
        int DriverType,
        IntPtr Software,
        uint Flags,
        uint* pFeatureLevels,
        uint FeatureLevels,
        uint SDKVersion,
        out IntPtr ppDevice,
        out uint pFeatureLevel,
        out IntPtr ppImmediateContext);

    [DllImport("d3dcompiler_47.dll", ExactSpelling = true, CharSet = CharSet.Ansi)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int D3DCompile(
        IntPtr pSrcData,
        nuint SrcDataSize,
        [MarshalAs(UnmanagedType.LPStr)] string? pSourceName,
        IntPtr pDefines,
        IntPtr pInclude,
        [MarshalAs(UnmanagedType.LPStr)] string pEntrypoint,
        [MarshalAs(UnmanagedType.LPStr)] string pTarget,
        uint Flags1,
        uint Flags2,
        out IntPtr ppCode,
        out IntPtr ppErrorMsgs);
}
