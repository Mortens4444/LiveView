using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace LiveView.Core.Services.Sound
{
    /// <summary>
    /// Captures what this computer plays, or its microphone (WASAPI, shared mode: it does not disturb the other programs). It follows the default device of Windows,
    /// and goes on when that is unplugged or changed. Windows gives no samples while nothing plays.
    /// </summary>
    public sealed class SoundCapture : IDisposable
    {
        private const int PollMilliseconds = 10;
        private const long BufferLength = 200 * 10000; // 200 ms in units of 100 ns
        private const uint SilentBuffer = 0x2; // AUDCLNT_BUFFERFLAGS_SILENT
        private const uint Loopback = 0x00020000; // AUDCLNT_STREAMFLAGS_LOOPBACK
        private const uint ConvertFormat = 0x80000000 | 0x08000000; // AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY
        private const int AllContexts = 0x17; // CLSCTX_ALL
        private const int NoDevice = unchecked((int)0x80070490); // ERROR_NOT_FOUND

        private static readonly TimeSpan DeviceCheckInterval = TimeSpan.FromSeconds(2);

        private readonly bool microphone;
        private readonly int sampleRate;
        private readonly Action<short[]> received;
        private readonly Action<string> failed;
        private readonly ManualResetEventSlim stopping = new ManualResetEventSlim();
        private int disposed;

        /// <param name="microphone">False: what the computer plays.</param>
        /// <param name="received">Gets the samples (mono) on the thread of the capture.</param>
        /// <param name="failed">Gets the reason when it cannot be captured, once until it works again. It is tried again.</param>
        public SoundCapture(bool microphone, int sampleRate, Action<short[]> received, Action<string> failed)
        {
            this.microphone = microphone;
            this.sampleRate = sampleRate;
            this.received = received ?? throw new ArgumentNullException(nameof(received));
            this.failed = failed ?? throw new ArgumentNullException(nameof(failed));
            var thread = new Thread(Run) { IsBackground = true, Name = microphone ? "Microphone capture" : "Computer sound capture" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
            {
                // The thread disposes it.
                stopping.Set();
            }
        }

        private void Run()
        {
            string lastError = null;
            do
            {
                try
                {
                    Capture(() => lastError = null);
                }
                catch (Exception ex) when (ex is COMException || ex is UnauthorizedAccessException || ex is InvalidCastException || ex is ArgumentException)
                {
                    var error = ex.HResult == NoDevice ? "there is no such device" : ex.Message;
                    if (error != lastError)
                    {
                        lastError = error;
                        failed(error);
                    }
                }
            }
            while (!stopping.Wait(DeviceCheckInterval));
            stopping.Dispose();
        }

        /// <summary>Returns when it is stopped, or when Windows has another default device.</summary>
        private void Capture(Action started)
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDevice device = null;
            object client = null;
            object capture = null;
            try
            {
                device = GetDefaultDevice(enumerator, out var deviceId);
                var clientId = typeof(IAudioClient).GUID;
                device.Activate(ref clientId, AllContexts, IntPtr.Zero, out client);
                var audioClient = (IAudioClient)client;
                var format = new WaveFormat
                {
                    FormatTag = 1, // PCM
                    Channels = 1,
                    SamplesPerSecond = sampleRate,
                    BytesPerSecond = sampleRate * sizeof(short),
                    BlockAlign = sizeof(short),
                    BitsPerSample = sizeof(short) * 8
                };
                audioClient.Initialize(0, ConvertFormat | (microphone ? 0 : Loopback), BufferLength, 0, ref format, IntPtr.Zero);
                var captureId = typeof(IAudioCaptureClient).GUID;
                audioClient.GetService(ref captureId, out capture);
                audioClient.Start();
                started();
                var nextCheck = Environment.TickCount64 + (long)DeviceCheckInterval.TotalMilliseconds;
                while (!stopping.Wait(PollMilliseconds))
                {
                    ReadPackets((IAudioCaptureClient)capture);
                    if (Environment.TickCount64 >= nextCheck)
                    {
                        Marshal.ReleaseComObject(GetDefaultDevice(enumerator, out var currentId));
                        if (currentId != deviceId)
                        {
                            return;
                        }
                        nextCheck = Environment.TickCount64 + (long)DeviceCheckInterval.TotalMilliseconds;
                    }
                }
                audioClient.Stop();
            }
            finally
            {
                foreach (var comObject in new[] { capture, client, device, enumerator })
                {
                    if (comObject != null)
                    {
                        _ = Marshal.ReleaseComObject(comObject);
                    }
                }
            }
        }

        private IMMDevice GetDefaultDevice(IMMDeviceEnumerator enumerator, out string id)
        {
            enumerator.GetDefaultAudioEndpoint(microphone ? 1 : 0, 0, out var device);
            device.GetId(out id);
            return device;
        }

        private void ReadPackets(IAudioCaptureClient capture)
        {
            capture.GetNextPacketSize(out var length);
            while (length > 0)
            {
                capture.GetBuffer(out var data, out var count, out var flags, IntPtr.Zero, IntPtr.Zero);
                try
                {
                    var samples = new short[count];
                    if ((flags & SilentBuffer) == 0)
                    {
                        Marshal.Copy(data, samples, 0, samples.Length);
                    }
                    received(samples);
                }
                finally
                {
                    capture.ReleaseBuffer(count);
                }
                capture.GetNextPacketSize(out length);
            }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct WaveFormat
        {
            public ushort FormatTag;
            public ushort Channels;
            public int SamplesPerSecond;
            public int BytesPerSecond;
            public ushort BlockAlign;
            public ushort BitsPerSample;
            public ushort ExtraSize;
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator
        {
        }

        // Only the methods that are used have their parameters, the others keep the order of the table.
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints();
            void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            void Activate(ref Guid interfaceId, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
            void OpenPropertyStore();
            void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient
        {
            void Initialize(int shareMode, uint flags, long bufferDuration, long periodicity, ref WaveFormat format, IntPtr session);
            void GetBufferSize();
            void GetStreamLatency();
            void GetCurrentPadding();
            void IsFormatSupported();
            void GetMixFormat();
            void GetDevicePeriod();
            void Start();
            void Stop();
            void Reset();
            void SetEventHandle();
            void GetService(ref Guid interfaceId, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        }

        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioCaptureClient
        {
            void GetBuffer(out IntPtr data, out uint count, out uint flags, IntPtr devicePosition, IntPtr counterPosition);
            void ReleaseBuffer(uint count);
            void GetNextPacketSize(out uint count);
        }
    }
}
