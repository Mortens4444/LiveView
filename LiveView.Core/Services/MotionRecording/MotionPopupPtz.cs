using Database.Enums;
using Database.Models;
using Database.Services;
using LiveView.Core.Enums.Network;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LiveView.Core.Services.MotionRecording
{
    /// <summary>
    /// Moves the camera of the topmost motion popup while no camera is shown in full screen: the joystick and the PTZ buttons of the Control Center
    /// have no camera window then that would send their commands to a camera. The commands are the custom commands of the camera, like in a full screen window.
    /// A camera that is left moving (its popup is closed, another popup comes above it, or a camera is opened in full screen) is stopped:
    /// the stop of the joystick would not reach it any more.
    /// Thread safe: the popups change on the UI thread, the commands come on the polling thread of the joystick too.
    /// </summary>
    public sealed class MotionPopupPtz
    {
        private readonly Func<Camera, IEnumerable<CameraFunction>> getFunctions;
        private readonly Func<Camera, Action<string>> createSender;
        private readonly Func<CameraFunctionType, bool> mayUse;
        private readonly object sync = new object();

        /// <summary>The cameras of the popups that are seen; the last one is the topmost.</summary>
        private readonly List<Target> targets = new List<Target>();

        /// <summary>The camera that got a move and no stop yet: null or the last of <see cref="targets"/>.</summary>
        private Target moving;

        /// <param name="getFunctions">The custom commands of a camera. Asked at the first command of a popup, so a change of them counts from the next popup of the camera.</param>
        /// <param name="createSender">Creates what sends the URL of a command to the camera in the background. Every camera has its own: a command of one must not wait for (or replace) a command of another.</param>
        /// <param name="mayUse">Whether the user may send the command. Not asked about a stop: only a camera that was moved from here is stopped.</param>
        public MotionPopupPtz(Func<Camera, IEnumerable<CameraFunction>> getFunctions, Func<Camera, Action<string>> createSender, Func<CameraFunctionType, bool> mayUse)
        {
            this.getFunctions = getFunctions ?? throw new ArgumentNullException(nameof(getFunctions));
            this.createSender = createSender ?? throw new ArgumentNullException(nameof(createSender));
            this.mayUse = mayUse ?? throw new ArgumentNullException(nameof(mayUse));
        }

        /// <summary>Call it whenever a popup appears, is closed, or gets above the others.</summary>
        /// <param name="cameras">The cameras of the popups that are seen now, from the lowest popup to the topmost one.</param>
        public void SetPopups(IEnumerable<Camera> cameras)
        {
            if (cameras == null)
            {
                throw new ArgumentNullException(nameof(cameras));
            }

            lock (sync)
            {
                // A popup that stays keeps its commands and its sender.
                var shown = cameras.Select(camera => targets.FirstOrDefault(item => item.Camera.Id == camera.Id) ?? new Target(camera)).ToList();
                targets.Clear();
                targets.AddRange(shown);
                StopMovingUnless(targets.LastOrDefault());
            }
        }

        /// <summary>The commands go to a full screen camera now.</summary>
        public void Release()
        {
            lock (sync)
            {
                StopMovingUnless(null);
            }
        }

        /// <summary>
        /// Sends a PTZ <see cref="NetworkCommand"/> to the camera of the topmost popup. Returns false when there is no popup or the message is not a PTZ command.
        /// Nothing is sent when the camera has no custom command for it (for example it cannot move), or the user must not use it.
        /// </summary>
        public bool Send(string message)
        {
            if (!PtzPermission.TryGetFunction(message, out var function))
            {
                return false;
            }

            lock (sync)
            {
                var target = targets.LastOrDefault();
                if (target == null)
                {
                    return false;
                }

                if (function == CameraFunctionType.PTZ_Stop)
                {
                    // Only after a move from here: a stop also stops a camera that is on its way to a preset.
                    StopMovingUnless(null);
                    return true;
                }

                var url = mayUse(function) ? GetUrl(target, function) : null;
                if (url != null)
                {
                    target.Send(url);
                    if (function != CameraFunctionType.PTZ_Load_Preset_0)
                    {
                        moving = target;
                    }
                }

                return true;
            }
        }

        private void StopMovingUnless(Target target)
        {
            if (moving == null || moving == target)
            {
                return;
            }

            var url = GetUrl(moving, CameraFunctionType.PTZ_Stop);
            if (url != null)
            {
                moving.Send(url);
            }

            moving = null;
        }

        /// <summary>The URL holds the username and the password of the camera: it must not be shown or logged.</summary>
        private string GetUrl(Target target, CameraFunctionType function)
        {
            if (target.Urls == null)
            {
                target.Urls = new Dictionary<CameraFunctionType, string>();
                foreach (var cameraFunction in getFunctions(target.Camera) ?? Enumerable.Empty<CameraFunction>())
                {
                    if (!String.IsNullOrWhiteSpace(cameraFunction.FunctionCallback) && !target.Urls.ContainsKey(cameraFunction.FunctionId))
                    {
                        target.Urls.Add(cameraFunction.FunctionId, CameraUrl.Resolve(cameraFunction.FunctionCallback, target.Camera));
                    }
                }

                target.Send = createSender(target.Camera);
            }

            return target.Urls.TryGetValue(function, out var url) ? url : null;
        }

        private sealed class Target
        {
            public Target(Camera camera)
            {
                Camera = camera;
            }

            public Camera Camera { get; }

            public Dictionary<CameraFunctionType, string> Urls { get; set; }

            public Action<string> Send { get; set; }
        }
    }
}
