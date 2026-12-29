using LiveView.Core.Services.Net;
using LiveView.Core.Services.Sound;
using LiveView.Dto;
using LiveView.Recording;
using LiveView.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Mtf.Network;
using Mtf.Network.Interfaces;
using NUnit.Framework;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Tests.Services
{
    /// <summary>The devices of the computer are not used here: the sound is made by the tests.</summary>
    [TestFixture]
    public class ComputerSoundTests
    {
        private const int PieceLength = ScreenSoundReader.SamplesPerPiece * 2;

        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

        private MjpegServer server;
        private CancellationTokenSource cancellation;
        private ListLogger logger;

        [SetUp]
        public void SetUp()
        {
            server = new MjpegServer(ScreenCameras.UserName, "secret", IPAddress.Loopback, 0);
            cancellation = new CancellationTokenSource();
            logger = new ListLogger();
        }

        [TearDown]
        public void TearDown()
        {
            cancellation.Cancel();
            cancellation.Dispose();
            server.Dispose();
        }

        /// <summary>Only lists them, no microphone is opened. A computer without one gives an empty list.</summary>
        [Test]
        public void EveryMicrophoneHasItsOwnIdAndAName()
        {
            var microphones = SoundCapture.GetMicrophones();

            Assert.That(microphones.Select(microphone => microphone.Id), Is.Unique);
            Assert.That(microphones.Select(microphone => microphone.Name), Has.None.Empty);
            Assert.That(microphones.Count(microphone => microphone.IsDefault), Is.EqualTo(microphones.Count > 0 ? 1 : 0));
        }

        [Test]
        public void ASourceIsHeardFromItsStartToItsEnd()
        {
            var track = new SoundTrack(1000);
            track.Write(Samples(50, 1), At(0));
            Assert.That(Read(track, 40), Is.EqualTo(new int[40]), "it waits until enough samples hide that they do not come evenly");

            track.Write(Samples(50, 2), At(10));
            Assert.That(Read(track, 50), Is.EqualTo(Samples(40, 1).Select(sample => (int)sample)));
            Assert.That(Read(track, 60), Is.EqualTo(Enumerable.Repeat(1, 10).Concat(Enumerable.Repeat(2, 30))));
            Assert.That(Read(track, 70), Is.EqualTo(Enumerable.Repeat(2, 20).Concat(new int[20])), "the source has stopped");
            Assert.That(Read(track, 110), Is.EqualTo(new int[40]));

            track.Write(Samples(5, 3), At(120));
            Assert.That(Read(track, 150), Is.EqualTo(new int[40]));
            Assert.That(Read(track, 230), Is.EqualTo(Enumerable.Repeat(3, 5).Concat(new int[35])), "a short sound is not kept back");
        }

        [Test]
        public void TheSoundDoesNotFallBehind()
        {
            var track = new SoundTrack(1000);
            for (short i = 0; i < 26; i++)
            {
                track.Write(Samples(10, i), At(i * 10));
            }

            Assert.That(Read(track, 260), Is.EqualTo(Enumerable.Range(18, 4).SelectMany(sample => Enumerable.Repeat(sample, 10))), "the last 80 ms are kept");
        }

        [Test]
        public void TheSourcesAreMixed()
        {
            var tracks = new[] { new SoundTrack(ScreenSoundReader.SampleRate), new SoundTrack(ScreenSoundReader.SampleRate) };
            tracks[0].Write(Samples(5000, 20000), At(0));
            Assert.That(ToSample(ComputerSoundReader.Mix(tracks, At(0))), Is.EqualTo(20000));

            tracks[0].Write(Samples(5000, 20000), At(0));
            tracks[1].Write(Samples(5000, 30000), At(0));
            var mixed = ComputerSoundReader.Mix(tracks, At(0));

            Assert.That(mixed, Has.Length.EqualTo(PieceLength));
            Assert.That(ToSample(mixed), Is.EqualTo(Int16.MaxValue), "it does not turn over");
        }

        [Test]
        public async Task ThereIsSilenceWhileNothingPlays()
        {
            using (var reader = new ComputerSoundReader(SoundSources.None, error => { }))
            {
                Assert.That(await reader.ReadAsync(cancellation.Token).ConfigureAwait(false), Is.EqualTo(ScreenSoundReader.CreateHeader()));
                var clock = Stopwatch.StartNew();
                for (var i = 0; i < 10; i++)
                {
                    Assert.That(await reader.ReadAsync(cancellation.Token).ConfigureAwait(false), Is.EqualTo(new byte[PieceLength]));
                }
                Assert.That(clock.ElapsedMilliseconds, Is.InRange(300, 5000), "10 pieces are 400 ms");
            }
        }

        [TestCase("http://192.0.2.1:4447/screen/1", true)]
        [TestCase("http://screen:secret@192.0.2.1:4447/Screen/12", true)]
        [TestCase("http://192.0.2.1:4447/screens", true)]
        [TestCase("http://192.0.2.1:4447/program/notepad", true)]
        [TestCase("http://192.0.2.1:4447/program/", false)]
        [TestCase("http://192.0.2.1/videostream.cgi?user=a&pwd=b", false)]
        [TestCase("http://192.0.2.1/screen", false)]
        [TestCase("rtsp://192.0.2.1/screens", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void TheReaderFitsTheCamera(string url, bool isScreen)
        {
            var camera = new RecorderCamera { Id = 1, Name = "Kamera", Url = url };

            Assert.That(ScreenSoundReader.IsScreen(url), Is.EqualTo(isScreen));
            Assert.That(CameraSoundReader.Create(camera, (samples, late) => { }, logger), Is.InstanceOf(isScreen ? typeof(ScreenSoundReader) : typeof(NetwaveSoundReader)));
            Assert.That(CameraSoundReader.GetSampleRate(camera), Is.EqualTo(isScreen ? 48000 : 8000));
        }

        [TestCase("", ScreenCameras.UserName, "secret")]
        [TestCase("screen:secret@", null, null)]
        public async Task TheRecorderGetsTheSoundOfAScreen(string userInfo, string userName, string password)
        {
            AddSound(Int32.MaxValue);
            using (var sounds = new BlockingCollection<byte[]>())
            {
                var camera = new RecorderCamera { Id = 1, Name = "Kamera", Url = $"http://{userInfo}127.0.0.1:{server.ListenerPort}/screen/1?a=1", UserName = userName, Password = password };
                var reader = CameraSoundReader.Create(camera, (samples, late) => sounds.Add(samples), logger);
                var running = reader.RunAsync(cancellation.Token);

                for (var i = 1; i <= 3; i++)
                {
                    Assert.That(sounds.TryTake(out var piece, Timeout), Is.True);
                    Assert.That(piece, Is.EqualTo(Enumerable.Repeat((byte)i, PieceLength)));
                }
                await cancellation.CancelAsync().ConfigureAwait(false);
                await running.WaitAsync(Timeout).ConfigureAwait(false);

                Assert.That(reader.LastSoundTime, Is.Not.Null);
                Assert.That(logger.Messages, Is.EqualTo(new[] { "The sound of camera 'Kamera' (id: 1) is recorded with its videos." }));
            }
        }

        [Test]
        public void ALostConnectionIsMadeAgain()
        {
            AddSound(2);
            using (var sounds = new BlockingCollection<byte[]>())
            {
                _ = CreateReader("secret", (samples, late) => sounds.Add(samples)).RunAsync(cancellation.Token);

                for (var i = 0; i < 5; i++)
                {
                    Assert.That(sounds.TryTake(out _, Timeout), Is.True, $"piece {i}");
                }
                Assert.That(logger.Messages[1], Does.Contain("is lost"));
                Assert.That(logger.Messages[2], Does.Contain("is received again"));
                cancellation.Cancel();
            }
        }

        [TestCase(true, "wrong", "refuses the user name or the password")]
        [TestCase(false, "secret", "does not share the sound")]
        public void TheReasonOfTheMissingSoundIsLoggedOnce(bool isShared, string password, string reason)
        {
            if (isShared)
            {
                AddSound(Int32.MaxValue);
            }
            else
            {
                server.Start();
            }

            var running = CreateReader(password, (samples, late) => { }).RunAsync(cancellation.Token);

            Assert.That(() => logger.Messages.Count, Is.EqualTo(1).After((int)Timeout.TotalMilliseconds, 20));
            Assert.That(running.Wait(300), Is.False, "it may be shared later");
            Assert.That(logger.Messages.Single(), Does.Contain(reason).And.Not.Contain("wrong"));
        }

        [Test]
        public async Task TheSoundOfTheVncServerHasAPasswordOfItsOwn()
        {
            using (var sound = new VncSound("K7QM-2RXW", SoundSources.None, IPAddress.Loopback, NullLogger.Instance))
            using (var client = CameraStreamReader.CreateHttpClient(new Uri("http://127.0.0.1"), VncSound.UserName, VncSound.GetPassword("K7QM-2RXW")))
            using (var clientWithVncPassword = CameraStreamReader.CreateHttpClient(new Uri("http://127.0.0.1"), VncSound.UserName, "K7QM-2RXW"))
            {
                var address = $"http://127.0.0.1:{sound.Port}/{ScreenSoundReader.Path}";
                using (var response = await client.GetAsync(address).ConfigureAwait(false))
                using (var refused = await clientWithVncPassword.GetAsync(address).ConfigureAwait(false))
                {
                    Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), "no source is shared");
                    Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
                }
            }
        }

        [Test]
        public void ThePortOfTheSoundIsFoundByTheAddressOfTheVncServer()
        {
            Globals.AgentInfos["192.0.2.7:50001"] = new AgentInfo { HostName = "OFFICE", VncServerPort = 5900, VncSoundPort = 5901 };
            try
            {
                Assert.That(Globals.GetVncSoundPort(" 192.0.2.7", 5900), Is.EqualTo(5901));
                Assert.That(Globals.GetVncSoundPort("192.0.2.7", 5902), Is.Zero);
                Assert.That(Globals.GetVncSoundPort("192.0.2.8", 5900), Is.Zero);
            }
            finally
            {
                Globals.AgentInfos.Clear();
            }
        }

        [Test]
        public void TheVncRecordingHasTheSound()
        {
            AddSound(Int32.MaxValue);
            var folder = Path.Combine(Path.GetTempPath(), $"LiveView.ComputerSoundTests.{Guid.NewGuid():N}");
            try
            {
                using (var recorder = new VncRecorder(folder, "pc"))
                using (var picture = new Bitmap(64, 48))
                {
                    recorder.RecordSound(received => CreateReader("secret", received));
                    for (var i = 0; i < 10; i++)
                    {
                        recorder.Write(picture);
                        Thread.Sleep(100);
                    }
                    recorder.Dispose();

                    var video = Encoding.Latin1.GetString(File.ReadAllBytes(recorder.FilePath));
                    Assert.That(video, Does.Contain("auds"));
                    Assert.That(CountOf(video, "01wb"), Is.GreaterThan(10), "pieces of the sound, in the video and in its index");
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        private static int CountOf(string text, string part)
        {
            return text.Split(part).Length - 1;
        }

        private static TimeSpan At(int milliseconds)
        {
            return TimeSpan.FromMilliseconds(milliseconds);
        }

        private static short[] Samples(int count, short value)
        {
            return Enumerable.Repeat(value, count).ToArray();
        }

        private static int[] Read(SoundTrack track, int now)
        {
            var mix = new int[40];
            track.AddTo(mix, At(now));
            return mix;
        }

        private static short ToSample(byte[] piece)
        {
            return BitConverter.ToInt16(piece, 0);
        }

        /// <summary>The pieces are full of 1, 2, 3...</summary>
        private void AddSound(int pieces)
        {
            server.AddContent(ScreenSoundReader.Path, ScreenSoundReader.ContentType, () => new TestReader(pieces));
            server.Start();
        }

        private ScreenSoundReader CreateReader(string password, Action<byte[], TimeSpan> received)
        {
            return new ScreenSoundReader(new Uri($"http://127.0.0.1:{server.ListenerPort}/{ScreenSoundReader.Path}"), ScreenCameras.UserName, password, "the screen of pc", received, logger)
            {
                ReconnectDelay = TimeSpan.FromMilliseconds(20)
            };
        }

        private sealed class TestReader : IContentReader
        {
            private readonly int pieces;
            private int count = -1;

            public TestReader(int pieces)
            {
                this.pieces = pieces;
            }

            public async Task<byte[]> ReadAsync(CancellationToken cancellationToken)
            {
                count++;
                if (count == 0)
                {
                    return ScreenSoundReader.CreateHeader();
                }

                await Task.Delay(ScreenSoundReader.PieceMilliseconds, cancellationToken).ConfigureAwait(false);
                return count <= pieces ? Enumerable.Repeat((byte)count, PieceLength).ToArray() : null;
            }

            public void Dispose()
            {
            }
        }

        private sealed class ListLogger : ILogger
        {
            private readonly ConcurrentQueue<string> messages = new ConcurrentQueue<string>();

            public List<string> Messages => messages.ToList();

            public IDisposable BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            {
                messages.Enqueue(formatter(state, exception));
            }
        }
    }
}
