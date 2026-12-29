using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace LiveView.Services.Voice
{
    /// <summary>
    /// Plays a sound on the default sound output of Windows (waveOut). The sound comes through the network: the playing starts a little later, so that a piece that
    /// comes late does not interrupt it, and pieces are left out when too many are waiting, so that the speech does not fall behind.
    /// </summary>
    public sealed class WaveOutPlayer : ISoundPlayer
    {
        private const int BytesPerSample = 2;
        private const int DefaultDevice = -1; // WAVE_MAPPER
        private const uint Done = 0x1; // WHDR_DONE

        private static readonly TimeSpan StartDelay = TimeSpan.FromMilliseconds(150);
        private static readonly TimeSpan DefaultMaxDelay = TimeSpan.FromSeconds(1);

        private readonly object sync = new object();
        private readonly int bytesPerSecond;
        private readonly TimeSpan maxDelay;
        private readonly Queue<IntPtr> buffers = new Queue<IntPtr>();
        private IntPtr device;
        private int waitingBytes;

        /// <param name="maxDelay">When so much is waiting, the new pieces are left out. Null: one second.</param>
        /// <exception cref="Win32Exception">The computer has no sound output, or it cannot be used.</exception>
        public WaveOutPlayer(int sampleRate, TimeSpan? maxDelay = null)
        {
            this.maxDelay = maxDelay ?? DefaultMaxDelay;
            bytesPerSecond = sampleRate * BytesPerSample;
            var format = new WaveFormat
            {
                FormatTag = 1, // PCM
                Channels = 1,
                SamplesPerSecond = sampleRate,
                BytesPerSecond = bytesPerSecond,
                BlockAlign = BytesPerSample,
                BitsPerSample = BytesPerSample * 8
            };
            Check(waveOutOpen(out device, DefaultDevice, ref format, IntPtr.Zero, IntPtr.Zero, 0));
        }

        /// <summary>The sound that is not played yet.</summary>
        public TimeSpan Waiting
        {
            get
            {
                lock (sync)
                {
                    FreePlayedBuffers(false);
                    return TimeSpan.FromSeconds((double)waitingBytes / bytesPerSecond);
                }
            }
        }

        public void Play(byte[] samples)
        {
            ArgumentNullException.ThrowIfNull(samples);
            lock (sync)
            {
                if (device == IntPtr.Zero || samples.Length < BytesPerSample || Waiting >= maxDelay)
                {
                    return;
                }

                if (waitingBytes == 0)
                {
                    Write(new byte[(int)(StartDelay.TotalSeconds * bytesPerSecond) / BytesPerSample * BytesPerSample]);
                }
                Write(samples);
            }
        }

        public void Finish()
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(Waiting + StartDelay).ConfigureAwait(false);
                Dispose();
            });
        }

        public void Dispose()
        {
            lock (sync)
            {
                if (device == IntPtr.Zero)
                {
                    return;
                }

                _ = waveOutReset(device);
                FreePlayedBuffers(true);
                _ = waveOutClose(device);
                device = IntPtr.Zero;
            }
        }

        private void Write(byte[] samples)
        {
            // The header and the samples are in one block: Windows uses both until the piece is played.
            var headerSize = Marshal.SizeOf<WaveHeader>();
            var buffer = Marshal.AllocHGlobal(headerSize + samples.Length);
            Marshal.Copy(samples, 0, buffer + headerSize, samples.Length);
            Marshal.StructureToPtr(new WaveHeader { Data = buffer + headerSize, BufferLength = samples.Length }, buffer, false);

            var error = waveOutPrepareHeader(device, buffer, headerSize);
            if (error == 0)
            {
                error = waveOutWrite(device, buffer, headerSize);
                if (error != 0)
                {
                    _ = waveOutUnprepareHeader(device, buffer, headerSize);
                }
            }

            if (error != 0)
            {
                Marshal.FreeHGlobal(buffer);
                Check(error);
            }

            buffers.Enqueue(buffer);
            waitingBytes += samples.Length;
        }

        private void FreePlayedBuffers(bool all)
        {
            while (buffers.Count > 0)
            {
                var buffer = buffers.Peek();
                var header = Marshal.PtrToStructure<WaveHeader>(buffer);
                if (!all && (header.Flags & Done) == 0)
                {
                    return;
                }

                _ = buffers.Dequeue();
                waitingBytes -= header.BufferLength;
                if (waveOutUnprepareHeader(device, buffer, Marshal.SizeOf<WaveHeader>()) == 0)
                {
                    // Otherwise Windows still uses it: a small leak is better than freed memory in use.
                    Marshal.FreeHGlobal(buffer);
                }
            }
        }

        private static void Check(int error)
        {
            if (error != 0)
            {
                var text = new char[256];
                var message = waveOutGetErrorText(error, text, text.Length) == 0 ? new String(text).TrimEnd('\0') : $"waveOut error {error}";
                throw new Win32Exception(error, message);
            }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct WaveFormat
        {
            public short FormatTag;
            public short Channels;
            public int SamplesPerSecond;
            public int BytesPerSecond;
            public short BlockAlign;
            public short BitsPerSample;
            public short ExtraSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveHeader
        {
            public IntPtr Data;
            public int BufferLength;
            public int BytesRecorded;
            public IntPtr UserData;
            public uint Flags;
            public uint Loops;
            public IntPtr Next;
            public IntPtr Reserved;
        }

        [DllImport("winmm.dll")]
        private static extern int waveOutOpen(out IntPtr device, int deviceId, ref WaveFormat format, IntPtr callback, IntPtr instance, uint flags);

        [DllImport("winmm.dll")]
        private static extern int waveOutPrepareHeader(IntPtr device, IntPtr header, int headerSize);

        [DllImport("winmm.dll")]
        private static extern int waveOutWrite(IntPtr device, IntPtr header, int headerSize);

        [DllImport("winmm.dll")]
        private static extern int waveOutUnprepareHeader(IntPtr device, IntPtr header, int headerSize);

        [DllImport("winmm.dll")]
        private static extern int waveOutReset(IntPtr device);

        [DllImport("winmm.dll")]
        private static extern int waveOutClose(IntPtr device);

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern int waveOutGetErrorText(int error, [Out] char[] text, int length);
    }
}
