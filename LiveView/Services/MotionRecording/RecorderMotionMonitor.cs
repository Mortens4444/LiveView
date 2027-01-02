using Database.Interfaces;
using Database.Models;
using LiveView.Core.Services;
using LiveView.Core.Services.MotionRecording;
using LiveView.Forms;
using LiveView.Recording;
using Microsoft.Extensions.Logging;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;

namespace LiveView.Services.MotionRecording
{
    /// <summary>
    /// Asks the recorder service several times a second whether there is motion on its recorded cameras, and shows such a camera in a <see cref="MotionWindow"/>
    /// until <see cref="CloseDelay"/> after the end of the motion. A popup the user closes comes back only at the next motion.
    /// A camera that is open in full screen gets no popup: it would cover the same picture with a delayed one, for example while the user moves the camera.
    /// While no camera is open in full screen, the joystick and the PTZ buttons of the Control Center move the camera of the topmost popup (see <see cref="MotionPopupPtz"/>).
    /// Only the cameras whose <see cref="Camera.MotionPopup"/> is set (Camera properties, Motion recording tab) and the logged in user may view are shown. Everything runs on the UI thread, except the queries of the recorder.
    /// </summary>
    public sealed class RecorderMotionMonitor : IDisposable
    {
        /// <summary>Short: the popup should open while there is still something to see.</summary>
        private const int PollIntervalInMs = 300;

        /// <summary>The motions often follow each other in a few seconds: the popup should not close and open again between them.</summary>
        private static readonly TimeSpan CloseDelay = TimeSpan.FromSeconds(10);

        private readonly ICameraRepository cameraRepository;
        private readonly PermissionManager<User> permissionManager;
        private readonly Func<Rectangle> getWindowBounds;
        private readonly Func<int, bool> isOpenInFullScreen;
        private readonly MotionPopupPtz popupPtz;
        private readonly ILogger logger;
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = PollIntervalInMs };
        private readonly RecorderMotionTracker tracker = new RecorderMotionTracker();
        private readonly Dictionary<int, OpenPopup> popups = new Dictionary<int, OpenPopup>();

        /// <summary>When the last popup of the camera was closed.</summary>
        private readonly Dictionary<int, DateTime> closedPopups = new Dictionary<int, DateTime>();
        private bool polling;
        private bool disposed;
        private string lastError;

        /// <param name="getWindowBounds">Where a full screen camera window opens now; asked at every new popup.</param>
        /// <param name="isOpenInFullScreen">Whether the camera (by its id) is open in full screen on this computer now.</param>
        /// <param name="popupPtz">It is told which popups are seen, and which of them is the topmost one.</param>
        public RecorderMotionMonitor(ICameraRepository cameraRepository, PermissionManager<User> permissionManager, Func<Rectangle> getWindowBounds, Func<int, bool> isOpenInFullScreen, MotionPopupPtz popupPtz, ILogger logger)
        {
            this.cameraRepository = cameraRepository ?? throw new ArgumentNullException(nameof(cameraRepository));
            this.permissionManager = permissionManager ?? throw new ArgumentNullException(nameof(permissionManager));
            this.getWindowBounds = getWindowBounds ?? throw new ArgumentNullException(nameof(getWindowBounds));
            this.isOpenInFullScreen = isOpenInFullScreen ?? throw new ArgumentNullException(nameof(isOpenInFullScreen));
            this.popupPtz = popupPtz ?? throw new ArgumentNullException(nameof(popupPtz));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            timer.Tick += Timer_Tick;
        }

        /// <summary>Call it on the UI thread.</summary>
        public void Start()
        {
            timer.Start();
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            timer.Dispose();
            CloseAll();
        }

        private async void Timer_Tick(object sender, EventArgs e)
        {
            if (polling)
            {
                return;
            }

            polling = true;
            try
            {
                await PollAsync();
                lastError = null;
            }
            catch (Exception ex)
            {
                // Logged once, not every second.
                if (lastError != ex.Message)
                {
                    lastError = ex.Message;
                    logger.LogError(ex, "The motion of the recorded cameras cannot be shown.");
                }
            }
            finally
            {
                polling = false;
            }
        }

