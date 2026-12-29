using LiveView.Agent.Maui.Services;
using LiveView.Core.Services;
using LiveView.Core.Services.Net;
using LiveView.Services.Calls;
using Microsoft.Extensions.Logging.Abstractions;
using Mtf.Network;
using NUnit.Framework;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace LiveView.Tests.Services
{
    /// <summary>The two sides of a video call (PhoneCalls of LiveView, LiveViewCall of the phone app) over a network connection of this computer.</summary>
    [TestFixture]
    public class PhoneCallTests
    {
        private const string Password = "TEST-TEST-TEST-TEST";

        private readonly List<FakeSound> liveViewSounds = new List<FakeSound>();
        private readonly List<FakeSound> phoneSounds = new List<FakeSound>();
        private readonly ConcurrentQueue<byte[]> pictures = new ConcurrentQueue<byte[]>();
        private Server server;
        private Client client;
        private PhoneCalls phoneCalls;
        private LiveViewCall phoneCall;
        private Socket phoneSocket;
        private string refusal;
        private string phoneEndReason;
        private string invitation;

        [SetUp]
        public void SetUp()
        {
            liveViewSounds.Clear();
            phoneSounds.Clear();
            pictures.Clear();
            refusal = phoneEndReason = invitation = null;
            phoneSocket = null;

            server = new Server(listenerPort: 0);
            var serverLines = new MessageLineBuffer();
            server.DataArrived += (sender, e) =>
            {
                phoneSocket = e.Socket;
                foreach (var message in Split(serverLines.Append(e.Data)))
                {
                    phoneCalls.Receive(e.Socket, message);
                }
            };
            server.Start();
            phoneCalls = new PhoneCalls(() => Password, SendToPhone, (captured, failed) => Open(liveViewSounds, captured), () => refusal, NullLogger.Instance);

            client = new Client("127.0.0.1", server.ListenerPortOfServer);
            var clientLines = new MessageLineBuffer();
            client.DataArrived += (sender, e) =>
            {
                foreach (var message in Split(clientLines.Append(e.Data)))
                {
                    invitation = message[0] == "CallInvite" ? message[0] : invitation;
                    phoneCall?.Receive(message);
                }
            };
            client.Connect();
            client.Send("Hello|", true);
            WaitFor(() => phoneSocket != null);
        }

        [TearDown]
        public void TearDown()
        {
            phoneCall?.Dispose();
            phoneCalls.Dispose();
            client.Dispose();
            server.Dispose();
            phoneCall = null;
        }

        [Test]
        public void SoundAndPicturesGoInBothDirectionsAtTheSameTime()
        {
            CallLiveView();
            WaitFor(() => phoneCalls.Current?.State == PhoneCallState.Ringing);
            Assert.That(phoneCalls.Current.CameraName, Is.EqualTo("Camera"));
            Assert.That(phoneSounds, Is.Empty, "The microphone is off until somebody answers.");

            phoneCalls.Answer(phoneCalls.Current);
            WaitFor(() => phoneCall.IsAnswered);
            var picture = RandomNumberGenerator.GetBytes(200_000);
            for (byte i = 1; i <= 50; i++)
            {
                phoneSounds[0].Captured(new[] { i, i });
                liveViewSounds[0].Captured(new[] { i, (byte)0 });
                if (i % 10 == 0)
                {
                    WaitFor(() => phoneCalls.CanSendPicture(phoneCalls.Current));
                    phoneCalls.SendPicture(phoneCalls.Current, picture);
                }
            }

            WaitFor(() => liveViewSounds[0].Played.Count == 50 && phoneSounds[0].Played.Count == 50 && pictures.Count == 5);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(liveViewSounds[0].Played.Select(sound => sound[1]), Is.EqualTo(Enumerable.Range(1, 50)));
                Assert.That(phoneSounds[0].Played.Select(sound => sound[0]), Is.EqualTo(Enumerable.Range(1, 50)));
                Assert.That(pictures, Has.All.EqualTo(picture));
            }

            phoneCalls.HangUp(phoneCalls.Current);
            WaitFor(() => phoneEndReason != null);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(phoneEndReason, Is.Empty);
                Assert.That(phoneCalls.Current, Is.Null);
                Assert.That(liveViewSounds[0].IsDisposed && phoneSounds[0].IsDisposed, Is.True, "The microphones are off after the call.");
            }
        }

        [Test]
        public void APhoneThatIsCalledIsConnectedWhenItAnswers()
        {
            var call = phoneCalls.Call(phoneSocket);
            WaitFor(() => invitation != null);
            Assert.That(call.State, Is.EqualTo(PhoneCallState.Calling));

            // Whether somebody is logged in matters only for the calls of the phones.
            refusal = "Nobody is there.";
            CallLiveView();
            WaitFor(() => call.State == PhoneCallState.Talking && phoneCall.IsAnswered);

            _ = phoneCall.HangUpAsync();
            WaitFor(() => call.State == PhoneCallState.Ended);
            Assert.That(call.EndReason, Is.Empty);
        }

        [Test]
        public void APhoneThatRefusesTheCallTellsIt()
        {
            var call = phoneCalls.Call(phoneSocket);
            client.Send("CallEnd|The phone refused the call.", true);
            WaitFor(() => call.State == PhoneCallState.Ended);
            Assert.That(call.EndReason, Is.EqualTo("The phone refused the call."));
        }

        [Test]
        public void LiveViewCanRefuseTheCall()
        {
            CallLiveView();
            WaitFor(() => phoneCalls.Current != null);
            phoneCalls.HangUp(phoneCalls.Current);
            WaitFor(() => phoneEndReason != null);
            Assert.That(phoneEndReason, Is.EqualTo("LiveView refused the call."));
        }

        [Test]
        public void NothingRingsWhenNobodyCanAnswer()
        {
            refusal = "Nobody is logged in to LiveView.";
            CallLiveView();
            WaitFor(() => phoneEndReason != null);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(phoneEndReason, Is.EqualTo(refusal));
                Assert.That(phoneCalls.Current, Is.Null);
            }
        }

        [Test]
        public void APhoneWithAnotherPasswordCannotCall()
        {
            CallLiveView("OTHER-PASSWORD");
            WaitFor(() => phoneEndReason != null);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(phoneEndReason, Does.Contain("camera stream password"));
                Assert.That(phoneCalls.Current, Is.Null);
                Assert.That(liveViewSounds, Is.Empty);
            }
        }

        [Test]
        public void ARecordedCallCannotBeListenedTo()
        {
            // Somebody who recorded the network calls with the same offer: the key is another one because of the salt.
            var offer = CallCipher.CreateOffer(Password, out var secret);
            var salt = CallCipher.CreateSalt();
            using (var phone = new CallCipher(secret, salt))
            using (var first = new CallCipher(secret, salt))
            using (var second = new CallCipher(secret, CallCipher.CreateSalt()))
            {
                var piece = phone.PhoneSound.Encrypt(new byte[] { 1, 2 }).Split('|');
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(CallCipher.TryReadOffer(offer, Password, out var read) && read.SequenceEqual(secret), Is.True);
                    Assert.That(second.PhoneSound.TryDecrypt(piece[0], piece[1], out _), Is.False);
                    Assert.That(first.LiveViewSound.TryDecrypt(piece[0], piece[1], out _), Is.False, "The two directions are not interchangeable.");
                    Assert.That(first.PhoneSound.TryDecrypt(piece[0], piece[1], out _), Is.True);
                    Assert.That(first.PhoneSound.TryDecrypt(piece[0], piece[1], out _), Is.False, "The same piece again.");
                }
            }
        }

        [Test]
        public void AMutedSideSendsSilence()
        {
            Talk();
            phoneCalls.Current.IsMuted = true;
            phoneCall.IsMuted = true;
            phoneSounds[0].Captured(new byte[] { 1, 2 });
            liveViewSounds[0].Captured(new byte[] { 3, 4 });
            WaitFor(() => !liveViewSounds[0].Played.IsEmpty && !phoneSounds[0].Played.IsEmpty);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(liveViewSounds[0].Played.Single(), Is.EqualTo(new byte[2]));
                Assert.That(phoneSounds[0].Played.Single(), Is.EqualTo(new byte[2]));
            }
        }

        [Test]
        public void PicturesWaitForTheSlowPhone()
        {
            Talk(false);
            var call = phoneCalls.Current;
            for (var i = 0; i < 10; i++)
            {
                phoneCalls.SendPicture(call, new byte[] { 1 });
            }

            WaitFor(() => pictures.Count == 2);
            Assert.That(phoneCalls.CanSendPicture(call), Is.False);
            phoneCall.ConfirmPicture();
            WaitFor(() => phoneCalls.CanSendPicture(call));
            Assert.That(pictures, Has.Count.EqualTo(2));
        }

        [Test]
        public void ALostPhoneEndsTheCall()
        {
            phoneCalls.SilenceTimeout = TimeSpan.FromMilliseconds(300);
            Talk();
            WaitFor(() => phoneCalls.Current == null && liveViewSounds[0].IsDisposed);
        }

        [Test]
        public void ItDoesNotRingForever()
        {
            phoneCalls.RingingTimeout = TimeSpan.FromMilliseconds(300);
            CallLiveView();
            WaitFor(() => phoneEndReason != null);
            Assert.That(phoneEndReason, Is.EqualTo("Nobody answered."));
        }

        [Test]
        public void ALiveViewThatDoesNotKnowCallsIsReported()
        {
            phoneCall = new LiveViewCall(message => true, captured => Open(phoneSounds, captured), Password, "Camera") { AnswerTimeout = TimeSpan.FromMilliseconds(200) };
            phoneCall.Ended += (sender, reason) => phoneEndReason = reason;
            _ = phoneCall.StartAsync();
            WaitFor(() => phoneEndReason != null);
            Assert.That(phoneEndReason, Does.Contain("does not answer"));
        }

        [Test]
        public void ThePhoneIsToldWhenLiveViewCannotPlaySound()
        {
            phoneCalls.Dispose();
            phoneCalls = new PhoneCalls(() => Password, SendToPhone, (captured, failed) => throw new Win32Exception("no device"), () => null, NullLogger.Instance);
            CallLiveView();
            WaitFor(() => phoneCalls.Current != null);
            phoneCalls.Answer(phoneCalls.Current);
            WaitFor(() => phoneEndReason != null);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(phoneEndReason, Does.Contain("no device"));
                Assert.That(phoneCalls.Current, Is.Null);
            }
        }

        private void CallLiveView(string password = Password, bool confirmsPictures = true)
        {
            phoneCall = new LiveViewCall(message => client.Send(message, true), captured => Open(phoneSounds, captured), password, "Camera");
            phoneCall.Ended += (sender, reason) => phoneEndReason = reason;
            phoneCall.PictureArrived += (sender, picture) =>
            {
                pictures.Enqueue(picture);
                if (confirmsPictures)
                {
                    phoneCall.ConfirmPicture();
                }
            };
            _ = phoneCall.StartAsync();
        }

        private void Talk(bool confirmsPictures = true)
        {
            CallLiveView(confirmsPictures: confirmsPictures);
            WaitFor(() => phoneCalls.Current != null);
            phoneCalls.Answer(phoneCalls.Current);
            WaitFor(() => phoneCall.IsAnswered);
        }

        private bool SendToPhone(Socket phone, string message)
        {
            return server.SendMessageToClient(phone, message, true);
        }

        private static FakeSound Open(List<FakeSound> sounds, Action<byte[]> captured)
        {
            var result = new FakeSound(captured);
            sounds.Add(result);
            return result;
        }

        private static IEnumerable<string[]> Split(byte[] lines)
        {
            return Encoding.UTF8.GetString(lines).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split('|'));
        }

        private static void WaitFor(Func<bool> condition)
        {
            Assert.That(condition, Is.True.After(10_000, 10));
        }

        private sealed class FakeSound : LiveView.Services.Calls.ICallSound, LiveView.Agent.Maui.Interfaces.ICallSound
        {
            public FakeSound(Action<byte[]> captured)
            {
                Captured = captured;
            }

            public Action<byte[]> Captured { get; }

            public ConcurrentQueue<byte[]> Played { get; } = new ConcurrentQueue<byte[]>();

            public bool IsDisposed { get; private set; }

            public void Play(byte[] samples)
            {
                Played.Enqueue(samples);
            }

            public void Dispose()
            {
                IsDisposed = true;
            }
        }
    }
}
