using System;
using System.Collections.Generic;

namespace LiveView.Core.Services.Sound
{
    /// <summary>
    /// The sound of one source between the thread that captures it and the one that sends it. The source has a clock of its own, and gives nothing while nothing
    /// plays: a missing sound is silence, and a few waiting samples hide that the pieces do not come evenly.
    /// </summary>
    internal sealed class SoundTrack
    {
        private static readonly TimeSpan StartDelay = TimeSpan.FromMilliseconds(80);
        private static readonly TimeSpan MaxDelay = TimeSpan.FromMilliseconds(250);

        /// <summary>The source has stopped when it gives nothing for this long: its last samples are not kept back.</summary>
        private static readonly TimeSpan EndDelay = TimeSpan.FromMilliseconds(100);

        private readonly object sync = new object();
        private readonly Queue<short> samples = new Queue<short>();
        private readonly int startSamples;
        private readonly int maxSamples;
        private TimeSpan lastWrite;
        private bool playing;

        public SoundTrack(int sampleRate)
        {
            startSamples = (int)(sampleRate * StartDelay.TotalSeconds);
            maxSamples = (int)(sampleRate * MaxDelay.TotalSeconds);
        }

        /// <param name="now">By the clock of <see cref="AddTo"/>.</param>
        public void Write(ReadOnlySpan<short> captured, TimeSpan now)
        {
            lock (sync)
            {
                foreach (var sample in captured)
                {
                    samples.Enqueue(sample);
                }

                if (samples.Count > maxSamples)
                {
                    // The clock of the source is faster, or nobody has read for a while.
                    while (samples.Count > startSamples)
                    {
                        _ = samples.Dequeue();
                    }
                }
                lastWrite = now;
            }
        }

        /// <summary>Adds the next samples to the mix; nothing where there is no sound.</summary>
        public void AddTo(Span<int> mix, TimeSpan now)
        {
            lock (sync)
            {
                if (!playing && samples.Count < startSamples && now - lastWrite < EndDelay)
                {
                    return;
                }

                playing = samples.Count >= mix.Length;
                var count = Math.Min(samples.Count, mix.Length);
                for (var i = 0; i < count; i++)
                {
                    mix[i] += samples.Dequeue();
                }
            }
        }
    }
}
