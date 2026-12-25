using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace CfdWorkbench.Desktop.Tests.Vignettes;

/// <summary>One narration beat submitted to <see cref="WindowsSpeechSynthesizer"/>.</summary>
public sealed record NarrationCueInput(string Text, double TrailingPauseSeconds = 0.35);

/// <summary>Measured timing and frame window for one synthesized narration beat.</summary>
public sealed record SynthesizedCueTiming(
    int Index,
    string Text,
    double StartSeconds,
    double SpeechEndSeconds,
    double EndSeconds,
    int StartFrame,
    int EndFrame,
    double AudioRms);

/// <summary>Complete synthesized 44.1 kHz 16-bit stereo PCM narration track plus frame-exact cue timings.</summary>
public sealed record SynthesizedNarrationTrack(
    int SampleRate,
    int Channels,
    int BitsPerSample,
    int Fps,
    byte[] MasterPcmBytes,
    IReadOnlyList<SynthesizedCueTiming> Cues,
    double TotalDurationSeconds,
    int TotalFrames,
    double MasterRms,
    string VoiceName,
    bool UsedFallback);

/// <summary>
/// Zero-NuGet Windows COM <c>SAPI.SpVoice</c> + <c>SAPI.SpFileStream</c> narration synthesizer
/// producing 44.1 kHz 16-bit stereo PCM and frame-accurate <c>.srt</c> subtitle sidecars.
/// Falls back to clean deterministic tone/silence only when no OS speech voice is available.
/// </summary>
public static class WindowsSpeechSynthesizer
{
    public const int TargetSampleRate = 44100;
    public const int TargetChannels = 2;
    public const int TargetBitsPerSample = 16;
    public const int BytesPerSampleFrame = TargetChannels * (TargetBitsPerSample / 8);

    // SpeechAudioFormatType.SAFT44kHz16BitStereo = 35
    private const int Saft44kHz16BitStereo = 35;
    // SpeechStreamFileMode.SSFMCreateForWrite = 3
    private const int SsfmCreateForWrite = 3;

