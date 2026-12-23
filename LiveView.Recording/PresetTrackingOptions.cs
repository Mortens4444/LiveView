using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LiveView.Recording
{
    /// <summary>
    /// Follows a person with the PTZ presets of a recorded camera (the "Tracking" part of a camera in recorder.json), see <see cref="PresetTracker"/>.
    /// The URLs are the commands of the camera that move it to a preset, e.g. http://camera/decoder_control.cgi?command=31&amp;user=admin&amp;pwd=... (Foscam: preset 1).
    /// </summary>
    public sealed class PresetTrackingOptions
    {
        /// <summary>The home position (e.g. preset 1): the camera goes there when the recorder starts it, and comes back to it at the end of <see cref="ReturnUrls"/>.</summary>
        public string HomeUrl { get; set; } = String.Empty;

        /// <summary>When someone leaves the home picture at the bottom, the camera goes through these positions in order (e.g. only preset 3).</summary>
        public List<string> BottomExitUrls { get; set; } = new List<string>();

        /// <summary>
        /// The way back to the home position, in order, when there is no motion for <see cref="ReturnAfterSeconds"/> after an exit (e.g. preset 2, then preset 1,
        /// so the camera turns back the same way). Empty: straight to <see cref="HomeUrl"/>.
        /// </summary>
        public List<string> ReturnUrls { get; set; } = new List<string>();

        /// <summary>How long a move to a preset takes: meanwhile (and for the warm-up after it) the picture is not compared, the next step waits for it.</summary>
        public double MoveSeconds { get; set; } = 5;

        /// <summary>The camera goes back home after this long without motion at the exit position.</summary>
        public double ReturnAfterSeconds { get; set; } = 10;

        /// <summary>Someone left the picture when there was no motion for this long after the last motion.</summary>
        public double ExitQuietSeconds { get; set; } = 1;

        /// <summary>The last motion left the picture at the bottom when at least this part (0-1) of its changed pixels was in the bottom fifth of the picture.</summary>
        public double MinimumEdgeShare { get; set; } = 0.3;

        /// <summary>
        /// The motion has to come down at least this much (0-1 of the picture height, the center of its change) from its highest point to the bottom edge:
        /// someone who only came in at the bottom is not leaving there.
        /// </summary>
        public double MinimumDownwardMove { get; set; } = 0.2;

        /// <summary>The steps back home: <see cref="ReturnUrls"/>, or <see cref="HomeUrl"/>.</summary>
        public IReadOnlyList<string> GetReturnSteps()
        {
            var steps = ReturnUrls.Where(url => !String.IsNullOrWhiteSpace(url)).ToList();
            if (steps.Count == 0 && !String.IsNullOrWhiteSpace(HomeUrl))
            {
                steps.Add(HomeUrl);
            }
            return steps;
        }

        /// <summary>Values out of their range are replaced with the nearest valid value, empty URLs are dropped.</summary>
        public PresetTrackingOptions Normalize()
        {
            HomeUrl = HomeUrl?.Trim() ?? String.Empty;
            BottomExitUrls = (BottomExitUrls ?? new List<string>()).Where(url => !String.IsNullOrWhiteSpace(url)).Select(url => url.Trim()).ToList();
            ReturnUrls = (ReturnUrls ?? new List<string>()).Where(url => !String.IsNullOrWhiteSpace(url)).Select(url => url.Trim()).ToList();
            MoveSeconds = Clamp(MoveSeconds, 0, 60, 5);
            ReturnAfterSeconds = Clamp(ReturnAfterSeconds, 1, 3600, 10);
            ExitQuietSeconds = Clamp(ExitQuietSeconds, 0.5, 10, 1);
            MinimumEdgeShare = Clamp(MinimumEdgeShare, 0.05, 1, 0.3);
            MinimumDownwardMove = Clamp(MinimumDownwardMove, 0, 1, 0.2);
            return this;
        }

        /// <summary>Everything the tracking depends on (a change restarts the camera); the URLs only by their count and hash, they hold passwords.</summary>
        public string Fingerprint => String.Join("|", HomeUrl.GetHashCode(), String.Join(",", BottomExitUrls.Select(url => url.GetHashCode())), String.Join(",", ReturnUrls.Select(url => url.GetHashCode())),
            MoveSeconds.ToString("R", CultureInfo.InvariantCulture), ReturnAfterSeconds.ToString("R", CultureInfo.InvariantCulture),
            ExitQuietSeconds.ToString("R", CultureInfo.InvariantCulture), MinimumEdgeShare.ToString("R", CultureInfo.InvariantCulture),
            MinimumDownwardMove.ToString("R", CultureInfo.InvariantCulture));

        public override string ToString()
        {
            return $"home: {(String.IsNullOrWhiteSpace(HomeUrl) ? "none" : "set")}, bottom exit: {BottomExitUrls.Count} steps, way back: {GetReturnSteps().Count} steps, " +
                $"move: {MoveSeconds.ToString(CultureInfo.InvariantCulture)} s, back after {ReturnAfterSeconds.ToString(CultureInfo.InvariantCulture)} s without motion, " +
                $"exit: {ExitQuietSeconds.ToString(CultureInfo.InvariantCulture)} s quiet after a motion with at least {MinimumEdgeShare.ToString(CultureInfo.InvariantCulture)} of it at the bottom, " +
                $"coming down at least {MinimumDownwardMove.ToString(CultureInfo.InvariantCulture)}";
        }

        private static double Clamp(double value, double minimum, double maximum, double defaultValue)
        {
            return Double.IsNaN(value) ? defaultValue : Math.Max(minimum, Math.Min(maximum, value));
        }
    }
}
