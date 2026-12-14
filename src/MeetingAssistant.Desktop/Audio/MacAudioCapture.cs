using System.Runtime.InteropServices;

namespace MeetingAssistant.Desktop.Audio;

/// <summary>
/// macOS system-audio capture via CoreAudio's AudioQueue (AudioToolbox), recording from the
/// default audio INPUT device as 48 kHz float. macOS has no built-in output loopback, so the
/// user routes meeting audio to a virtual device (e.g. BlackHole) and selects it as the input.
/// Capturing an input device needs Microphone permission (NSMicrophoneUsageDescription).
/// </summary>
public sealed class MacAudioCapture : IAudioCapture
{
    private const string AudioToolbox =
        "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";

    private const uint FormatLinearPCM = 0x6C70636D; // 'lpcm'
    private const uint FlagIsFloat = 1 << 0;         // kAudioFormatFlagIsFloat
    private const uint FlagIsPacked = 1 << 3;        // kAudioFormatFlagIsPacked
    private const int NativeRate = 48000;
    private const int NativeChannels = 2;
    private const int BufferFrames = 4800;           // ~100 ms
    private const int BufferCount = 3;

    public int SampleRate => NativeRate;
    public event Action<float[]>? Samples;
    public event Action<Exception>? Error;

    private IntPtr _queue;
    private AudioQueueInputCallback? _callback; // kept alive so the GC won't collect it
    private readonly List<IntPtr> _buffers = new();
    private bool _running;

    public void Start()
    {
        var fmt = new AudioStreamBasicDescription
        {
            mSampleRate = NativeRate,
            mFormatID = FormatLinearPCM,
            mFormatFlags = FlagIsFloat | FlagIsPacked,
            mFramesPerPacket = 1,
            mChannelsPerFrame = NativeChannels,
            mBitsPerChannel = 32,
            mBytesPerFrame = (uint)(NativeChannels * 4),
            mBytesPerPacket = (uint)(NativeChannels * 4),
            mReserved = 0,
        };

        _callback = OnBuffer;
        int status = AudioQueueNewInput(ref fmt, _callback, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out _queue);
        if (status != 0 || _queue == IntPtr.Zero)
        {
            Error?.Invoke(new InvalidOperationException(
                $"Could not open audio input (AudioQueueNewInput status {status}). " +
                "Grant microphone permission and select BlackHole as your input device."));
            return;
        }

        uint byteSize = (uint)(BufferFrames * fmt.mBytesPerFrame);
        for (int i = 0; i < BufferCount; i++)
        {
            if (AudioQueueAllocateBuffer(_queue, byteSize, out var buf) != 0) continue;
            AudioQueueEnqueueBuffer(_queue, buf, 0, IntPtr.Zero);
            _buffers.Add(buf);
        }

        _running = true;
        int start = AudioQueueStart(_queue, IntPtr.Zero);
        if (start != 0)
            Error?.Invoke(new InvalidOperationException($"Could not start audio input (status {start})."));
    }

    private void OnBuffer(IntPtr userData, IntPtr aq, IntPtr bufferPtr, IntPtr startTime,
        uint numPacketDescs, IntPtr packetDescs)
    {
        try
        {
            var buf = Marshal.PtrToStructure<AudioQueueBuffer>(bufferPtr);
            int byteSize = (int)buf.mAudioDataByteSize;
            if (byteSize > 0 && buf.mAudioData != IntPtr.Zero)
            {
                int floatCount = byteSize / 4;
                var interleaved = new float[floatCount];
                Marshal.Copy(buf.mAudioData, interleaved, 0, floatCount);

                // Downmix interleaved stereo -> mono.
                int frames = floatCount / NativeChannels;
                var mono = new float[frames];
                for (int i = 0; i < frames; i++)
                {
                    float sum = 0;
                    for (int c = 0; c < NativeChannels; c++) sum += interleaved[i * NativeChannels + c];
                    mono[i] = sum / NativeChannels;
                }
                if (frames > 0) Samples?.Invoke(mono);
            }
        }
        catch (Exception ex) { Error?.Invoke(ex); }
        finally
        {
            if (_running && _queue != IntPtr.Zero)
                AudioQueueEnqueueBuffer(_queue, bufferPtr, 0, IntPtr.Zero);
        }
    }

    public void Stop()
    {
        _running = false;
        if (_queue != IntPtr.Zero)
        {
            try { AudioQueueStop(_queue, true); } catch { }
        }
    }

    public void Dispose()
    {
        _running = false;
        if (_queue != IntPtr.Zero)
        {
            try { AudioQueueStop(_queue, true); } catch { }
            try { AudioQueueDispose(_queue, true); } catch { }
            _queue = IntPtr.Zero;
        }
        _buffers.Clear();
        _callback = null;
    }

    // ---- CoreAudio interop ----

    [StructLayout(LayoutKind.Sequential)]
    private struct AudioStreamBasicDescription
    {
        public double mSampleRate;
        public uint mFormatID;
        public uint mFormatFlags;
        public uint mBytesPerPacket;
        public uint mFramesPerPacket;
        public uint mBytesPerFrame;
        public uint mChannelsPerFrame;
        public uint mBitsPerChannel;
        public uint mReserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AudioQueueBuffer
    {
        public uint mAudioDataBytesCapacity;
        public IntPtr mAudioData;
        public uint mAudioDataByteSize;
        public IntPtr mUserData;
        public uint mPacketDescriptionCapacity;
        public IntPtr mPacketDescriptions;
        public int mPacketDescriptionCount;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void AudioQueueInputCallback(
        IntPtr userData, IntPtr aq, IntPtr buffer, IntPtr startTime, uint numPacketDescs, IntPtr packetDescs);

    [DllImport(AudioToolbox)]
    private static extern int AudioQueueNewInput(
        ref AudioStreamBasicDescription format, AudioQueueInputCallback callback, IntPtr userData,
        IntPtr callbackRunLoop, IntPtr callbackRunLoopMode, uint flags, out IntPtr audioQueue);

    [DllImport(AudioToolbox)]
    private static extern int AudioQueueAllocateBuffer(IntPtr aq, uint bufferByteSize, out IntPtr buffer);

    [DllImport(AudioToolbox)]
    private static extern int AudioQueueEnqueueBuffer(IntPtr aq, IntPtr buffer, uint numPacketDescs, IntPtr packetDescs);

    [DllImport(AudioToolbox)]
    private static extern int AudioQueueStart(IntPtr aq, IntPtr startTime);

    [DllImport(AudioToolbox)]
    private static extern int AudioQueueStop(IntPtr aq, bool immediate);

    [DllImport(AudioToolbox)]
    private static extern int AudioQueueDispose(IntPtr aq, bool immediate);
}