    public static SynthesizedNarrationTrack SynthesizeTrack(
        IReadOnlyList<NarrationCueInput> cues,
        int fps = 30,
        int speechRate = 1)
    {
        if (cues is null || cues.Count == 0)
            throw new ArgumentException("At least one narration cue is required.", nameof(cues));

        SynthesizedNarrationTrack? result = null;
        Exception? failure = null;

        var staThread = new Thread(() =>
        {
            try
            {
                result = SynthesizeOnStaThread(cues, fps, speechRate);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        })
        {
            IsBackground = true,
            Name = "VignetteSpeechSta"
        };
        if (OperatingSystem.IsWindows())
            staThread.SetApartmentState(ApartmentState.STA);
        staThread.Start();
        staThread.Join();

        if (failure is not null)
            throw new InvalidOperationException("Speech synthesis failed on STA thread.", failure);
        return result ?? throw new InvalidOperationException("Speech synthesis returned no result.");
    }

    public static void WriteSrt(string srtPath, IReadOnlyList<SynthesizedCueTiming> cues)
    {
        var dir = Path.GetDirectoryName(srtPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var sb = new StringBuilder();
        for (int i = 0; i < cues.Count; i++)
        {
            var cue = cues[i];
            sb.Append(i + 1).Append('\n');
            sb.Append(FormatSrtTime(cue.StartSeconds))
              .Append(" --> ")
              .Append(FormatSrtTime(Math.Max(cue.StartSeconds + 0.1, cue.SpeechEndSeconds)))
              .Append('\n');
            sb.Append(cue.Text.Trim()).Append("\n\n");
        }
        File.WriteAllText(srtPath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static string FormatSrtTime(double seconds)
    {
        int totalMs = Math.Max(0, (int)Math.Round(seconds * 1000.0));
        int hours = totalMs / 3_600_000;
        int minutes = (totalMs % 3_600_000) / 60_000;
        int secs = (totalMs % 60_000) / 1000;
        int ms = totalMs % 1000;
        return string.Create(CultureInfo.InvariantCulture, $"{hours:00}:{minutes:00}:{secs:00},{ms:000}");
    }

    private static SynthesizedNarrationTrack SynthesizeOnStaThread(
        IReadOnlyList<NarrationCueInput> cues,
        int fps,
        int speechRate)
    {
        using var masterStream = new MemoryStream(capacity: 2_000_000);
        var timings = new List<SynthesizedCueTiming>(cues.Count);
        string voiceName = "DeterministicFallback";
        bool usedFallback = false;

        object? voice = null;
        Type? fileStreamType = null;
        Type? formatType = null;

        try
        {
            if (OperatingSystem.IsWindows())
            {
                var voiceType = Type.GetTypeFromProgID("SAPI.SpVoice");
                fileStreamType = Type.GetTypeFromProgID("SAPI.SpFileStream");
                formatType = Type.GetTypeFromProgID("SAPI.SpAudioFormat");
                if (voiceType is not null && fileStreamType is not null && formatType is not null)
                {
                    voice = Activator.CreateInstance(voiceType);
                    if (voice is not null)
                    {
                        voiceName = SelectBestEnglishVoice(voice);
                        SetComProperty(voice, "Rate", Math.Clamp(speechRate, -4, 4));
                        SetComProperty(voice, "Volume", 100);
                    }
                }
            }

            if (voice is null || fileStreamType is null || formatType is null)
                usedFallback = true;

            double cursorSec = 0.0;
            for (int i = 0; i < cues.Count; i++)
            {
                var cue = cues[i];
                byte[] speechPcm;
                if (!usedFallback)
                {
                    try
                    {
                        speechPcm = SynthesizeSingleCueWithSapi(voice!, fileStreamType!, formatType!, cue.Text);
                        if (speechPcm.Length < TargetSampleRate / 10 * BytesPerSampleFrame)
                        {
                            usedFallback = true;
                            speechPcm = SynthesizeFallbackCuePcm(cue.Text);
                        }
                    }
                    catch
                    {
                        usedFallback = true;
                        speechPcm = SynthesizeFallbackCuePcm(cue.Text);
                    }
                }
                else
                {
                    speechPcm = SynthesizeFallbackCuePcm(cue.Text);
                }

                double cueRms = ComputePcm16Rms(speechPcm);
                double speechDurationSec = speechPcm.Length / (double)(TargetSampleRate * BytesPerSampleFrame);
                double pauseSec = Math.Max(0.15, cue.TrailingPauseSeconds);
                int pauseBytes = AlignToFrame((int)Math.Round(pauseSec * TargetSampleRate) * BytesPerSampleFrame);

                int startFrame = (int)Math.Round(cursorSec * fps);
                double speechEndSec = cursorSec + speechDurationSec;
                double endSec = speechEndSec + (pauseBytes / (double)(TargetSampleRate * BytesPerSampleFrame));
                int endFrame = Math.Max(startFrame + 1, (int)Math.Ceiling(endSec * fps));

                // Pad exact audio samples to match the integer video frame boundary so audio & video never drift.
                int desiredTotalBytes = AlignToFrame((int)Math.Round((endFrame / (double)fps) * TargetSampleRate) * BytesPerSampleFrame);
                masterStream.Write(speechPcm, 0, speechPcm.Length);
                int padBytes = Math.Max(0, desiredTotalBytes - (int)masterStream.Length);
                if (padBytes > 0)
                    masterStream.Write(new byte[padBytes], 0, padBytes);

                double actualEndSec = endFrame / (double)fps;
                timings.Add(new SynthesizedCueTiming(
                    Index: i,
                    Text: cue.Text,
                    StartSeconds: cursorSec,
                    SpeechEndSeconds: speechEndSec,
                    EndSeconds: actualEndSec,
                    StartFrame: startFrame,
                    EndFrame: endFrame,
                    AudioRms: cueRms));
                cursorSec = actualEndSec;
            }
        }
        finally
        {
            ReleaseCom(voice);
        }

        byte[] masterPcm = masterStream.ToArray();
        int totalFrames = timings.Count > 0 ? timings[^1].EndFrame : 1;
        double totalSec = totalFrames / (double)fps;
        double masterRms = ComputePcm16Rms(masterPcm);

        return new SynthesizedNarrationTrack(
            SampleRate: TargetSampleRate,
            Channels: TargetChannels,
            BitsPerSample: TargetBitsPerSample,
            Fps: fps,
            MasterPcmBytes: masterPcm,
            Cues: timings,
            TotalDurationSeconds: totalSec,
            TotalFrames: totalFrames,
            MasterRms: masterRms,
            VoiceName: voiceName,
            UsedFallback: usedFallback);
    }

    private static string SelectBestEnglishVoice(object voice)
    {
        object? voices = null;
        try
        {
            voices = InvokeComMethod(voice, "GetVoices", "", "");
            if (voices is null) return "SAPI Default";
            int count = Convert.ToInt32(GetComProperty(voices, "Count") ?? 0, CultureInfo.InvariantCulture);
            object? preferred = null;
            string preferredName = "SAPI Default";

            for (int i = 0; i < count; i++)
            {
                object? token = InvokeComMethod(voices, "Item", i);
                if (token is null) continue;
                string desc = Convert.ToString(InvokeComMethod(token, "GetDescription"), CultureInfo.InvariantCulture) ?? "";
                bool isEnglish = desc.Contains("English", StringComparison.OrdinalIgnoreCase) ||
                                 desc.Contains("David", StringComparison.OrdinalIgnoreCase) ||
                                 desc.Contains("Zira", StringComparison.OrdinalIgnoreCase) ||
                                 desc.Contains("Mark", StringComparison.OrdinalIgnoreCase);
                bool isPreferredVoice = desc.Contains("David", StringComparison.OrdinalIgnoreCase) ||
                                        desc.Contains("Mark", StringComparison.OrdinalIgnoreCase) ||
                                        desc.Contains("Zira", StringComparison.OrdinalIgnoreCase);
                if (preferred is null && isEnglish)
                {
                    preferred = token;
                    preferredName = desc;
                }
                else if (isPreferredVoice && !preferredName.Contains("David", StringComparison.OrdinalIgnoreCase))
                {
                    ReleaseCom(preferred);
                    preferred = token;
                    preferredName = desc;
                }
                else
                {
                    ReleaseCom(token);
                }
            }

            if (preferred is not null)
            {
                SetComPropertyRef(voice, "Voice", preferred);
                ReleaseCom(preferred);
                return preferredName;
            }
            return "SAPI Default";
        }
        catch
        {
            return "SAPI Default";
        }
        finally
        {
            ReleaseCom(voices);
        }
    }

    private static byte[] SynthesizeSingleCueWithSapi(object voice, Type fileStreamType, Type formatType, string text)
    {
        string wavPath = TestTemp.Combine($"cfdw-sapi-{Guid.NewGuid():N}.wav");
        object? stream = null;
        object? format = null;
        try
        {
            stream = Activator.CreateInstance(fileStreamType)
                     ?? throw new InvalidOperationException("Could not instantiate SAPI.SpFileStream.");
            format = Activator.CreateInstance(formatType)
                     ?? throw new InvalidOperationException("Could not instantiate SAPI.SpAudioFormat.");

            SetComProperty(format, "Type", Saft44kHz16BitStereo);
            SetComPropertyRef(stream, "Format", format);
            InvokeComMethod(stream, "Open", wavPath, SsfmCreateForWrite, false);
            SetComPropertyRef(voice, "AudioOutputStream", stream);
            InvokeComMethod(voice, "Speak", text, 0);
            InvokeComMethod(stream, "Close");

            byte[] wavBytes = File.ReadAllBytes(wavPath);
            return ExtractAndNormalizeWavTo44100Stereo16(wavBytes);
        }
        finally
        {
            try { SetComPropertyRef(voice, "AudioOutputStream", null!); } catch { }
            try { if (stream is not null) InvokeComMethod(stream, "Close"); } catch { }
            ReleaseCom(stream);
            ReleaseCom(format);
            try { if (File.Exists(wavPath)) File.Delete(wavPath); } catch (IOException) { }
        }
    }

    private static byte[] ExtractAndNormalizeWavTo44100Stereo16(byte[] wav)
    {
        if (wav.Length < 44 ||
            wav[0] != 'R' || wav[1] != 'I' || wav[2] != 'F' || wav[3] != 'F')
            throw new InvalidDataException("Invalid WAV header emitted by SAPI.");

        int sampleRate = TargetSampleRate;
        int channels = TargetChannels;
        int bitsPerSample = TargetBitsPerSample;
        int dataOffset = -1;
        int dataLength = 0;

        int pos = 12;
        while (pos + 8 <= wav.Length)
        {
            string chunkId = Encoding.ASCII.GetString(wav, pos, 4);
            int chunkSize = BitConverter.ToInt32(wav, pos + 4);
            if (chunkSize < 0)
                throw new InvalidDataException("Invalid negative RIFF chunk size in WAV data.");
            int payloadStart = pos + 8;
            if (chunkId == "fmt " && payloadStart + 16 <= wav.Length)
            {
                channels = BitConverter.ToInt16(wav, payloadStart + 2);
                sampleRate = BitConverter.ToInt32(wav, payloadStart + 4);
                bitsPerSample = BitConverter.ToInt16(wav, payloadStart + 14);
            }
            else if (chunkId == "data")
            {
                dataOffset = payloadStart;
                dataLength = Math.Min(chunkSize, wav.Length - payloadStart);
                break;
            }
            long nextPos = (long)payloadStart + chunkSize + (chunkSize & 1);
            if (nextPos > wav.Length)
                break;
            pos = (int)nextPos;
        }

        if (dataOffset < 0 || dataLength <= 0)
            return [];

        if (sampleRate == TargetSampleRate && channels == TargetChannels && bitsPerSample == TargetBitsPerSample)
        {
            byte[] exact = new byte[AlignToFrame(dataLength)];
            Buffer.BlockCopy(wav, dataOffset, exact, 0, exact.Length);
            return exact;
        }

        // Convert arbitrary 16-bit PCM (e.g. 22050 Hz mono) to 44100 Hz 16-bit stereo linearly.
        int inBytesPerFrame = Math.Max(1, channels * (bitsPerSample / 8));
        int inFrames = dataLength / inBytesPerFrame;
        int outFrames = Math.Max(1, (int)Math.Round(inFrames * (TargetSampleRate / (double)Math.Max(1, sampleRate))));
        byte[] output = new byte[outFrames * BytesPerSampleFrame];

        for (int i = 0; i < outFrames; i++)
        {
            double srcIdx = i * (sampleRate / (double)TargetSampleRate);
            int idx0 = Math.Clamp((int)srcIdx, 0, Math.Max(0, inFrames - 1));
            int idx1 = Math.Min(idx0 + 1, Math.Max(0, inFrames - 1));
            double frac = srcIdx - idx0;

            short left0 = ReadSample16(wav, dataOffset, idx0, 0, channels, bitsPerSample);
            short left1 = ReadSample16(wav, dataOffset, idx1, 0, channels, bitsPerSample);
            short right0 = channels > 1 ? ReadSample16(wav, dataOffset, idx0, 1, channels, bitsPerSample) : left0;
            short right1 = channels > 1 ? ReadSample16(wav, dataOffset, idx1, 1, channels, bitsPerSample) : left1;

            short l = (short)Math.Clamp((int)Math.Round(left0 + (left1 - left0) * frac), short.MinValue, short.MaxValue);
            short r = (short)Math.Clamp((int)Math.Round(right0 + (right1 - right0) * frac), short.MinValue, short.MaxValue);

            int outOff = i * BytesPerSampleFrame;
            output[outOff] = (byte)(l & 0xFF);
            output[outOff + 1] = (byte)((l >> 8) & 0xFF);
            output[outOff + 2] = (byte)(r & 0xFF);
            output[outOff + 3] = (byte)((r >> 8) & 0xFF);
        }
        return output;
    }

    private static short ReadSample16(byte[] wav, int dataOffset, int frameIdx, int channelIdx, int channels, int bits)
    {
        int bytesPerSample = Math.Max(1, bits / 8);
        int off = dataOffset + (frameIdx * channels + channelIdx) * bytesPerSample;
        if (off + bytesPerSample > wav.Length) return 0;
        if (bits == 8) return (short)((wav[off] - 128) << 8);
        return BitConverter.ToInt16(wav, off);
    }

    private static byte[] SynthesizeFallbackCuePcm(string text)
    {
        int words = Math.Max(4, text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
        double durationSec = Math.Clamp(words / 2.8, 1.4, 8.0);
        int frames = (int)Math.Round(durationSec * TargetSampleRate);
        byte[] pcm = new byte[frames * BytesPerSampleFrame];
        // Clean soft introductory chime (240 ms) + quiet ambient bed so fallback audio is non-silent and pleasant.
        int chimeFrames = Math.Min(frames, (int)(0.24 * TargetSampleRate));
        for (int i = 0; i < chimeFrames; i++)
        {
            double t = i / (double)TargetSampleRate;
            double env = Math.Sin(Math.PI * (i / (double)chimeFrames));
            double sample = 0.08 * env * (Math.Sin(2.0 * Math.PI * 523.25 * t) + 0.5 * Math.Sin(2.0 * Math.PI * 659.25 * t));
            short s16 = (short)Math.Clamp((int)(sample * short.MaxValue), short.MinValue, short.MaxValue);
            int off = i * BytesPerSampleFrame;
            pcm[off] = (byte)(s16 & 0xFF);
            pcm[off + 1] = (byte)((s16 >> 8) & 0xFF);
            pcm[off + 2] = pcm[off];
            pcm[off + 3] = pcm[off + 1];
        }
        return pcm;
    }

    public static double ComputePcm16Rms(byte[] pcmBytes)
    {
        if (pcmBytes.Length < 2) return 0.0;
        int sampleCount = pcmBytes.Length / 2;
        double sumSq = 0.0;
        for (int i = 0; i < sampleCount; i++)
        {
            short s = BitConverter.ToInt16(pcmBytes, i * 2);
            double norm = s / 32768.0;
            sumSq += norm * norm;
        }
        return Math.Sqrt(sumSq / sampleCount);
    }

    private static int AlignToFrame(int byteCount) => (byteCount / BytesPerSampleFrame) * BytesPerSampleFrame;

    private static object? InvokeComMethod(object target, string name, params object?[] args) =>
        target.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, target, args, CultureInfo.InvariantCulture);

    private static object? GetComProperty(object target, string name) =>
        target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, null, CultureInfo.InvariantCulture);

    private static void SetComProperty(object target, string name, object? value) =>
        target.GetType().InvokeMember(name, BindingFlags.SetProperty, null, target, [value], CultureInfo.InvariantCulture);

    private static void SetComPropertyRef(object target, string name, object? value) =>
        target.GetType().InvokeMember(name, BindingFlags.PutRefDispProperty, null, target, [value], CultureInfo.InvariantCulture);

    private static void ReleaseCom(object? obj)
    {
        if (obj is not null && OperatingSystem.IsWindows() && Marshal.IsComObject(obj))
            Marshal.FinalReleaseComObject(obj);
    }
}
