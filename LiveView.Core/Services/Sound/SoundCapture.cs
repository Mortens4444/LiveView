using System;
using System.Collections.Generic;
using System.Linq;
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
        private const long BufferLength = 1000 * 10000; // 1 s in units of 100 ns: nothing is lost when the thread is held up, e.g. by the network
        private const uint SilentBuffer = 0x2; // AUDCLNT_BUFFERFLAGS_SILENT
        private const uint Loopback = 0x00020000; // AUDCLNT_STREAMFLAGS_LOOPBACK
        private const uint ConvertFormat = 0x80000000 | 0x08000000; // AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY
        private const int AllContexts = 0x17; // CLSCTX_ALL
        private const int NoDevice = unchecked((int)0x80070490); // ERROR_NOT_FOUND

        private static readonly TimeSpan DeviceCheckInterval = TimeSpan.FromSeconds(2);

        private readonly bool microphone;
        private readonly bool call;
        private readonly Func<string> getDeviceId;
        private readonly int sampleRate;
        private readonly Action<short[]> received;
        private readonly Action<string> failed;
        private readonly ManualResetEventSlim stopping = new ManualResetEventSlim();
        private int disposed;

        /// <param name="microphone">False: what the computer plays.</param>
        /// <param name="received">Gets the samples (mono) on the thread of the capture.</param>
        /// <param name="failed">Gets the reason when it cannot be captured, once until it works again. It is tried again.</param>
        /// <param name="call">The microphone is used for a call: Windows (or its driver) removes from its sound what the computer plays, where it can.</param>
        /// <param name="getDeviceId">The id of the device to use, it may change meanwhile; null or empty: the default one of Windows. Not the one that Windows has for communication: that is easily something else than the user thinks, e.g. a virtual cable.</param>
        public SoundCapture(bool microphone, int sampleRate, Action<short[]> received, Action<string> failed, bool call = false, Func<string> getDeviceId = null)
        {
            this.microphone = microphone;
            this.call = call;
            this.getDeviceId = getDeviceId;
            this.sampleRate = sampleRate;
            this.received = received ?? throw new ArgumentNullException(nameof(received));
            this.failed = failed ?? throw new ArgumentNullException(nameof(failed));
            var thread = new Thread(Run) { IsBackground = true, Name = microphone ? "Microphone capture" : "Computer sound capture" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        /// <summary>The microphones that can be used now, in the order of their names.</summary>
        /// <exception cref="COMException">The sound service of Windows does not work.</exception>
        public static IReadOnlyList<Microphone> GetMicrophones()
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDeviceCollection devices = null;
            try
            {
                enumerator.EnumAudioEndpoints(1, 1, out devices); // eCapture, DEVICE_STATE_ACTIVE
                devices.GetCount(out var count);
                var result = new List<Microphone>();
                if (count > 0)
                {
                    enumerator.GetDefaultAudioEndpoint(1, 0, out var defaultDevice);
                    defaultDevice.GetId(out var defaultId);
                    Marshal.ReleaseComObject(defaultDevice);
                    for (var i = 0; i < count; i++)
                    {
                        devices.Item(i, out var device);
                        device.GetId(out var id);
                        result.Add(new Microphone(id, GetName(device), id == defaultId));
                        Marshal.ReleaseComObject(device);
                    }
                }

                return result.OrderBy(device => device.Name, StringComparer.CurrentCulture).ToList();
            }
            finally
            {
                if (devices != null)
                {
                    _ = Marshal.ReleaseComObject(devices);
                }

                _ = Marshal.ReleaseComObject(enumerator);
            }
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

        /// <summary>Returns when it is stopped, or when another device has to be used.</summary>
        private void Capture(Action started)
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDevice device = null;
            object client = null;
            object capture = null;
            try
            {
                device = GetDevice(enumerator, out var deviceId);
                var clientId = typeof(IAudioClient).GUID;
                device.Activate(ref clientId, AllContexts, IntPtr.Zero, out client);
                var audioClient = (IAudioClient)client;
                if (call)
                {
                    var properties = new AudioClientProperties { Size = Marshal.SizeOf<AudioClientProperties>(), Category = 3 }; // AudioCategory_Communications
                    ((IAudioClient2)client).SetClientProperties(ref properties);
                }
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
                        Marshal.ReleaseComObject(GetDevice(enumerator, out var currentId));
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

        private IMMDevice GetDevice(IMMDeviceEnumerator enumerator, out string id)
        {
            IMMDevice device;
            var chosenId = getDeviceId?.Invoke();
            if (String.IsNullOrEmpty(chosenId))
            {
                enumerator.GetDefaultAudioEndpoint(microphone ? 1 : 0, 0, out device);
            }
            else
            {
                enumerator.GetDevice(chosenId, out device);
            }

            device.GetId(out id);
            return device;
        }

        private static string GetName(IMMDevice device)
        {
            device.OpenPropertyStore(0, out var properties); // STGM_READ
            try
            {
                var key = new PropertyKey { FormatId = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 }; // PKEY_Device_FriendlyName
                properties.GetValue(ref key, out var value);
                var name = value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) : String.Empty; // VT_LPWSTR
                _ = PropVariantClear(ref value);
                return name;
            }
            finally
            {
                _ = Marshal.ReleaseComObject(properties);
            }
        }

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PropertyValue value);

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

        [StructLayout(LayoutKind.Sequential)]
        private struct AudioClientProperties
        {
            public int Size;
            public int IsOffload;
            public int Category;
            public int Options;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct PropertyKey
        {
            public Guid FormatId;
            public int Id;
        }

        /// <summary>PROPVARIANT: 16 bytes in a 32-bit process, 24 bytes in a 64-bit one.</summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyValue
        {
            public ushort Type;
            public ushort Reserved1;
            public ushort Reserved2;
            public ushort Reserved3;
            public IntPtr Pointer;
            public IntPtr Rest;
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator
        {
        }

        // Only the methods that are used have their parameters, the others keep the order of the table.
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints(int dataFlow, int states, out IMMDeviceCollection devices);
            void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
            void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            void GetCount(out int count);
            void Item(int index, out IMMDevice device);
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            void GetCount();
            void GetAt();
            void GetValue(ref PropertyKey key, out PropertyValue value);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            void Activate(ref Guid interfaceId, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
            void OpenPropertyStore(int access, out IPropertyStore properties);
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

        [ComImport, Guid("726778CD-F60A-4EDA-82DE-E47610CD78AA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient2
        {
            void Initialize();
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
            void GetService();
            void IsOffloadCapable();
            void SetClientProperties(ref AudioClientProperties properties);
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
