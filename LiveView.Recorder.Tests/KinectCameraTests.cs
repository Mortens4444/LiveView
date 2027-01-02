using LiveView.Recording;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using SkiaSharp;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace LiveView.Recorder.Tests
{
    /// <summary>No sensor is needed: the tests of the service have a made-up one.</summary>
    [TestFixture]
    public class KinectCameraTests
    {
        [TestCase("kinect://color", true)]
        [TestCase(" Kinect://Color/ ", true)]
        [TestCase("kinect://depth", false)]
        [TestCase("http://192.0.2.1/color", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void TheUrlOfTheKinect(string url, bool expected)
        {
            Assert.That(KinectCamera.IsKinect(url), Is.EqualTo(expected));
        }

        [Test]
        public void TheMirrorImageOfTheSensorIsTurnedBack()
        {
            const int width = 64;
            const int height = 32;
            var pixels = new byte[width * height * 4];
            for (var i = 0; i < width * height; i++)
            {
                // Blue on the left, red on the right; the unused byte stays 0.
                pixels[i * 4 + (i % width < width / 2 ? 0 : 2)] = 255;
            }

            using (var image = SKBitmap.Decode(KinectColorCamera.ToJpeg(pixels, width, height)))
            {
                var left = image.GetPixel(8, 16);
                var right = image.GetPixel(width - 8, 16);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That((image.Width, image.Height), Is.EqualTo((width, height)));
                    Assert.That(left.Red, Is.GreaterThan(200));
                    Assert.That(left.Blue, Is.LessThan(50));
                    Assert.That(right.Blue, Is.GreaterThan(200));
                    Assert.That(right.Red, Is.LessThan(50));
                }
            }
        }

        [Test]
        public void TheReasonOfAnErrorIsReadable()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(KinectColorCamera.GetReason(unchecked((int)0x83010009)), Is.EqualTo("another program uses it"));
                Assert.That(KinectColorCamera.GetReason(unchecked((int)0x80004005)), Does.StartWith("another program may use it").And.EndsWith("0x80004005"));
                Assert.That(KinectColorCamera.GetReason(unchecked((int)0x83010005)), Is.EqualTo("error 0x83010005"));
            }
        }

        /// <summary>The Kinect runtime can hang at its end: the process is ended, whatever it does.</summary>
        [Test]
        public void TheProcessOfTheKinectSendsItsImagesAndIsEnded()
        {
            using (var kinect = CreateProcess("Send 79 @(); Send 74 @(1,2,3); Write-Id; Start-Sleep 60"))
            {
                kinect.Open();
                var image = Read(kinect);
                // The second image holds the id of the process.
                var id = BitConverter.ToInt32(Read(kinect));
                using (var process = Process.GetProcessById(id))
                {
                    Assert.That(image, Is.EqualTo(new byte[] { 1, 2, 3 }));
                    Assert.That(kinect.Read(TimeSpan.FromMilliseconds(50)), Is.Null, "no image yet");

                    var stopwatch = Stopwatch.StartNew();
                    kinect.Dispose();

                    Assert.That(process.WaitForExit(0), Is.True);
                    Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(5)));
                }
            }
        }

        [TestCase("Send 69 ([Text.Encoding]::UTF8.GetBytes('another program uses it')); Start-Sleep 60", "another program uses it")]
        [TestCase("Send 79 @(); exit 3", "ended unexpectedly")]
        [TestCase("Send 1 @(); Start-Sleep 60", "unexpected answer")]
        [TestCase("Start-Sleep 60", "does not answer")]
        public void AFaultOfTheProcessIsAnOutage(string script, string expected)
        {
            using (var kinect = CreateProcess(script, script == "Start-Sleep 60" ? 1 : 30))
            {
                var error = Assert.Throws<IOException>(() =>
                {
                    kinect.Open();
                    _ = Read(kinect);
                });

                Assert.That(error.Message, Does.Contain(expected));
            }

            // The sensor is free for the next one.
            using (var next = CreateProcess("Send 79 @(); Start-Sleep 60"))
            {
                Assert.That(next.Open, Throws.Nothing);
            }
        }

        [Test]
        public void TheKinectIsRecordedAndClosedAtTheEnd()
        {
            var kinect = new TestKinect();
            using (var service = new MotionRecordingService(options => new NoMotionMeter(), NullLogger.Instance, null, () => kinect))
            {
                service.Start(Settings());

                Assert.That(() => service.Streams.Single().LastImageTime, Is.Not.Null.After(5000, 20));
                Assert.That(service.Streams.Single().Recorder, Is.Not.Null);
                Assert.That(kinect.IsDisposed, Is.False);
            }

            Assert.That(() => kinect.IsDisposed, Is.True.After(5000, 20));
        }

        [Test]
        public void AKinectThatCannotBeOpenedIsOnlyAnOutage()
        {
            var kinect = new TestKinect { Error = new IOException("another program uses it") };
            using (var service = new MotionRecordingService(options => new NoMotionMeter(), NullLogger.Instance, null, () => kinect))
            {
                service.Start(Settings());

                Assert.That(() => kinect.IsDisposed, Is.True.After(5000, 20));
                Assert.That(service.Streams.Single().LastImageTime, Is.Null);
            }
        }

        [Test]
        public void LiveViewCanAddItToTheSettings()
        {
            var json = RecorderSettingsEditor.SetCamera("{}", 7, new RecorderCameraSettings { Name = "Kinect", Url = KinectCamera.Url, Record = true });

            var camera = RecorderSettings.Parse(json).Cameras.Single();
            Assert.That((camera.Id, camera.Url, camera.Record), Is.EqualTo((7, KinectCamera.Url, true)));
        }

        /// <param name="script">What the process does instead of reading a Kinect. Send: a packet; Write-Id: an image that holds the process id.</param>
        private static KinectProcess CreateProcess(string script, int openSeconds = 30)
        {
            const string functions = "$o=[Console]::OpenStandardOutput(); function Send($kind,$content){ $b=[byte[]]@($kind)+[BitConverter]::GetBytes([int]$content.Count)+[byte[]]$content; $o.Write($b,0,$b.Length); $o.Flush() }; function Write-Id { Send 74 ([BitConverter]::GetBytes([int]$PID)) }; ";
            return new KinectProcess(() =>
            {
                var startInfo = new ProcessStartInfo("powershell.exe");
                foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-Command", functions + script })
                {
                    startInfo.ArgumentList.Add(argument);
                }

                return startInfo;
            }, TimeSpan.FromSeconds(openSeconds));
        }

        private static byte[] Read(KinectProcess kinect)
        {
            return kinect.Read(TimeSpan.FromSeconds(20));
        }

        private static RecorderSettings Settings()
        {
            var settings = new RecorderSettings();
            // The sound is asked for too: there is none, the picture is recorded without it.
            settings.Cameras.Add(new RecorderCamera { Id = 1, Url = KinectCamera.Url, Record = true, Sound = true, Folder = Path.Combine(Path.GetTempPath(), "LiveView.Recorder.Tests", "kinect") });
            return settings;
        }

        private sealed class NoMotionMeter : IMotionMeter
        {
            public MotionRegion LastRegion => null;

            public double? Measure(byte[] jpeg) => 0;

            public void Reset()
            {
            }
        }

        private sealed class TestKinect : IKinectCamera
        {
            public Exception Error { get; set; }

            public bool IsDisposed { get; private set; }

            public void Open()
            {
                if (Error != null)
                {
                    throw Error;
                }
            }

            public byte[] Read(TimeSpan timeout)
            {
                Thread.Sleep(20);
                return new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 };
            }

            public void Dispose()
            {
                IsDisposed = true;
            }
        }
    }
}
