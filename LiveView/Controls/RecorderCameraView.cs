using Database.Models;
using Database.Services;
using Database.Services.PasswordHashers;
using LiveView.Core.Services.MotionRecording;
using LiveView.Recording;
using Mtf.LanguageService;
using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Controls
{
    /// <summary>
    /// Whether the recorder service runs and what it does with the camera, and the switches of the recording. They are in the settings file of the recorder (recorder.json),
    /// not in the database: the recorder works without LiveView, and it may be on another computer.
    /// </summary>
    public sealed class RecorderCameraView : UserControl
    {
        /// <summary>The recorder reads its settings again, connects to the camera and gets the first images in this time.</summary>
        private static readonly TimeSpan ApplyTime = TimeSpan.FromSeconds(3);

        private readonly RecorderLocator locator;
        private readonly Camera camera;
        private readonly bool mayChange;
        private readonly Label status;
        private readonly CheckBox record;
        private readonly CheckBox continuous;
        private readonly CheckBox sound;
        private bool canChange;

        /// <summary>What is turned on in the recorder; null when it does not know the camera.</summary>
        private RecorderCameraSwitches current;

        public RecorderCameraView(RecorderLocator locator, Camera camera, bool mayChange)
        {
            this.locator = locator;
            this.camera = camera;
            this.mayChange = mayChange;
            Size = new Size(860, 140);

            status = new Label { Name = "lblRecorderStatus", AutoSize = false, Location = new Point(0, 0), Size = new Size(Width, 62), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            record = CreateBox("chkRecord", "Record the motion of this camera", 0, status.Bottom + 4);
            continuous = CreateBox("chkContinuous", "Record everything, not only the motion (it needs much space)", 20, record.Bottom + 4);
            sound = CreateBox("chkSound", "Record its sound too (Foscam FI89xx, Maginon IPC and similar cameras, screens of an agent)", 20, continuous.Bottom + 4);
            record.CheckedChanged += (sender, e) => EnableBoxes();
            Controls.AddRange(new Control[] { status, record, continuous, sound });
            EnableBoxes();
        }

        private bool CanBeRecorded => CameraStreamReader.CanRead(CameraUrl.Resolve(camera.StreamUrl, camera));

        /// <summary>Asks the recorder, and shows its answer.</summary>
        public async Task LoadAsync()
        {
            canChange = false;
            EnableBoxes();
            status.Text = Lng.Elem("Checking the recorder service...");
            var answer = await Task.Run(() => locator.GetStatusAsync()).ConfigureAwait(true);
            if (IsDisposed)
            {
                return;
            }

            var cameraStatus = answer?.Cameras.FirstOrDefault(item => item.Id == camera.Id);
            ShowStatus(answer, cameraStatus);
            if (answer == null)
            {
                return;
            }

            current = cameraStatus?.Settings;
            record.Checked = current?.Record ?? cameraStatus?.Recorded ?? false;
            continuous.Checked = current?.Continuous ?? cameraStatus?.Continuous ?? false;
            sound.Checked = current?.Sound ?? cameraStatus?.ReceivingSound ?? false;
            canChange = mayChange && answer.CanChangeCameras && (cameraStatus != null || CanBeRecorded);
            EnableBoxes();
        }

        /// <summary>
        /// Sends the switches to the recorder when they were changed, and shows the new state. A camera that the recorder does not know is added to its settings with its stream URL and
        /// password. Returns null, or the reason why it cannot be done.
        /// </summary>
        public async Task<string> SaveAsync()
        {
            var settings = new RecorderCameraSettings { Record = record.Checked, Continuous = record.Checked && continuous.Checked, Sound = record.Checked && sound.Checked };
            if (current != null && !settings.Record)
            {
                // They are kept in the recorder for the time when it is turned on again.
                settings.Continuous = current.Continuous;
                settings.Sound = current.Sound;
            }

            if (!canChange || (settings.Record == (current?.Record ?? false) && settings.Continuous == (current?.Continuous ?? false) && settings.Sound == (current?.Sound ?? false)))
            {
                return null;
            }

            if (current == null)
            {
                settings.Name = camera.CameraName;
                settings.Url = CameraUrl.Resolve(camera.StreamUrl, camera);
                settings.UserName = camera.Username;
                settings.Password = CameraPasswordCryptor.PasswordDecrypt(camera.EncryptedPassword);
            }

            canChange = false;
            EnableBoxes();
            var error = await Task.Run(() => locator.ChangeCameraAsync(camera.Id, settings)).ConfigureAwait(true);
            if (IsDisposed)
            {
                return error;
            }

            if (error == null)
            {
                status.Text = Lng.Elem("Checking the recorder service...");
                await Task.Delay(ApplyTime).ConfigureAwait(true);
            }

            if (!IsDisposed)
            {
                await LoadAsync().ConfigureAwait(true);
            }

            return error;
        }

        private static CheckBox CreateBox(string name, string text, int left, int top)
        {
            return new CheckBox { Name = name, Text = Lng.Elem(text), AutoSize = true, Location = new Point(3 + left, top) };
        }

        private void EnableBoxes()
        {
            record.Enabled = canChange;
            continuous.Enabled = sound.Enabled = canChange && record.Checked;
        }

        private void ShowStatus(RecorderStatus answer, RecorderCameraStatus cameraStatus)
        {
            if (answer == null)
            {
                status.ForeColor = Color.DarkRed;
                status.Text = locator.Find() == null
                    ? Lng.Elem("The recorder service (LiveViewRecorder) does not run: nothing is recorded, the camera windows connect to the cameras themselves.")
                    : Lng.Elem("The recorder service is set or registered, but it does not answer.");
                return;
            }

            if (cameraStatus == null)
            {
                status.ForeColor = Color.DarkOrange;
                status.Text = $"{Lng.Elem("The recorder service runs on")} {answer.MachineName}, {Lng.Elem("but this camera is not in its settings, so it is not recorded and the camera windows connect to it themselves.")}"
                    + (CanBeRecorded ? String.Empty : $" {Lng.Elem("Only a camera with an HTTP(S) MJPEG or an RTSP stream can be recorded.")}")
                    + GetOldRecorderText(answer);
                return;
            }

            var receiving = cameraStatus.Receiving ? Lng.Elem("it receives the images of the camera") : Lng.Elem("it does not receive images from the camera now");
            status.ForeColor = cameraStatus.Recorded && !cameraStatus.Receiving ? Color.DarkRed : Color.DarkGreen;
            status.Text = (cameraStatus.Recorded
                ? $"{Lng.Elem("The recorder service on")} {answer.MachineName} {Lng.Elem(cameraStatus.Continuous ? "records this camera continuously" : "records this camera")}{(cameraStatus.ReceivingSound ? $" ({Lng.Elem("with sound")})" : String.Empty)}, {receiving}. {Lng.Elem("The images are saved to")} {cameraStatus.Folder}, {Lng.Elem("saved since its start")}: {cameraStatus.SavedImages} {Lng.Elem("images")}, {cameraStatus.SavedVideos} {Lng.Elem("videos")}."
                : $"{Lng.Elem("The recorder service on")} {answer.MachineName} {Lng.Elem("does not record this camera, it only serves its stream to the camera windows")} ({Lng.Elem("viewers")}: {cameraStatus.Viewers}).")
                + GetOldRecorderText(answer);
        }

        private static string GetOldRecorderText(RecorderStatus answer)
        {
            return answer.CanChangeCameras ? String.Empty : $" {Lng.Elem("The recorder service is older than LiveView: update it to change the recording here.")}";
        }
    }
}
