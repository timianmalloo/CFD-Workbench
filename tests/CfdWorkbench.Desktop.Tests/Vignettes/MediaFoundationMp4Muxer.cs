using System.Runtime.InteropServices;
using System.Text;

namespace CfdWorkbench.Desktop.Tests.Vignettes;

/// <summary>ISO BMFF box verification summary returned by <see cref="MediaFoundationMp4Muxer.VerifyMp4Structure"/>.</summary>
public sealed record Mp4BoxSummary(
    long FileBytes,
    bool HasFtyp,
    bool HasMoov,
    bool HasMdat,
    IReadOnlyList<string> TopLevelBoxes);

/// <summary>
/// Zero-NuGet, native Windows Media Foundation (<c>mfplat.dll</c> + <c>mfreadwrite.dll</c>)
/// <c>IMFSinkWriter</c> H.264 (1920x1080 @ 30fps, 8 Mbps, progressive, top-down RGB32 input)
/// + AAC (44.1 kHz stereo, 128 kbps, PCM input) MP4 muxer.
/// </summary>
public sealed class MediaFoundationMp4Muxer : IDisposable
{
    private const uint MfVersion = 0x00020070;
    private const uint MfStartupFull = 0;
    private const uint MfVideoInterlaceProgressive = 2;
    private const uint MfSourceReaderFirstVideoStream = 0xFFFFFFFC;

    private static readonly Guid MF_MT_MAJOR_TYPE = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    private static readonly Guid MF_MT_SUBTYPE = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    private static readonly Guid MF_MT_AVG_BITRATE = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
    private static readonly Guid MF_MT_INTERLACE_MODE = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
    private static readonly Guid MF_MT_FRAME_SIZE = new("1652c33d-d6b2-4012-b834-72030849a37d");
    private static readonly Guid MF_MT_FRAME_RATE = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
    private static readonly Guid MF_MT_PIXEL_ASPECT_RATIO = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
    private static readonly Guid MF_MT_DEFAULT_STRIDE = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
    private static readonly Guid MF_MT_ALL_SAMPLES_INDEPENDENT = new("c9173739-5e56-461c-b713-46fb995cb95f");

    private static readonly Guid MF_MT_AUDIO_NUM_CHANNELS = new("37e48bf5-645e-4c5b-89de-ada9e29b696a");
    private static readonly Guid MF_MT_AUDIO_SAMPLES_PER_SECOND = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
    private static readonly Guid MF_MT_AUDIO_BITS_PER_SAMPLE = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
    private static readonly Guid MF_MT_AUDIO_AVG_BYTES_PER_SECOND = new("1aab75c8-cfef-451c-ab95-ac034b8e1731");
    private static readonly Guid MF_MT_AUDIO_BLOCK_ALIGNMENT = new("322de230-9eeb-43bd-ab7a-ff412251541d");
    private static readonly Guid MF_MT_AAC_PAYLOAD_TYPE = new("bfbabe79-7434-4d1c-94f0-72a3b9e17188");
    private static readonly Guid MF_MT_AAC_AUDIO_PROFILE_LEVEL_INDICATION = new("7632f0e6-9538-4d61-acda-ea29c8c14456");

    private static readonly Guid MF_SINK_WRITER_DISABLE_THROTTLING = new("08b845d8-2b74-4afe-9d53-be16d2d5ae4f");
    private static readonly Guid MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING = new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d");

    private static readonly Guid MFMediaType_Video = new("73646976-0000-0010-8000-00aa00389b71");
    private static readonly Guid MFMediaType_Audio = new("73647561-0000-0010-8000-00aa00389b71");
    private static readonly Guid MFVideoFormat_H264 = new("34363248-0000-0010-8000-00aa00389b71");
    private static readonly Guid MFVideoFormat_RGB32 = new("00000016-0000-0010-8000-00aa00389b71");
    private static readonly Guid MFAudioFormat_PCM = new("00000001-0000-0010-8000-00aa00389b71");
    private static readonly Guid MFAudioFormat_AAC = new("00001610-0000-0010-8000-00aa00389b71");

    private readonly int width;
    private readonly int height;
    private readonly int fps;
    private readonly int sampleRate;
    private readonly int audioChannels;
    private readonly int audioBitsPerSample;
    private readonly int audioBlockAlign;
    private readonly long frameDurationHns;
    private readonly uint videoStreamIndex;
    private readonly uint audioStreamIndex;

    private IMFSinkWriter? sinkWriter;
    private bool mfStarted;
    private bool finalized;
    private bool disposed;
    private long audioSampleFramesWritten;

