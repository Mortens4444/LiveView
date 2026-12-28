using LiveView.Core.Services;
using LiveView.Core.Services.Net;
using LiveView.Recording;
using LiveView.Services;
using Microsoft.Extensions.Logging;
using Mtf.LanguageService;
using Mtf.Network;
using Mtf.Network.Enums;
using Mtf.Network.EventArg;
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Forms;

namespace LiveView.Forms
{
    /// <summary>
    /// The screen of a remote computer. The keys and the mouse go to that computer, so no control here may take the keyboard: the tool strip and the picture
    /// cannot be selected.
    /// </summary>
    public partial class VncClientForm : Form
    {
        private static readonly Icon WindowIcon = Icon.FromHandle(Properties.Resources.vnc.GetHicon());

        private readonly VncClient vncClient;
        private readonly string host;
        private readonly ushort port;
        private readonly string password;
        private readonly ILogger<VncClientForm> logger;

        /// <summary>Null while nothing is recorded. The thread of the client writes the frames into it.</summary>
        private VncRecorder recorder;

        /// <summary>The last image of the remote screen that is not shown yet.</summary>
        private Image arrivedFrame;

        public VncClientForm(string ipOrHostname, ushort port, string password, ILogger<VncClientForm> logger)
        {
            InitializeComponent();
            host = ipOrHostname;
            this.port = port;
            this.password = password;
            this.logger = logger;
            ShowRecordButton(false);
            Icon = WindowIcon;
            Text = $"{Lng.Elem("VNC client")} - {ipOrHostname}:{port}";
            vncClient = new VncClient(ipOrHostname, port, password);
            vncClient.ErrorOccurred += VncClient_ErrorOccurred;
            vncClient.FrameArrived += VncClient_FrameArrived;
            vncClient.Start();
            Globals.VncClients[this] = $"{ipOrHostname}:{port}";
        }

        private void VncClient_FrameArrived(object sender, FrameArrivedEventArgs e)
        {
            // Before the frame is shown: the form may dispose it any time after that.
            Record(e.Frame);

            var frame = (Image)e.Frame.Clone();
            e.Frame.Dispose();

            // Shown on the thread of the form, because the previous image can be disposed only when the form does not paint it.
            // An image that could not be shown until now is replaced by the newer one.
            var skippedFrame = Interlocked.Exchange(ref arrivedFrame, frame);
            skippedFrame?.Dispose();
            if (skippedFrame == null)
            {
                RunOnForm(ShowArrivedFrame);
            }
        }

