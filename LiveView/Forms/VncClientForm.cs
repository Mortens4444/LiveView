using LiveView.Core.Services;
using Mtf.Network;
using Mtf.Network.Enums;
using Mtf.Network.EventArg;
using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Forms;

namespace LiveView.Forms
{
    public partial class VncClientForm : Form
    {
        private readonly VncClient vncClient;

        /// <summary>The last image of the remote screen that is not shown yet.</summary>
        private Image arrivedFrame;

        public VncClientForm(string ipOrHostname, ushort port, string password)
        {
            InitializeComponent();
            DoubleBuffered = true;
            vncClient = new VncClient(ipOrHostname, port, password);
            vncClient.ErrorOccurred += VncClient_ErrorOccurred;
            vncClient.FrameArrived += VncClient_FrameArrived;
            vncClient.Start();
            //ClientSize = new Size(width, height);
        }

        private void VncClient_FrameArrived(object sender, FrameArrivedEventArgs e)
        {
            var frame = (Image)e.Frame.Clone();
            e.Frame.Dispose();

            // Shown on the thread of the form, because the previous image can be disposed only when the form does not paint it.
            // An image that could not be shown until now is replaced by the newer one.
            var skippedFrame = Interlocked.Exchange(ref arrivedFrame, frame);
            skippedFrame?.Dispose();
            if (skippedFrame == null && IsHandleCreated)
            {
                try
                {
                    BeginInvoke((Action)ShowArrivedFrame);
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
                var previousFrame = BackgroundImage;
                BackgroundImage = frame;
                previousFrame?.Dispose();
            }
        }

        private void VncClient_ErrorOccurred(object sender, ExceptionEventArgs e)
        {
            ExceptionBox.Show(e.Exception);
        }

        private void VncClientForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            vncClient.FrameArrived -= VncClient_FrameArrived;
            vncClient.ErrorOccurred -= VncClient_ErrorOccurred;
            vncClient.Dispose();
            Interlocked.Exchange(ref arrivedFrame, null)?.Dispose();
        }

        private void VncClientForm_KeyPress(object sender, KeyPressEventArgs e)
        {
            Send($"{VncCommand.KeyPressed} {e.KeyChar}");
        }

        private void VncClient_MouseMove(object sender, MouseEventArgs e)
        {
            // The image fills the form: a point of the form is not the same point of the remote screen.
            var screenSize = BackgroundImage?.Size ?? ClientSize;
            var location = GetScreenLocation(e.Location, ClientSize, screenSize);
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