    public MediaFoundationMp4Muxer(
        string outputMp4Path,
        int width = OffscreenStudioStage.PixelWidth,
        int height = OffscreenStudioStage.PixelHeight,
        int fps = 30,
        uint videoBitrateBps = 8_000_000,
        int sampleRate = WindowsSpeechSynthesizer.TargetSampleRate,
        int audioChannels = WindowsSpeechSynthesizer.TargetChannels,
        int audioBitsPerSample = WindowsSpeechSynthesizer.TargetBitsPerSample,
        uint audioBitrateBytesPerSec = 16_000)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("MediaFoundationMp4Muxer requires Windows Media Foundation.");
        ArgumentException.ThrowIfNullOrWhiteSpace(outputMp4Path);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fps);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(audioChannels);
        if (audioBitsPerSample is not (8 or 16))
            throw new ArgumentOutOfRangeException(nameof(audioBitsPerSample), "Audio bits per sample must be 8 or 16.");
        if ((long)width * height * 4 > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(width), "Video frame dimensions exceed 32-bit buffer capacity.");

        this.width = width;
        this.height = height;
        this.fps = fps;
        this.sampleRate = sampleRate;
        this.audioChannels = audioChannels;
        this.audioBitsPerSample = audioBitsPerSample;
        audioBlockAlign = audioChannels * (audioBitsPerSample / 8);
        frameDurationHns = 10_000_000L / fps;

        var dir = Path.GetDirectoryName(outputMp4Path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        if (File.Exists(outputMp4Path))
            File.Delete(outputMp4Path);

        CheckHr(MFStartup(MfVersion, MfStartupFull), "MFStartup");
        mfStarted = true;

        IMFAttributes? writerAttrs = null;
        IMFMediaType? videoOut = null;
        IMFMediaType? videoIn = null;
        IMFMediaType? audioOut = null;
        IMFMediaType? audioIn = null;

        try
        {
            CheckHr(MFCreateAttributes(out writerAttrs, 2), "MFCreateAttributes");
            CheckHr(writerAttrs.SetUINT32(MF_SINK_WRITER_DISABLE_THROTTLING, 1), "SetUINT32(DISABLE_THROTTLING)");

            CheckHr(MFCreateSinkWriterFromURL(outputMp4Path, IntPtr.Zero, writerAttrs, out sinkWriter), "MFCreateSinkWriterFromURL");

            // 1. Video output stream (H.264)
            CheckHr(MFCreateMediaType(out videoOut), "MFCreateMediaType(videoOut)");
            CheckHr(videoOut.SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video), "videoOut.MajorType");
            CheckHr(videoOut.SetGUID(MF_MT_SUBTYPE, MFVideoFormat_H264), "videoOut.Subtype(H264)");
            CheckHr(videoOut.SetUINT32(MF_MT_AVG_BITRATE, videoBitrateBps), "videoOut.Bitrate");
            CheckHr(videoOut.SetUINT32(MF_MT_INTERLACE_MODE, MfVideoInterlaceProgressive), "videoOut.Interlace");
            CheckHr(videoOut.SetUINT64(MF_MT_FRAME_SIZE, PackRatio((uint)width, (uint)height)), "videoOut.FrameSize");
            CheckHr(videoOut.SetUINT64(MF_MT_FRAME_RATE, PackRatio((uint)fps, 1)), "videoOut.FrameRate");
            CheckHr(videoOut.SetUINT64(MF_MT_PIXEL_ASPECT_RATIO, PackRatio(1, 1)), "videoOut.PAR");
            CheckHr(sinkWriter.AddStream(videoOut, out videoStreamIndex), "AddStream(video)");

            // 2. Audio output stream (AAC-LC)
            CheckHr(MFCreateMediaType(out audioOut), "MFCreateMediaType(audioOut)");
            CheckHr(audioOut.SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Audio), "audioOut.MajorType");
            CheckHr(audioOut.SetGUID(MF_MT_SUBTYPE, MFAudioFormat_AAC), "audioOut.Subtype(AAC)");
            CheckHr(audioOut.SetUINT32(MF_MT_AUDIO_BITS_PER_SAMPLE, (uint)audioBitsPerSample), "audioOut.BitsPerSample");
            CheckHr(audioOut.SetUINT32(MF_MT_AUDIO_SAMPLES_PER_SECOND, (uint)sampleRate), "audioOut.SampleRate");
            CheckHr(audioOut.SetUINT32(MF_MT_AUDIO_NUM_CHANNELS, (uint)audioChannels), "audioOut.Channels");
            CheckHr(audioOut.SetUINT32(MF_MT_AUDIO_AVG_BYTES_PER_SECOND, audioBitrateBytesPerSec), "audioOut.AvgBytesPerSec");
            CheckHr(audioOut.SetUINT32(MF_MT_AAC_PAYLOAD_TYPE, 0), "audioOut.AacPayloadType");
            CheckHr(audioOut.SetUINT32(MF_MT_AAC_AUDIO_PROFILE_LEVEL_INDICATION, 0x29), "audioOut.AacProfile");
            CheckHr(sinkWriter.AddStream(audioOut, out audioStreamIndex), "AddStream(audio)");

            // 3. Video input stream (top-down RGB32 / BGRA32 with explicit positive stride)
            CheckHr(MFCreateMediaType(out videoIn), "MFCreateMediaType(videoIn)");
            CheckHr(videoIn.SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video), "videoIn.MajorType");
            CheckHr(videoIn.SetGUID(MF_MT_SUBTYPE, MFVideoFormat_RGB32), "videoIn.Subtype(RGB32)");
            CheckHr(videoIn.SetUINT32(MF_MT_INTERLACE_MODE, MfVideoInterlaceProgressive), "videoIn.Interlace");
            CheckHr(videoIn.SetUINT64(MF_MT_FRAME_SIZE, PackRatio((uint)width, (uint)height)), "videoIn.FrameSize");
            CheckHr(videoIn.SetUINT64(MF_MT_FRAME_RATE, PackRatio((uint)fps, 1)), "videoIn.FrameRate");
            CheckHr(videoIn.SetUINT64(MF_MT_PIXEL_ASPECT_RATIO, PackRatio(1, 1)), "videoIn.PAR");
            CheckHr(videoIn.SetUINT32(MF_MT_DEFAULT_STRIDE, unchecked((uint)(width * 4))), "videoIn.DefaultStride");
            CheckHr(videoIn.SetUINT32(MF_MT_ALL_SAMPLES_INDEPENDENT, 1), "videoIn.AllIndependent");
            CheckHr(sinkWriter.SetInputMediaType(videoStreamIndex, videoIn, null), "SetInputMediaType(video)");

            // 4. Audio input stream (16-bit PCM)
            CheckHr(MFCreateMediaType(out audioIn), "MFCreateMediaType(audioIn)");
            CheckHr(audioIn.SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Audio), "audioIn.MajorType");
            CheckHr(audioIn.SetGUID(MF_MT_SUBTYPE, MFAudioFormat_PCM), "audioIn.Subtype(PCM)");
            CheckHr(audioIn.SetUINT32(MF_MT_AUDIO_BITS_PER_SAMPLE, (uint)audioBitsPerSample), "audioIn.BitsPerSample");
            CheckHr(audioIn.SetUINT32(MF_MT_AUDIO_SAMPLES_PER_SECOND, (uint)sampleRate), "audioIn.SampleRate");
            CheckHr(audioIn.SetUINT32(MF_MT_AUDIO_NUM_CHANNELS, (uint)audioChannels), "audioIn.Channels");
            CheckHr(audioIn.SetUINT32(MF_MT_AUDIO_BLOCK_ALIGNMENT, (uint)audioBlockAlign), "audioIn.BlockAlign");
            CheckHr(audioIn.SetUINT32(MF_MT_AUDIO_AVG_BYTES_PER_SECOND, (uint)(sampleRate * audioBlockAlign)), "audioIn.AvgBytesPerSec");
            CheckHr(sinkWriter.SetInputMediaType(audioStreamIndex, audioIn, null), "SetInputMediaType(audio)");

            CheckHr(sinkWriter.BeginWriting(), "BeginWriting");
        }
        catch
        {
            ReleaseCom(sinkWriter);
            sinkWriter = null;
            if (mfStarted)
            {
                MFShutdown();
                mfStarted = false;
            }
            throw;
        }
        finally
        {
            ReleaseCom(writerAttrs);
            ReleaseCom(videoOut);
            ReleaseCom(videoIn);
            ReleaseCom(audioOut);
            ReleaseCom(audioIn);
        }
    }

    /// <summary>Writes one top-down BGRA32 video frame at exact frame index <paramref name="frameIndex"/>.</summary>
    public unsafe void WriteVideoFrame(byte[] bgraTopDown, int frameIndex)
    {
        ArgumentNullException.ThrowIfNull(bgraTopDown);
        ArgumentOutOfRangeException.ThrowIfNegative(frameIndex);
        if (sinkWriter is null || finalized)
            throw new ObjectDisposedException(nameof(MediaFoundationMp4Muxer));

        int frameBytes = width * height * 4;
        if (bgraTopDown.Length < frameBytes)
            throw new ArgumentException($"Video frame buffer must be at least {frameBytes} bytes.", nameof(bgraTopDown));

        IMFMediaBuffer? buffer = null;
        IMFSample? sample = null;
        try
        {
            CheckHr(MFCreateMemoryBuffer((uint)frameBytes, out buffer), "MFCreateMemoryBuffer(video)");
            CheckHr(buffer.Lock(out IntPtr destPtr, out uint maxLen, out _), "buffer.Lock(video)");
            try
            {
                if (destPtr == IntPtr.Zero || maxLen < (uint)frameBytes)
                    throw new InvalidOperationException("Media Foundation video buffer lock returned invalid pointer or capacity.");
                fixed (byte* srcPtr = bgraTopDown)
                {
                    Buffer.MemoryCopy(srcPtr, (void*)destPtr, frameBytes, frameBytes);
                }
            }
            finally
            {
                CheckHr(buffer.Unlock(), "buffer.Unlock(video)");
            }
            CheckHr(buffer.SetCurrentLength((uint)frameBytes), "buffer.SetCurrentLength(video)");

            CheckHr(MFCreateSample(out sample), "MFCreateSample(video)");
            CheckHr(sample.AddBuffer(buffer), "sample.AddBuffer(video)");
            long startHns = (frameIndex * 10_000_000L) / fps;
            CheckHr(sample.SetSampleTime(startHns), "sample.SetSampleTime(video)");
            CheckHr(sample.SetSampleDuration(frameDurationHns), "sample.SetSampleDuration(video)");
            CheckHr(sinkWriter.WriteSample(videoStreamIndex, sample), "WriteSample(video)");
        }
        finally
        {
            ReleaseCom(sample);
            ReleaseCom(buffer);
        }
    }

    /// <summary>Writes a slice of 16-bit PCM audio bytes into the AAC audio stream.</summary>
    public unsafe void WriteAudioPcmSlice(byte[] pcmBytes, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(pcmBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (offset > pcmBytes.Length || count > pcmBytes.Length - offset)
            throw new ArgumentOutOfRangeException(nameof(count), "PCM slice (offset + count) exceeds pcmBytes bounds.");
        if (sinkWriter is null || finalized)
            throw new ObjectDisposedException(nameof(MediaFoundationMp4Muxer));
        int alignedCount = (count / audioBlockAlign) * audioBlockAlign;
        if (alignedCount <= 0) return;

        IMFMediaBuffer? buffer = null;
        IMFSample? sample = null;
        try
        {
            CheckHr(MFCreateMemoryBuffer((uint)alignedCount, out buffer), "MFCreateMemoryBuffer(audio)");
            CheckHr(buffer.Lock(out IntPtr destPtr, out uint maxLen, out _), "buffer.Lock(audio)");
            try
            {
                if (destPtr == IntPtr.Zero || maxLen < (uint)alignedCount)
                    throw new InvalidOperationException("Media Foundation audio buffer lock returned invalid pointer or capacity.");
                fixed (byte* srcPtr = &pcmBytes[offset])
                {
                    Buffer.MemoryCopy(srcPtr, (void*)destPtr, alignedCount, alignedCount);
                }
            }
            finally
            {
                CheckHr(buffer.Unlock(), "buffer.Unlock(audio)");
            }
            CheckHr(buffer.SetCurrentLength((uint)alignedCount), "buffer.SetCurrentLength(audio)");

            int sampleFrames = alignedCount / audioBlockAlign;
            long startHns = (audioSampleFramesWritten * 10_000_000L) / sampleRate;
            long durationHns = (sampleFrames * 10_000_000L) / sampleRate;
            audioSampleFramesWritten += sampleFrames;

            CheckHr(MFCreateSample(out sample), "MFCreateSample(audio)");
            CheckHr(sample.AddBuffer(buffer), "sample.AddBuffer(audio)");
            CheckHr(sample.SetSampleTime(startHns), "sample.SetSampleTime(audio)");
            CheckHr(sample.SetSampleDuration(Math.Max(1, durationHns)), "sample.SetSampleDuration(audio)");
            CheckHr(sinkWriter.WriteSample(audioStreamIndex, sample), "WriteSample(audio)");
        }
        finally
        {
            ReleaseCom(sample);
            ReleaseCom(buffer);
        }
    }

    /// <summary>Finalizes the MP4 container (writing the <c>moov</c> atom and flushing streams).</summary>
    public void Finish()
    {
        if (finalized || sinkWriter is null) return;
        finalized = true;
        CheckHr(sinkWriter.Finalize_(), "IMFSinkWriter.Finalize");
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try
        {
            if (!finalized && sinkWriter is not null)
                sinkWriter.Finalize_();
        }
        catch
        {
            // Best-effort finalize on abnormal disposal.
        }
        ReleaseCom(sinkWriter);
        sinkWriter = null;
        if (mfStarted)
        {
            MFShutdown();
            mfStarted = false;
        }
    }

    /// <summary>Parses top-level ISO BMFF boxes in an MP4 file to verify <c>ftyp</c>, <c>moov</c>, and <c>mdat</c>.</summary>
    public static Mp4BoxSummary VerifyMp4Structure(string mp4Path)
    {
        using var fs = new FileStream(mp4Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        long len = fs.Length;
        var boxes = new List<string>();
        byte[] header = new byte[16];

        long pos = 0;
        while (pos + 8 <= len)
        {
            fs.Position = pos;
            int read = fs.Read(header, 0, 8);
            if (read < 8) break;
            uint size32 = ((uint)header[0] << 24) | ((uint)header[1] << 16) | ((uint)header[2] << 8) | header[3];
            string boxType = Encoding.ASCII.GetString(header, 4, 4);
            long boxSize = size32;
            if (size32 == 1)
            {
                if (pos + 16 > len || fs.Read(header, 8, 8) < 8) break;
                ulong size64 = ((ulong)header[8] << 56) | ((ulong)header[9] << 48) | ((ulong)header[10] << 40) |
                               ((ulong)header[11] << 32) | ((ulong)header[12] << 24) | ((ulong)header[13] << 16) |
                               ((ulong)header[14] << 8) | header[15];
                boxSize = (long)size64;
            }
            else if (size32 == 0)
            {
                boxSize = len - pos;
            }
            if (boxSize < 8 || pos + boxSize > len) break;
            boxes.Add(boxType);
            pos += boxSize;
        }

        return new Mp4BoxSummary(
            FileBytes: len,
            HasFtyp: boxes.Contains("ftyp", StringComparer.Ordinal),
            HasMoov: boxes.Contains("moov", StringComparer.Ordinal),
            HasMdat: boxes.Contains("mdat", StringComparer.Ordinal),
            TopLevelBoxes: boxes);
    }

    /// <summary>
    /// Decodes the first H.264 video frame from <paramref name="mp4Path"/> into a top-down RGB32/BGRA32
    /// buffer using Media Foundation <c>IMFSourceReader</c>, allowing tests to verify right-side-up orientation.
    /// </summary>
    public static unsafe bool TryDecodeFirstVideoFrameTopDown(
        string mp4Path,
        out int decodedWidth,
        out int decodedHeight,
        out byte[] bgraTopDown)
    {
        decodedWidth = 0;
        decodedHeight = 0;
        bgraTopDown = [];
        if (!OperatingSystem.IsWindows()) return false;

        CheckHr(MFStartup(MfVersion, MfStartupFull), "MFStartup(reader)");
        IMFAttributes? attrs = null;
        IMFSourceReader? reader = null;
        IMFMediaType? rgbType = null;
        IMFMediaType? actualType = null;
        IMFSample? sample = null;
        IMFMediaBuffer? buffer = null;

        try
        {
            CheckHr(MFCreateAttributes(out attrs, 1), "MFCreateAttributes(reader)");
            CheckHr(attrs.SetUINT32(MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING, 1), "ENABLE_VIDEO_PROCESSING");
            CheckHr(MFCreateSourceReaderFromURL(mp4Path, attrs, out reader), "MFCreateSourceReaderFromURL");

            CheckHr(MFCreateMediaType(out rgbType), "MFCreateMediaType(readerRgb)");
            CheckHr(rgbType.SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video), "readerRgb.MajorType");
            CheckHr(rgbType.SetGUID(MF_MT_SUBTYPE, MFVideoFormat_RGB32), "readerRgb.Subtype");
            CheckHr(reader.SetCurrentMediaType(MfSourceReaderFirstVideoStream, IntPtr.Zero, rgbType), "SetCurrentMediaType(readerRgb)");

            CheckHr(reader.GetCurrentMediaType(MfSourceReaderFirstVideoStream, out actualType), "GetCurrentMediaType");
            CheckHr(actualType.GetUINT64(MF_MT_FRAME_SIZE, out ulong packedSize), "GetFrameSize");
            decodedWidth = (int)(packedSize >> 32);
            decodedHeight = (int)(packedSize & 0xFFFFFFFF);
            if (decodedWidth <= 0 || decodedHeight <= 0 || decodedWidth > 16384 || decodedHeight > 16384)
                return false;
            int stride = decodedWidth * 4;
            if (actualType.GetUINT32(MF_MT_DEFAULT_STRIDE, out uint rawStride) == 0)
                stride = unchecked((int)rawStride);
            if (stride == 0 || stride == int.MinValue)
                return false;

            for (int attempt = 0; attempt < 8; attempt++)
            {
                CheckHr(reader.ReadSample(MfSourceReaderFirstVideoStream, 0, out _, out uint flags, out _, out sample), "ReadSample");
                if (sample is not null) break;
                if ((flags & 0x2) != 0) return false; // EOS
            }
            if (sample is null) return false;

            CheckHr(sample.ConvertToContiguousBuffer(out buffer), "ConvertToContiguousBuffer");
            CheckHr(buffer.Lock(out IntPtr srcPtr, out _, out uint curLen), "readerBuffer.Lock");
            try
            {
                if (srcPtr == IntPtr.Zero) return false;
                int rowBytes = decodedWidth * 4;
                int absStride = Math.Abs(stride);
                if (absStride < rowBytes) return false;
                long requiredSrcBytes = (long)(decodedHeight - 1) * absStride + rowBytes;
                if (curLen < requiredSrcBytes) return false;
                int expectedBytes = rowBytes * decodedHeight;
                bgraTopDown = new byte[expectedBytes];
                bool isBottomUp = stride < 0;
                fixed (byte* dstBase = bgraTopDown)
                {
                    byte* srcBase = (byte*)srcPtr;
                    for (int y = 0; y < decodedHeight; y++)
                    {
                        int srcRow = isBottomUp ? (decodedHeight - 1 - y) : y;
                        Buffer.MemoryCopy(srcBase + (long)srcRow * absStride, dstBase + (long)y * rowBytes, rowBytes, rowBytes);
                    }
                }
                return true;
            }
            finally
            {
                CheckHr(buffer.Unlock(), "readerBuffer.Unlock");
            }
        }
        finally
        {
            ReleaseCom(buffer);
            ReleaseCom(sample);
            ReleaseCom(actualType);
            ReleaseCom(rgbType);
            ReleaseCom(reader);
            ReleaseCom(attrs);
            MFShutdown();
        }
    }

    private static ulong PackRatio(uint high, uint low) => ((ulong)high << 32) | low;

    private static void CheckHr(int hr, string operation)
    {
        if (hr < 0)
            throw new COMException($"Media Foundation call '{operation}' failed with HRESULT 0x{hr:X8}.", hr);
    }

    private static void ReleaseCom(object? comObj)
    {
        if (comObj is not null && OperatingSystem.IsWindows() && Marshal.IsComObject(comObj))
            Marshal.FinalReleaseComObject(comObj);
    }

    // ---------------------------------------------------------------- P/Invoke declarations

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFStartup(uint version, uint dwFlags);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFShutdown();

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateAttributes(out IMFAttributes ppMFAttributes, uint cInitialSize);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateMediaType(out IMFMediaType ppMFType);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateMemoryBuffer(uint cbMaxLength, out IMFMediaBuffer ppBuffer);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateSample(out IMFSample ppIMFSample);

    [DllImport("mfreadwrite.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int MFCreateSinkWriterFromURL(
        [MarshalAs(UnmanagedType.LPWStr)] string pwszOutputURL,
        IntPtr pByteStream,
        IMFAttributes? pAttributes,
        out IMFSinkWriter ppSinkWriter);

    [DllImport("mfreadwrite.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int MFCreateSourceReaderFromURL(
        [MarshalAs(UnmanagedType.LPWStr)] string pwszURL,
        IMFAttributes? pAttributes,
        out IMFSourceReader ppSourceReader);

    // ---------------------------------------------------------------- COM vtable interfaces

    [ComImport]
    [Guid("2CD2D921-C447-44A7-A13C-4ADABFC247E3")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFAttributes
    {
        [PreserveSig] int GetItem(in Guid guidKey, IntPtr pValue);
        [PreserveSig] int GetItemType(in Guid guidKey, out int pType);
        [PreserveSig] int CompareItem(in Guid guidKey, IntPtr value, [MarshalAs(UnmanagedType.Bool)] out bool pbResult);
        [PreserveSig] int Compare(IMFAttributes pTheirs, int matchType, [MarshalAs(UnmanagedType.Bool)] out bool pbResult);
        [PreserveSig] int GetUINT32(in Guid guidKey, out uint punValue);
        [PreserveSig] int GetUINT64(in Guid guidKey, out ulong punValue);
        [PreserveSig] int GetDouble(in Guid guidKey, out double pfValue);
        [PreserveSig] int GetGUID(in Guid guidKey, out Guid pguidValue);
        [PreserveSig] int GetStringLength(in Guid guidKey, out uint pcchLength);
        [PreserveSig] int GetString(in Guid guidKey, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pwszValue, uint cchBufSize, out uint pcchLength);
        [PreserveSig] int GetAllocatedString(in Guid guidKey, out IntPtr ppwszValue, out uint pcchLength);
        [PreserveSig] int GetBlobSize(in Guid guidKey, out uint pcbBlobSize);
        [PreserveSig] int GetBlob(in Guid guidKey, [Out] byte[] pBuf, uint cbBufSize, out uint pcbBlobSize);
        [PreserveSig] int GetAllocatedBlob(in Guid guidKey, out IntPtr ppBuf, out uint pcbSize);
        [PreserveSig] int GetUnknown(in Guid guidKey, in Guid riid, out IntPtr ppv);
        [PreserveSig] int SetItem(in Guid guidKey, IntPtr value);
        [PreserveSig] int DeleteItem(in Guid guidKey);
        [PreserveSig] int DeleteAllItems();
        [PreserveSig] int SetUINT32(in Guid guidKey, uint unValue);
        [PreserveSig] int SetUINT64(in Guid guidKey, ulong unValue);
        [PreserveSig] int SetDouble(in Guid guidKey, double fValue);
        [PreserveSig] int SetGUID(in Guid guidKey, in Guid guidValue);
        [PreserveSig] int SetString(in Guid guidKey, [MarshalAs(UnmanagedType.LPWStr)] string wszValue);
        [PreserveSig] int SetBlob(in Guid guidKey, IntPtr pBuf, uint cbBufSize);
        [PreserveSig] int SetUnknown(in Guid guidKey, [MarshalAs(UnmanagedType.IUnknown)] object pUnknown);
        [PreserveSig] int LockStore();
        [PreserveSig] int UnlockStore();
        [PreserveSig] int GetCount(out uint pcItems);
        [PreserveSig] int GetItemByIndex(uint unIndex, out Guid pguidKey, IntPtr pValue);
        [PreserveSig] int CopyAllItems(IMFAttributes pDest);
    }

    [ComImport]
    [Guid("44AE0FA8-EA31-4109-8D2E-4CAE4997C555")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFMediaType
    {
        // IMFAttributes vtable slots (must match exact order)
        [PreserveSig] int GetItem(in Guid guidKey, IntPtr pValue);
        [PreserveSig] int GetItemType(in Guid guidKey, out int pType);
        [PreserveSig] int CompareItem(in Guid guidKey, IntPtr value, [MarshalAs(UnmanagedType.Bool)] out bool pbResult);
        [PreserveSig] int Compare(IMFAttributes pTheirs, int matchType, [MarshalAs(UnmanagedType.Bool)] out bool pbResult);
        [PreserveSig] int GetUINT32(in Guid guidKey, out uint punValue);
        [PreserveSig] int GetUINT64(in Guid guidKey, out ulong punValue);
        [PreserveSig] int GetDouble(in Guid guidKey, out double pfValue);
        [PreserveSig] int GetGUID(in Guid guidKey, out Guid pguidValue);
        [PreserveSig] int GetStringLength(in Guid guidKey, out uint pcchLength);
        [PreserveSig] int GetString(in Guid guidKey, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pwszValue, uint cchBufSize, out uint pcchLength);
        [PreserveSig] int GetAllocatedString(in Guid guidKey, out IntPtr ppwszValue, out uint pcchLength);
        [PreserveSig] int GetBlobSize(in Guid guidKey, out uint pcbBlobSize);
        [PreserveSig] int GetBlob(in Guid guidKey, [Out] byte[] pBuf, uint cbBufSize, out uint pcbBlobSize);
        [PreserveSig] int GetAllocatedBlob(in Guid guidKey, out IntPtr ppBuf, out uint pcbSize);
        [PreserveSig] int GetUnknown(in Guid guidKey, in Guid riid, out IntPtr ppv);
        [PreserveSig] int SetItem(in Guid guidKey, IntPtr value);
        [PreserveSig] int DeleteItem(in Guid guidKey);
        [PreserveSig] int DeleteAllItems();
        [PreserveSig] int SetUINT32(in Guid guidKey, uint unValue);
        [PreserveSig] int SetUINT64(in Guid guidKey, ulong unValue);
        [PreserveSig] int SetDouble(in Guid guidKey, double fValue);
        [PreserveSig] int SetGUID(in Guid guidKey, in Guid guidValue);
        [PreserveSig] int SetString(in Guid guidKey, [MarshalAs(UnmanagedType.LPWStr)] string wszValue);
        [PreserveSig] int SetBlob(in Guid guidKey, IntPtr pBuf, uint cbBufSize);
        [PreserveSig] int SetUnknown(in Guid guidKey, [MarshalAs(UnmanagedType.IUnknown)] object pUnknown);
        [PreserveSig] int LockStore();
        [PreserveSig] int UnlockStore();
        [PreserveSig] int GetCount(out uint pcItems);
        [PreserveSig] int GetItemByIndex(uint unIndex, out Guid pguidKey, IntPtr pValue);
        [PreserveSig] int CopyAllItems(IMFAttributes pDest);

        // IMFMediaType vtable slots
        [PreserveSig] int GetMajorType(out Guid pguidMajorType);
        [PreserveSig] int IsCompressedFormat([MarshalAs(UnmanagedType.Bool)] out bool pfCompressed);
        [PreserveSig] int IsEqual(IMFMediaType pIMediaType, out uint pdwFlags);
        [PreserveSig] int GetRepresentation(Guid guidRepresentation, out IntPtr ppvRepresentation);
        [PreserveSig] int FreeRepresentation(Guid guidRepresentation, IntPtr pvRepresentation);
    }

    [ComImport]
    [Guid("045FA593-8799-42B8-BC8D-8968C6453507")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFMediaBuffer
    {
        [PreserveSig] int Lock(out IntPtr ppbBuffer, out uint pcbMaxLength, out uint pcbCurrentLength);
        [PreserveSig] int Unlock();
        [PreserveSig] int GetCurrentLength(out uint pcbCurrentLength);
        [PreserveSig] int SetCurrentLength(uint cbCurrentLength);
        [PreserveSig] int GetMaxLength(out uint pcbMaxLength);
    }

    [ComImport]
    [Guid("C40A00F2-B93A-4D80-AE8C-5A1C634F58E4")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFSample
    {
        // IMFAttributes vtable slots
        [PreserveSig] int GetItem(in Guid guidKey, IntPtr pValue);
        [PreserveSig] int GetItemType(in Guid guidKey, out int pType);
        [PreserveSig] int CompareItem(in Guid guidKey, IntPtr value, [MarshalAs(UnmanagedType.Bool)] out bool pbResult);
        [PreserveSig] int Compare(IMFAttributes pTheirs, int matchType, [MarshalAs(UnmanagedType.Bool)] out bool pbResult);
        [PreserveSig] int GetUINT32(in Guid guidKey, out uint punValue);
        [PreserveSig] int GetUINT64(in Guid guidKey, out ulong punValue);
        [PreserveSig] int GetDouble(in Guid guidKey, out double pfValue);
        [PreserveSig] int GetGUID(in Guid guidKey, out Guid pguidValue);
        [PreserveSig] int GetStringLength(in Guid guidKey, out uint pcchLength);
        [PreserveSig] int GetString(in Guid guidKey, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pwszValue, uint cchBufSize, out uint pcchLength);
        [PreserveSig] int GetAllocatedString(in Guid guidKey, out IntPtr ppwszValue, out uint pcchLength);
        [PreserveSig] int GetBlobSize(in Guid guidKey, out uint pcbBlobSize);
        [PreserveSig] int GetBlob(in Guid guidKey, [Out] byte[] pBuf, uint cbBufSize, out uint pcbBlobSize);
        [PreserveSig] int GetAllocatedBlob(in Guid guidKey, out IntPtr ppBuf, out uint pcbSize);
        [PreserveSig] int GetUnknown(in Guid guidKey, in Guid riid, out IntPtr ppv);
        [PreserveSig] int SetItem(in Guid guidKey, IntPtr value);
        [PreserveSig] int DeleteItem(in Guid guidKey);
        [PreserveSig] int DeleteAllItems();
        [PreserveSig] int SetUINT32(in Guid guidKey, uint unValue);
        [PreserveSig] int SetUINT64(in Guid guidKey, ulong unValue);
        [PreserveSig] int SetDouble(in Guid guidKey, double fValue);
        [PreserveSig] int SetGUID(in Guid guidKey, in Guid guidValue);
        [PreserveSig] int SetString(in Guid guidKey, [MarshalAs(UnmanagedType.LPWStr)] string wszValue);
        [PreserveSig] int SetBlob(in Guid guidKey, IntPtr pBuf, uint cbBufSize);
        [PreserveSig] int SetUnknown(in Guid guidKey, [MarshalAs(UnmanagedType.IUnknown)] object pUnknown);
        [PreserveSig] int LockStore();
        [PreserveSig] int UnlockStore();
        [PreserveSig] int GetCount(out uint pcItems);
        [PreserveSig] int GetItemByIndex(uint unIndex, out Guid pguidKey, IntPtr pValue);
        [PreserveSig] int CopyAllItems(IMFAttributes pDest);

        // IMFSample vtable slots
        [PreserveSig] int GetSampleFlags(out uint pdwSampleFlags);
        [PreserveSig] int SetSampleFlags(uint dwSampleFlags);
        [PreserveSig] int GetSampleTime(out long phnsSampleTime);
        [PreserveSig] int SetSampleTime(long hnsSampleTime);
        [PreserveSig] int GetSampleDuration(out long phnsSampleDuration);
        [PreserveSig] int SetSampleDuration(long hnsSampleDuration);
        [PreserveSig] int GetBufferCount(out uint pdwBufferCount);
        [PreserveSig] int GetBufferByIndex(uint dwIndex, out IMFMediaBuffer ppBuffer);
        [PreserveSig] int ConvertToContiguousBuffer(out IMFMediaBuffer ppBuffer);
        [PreserveSig] int AddBuffer(IMFMediaBuffer pBuffer);
        [PreserveSig] int RemoveBufferByIndex(uint dwIndex);
        [PreserveSig] int RemoveAllBuffers();
        [PreserveSig] int GetTotalLength(out uint pcbTotalLength);
        [PreserveSig] int CopyToBuffer(IMFMediaBuffer pBuffer);
    }

    [ComImport]
    [Guid("3137F1CD-FE5E-4805-A5D8-FB477448CB3D")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFSinkWriter
    {
        [PreserveSig] int AddStream(IMFMediaType pTargetMediaType, out uint pdwStreamIndex);
        [PreserveSig] int SetInputMediaType(uint dwStreamIndex, IMFMediaType pInputMediaType, IMFAttributes? pEncodingParameters);
        [PreserveSig] int BeginWriting();
        [PreserveSig] int WriteSample(uint dwStreamIndex, IMFSample pSample);
        [PreserveSig] int SendStreamTick(uint dwStreamIndex, long llTimestamp);
        [PreserveSig] int PlaceMarker(int dwMarkerType, uint dwStreamIndex, IntPtr pvContext);
        [PreserveSig] int NotifyEndOfSegment(uint dwStreamIndex);
        [PreserveSig] int Flush(uint dwStreamIndex);
        [PreserveSig] int Finalize_();
        [PreserveSig] int GetServiceForStream(uint dwStreamIndex, in Guid guidService, in Guid riid, out IntPtr ppvObject);
        [PreserveSig] int GetStatistics(uint dwStreamIndex, IntPtr pStats);
    }

    [ComImport]
    [Guid("70AE66F2-C809-4E4F-8915-BDCB406B7993")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFSourceReader
    {
        [PreserveSig] int GetStreamSelection(uint dwStreamIndex, [MarshalAs(UnmanagedType.Bool)] out bool pfSelected);
        [PreserveSig] int SetStreamSelection(uint dwStreamIndex, [MarshalAs(UnmanagedType.Bool)] bool fSelected);
        [PreserveSig] int GetNativeMediaType(uint dwStreamIndex, uint dwMediaTypeIndex, out IMFMediaType ppMediaType);
        [PreserveSig] int GetCurrentMediaType(uint dwStreamIndex, out IMFMediaType ppMediaType);
        [PreserveSig] int SetCurrentMediaType(uint dwStreamIndex, IntPtr pdwReserved, IMFMediaType pMediaType);
        [PreserveSig] int SetCurrentPosition(in Guid guidTimeFormat, IntPtr varPosition);
        [PreserveSig] int ReadSample(
            uint dwStreamIndex,
            uint dwControlFlags,
            out uint pdwActualStreamIndex,
            out uint pdwStreamFlags,
            out long pllTimestamp,
            out IMFSample? ppSample);
        [PreserveSig] int Flush(uint dwStreamIndex);
        [PreserveSig] int GetServiceForStream(uint dwStreamIndex, in Guid guidService, in Guid riid, out IntPtr ppvObject);
        [PreserveSig] int GetPresentationAttribute(uint dwStreamIndex, in Guid guidAttribute, IntPtr pvarAttribute);
    }
}
