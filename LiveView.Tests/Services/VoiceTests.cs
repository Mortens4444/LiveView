using LiveView.Core.Services.Net;
using LiveView.Services.Voice;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace LiveView.Tests.Services
{
    [TestFixture]
    public class VoiceTests
    {
        private const string Password = "TEST-TEST-TEST-TEST";

        private readonly List<FakePlayer> players = new List<FakePlayer>();
        private TcpListener listener;
        private Socket phone;

        [SetUp]
        public void SetUp()
        {
            players.Clear();
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            phone = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            phone.Connect(listener.LocalEndpoint);
        }

        [TearDown]
        public void TearDown()
        {
            phone.Dispose();
            listener.Dispose();
        }

        [Test]
        public void ASpeechIsPlayedFromItsStartToItsEnd()
        {
            var receiver = CreateReceiver();
            using (var speech = VoiceCipher.Create(Password))
            {
                var first = speech.Encrypt(new byte[] { 1, 2, 3, 4 });
                var second = speech.Encrypt(new byte[] { 5, 6 });

                Assert.That(receiver.Start(phone, speech.Token), Is.Null);
                Play(receiver, first);
                Play(receiver, second);
                receiver.Stop(phone);
                Play(receiver, speech.Encrypt(new byte[] { 7, 8 }));
            }

            var player = players.Single();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(player.SampleRate, Is.EqualTo(VoiceCipher.SampleRate));
                Assert.That(player.Sound, Is.EqualTo(new byte[] { 1, 2, 3, 4, 5, 6 }));
                Assert.That(player.Finished, Is.True);
            }
        }

        [Test]
        public void APhoneWithAnotherPasswordCannotSpeak()
        {
            var receiver = CreateReceiver();
            using (var speech = VoiceCipher.Create("OTHER-PASSWORD"))
            {
                Assert.That(receiver.Start(phone, speech.Token), Does.Contain("camera stream password"));
                Play(receiver, speech.Encrypt(new byte[2]));
            }

            Assert.That(players, Is.Empty);
        }

        [Test]
        public void ARecordedSpeechCannotBePlayedAgain()
        {
            var receiver = CreateReceiver();
            using (var speech = VoiceCipher.Create(Password))
            {
                var piece = speech.Encrypt(new byte[] { 1, 2 });
                Assert.That(receiver.Start(phone, speech.Token), Is.Null);
                Play(receiver, piece);
                Play(receiver, piece);
                receiver.Stop(phone);

                Assert.That(receiver.Start(phone, speech.Token), Is.Not.Null);
                Play(receiver, piece);
            }

            Assert.That(players.Single().Sound, Is.EqualTo(new byte[] { 1, 2 }));
        }

        [Test]
        public void AChangedPieceIsLeftOut()
        {
            var receiver = CreateReceiver();
            using (var speech = VoiceCipher.Create(Password))
            {
                Assert.That(receiver.Start(phone, speech.Token), Is.Null);
                var parts = speech.Encrypt(new byte[] { 1, 2 }).Split('|');
                var data = Convert.FromBase64String(parts[1]);
                data[^1] ^= 1;

                Assert.That(receiver.Play(phone, parts[0], Convert.ToBase64String(data)), Is.Null);
                Assert.That(receiver.Play(phone, parts[0], "not base64"), Is.Null);
                Assert.That(receiver.Play(phone, "x", parts[1]), Is.Null);
                Play(receiver, speech.Encrypt(new byte[] { 3, 4 }));
            }

            Assert.That(players.Single().Sound, Is.EqualTo(new byte[] { 3, 4 }));
        }

        [Test]
        public void ThePhoneIsToldThatTheComputerCannotPlay()
        {
            var receiver = new VoiceReceiver(() => Password, _ => throw new Win32Exception(2, "no device"), NullLogger.Instance);
            using (var speech = VoiceCipher.Create(Password))
            {
                Assert.That(receiver.Start(phone, speech.Token), Does.Contain("cannot play sound: no device"));
            }
        }

        [Test]
        public void TheSpeechOfALostPhoneEnds()
        {
            var receiver = CreateReceiver();
            receiver.SilenceTimeout = TimeSpan.FromMilliseconds(50);
            using (var speech = VoiceCipher.Create(Password))
            {
                Assert.That(receiver.Start(phone, speech.Token), Is.Null);
            }

            Assert.That(() => players.Single().Finished, Is.True.After(5000, 20));
        }

        /// <summary>On the real sound output, with silence. Skipped on a computer without one.</summary>
        [Test]
        public void TheSoundOutputPlaysAsFastAsTheSoundIs()
        {
            WaveOutPlayer player;
            try
            {
                player = new WaveOutPlayer(VoiceCipher.SampleRate);
            }
            catch (Win32Exception ex)
            {
                Assert.Ignore($"This computer cannot play sound: {ex.Message}");
                return;
            }

            using (player)
            {
                var piece = new byte[VoiceCipher.SampleRate * 2 / 25];
                for (var i = 0; i < 5; i++)
                {
                    player.Play(piece);
                }

                Assert.That(player.Waiting, Is.GreaterThan(TimeSpan.FromMilliseconds(100)).And.LessThanOrEqualTo(TimeSpan.FromMilliseconds(350)), "200 ms and the delay of the start");
                Assert.That(() => player.Waiting, Is.EqualTo(TimeSpan.Zero).After(3000, 20));

                for (var i = 0; i < 100; i++)
                {
                    player.Play(piece);
                }
                Assert.That(player.Waiting, Is.LessThanOrEqualTo(TimeSpan.FromMilliseconds(1040)), "a speech that arrives too fast is not played later and later");
            }
            Assert.That(() => player.Play(new byte[2]), Throws.Nothing, "closed");
        }

        private static void Play(VoiceReceiver receiver, string piece, Socket socket)
        {
            var parts = piece.Split('|');
            Assert.That(receiver.Play(socket, parts[0], parts[1]), Is.Null);
        }

        private void Play(VoiceReceiver receiver, string piece)
        {
            Play(receiver, piece, phone);
        }

        private VoiceReceiver CreateReceiver()
        {
            return new VoiceReceiver(() => Password, sampleRate =>
            {
                var player = new FakePlayer(sampleRate);
                players.Add(player);
                return player;
            }, NullLogger.Instance);
        }

        private sealed class FakePlayer : ISoundPlayer
        {
            private int finished;

            public FakePlayer(int sampleRate)
            {
                SampleRate = sampleRate;
            }

            public int SampleRate { get; }

            public List<byte> Sound { get; } = new List<byte>();

            public bool Finished => Volatile.Read(ref finished) == 1;

            public void Play(byte[] samples)
            {
                Sound.AddRange(samples);
            }

            public void Finish()
            {
                Volatile.Write(ref finished, 1);
            }

            public void Dispose()
            {
                Finish();
            }
        }
    }
}
