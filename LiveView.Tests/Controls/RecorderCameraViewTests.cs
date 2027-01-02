using Database.Models;
using Database.Services.PasswordHashers;
using LiveView.Controls;
using LiveView.Core.Services.MotionRecording;
using LiveView.Recording;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Tests.Controls
{
    /// <summary>The recording switches of a camera, with the real server of the recorder on the loopback address.</summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class RecorderCameraViewTests
    {
        private readonly List<(int Id, RecorderCameraSettings Settings)> changes = new List<(int, RecorderCameraSettings)>();
        private X509Certificate2 certificate;
        private CameraStreamServer server;
        private RecorderStatus status;
        private string error;
        private Camera camera;

        [SetUp]
        public void SetUp()
        {
            changes.Clear();
            error = null;
            status = new RecorderStatus { MachineName = "PC", CanChangeCameras = true };
            using (var rsa = RSA.Create(2048))
            using (var created = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1)))
            {
                certificate = X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.UserKeySet);
            }

            server = new CameraStreamServer(certificate, "secret", NullLogger.Instance, IPAddress.Loopback)
            {
                StatusProvider = () => JsonSerializer.Serialize(status),
                ChangeCamera = (id, settings) =>
                {
                    changes.Add((id, settings));
                    return error;
                }
            };
            server.Start();
        }

        [TearDown]
        public void TearDown()
        {
            server.Dispose();
            certificate.Dispose();
        }

        [Test]
        public void TheRecordingIsTurnedOff()
        {
            status.Cameras.Add(new RecorderCameraStatus { Id = 5, Recorded = true, Receiving = true, Settings = new RecorderCameraSwitches { Record = true, Sound = true } });
            using (var view = CreateView())
            {
                Run(view.LoadAsync());
                Assert.That(GetBoxes(view), Is.EqualTo("Record+ Continuous- Sound+"));
                Assert.That(Run(view.SaveAsync()), Is.Null);
                Assert.That(changes, Is.Empty, "nothing has changed");

                GetBox(view, "Record").Checked = false;
                Assert.That(GetBoxes(view), Is.EqualTo("Record- (Continuous-) (Sound+)"));
                status.Cameras[0].Settings.Record = false;
                Assert.That(Run(view.SaveAsync()), Is.Null);
            }

            var (id, settings) = changes.Single();
            Assert.That((id, settings.Record, settings.Sound, settings.Url, settings.Password), Is.EqualTo((5, false, true, (string)null, (string)null)), "the sound is kept, and the password is not sent when it is not needed");
        }

        /// <summary>The recorder does not try a refused login again until it gets another one.</summary>
        [Test]
        public void AChangedLoginIsSentToTheRecorder()
        {
            status.Cameras.Add(new RecorderCameraStatus { Id = 5, Recorded = true, Receiving = true, LastImageUtc = DateTime.UtcNow, Settings = new RecorderCameraSwitches { Record = true } });
            using (var view = CreateView())
            {
                Run(view.LoadAsync());
                camera.EncryptedPassword = CameraPasswordCryptor.PasswordEncrypt("new");

                Assert.That(Run(view.SaveAsync()), Is.Null);
                Assert.That(Run(view.SaveAsync()), Is.Null, "the second time there is nothing to send");
            }

            var (_, settings) = changes.Single();
            Assert.That((settings.Record, settings.Url, settings.UserName, settings.Password), Is.EqualTo((true, "http://operator:new@192.0.2.1/video.cgi", "operator", "new")));
        }

        [TestCase(true, false, 1, Description = "The login that the recorder has may be wrong.")]
        [TestCase(true, true, 0, Description = "It had images, so its login is good: the camera is off now.")]
        [TestCase(false, false, 0, Description = "It is not recorded: the recorder does not connect to it.")]
        public void TheLoginIsSentWhenTheRecorderHasNeverGotAnImage(bool isRecorded, bool hadImage, int expected)
        {
            status.Cameras.Add(new RecorderCameraStatus { Id = 5, Recorded = isRecorded, LastImageUtc = hadImage ? DateTime.UtcNow : (DateTime?)null, Settings = new RecorderCameraSwitches { Record = isRecorded } });
            using (var view = CreateView())
            {
                Run(view.LoadAsync());
                Assert.That(Run(view.SaveAsync()), Is.Null);
            }

            Assert.That(changes.Select(change => change.Settings.Password), Is.EqualTo(Enumerable.Repeat("pass", expected)));
        }

        [Test]
        public void ACameraThatTheRecorderDoesNotKnowIsAddedAndTheReasonOfAnErrorIsTold()
        {
            error = "no folder";
            using (var view = CreateView())
            {
                Run(view.LoadAsync());
                Assert.That(GetBoxes(view), Is.EqualTo("Record- (Continuous-) (Sound-)"));

                GetBox(view, "Record").Checked = true;
                Assert.That(Run(view.SaveAsync()), Is.EqualTo("no folder"));
                Assert.That(GetBoxes(view), Is.EqualTo("Record- (Continuous-) (Sound-)"), "it shows what the recorder has");
            }

            var (id, settings) = changes.Single();
            Assert.That((id, settings.Record, settings.Name, settings.Url, settings.UserName, settings.Password), Is.EqualTo((5, true, "Gate", "http://operator:pass@192.0.2.1/video.cgi", "operator", "pass")));
        }

        [TestCase(false, true, "http://192.0.2.1/video.cgi", Description = "The user may not change cameras.")]
        [TestCase(true, false, "http://192.0.2.1/video.cgi", Description = "An older recorder.")]
        [TestCase(true, true, "mms://192.0.2.1/stream", Description = "It cannot be recorded.")]
        public void TheSwitchesAreDisabledWhenTheyCannotBeUsed(bool mayChange, bool canChangeCameras, string url)
        {
            status.CanChangeCameras = canChangeCameras;
            using (var view = CreateView(mayChange, url))
            {
                Run(view.LoadAsync());

                Assert.That(GetBoxes(view), Is.EqualTo("(Record-) (Continuous-) (Sound-)"));
            }
        }

        private RecorderCameraView CreateView(bool mayChange = true, string url = "http://{username}:{password}@{ip_address}/video.cgi")
        {
            var recorderUrl = new RecorderEndpoint { Address = "127.0.0.1", Port = server.Port, AccessKey = "secret", CertificateHash = server.CertificateHash }.ToConnectionUrl();
            camera = new Camera { Id = 5, CameraName = "Gate", IpAddress = "192.0.2.1", StreamUrl = url, EncryptedUsername = CameraPasswordCryptor.UsernameEncrypt("operator"), EncryptedPassword = CameraPasswordCryptor.PasswordEncrypt("pass") };
            return new RecorderCameraView(new RecorderLocator(() => recorderUrl), camera, mayChange);
        }

        private static CheckBox GetBox(Control view, string name)
        {
            return (CheckBox)view.Controls["chk" + name];
        }

        /// <summary>In parentheses: disabled.</summary>
        private static string GetBoxes(Control view)
        {
            return String.Join(" ", new[] { "Record", "Continuous", "Sound" }.Select(name =>
            {
                var box = GetBox(view, name);
                var text = name + (box.Checked ? "+" : "-");
                return box.Enabled ? text : $"({text})";
            }));
        }

        private static T Run<T>(Task<T> task)
        {
            Run((Task)task);
            return task.Result;
        }

        private static void Run(Task task)
        {
            for (var clock = Stopwatch.StartNew(); !task.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(20);)
            {
                Application.DoEvents();
                Thread.Sleep(5);
            }

            Assert.That(task.IsCompletedSuccessfully, Is.True, task.Exception?.ToString() ?? "it did not end");
        }
    }
}
