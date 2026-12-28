using LiveView.Recording;
using Mtf.Network.Interfaces;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Core.Services.Sound
{
    /// <summary>
    /// The sound of this computer for one listener, as <see cref="ScreenSoundReader"/> expects it: a WAV file without an end. The devices are captured only while
    /// it is open.
    /// </summary>
    public sealed class ComputerSoundReader : IContentReader
    {
        /// <summary>A listener that is so much behind is disconnected, it connects again.</summary>
        private static readonly TimeSpan MaxLag = TimeSpan.FromSeconds(10);

        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly List<SoundTrack> tracks = new List<SoundTrack>();
        private readonly List<SoundCapture> captures = new List<SoundCapture>();
        private bool headerSent;
        private long pieces;

        /// <param name="failed">Gets the reason when a device cannot be captured; there is silence until it works.</param>
        public ComputerSoundReader(SoundSources sources, Action<string> failed)
        {
            if (sources.HasFlag(SoundSources.Computer))
            {
                Capture(false, error => failed($"The sound of this computer cannot be shared: {error}"));
            }
            if (sources.HasFlag(SoundSources.Microphone))
            {
                Capture(true, error => failed($"The microphone of this computer cannot be shared: {error}"));
            }
        }

        public async Task<byte[]> ReadAsync(CancellationToken cancellationToken)
        {
            if (!headerSent)
            {
                headerSent = true;
                return ScreenSoundReader.CreateHeader();
            }

            // By the clock, not by the devices: they give nothing while nothing plays, and the pictures have to stay together with the sound.
            var wait = TimeSpan.FromMilliseconds((pieces + 1) * ScreenSoundReader.PieceMilliseconds) - clock.Elapsed;
            if (wait < -MaxLag)
            {
                return null;
            }
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
            }
            pieces++;
            return Mix(tracks, clock.Elapsed);
        }

        public void Dispose()
        {
            captures.ForEach(capture => capture.Dispose());
        }

        internal static byte[] Mix(IEnumerable<SoundTrack> tracks, TimeSpan now)
        {
            var mix = new int[ScreenSoundReader.SamplesPerPiece];
            foreach (var track in tracks)
            {
                track.AddTo(mix, now);
            }

            var samples = new short[mix.Length];
            for (var i = 0; i < mix.Length; i++)
            {
                samples[i] = (short)Math.Clamp(mix[i], Int16.MinValue, Int16.MaxValue);
            }
            return MemoryMarshal.AsBytes(samples.AsSpan()).ToArray();
        }

        private void Capture(bool microphone, Action<string> failed)
        {
            var track = new SoundTrack(ScreenSoundReader.SampleRate);
            tracks.Add(track);
            captures.Add(new SoundCapture(microphone, ScreenSoundReader.SampleRate, samples => track.Write(samples, clock.Elapsed), failed));
        }
    }
}