        private async Task PollAsync()
        {
            if (permissionManager.CurrentUser == null)
            {
                tracker.Reset();
                CloseAll();
                return;
            }

            // The search of the recorder reads the database and a file: not on the UI thread.
            var status = await Task.Run(() => RecorderLocator.Default.GetStatusAsync());
            if (disposed || permissionManager.CurrentUser == null)
            {
                return;
            }

            var now = DateTime.UtcNow;
            foreach (var cameraStatus in status?.Cameras.Where(item => item.Motion) ?? Enumerable.Empty<RecorderCameraStatus>())
            {
                if (popups.TryGetValue(cameraStatus.Id, out var popup))
                {
                    popup.LastMotionUtc = now;
                }
            }

            foreach (var cameraStatus in tracker.Update(status))
            {
                ShowPopup(cameraStatus.Id, status.CanReplay, now);
            }

            foreach (var popup in popups.Values.Where(item => now - item.LastMotionUtc > CloseDelay || !MayView(item.Camera) || isOpenInFullScreen(item.Camera.Id)).ToList())
            {
                popup.Form.Close();
            }
        }

        private void ShowPopup(int cameraId, bool replay, DateTime now)
        {
            if (popups.TryGetValue(cameraId, out var open))
            {
                open.LastMotionUtc = now;
                return;
            }

            // The id in recorder.json is the id of the camera in LiveView; an unknown one has no permissions, so it is not shown.
            // Read at every new motion: a change of the camera's popup setting counts from its next motion.
            var camera = cameraRepository.Select(cameraId);
            if (camera == null || !camera.MotionPopup || !MayView(camera) || isOpenInFullScreen(cameraId))
            {
                return;
            }

            // The popup starts with the seconds before it opened (the motion that opened it), then catches up with the live image.
            // Not when these were seen in the previous popup.
            replay &= !closedPopups.TryGetValue(cameraId, out var closed) || now - closed > CameraStreamServer.ReplayDuration;
            var source = RecorderLocator.Default.GetStreamSource(cameraId, replay);
            if (source == null)
            {
                return;
            }

            var form = new MotionWindow(camera.CameraName, source, getWindowBounds());
            popups[cameraId] = new OpenPopup(camera, form) { LastMotionUtc = now };
            form.Shown += (sender, e) => ShowPopupsToPtz();
            form.Activated += (sender, e) => ShowPopupsToPtz();
            form.FormClosed += (sender, e) =>
            {
                popups.Remove(cameraId);
                closedPopups[cameraId] = DateTime.UtcNow;
                ShowPopupsToPtz();
            };
            form.Open();
        }

        /// <summary>
        /// Which popups are seen, and in which order they cover each other. It changes when a popup appears (only with its first image, so the newest popup
        /// is not always the topmost one), when the user clicks on one (for example on a popup of another display), and when one is closed.
        /// The order is asked from Windows: the popups appear without taking the focus, so it is not known here which of them got above the others.
        /// </summary>
        private void ShowPopupsToPtz()
        {
            var visible = popups.Values.Where(popup => popup.Form.Visible).ToDictionary(popup => popup.Form.Handle);
            popupPtz.SetPopups(WinAPI.SortBottomToTop(visible.Keys).Select(handle => visible[handle].Camera).ToList());
        }

        private bool MayView(Camera camera)
        {
            return permissionManager.HasCameraPermission(camera.PermissionCamera) == AccessResult.Allowed;
        }

        private void CloseAll()
        {
            foreach (var popup in popups.Values.ToList())
            {
                popup.Form.Close();
            }
        }

        private sealed class OpenPopup
        {
            public OpenPopup(Camera camera, MotionWindow form)
            {
                Camera = camera;
                Form = form;
            }

            public Camera Camera { get; }

            public MotionWindow Form { get; }

            public DateTime LastMotionUtc { get; set; }
        }
    }
}
