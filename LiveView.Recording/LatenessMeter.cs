using System;
using System.Diagnostics;

namespace LiveView.Recording
{
    /// <summary>Tells how much later a piece of the sound arrived than the quickest ones, from the time of the source that belongs to it.</summary>
    internal sealed class LatenessMeter
    {
        /// <summary>The quickest delay is forgotten this slowly (for every piece, 25 in a second): the two clocks do not run exactly together.</summary>
        private const double ForgetMilliseconds = 0.2;

        private readonly Stopwatch clock = Stopwatch.StartNew();
        private double quickest = Double.MaxValue;

        /// <param name="sourceMilliseconds">The time of the piece by the clock of the source, from any starting point.</param>
        public TimeSpan Measure(double sourceMilliseconds)
        {
            var delay = clock.Elapsed.TotalMilliseconds - sourceMilliseconds;
            quickest = Math.Min(quickest + ForgetMilliseconds, delay);
            return TimeSpan.FromMilliseconds(delay - quickest);
        }
    }
}