        private void RunOnForm(Action action)
        {
            if (IsHandleCreated)
            {
                try
                {
                    BeginInvoke(action);
                }
                catch (InvalidOperationException)
                {
                    // The form has been closed meanwhile.
                }
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ShowArrivedFrame();
        }

        private void ShowArrivedFrame()
        {
            var frame = Interlocked.Exchange(ref arrivedFrame, null);
            if (frame != null)
            {
                var previousFrame = pbScreen.Image;
                pbScreen.Image = frame;
                previousFrame?.Dispose();
            }

            var current = recorder;
            if (current?.FilePath != null)
            {
                tslRecording.Text = $"{Path.GetFileName(current.FilePath)}  {current.Duration:hh\\:mm\\:ss}";
            }
        }

        private void TsbRecord_Click(object sender, EventArgs e)
        {
            var current = Interlocked.Exchange(ref recorder, null);
            if (current != null)
            {
                ShowRecordingEnd(current, Finish(current));
                return;
            }

            ShowRecordButton(true);
            tslRecording.IsLink = false;
            tslRecording.Text = String.Empty;
            Volatile.Write(ref recorder, CreateRecorder());
        }

        /// <summary>With the sound of the remote computer when its agent shares it.</summary>
        private VncRecorder CreateRecorder()
        {
            var result = new VncRecorder(VncRecorder.DefaultFolder, host);
            var soundPort = Globals.GetVncSoundPort(host, port);
            if (soundPort != 0)
            {
                var address = new UriBuilder(Uri.UriSchemeHttp, host.Trim(), soundPort, ScreenSoundReader.Path).Uri;
                result.RecordSound(received => new ScreenSoundReader(address, VncSound.UserName, VncSound.GetPassword(password), $"the screen of {host}", received, logger));
            }
            return result;
        }

        /// <summary>Shows the finished video in its folder.</summary>
        private void TslRecording_Click(object sender, EventArgs e)
        {
            if (tslRecording.IsLink && tslRecording.Tag is string path)
            {
                try
                {
                    using (Process.Start("explorer.exe", $"/select,\"{path}\""))
                    {
                    }
                }
                catch (Exception ex)
                {
                    ExceptionBox.Show(ex);
                }
            }
        }

        private void Record(Image frame)
        {
            var current = Volatile.Read(ref recorder);
            try
            {
                current?.Write(frame);
            }
            catch (Exception ex)
            {
                // E.g. the disk is full: the recording ends, what was written until now is kept.
                if (Interlocked.CompareExchange(ref recorder, null, current) == current)
                {
                    _ = Finish(current);
                    RunOnForm(() => ShowRecordingEnd(current, ex));
                }
            }
        }

        /// <summary>Null when the video is finished. Otherwise the file keeps its .part extension.</summary>
        private static Exception Finish(VncRecorder finished)
        {
            try
            {
                finished.Dispose();
                return null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return ex;
            }
        }

        private void ShowRecordingEnd(VncRecorder finished, Exception error)
        {
            ShowRecordButton(false);
            var isSaved = File.Exists(finished.FilePath);
            tslRecording.Text = isSaved ? finished.FilePath : String.Empty;
            tslRecording.Tag = finished.FilePath;
            tslRecording.IsLink = isSaved;
            if (error != null)
            {
                ExceptionBox.Show(Lng.Elem("The recording has stopped."), error);
            }
        }

        private void ShowRecordButton(bool isRecording)
        {
            tsbRecord.Text = isRecording ? Lng.Elem("Stop recording") : Lng.Elem("Start recording");
            tsbRecord.ForeColor = isRecording ? Color.Red : SystemColors.ControlText;
        }

        private void VncClient_ErrorOccurred(object sender, ExceptionEventArgs e)
        {
            ExceptionBox.Show(e.Exception);
        }

        private void VncClientForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            Globals.VncClients.TryRemove(this, out _);
            vncClient.FrameArrived -= VncClient_FrameArrived;
            vncClient.ErrorOccurred -= VncClient_ErrorOccurred;
            vncClient.Dispose();
            Interlocked.Exchange(ref arrivedFrame, null)?.Dispose();

            var current = Interlocked.Exchange(ref recorder, null);
            var error = current == null ? null : Finish(current);
            if (error != null)
            {
                ExceptionBox.Show(error);
            }
        }

        private void VncClientForm_KeyPress(object sender, KeyPressEventArgs e)
        {
            Send($"{VncCommand.KeyPressed} {e.KeyChar}");
        }

        private void VncClient_MouseMove(object sender, MouseEventArgs e)
        {
            // The image fills the picture box: a point of it is not the same point of the remote screen.
            var screenSize = pbScreen.Image?.Size ?? pbScreen.ClientSize;
            var location = GetScreenLocation(e.Location, pbScreen.ClientSize, screenSize);
            Send($"{VncCommand.MouseMove} {location.X} {location.Y}");
        }

        public static Point GetScreenLocation(Point location, Size clientSize, Size screenSize)
        {
            return clientSize.Width <= 0 || clientSize.Height <= 0 ? location :
                new Point((int)((long)location.X * screenSize.Width / clientSize.Width), (int)((long)location.Y * screenSize.Height / clientSize.Height));
        }

        // Windows makes the clicks and the double clicks of the remote computer from these two.
        private void VncClient_MouseDown(object sender, MouseEventArgs e)
        {
            SendMouseEvent(VncCommand.MouseDown, e);
        }

        private void VncClient_MouseUp(object sender, MouseEventArgs e)
        {
            SendMouseEvent(VncCommand.MouseUp, e);
        }

        private void VncClient_Wheel(object sender, MouseEventArgs e)
        {
            Send($"{VncCommand.Scroll} {e.Delta}");
        }

        private void SendMouseEvent(string eventType, MouseEventArgs e)
        {
            var button = Get(e.Button);
            Send($"{eventType} {button}");
        }

        private void Send(string message, [CallerMemberName] string callerFunction = "")
        {
            try
            {
                vncClient.Send(message);
            }
            catch (Exception ex)
            {
                ExceptionBox.Show(callerFunction, ex);
            }
        }

        private int Get(MouseButtons mouseButton)
        {
            switch (mouseButton)
            {
                case MouseButtons.Left:
                    return 0;
                case MouseButtons.Middle:
                    return 1;
                case MouseButtons.Right:
                    return 2;
            }
            return -1;
        }
    }
}
