using LiveView.Recording;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Recorder.Tests
{
    [TestFixture]
    public class NetwaveSoundReaderTests
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

        [Test]
        public async Task TheSoundOfTheCameraIsReceived()
        {
            using (var camera = new FakeNetwaveCamera("operator", "secret"))
            using (var cancellation = new CancellationTokenSource())
            using (var sounds = new BlockingCollection<byte[]>())
            {
                var logger = new ListLogger();
                var reader = new NetwaveSoundReader(camera.CreateSettings("user=operator&pwd=secret"), (sound, late) => sounds.Add(sound), logger);
                var running = reader.RunAsync(cancellation.Token);

                var received = new List<byte[]>();
                for (var i = 0; i < 3 && sounds.TryTake(out var sound, Timeout); i++)
                {
                    received.Add(sound);
                }
                await cancellation.CancelAsync().ConfigureAwait(false);
                await running.WaitAsync(Timeout).ConfigureAwait(false);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(received.Select(sound => sound.Length), Is.EqualTo(new[] { 640, 640, 640 }), "320 samples in a packet");
                    Assert.That(reader.LastSoundTime, Is.Not.Null);
                    Assert.That(logger.Messages, Is.EqualTo(new[] { "The sound of camera 'Kamera' (id: 1) is recorded with its videos." }));
                }
            }
        }

        [Test]
        public async Task ARefusedLoginIsNotTriedAgain()
        {
            using (var camera = new FakeNetwaveCamera("operator", "secret"))
            {
                var logger = new ListLogger();
                var reader = new NetwaveSoundReader(camera.CreateSettings("user=operator&pwd=wrong"), (sound, late) => { }, logger) { ReconnectDelay = TimeSpan.Zero };

                await reader.RunAsync(CancellationToken.None).WaitAsync(Timeout).ConfigureAwait(false);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(camera.Logins, Is.EqualTo(1));
                    Assert.That(logger.Messages.Single(), Does.Contain("refuses the username or the password").And.Not.Contain("wrong"));
                }
            }
        }

        [Test]
        public async Task ALostConnectionIsMadeAgain()
        {
            using (var camera = new FakeNetwaveCamera("operator", "secret") { PacketsPerConnection = 2 })
            using (var cancellation = new CancellationTokenSource())
            using (var sounds = new BlockingCollection<byte[]>())
            {
                var logger = new ListLogger();
                var reader = new NetwaveSoundReader(camera.CreateSettings("user=operator&pwd=secret"), (sound, late) => sounds.Add(sound), logger) { ReconnectDelay = TimeSpan.FromMilliseconds(10) };
                var running = reader.RunAsync(cancellation.Token);

                for (var i = 0; i < 5; i++)
                {
                    Assert.That(sounds.TryTake(out _, Timeout), Is.True, $"packet {i}");
                }
                await cancellation.CancelAsync().ConfigureAwait(false);
                await running.WaitAsync(Timeout).ConfigureAwait(false);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(camera.Logins, Is.GreaterThanOrEqualTo(3));
                    Assert.That(logger.Messages[1], Does.Contain("is lost"));
                    Assert.That(logger.Messages[2], Does.Contain("is received again"));
                }
            }
        }

        [Test]
        public async Task ALatePieceIsRecognized()
        {
            using (var camera = new FakeNetwaveCamera("operator", "secret") { LatePacket = 10 })
            using (var cancellation = new CancellationTokenSource())
            using (var delays = new BlockingCollection<TimeSpan>())
            {
                var running = new NetwaveSoundReader(camera.CreateSettings("user=operator&pwd=secret"), (sound, late) => delays.Add(late), new ListLogger()).RunAsync(cancellation.Token);

                var received = new List<TimeSpan>();
                while (received.Count < 13 && delays.TryTake(out var late, Timeout))
                {
                    received.Add(late);
                }
                await cancellation.CancelAsync().ConfigureAwait(false);
                await running.WaitAsync(Timeout).ConfigureAwait(false);

                Assert.That(received[10], Is.GreaterThan(TimeSpan.FromMilliseconds(400)).And.LessThan(TimeSpan.FromSeconds(5)));
            }
        }

        [TestCase("http://operator:se%40cret@192.0.2.1/videostream.cgi", null, "operator", "se@cret")]
        [TestCase("http://192.0.2.1/videostream.cgi", "operator", "operator", "fromSettings")]
        [TestCase("http://192.0.2.1/videostream.cgi?rate=0&User=operator&pwd=a%26b", null, "operator", "a&b")]
        [TestCase("http://192.0.2.1/videostream.cgi", null, "", "")]
        public void TheCredentialsComeFromTheSettingsOrTheUrl(string url, string settingsUserName, string userName, string password)
        {
            var camera = new RecorderCamera { Id = 1, Url = url, UserName = settingsUserName, Password = settingsUserName == null ? null : "fromSettings" };

            Assert.That(NetwaveSoundReader.GetCredentials(camera), Is.EqualTo((userName, password)));
        }

        [Test]
        public void TheSoundIsRightAfterTheFirstSilence()
        {
            // The camera has been encoding a tone (shifted by the microphone) for a while when the reader connects: only the second half is decoded, it begins with the tone, then silence and the tone again.
            var tone = Enumerable.Range(0, 16000).Select(i => (short)(2000 + (i >= 9000 && i < 10000 ? 0 : 8000 * Math.Sin(2 * Math.PI * 500 * i / 8000)))).ToArray();
            var encoded = EncodeAdpcm(tone);

            var decoded = new ImaAdpcmDecoder().Decode(encoded.AsSpan(encoded.Length / 2));

            var samples = Enumerable.Range(0, decoded.Length / 2).Select(i => (double)BitConverter.ToInt16(decoded, 2 * i)).Skip(4000).ToArray();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(samples.Average(), Is.Zero.Within(50), "not shifted");
                Assert.That(Math.Sqrt(samples.Average(sample => sample * sample)), Is.EqualTo(8000 / Math.Sqrt(2)).Within(5).Percent, "the volume of the tone");
                Assert.That(Amplitude(samples, 500), Is.EqualTo(8000).Within(5).Percent);
                Assert.That(Amplitude(samples, 1500), Is.LessThan(200));
            }
        }

        private static double Amplitude(double[] samples, double frequency)
        {
            var real = samples.Select((sample, i) => sample * Math.Cos(2 * Math.PI * frequency * i / 8000)).Sum();
            var imaginary = samples.Select((sample, i) => sample * Math.Sin(2 * Math.PI * frequency * i / 8000)).Sum();
            return 2 * Math.Sqrt((real * real) + (imaginary * imaginary)) / samples.Length;
        }

        /// <summary>IMA ADPCM, written from the description of the format: every sample is the code whose decoded value is the nearest.</summary>
        private static byte[] EncodeAdpcm(short[] samples)
        {
            var steps = new List<int> { 7 };
            foreach (var step in new[] { 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767 })
            {
                steps.Add(step);
            }

            var result = new byte[samples.Length / 2];
            var value = 0;
            var index = 0;
            for (var i = 0; i < samples.Length; i++)
            {
                var step = steps[index];
                var candidates = Enumerable.Range(0, 16).Select(code =>
                {
                    var difference = (step >> 3) + ((code & 4) != 0 ? step : 0) + ((code & 2) != 0 ? step >> 1 : 0) + ((code & 1) != 0 ? step >> 2 : 0);
                    return (Code: code, Value: Math.Clamp((code & 8) != 0 ? value - difference : value + difference, Int16.MinValue, Int16.MaxValue));
                });
                var best = candidates.MinBy(candidate => Math.Abs(candidate.Value - samples[i]));
                value = best.Value;
                index = Math.Clamp(index + new[] { -1, -1, -1, -1, 2, 4, 6, 8 }[best.Code & 7], 0, steps.Count - 1);
                result[i / 2] |= (byte)(i % 2 == 0 ? best.Code << 4 : best.Code);
            }
            return result;
        }

        /// <summary>Answers as the real camera does (checked with a Maginon IPC, firmware 0.41.2.51).</summary>
        private sealed class FakeNetwaveCamera : IDisposable
        {
            private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly string userName;
            private readonly string password;
            private int logins;

            public FakeNetwaveCamera(string userName, string password)
            {
                this.userName = userName;
                this.password = password;
                listener.Start();
                _ = Task.Run(AcceptAsync);
            }

            public int PacketsPerConnection { get; init; } = Int32.MaxValue;

            /// <summary>The number of the packet that is sent half a second late.</summary>
            public int LatePacket { get; init; } = -1;

            public int Logins => Volatile.Read(ref logins);

            public RecorderCamera CreateSettings(string query)
            {
                return new RecorderCamera { Id = 1, Name = "Kamera", Sound = true, Url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/videostream.cgi?{query}" };
            }

            public void Dispose()
            {
                listener.Stop();
            }

            private async Task AcceptAsync()
            {
                try
                {
                    while (true)
                    {
                        var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                        _ = Task.Run(() => ServeAsync(client));
                    }
                }
                catch (Exception ex) when (ex is SocketException || ex is ObjectDisposedException)
                {
                    // Disposed.
                }
            }

            private async Task ServeAsync(TcpClient client)
            {
                using (client)
                {
                    try
                    {
                        var stream = client.GetStream();
                        while (true)
                        {
                            var header = new byte[23];
                            await stream.ReadExactlyAsync(header).ConfigureAwait(false);
                            var content = new byte[BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(15))];
                            await stream.ReadExactlyAsync(content).ConfigureAwait(false);
                            var connection = Encoding.ASCII.GetString(header, 0, 4);
                            switch (connection, BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(4)))
                            {
                                case ("MO_O", 0):
                                    await SendAsync(stream, connection, 1, new byte[27]).ConfigureAwait(false);
                                    break;
                                case ("MO_O", 2):
                                    _ = Interlocked.Increment(ref logins);
                                    var accepted = Encoding.ASCII.GetString(content, 0, 13).TrimEnd('\0') == userName && Encoding.ASCII.GetString(content, 13, 13).TrimEnd('\0') == password;
                                    await SendAsync(stream, connection, 3, new byte[] { accepted ? (byte)0 : (byte)5, 0, 0 }).ConfigureAwait(false);
                                    // The settings of the camera, nobody asked for them.
                                    await SendAsync(stream, connection, 28, new byte[1152]).ConfigureAwait(false);
                                    break;
                                case ("MO_O", 8):
                                    await SendAsync(stream, connection, 9, new byte[] { 0, 0, 7, 0, 0, 0 }).ConfigureAwait(false);
                                    break;
                                case ("MO_V", 0) when content.SequenceEqual(new byte[] { 7, 0, 0, 0 }):
                                    var clock = System.Diagnostics.Stopwatch.StartNew();
                                    for (var i = 0; i < PacketsPerConnection; i++)
                                    {
                                        var time = (uint)(UInt32.MaxValue - 3 + (clock.ElapsedMilliseconds / 10));
                                        if (i == LatePacket)
                                        {
                                            await Task.Delay(500).ConfigureAwait(false);
                                        }
                                        var sound = new byte[17 + 160];
                                        BinaryPrimitives.WriteUInt32LittleEndian(sound, time);
                                        BinaryPrimitives.WriteInt32LittleEndian(sound.AsSpan(13), 160);
                                        await SendAsync(stream, connection, 2, sound).ConfigureAwait(false);
                                        await Task.Delay(5).ConfigureAwait(false);
                                    }
                                    return;
                            }
                        }
                    }
                    catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException)
                    {
                        // The reader left.
                    }
                }
            }

            private static async Task SendAsync(NetworkStream stream, string connection, ushort code, byte[] content)
            {
                var packet = new byte[23 + content.Length];
                Encoding.ASCII.GetBytes(connection).CopyTo(packet, 0);
                BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(4), code);
                BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(15), content.Length);
                content.CopyTo(packet, 23);
                await stream.WriteAsync(packet).ConfigureAwait(false);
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
