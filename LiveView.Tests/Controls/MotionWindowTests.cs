using LiveView.Core.Services.MotionRecording;
using LiveView.Forms;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Tests.Controls
{
    /// <summary>The window of a motion with a small MJPEG server, outside of the screen.</summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class MotionWindowTests
    {
        private readonly List<string> requests = new List<string>();
        private ManualResetEventSlim sendImage;
        private ManualResetEventSlim closeStream;
        private TcpListener listener;
        private MotionWindow window;

        [SetUp]
        public void SetUp()
        {
            requests.Clear();
            sendImage = new ManualResetEventSlim();
            closeStream = new ManualResetEventSlim();
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            _ = Task.Run(ServeAsync);
            var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/camera/1";
            window = new MotionWindow("Gate", new RecorderStreamSource { Url = url + "/replay", LiveUrl = url }, new Rectangle(-9000, -9000, 320, 240));
        }

        [TearDown]
        public void TearDown()
        {
            sendImage.Set();
            closeStream.Set();
            window.Dispose();
            listener.Dispose();
            sendImage.Dispose();
            closeStream.Dispose();
        }

        [Test]
        public void ItAppearsWithItsFirstImageAndIsNotReplayedAgainAfterALostConnection()
        {
            window.Open();
            Wait(() => GetRequests().Length == 1);
            Pump(300);
            Assert.That(window.Visible, Is.False, "there is no image yet");

            sendImage.Set();
            Wait(() => window.Visible);
            Assert.That(((PictureBox)window.Controls["videoWindow"]).Image, Is.Not.Null);

            closeStream.Set();
            Wait(() => GetRequests().Length > 1);
            Assert.That(GetRequests()[..2], Is.EqualTo(new[] { "/camera/1/replay", "/camera/1" }));
        }

        [Test]
        public void ItCanBeClosedBeforeItAppears()
        {
            var closed = false;
            window.FormClosed += (sender, e) => closed = true;
            window.Open();
            Wait(() => GetRequests().Length == 1);

            window.Close();
            sendImage.Set();
            Pump(300);

            Assert.That((closed, window.IsDisposed, window.Visible), Is.EqualTo((true, true, false)));
        }

        private async Task ServeAsync()
        {
            byte[] jpeg;
            using (var bitmap = new Bitmap(32, 24))
            using (var stream = new MemoryStream())
            {
                bitmap.Save(stream, ImageFormat.Jpeg);
                jpeg = stream.ToArray();
            }

            try
            {
                while (true)
                {
                    using (var client = await listener.AcceptTcpClientAsync())
                    using (var stream = client.GetStream())
                    using (var reader = new StreamReader(stream))
                    {
                        var request = await reader.ReadLineAsync();
                        lock (requests)
                        {
                            requests.Add(request.Split(' ')[1]);
                        }

                        await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: multipart/x-mixed-replace; boundary=b\r\nConnection: close\r\n\r\n"));
                        sendImage.Wait();
                        for (var i = 0; i < 2; i++)
                        {
                            await stream.WriteAsync(Encoding.ASCII.GetBytes($"--b\r\nContent-Type: image/jpeg\r\nContent-Length: {jpeg.Length}\r\n\r\n"));
                            await stream.WriteAsync(jpeg);
                            await stream.WriteAsync(Encoding.ASCII.GetBytes("\r\n"));
                        }

                        closeStream.Wait();
                    }
                }
            }
            catch (Exception ex) when (ex is SocketException || ex is ObjectDisposedException || ex is IOException || ex is InvalidOperationException)
            {
                // The test is over.
            }
        }

        private string[] GetRequests()
        {
            lock (requests)
            {
                return requests.ToArray();
            }
        }

        private static void Wait(Func<bool> condition)
        {
            var clock = Stopwatch.StartNew();
            while (!condition())
            {
                Assert.That(clock.Elapsed, Is.LessThan(TimeSpan.FromSeconds(10)));
                Pump(10);
            }
        }

        private static void Pump(int milliseconds)
        {
            for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < milliseconds;)
            {
                Application.DoEvents();
                Thread.Sleep(5);
            }
        }
    }
}
