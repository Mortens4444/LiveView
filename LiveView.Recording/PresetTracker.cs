using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace LiveView.Recording
{
    /// <summary>
    /// Follows a person with the presets of a camera (<see cref="PresetTrackingOptions"/>): the camera starts at its home position; when someone leaves
    /// the picture at the bottom, it goes to the exit position(s); when there is no motion there for a while, it comes back the way back.
    /// Called by the <see cref="CameraMotionRecorder"/> for every compared image. While the camera moves (and the next step waits) its pictures
    /// are not motion. Not thread safe, like the recorder.
    /// </summary>
    public sealed class PresetTracker
    {
        private readonly RecorderCamera camera;
        private readonly PresetTrackingOptions options;
        private readonly Func<string, Task<string>> sendCommand;
        private readonly ILogger logger;
        private readonly Queue<string> steps = new Queue<string>();
        private readonly TimeSpan moveTime;
        private int stepNumber;
        private int stepCount;
        private DateTime moveEnd = DateTime.MinValue;
        private bool away;
        private DateTime? lastMotion;
        private MotionRegion lastMotionRegion;
        private int motionSamples;
        private double highestMotionCenterY;
        private DateTime settledAt = DateTime.MinValue;
        private string activity;

        /// <param name="sendCommand">Sends a URL to the camera; returns null when the camera accepted it, otherwise the reason.</param>
        public PresetTracker(RecorderCamera camera, PresetTrackingOptions options, Func<string, Task<string>> sendCommand, ILogger logger)
        {
            this.camera = camera ?? throw new ArgumentNullException(nameof(camera));
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            this.sendCommand = sendCommand ?? throw new ArgumentNullException(nameof(sendCommand));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            moveTime = TimeSpan.FromSeconds(options.MoveSeconds);

            // The camera may have been left anywhere: it starts at home.
            if (!String.IsNullOrWhiteSpace(options.HomeUrl))
            {
                Go(new[] { options.HomeUrl }, "goes to its home position");
            }
        }

        /// <summary>
        /// Processes a compared image: <paramref name="motion"/> is true when it changed more than the motion threshold, <paramref name="region"/> is where.
        /// Returns true while the camera moves: the image (and the next one compared with it) is not motion then.
        /// </summary>
        public bool Process(DateTime now, bool motion, MotionRegion region)
        {
            if (now < moveEnd)
            {
                return true;
            }

            if (steps.Count > 0)
            {
                SendNextStep(now);
                return true;
            }

            if (settledAt < moveEnd)
            {
                settledAt = now;
                lastMotion = null;
                lastMotionRegion = null;
            }

            if (motion)
            {
                // A new motion starts after a quiet time: where it was the highest shows whether it came down to the bottom edge.
                if (!lastMotion.HasValue || (now - lastMotion.Value).TotalSeconds >= options.ExitQuietSeconds)
                {
                    motionSamples = 0;
                    highestMotionCenterY = 1;
                }

                lastMotion = now;
                lastMotionRegion = region ?? MotionRegion.None;
                motionSamples++;
                highestMotionCenterY = Math.Min(highestMotionCenterY, lastMotionRegion.CenterY);
                return false;
            }

            if (!away)
            {
                // At home: did the last motion leave the picture at the bottom?
                if (lastMotion.HasValue && (now - lastMotion.Value).TotalSeconds >= options.ExitQuietSeconds)
                {
                    var exitRegion = lastMotionRegion;
                    lastMotion = null;
                    lastMotionRegion = null;
                    var downward = exitRegion.CenterY - highestMotionCenterY;
                    var atTheBottom = exitRegion.BottomShare >= options.MinimumEdgeShare;
                    // Someone who only came in at the bottom (or stopped there) also ends at the bottom: an exit comes down from the picture.
                    var leftAtTheBottom = atTheBottom && motionSamples >= 2 && downward >= options.MinimumDownwardMove;
                    if (atTheBottom && !leftAtTheBottom)
                    {
                        logger.LogInformation($"Camera {camera.Description}: the motion ended at the bottom ({exitRegion.BottomShare.ToString("0.00", CultureInfo.InvariantCulture)} of the last change), " +
                            $"but it did not come down from the picture ({motionSamples} images, down {downward.ToString("0.00", CultureInfo.InvariantCulture)}): not an exit.");
                    }

                    if (leftAtTheBottom && options.BottomExitUrls.Count > 0)
                    {
                        logger.LogInformation($"Camera {camera.Description}: someone left the picture at the bottom ({exitRegion.BottomShare.ToString("0.00", CultureInfo.InvariantCulture)} of the last change, " +
                            $"down {downward.ToString("0.00", CultureInfo.InvariantCulture)}), it follows to the exit position.");
                        away = true;
                        Go(options.BottomExitUrls, "goes to the exit position");
                        SendNextStep(now);
                        return true;
                    }
                }
                return false;
            }

            // At the exit position: back home when there was no motion for a while.
            var quietSince = lastMotion ?? settledAt;
            if ((now - quietSince).TotalSeconds >= options.ReturnAfterSeconds)
            {
                away = false;
                var returnSteps = options.GetReturnSteps();
                if (returnSteps.Count > 0)
                {
                    logger.LogInformation($"Camera {camera.Description}: no motion for {options.ReturnAfterSeconds.ToString(CultureInfo.InvariantCulture)} s, it goes back to its home position.");
                    Go(returnSteps, "goes back");
                    SendNextStep(now);
                    return true;
                }
            }
            return false;
        }

        private void Go(IEnumerable<string> urls, string activity)
        {
            steps.Clear();
            foreach (var url in urls)
            {
                steps.Enqueue(url);
            }
            stepNumber = 0;
            stepCount = steps.Count;
            this.activity = activity;
        }

        private void SendNextStep(DateTime now)
        {
            var url = steps.Dequeue();
            stepNumber++;
            moveEnd = now + moveTime;
            var description = $"Camera {camera.Description} {activity}{(stepCount > 1 ? $" (step {stepNumber} of {stepCount})" : String.Empty)}";
            _ = SendAsync(url, description);
        }

        /// <summary>The URL is never logged: it holds the password of the camera.</summary>
        private async Task SendAsync(string url, string description)
        {
            try
            {
                var error = await sendCommand(url).ConfigureAwait(false);
                if (error == null)
                {
                    logger.LogInformation($"{description}.");
                }
                else
                {
                    logger.LogWarning($"{description}: the command was not accepted. {error}");
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning($"{description}: the command cannot be sent. {ex.GetBaseException().Message}");
            }
        }
    }
}
