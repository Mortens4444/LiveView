using CameraForms.Interfaces;
using CameraForms.Services;
using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Core.Dto;
using LiveView.Core.Services.Pipe;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace CameraForms.Tests.Services
{
    /// <summary>Without a LiveView server and without a window.</summary>
    [TestFixture]
    public class Kbd300APtzTests
    {
        private List<string> sent;
        private Kbd300APtz kbd300APtz;

        [SetUp]
        public void SetUp()
        {
            sent = new List<string>();
            kbd300APtz = new Kbd300APtz(sent.Add, presetNumber => sent.Add($"Preset {presetNumber}"), patternNumber => sent.Add($"Pattern {patternNumber}"));
        }

        [TestCase(@"2\a", "Preset 2")]
        [TestCase(@"15\a", "Preset 15")]
        [TestCase("1pa,1pa", "Pattern 1,Pattern 1")]
        [TestCase("32La,~La", "PanToWest,StopPanAndTilt")]
        [TestCase("32Ra,~Ra", "PanToEast,StopPanAndTilt")]
        [TestCase("32Ua,~Ua", "TiltToNorth,StopPanAndTilt")]
        [TestCase("32Da,~Da", "TiltToSouth,StopPanAndTilt")]
        [TestCase("32La,32Ua,sa", "PanToWest,PanToWestAndTiltToNorth,StopPanAndTilt")]
        [TestCase("Ta,~Ta,Wa,~Wa", "ZoomIn,StopZoom,ZoomOut,StopZoom")]
        public void TheMessagesOfTheKeyboardMoveTheCamera(string messages, string expected)
        {
            foreach (var message in messages.Split(','))
            {
                Assert.That(kbd300APtz.Execute(message), Is.True, message);
            }

            Assert.That(String.Join(",", sent), Is.EqualTo(expected));
        }

        [Test]
        public void TheSelectionOfTheCameraIsKnownButSendsNothing()
        {
            Assert.That(kbd300APtz.Execute("2#a"), Is.True);
            Assert.That(sent, Is.Empty);
        }

        [TestCase("Na")]
        [TestCase("~Na")]
        [TestCase("Fa")]
        [TestCase("Oa")]
        [TestCase("~Ca")]
        public void TheFocusAndIrisButtonsAreKnownButSendNothing(string message)
        {
            Assert.That(kbd300APtz.Execute(message), Is.True);
            Assert.That(sent, Is.Empty);
        }

        [Test]
        public void ThePresetIsUnknownWithoutItsHandler()
        {
            Assert.That(new Kbd300APtz(sent.Add, null).Execute(@"2\a"), Is.False);
            Assert.That(sent, Is.Empty);
        }

        [TestCase("Not implemented...")]
        [TestCase(@"\a")]
        [TestCase(@"~2\a")]
        [TestCase("pa")]
        [TestCase(@"99999999999\a")]
        [TestCase("#a")]
        [TestCase("")]
        [TestCase(null)]
        public void OtherMessagesAreNotExecuted(string message)
        {
            Assert.That(kbd300APtz.Execute(message), Is.False);
            Assert.That(sent, Is.Empty);
        }

        [Test]
        public void ThePatternIsUnknownWithoutItsHandler()
        {
            Assert.That(new Kbd300APtz(sent.Add, presetNumber => sent.Add($"Preset {presetNumber}")).Execute("1pa"), Is.False);
            Assert.That(sent, Is.Empty);
        }

        [Test]
        public async Task ThePatternButtonStartsAndStopsThePatrol()
        {
            using (var cameraListener = new TcpListener(IPAddress.Loopback, 0))
            {
                cameraListener.Start();
                var url = $"http://127.0.0.1:{((IPEndPoint)cameraListener.LocalEndpoint).Port}/";
                var cameraFunctionRepository = Substitute.For<ICameraFunctionRepository>();
                cameraFunctionRepository.SelectWhere(Arg.Any<object>()).Returns(new ReadOnlyCollection<CameraFunction>(new[]
                {
                    new CameraFunction { FunctionId = CameraFunctionType.PTZ_Start_Vertical_Patrol, FunctionCallback = url + "vertical/start" },
                    new CameraFunction { FunctionId = CameraFunctionType.PTZ_Stop_Vertical_Patrol, FunctionCallback = url + "vertical/stop" },
                    new CameraFunction { FunctionId = CameraFunctionType.PTZ_Start_Horizontal_Patrol, FunctionCallback = url + "horizontal/start" },
                    new CameraFunction { FunctionId = CameraFunctionType.PTZ_Load_Preset_2, FunctionCallback = url + "preset2" }
                }));

                using (var handler = new FullScreenCameraMessageHandler(1, 42, new Camera { Id = 42 }, null, new DisplayDto(), CameraMode.MortoGraphy, cameraFunctionRepository, Substitute.For<ICameraRegister>()))
                {
                    foreach (var (message, path) in new[]
                    {
                        ("1pa", "vertical/start"),
                        ("1pa", "vertical/stop"),
                        ("1pa", "vertical/start"),
                        ("2pa", "horizontal/start"),
                        ("1pa", "vertical/start"),
                        (@"2\a", "preset2"),
                        ("1pa", "vertical/start") // The preset ended the patrol.
                    })
                    {
                        var request = ReadRequestAsync(cameraListener);
                        Assert.That(handler.ExecuteKbd300AMessage(message), Is.True);
                        Assert.That(await request.WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false), Is.EqualTo($"GET /{path} HTTP/1.1"));
                    }
                }
            }
        }

        [Test]
        public async Task Preset2OfTheSimulatorSendsTheCustomCommandOfTheCamera()
        {
            using (var cameraListener = new TcpListener(IPAddress.Loopback, 0))
            {
                cameraListener.Start();
                var request = ReadRequestAsync(cameraListener);
                var url = $"http://127.0.0.1:{((IPEndPoint)cameraListener.LocalEndpoint).Port}/decoder_control.cgi?command=";
                var cameraFunctionRepository = Substitute.For<ICameraFunctionRepository>();
                cameraFunctionRepository.SelectWhere(Arg.Any<object>()).Returns(new ReadOnlyCollection<CameraFunction>(new[]
                {
                    new CameraFunction { FunctionId = CameraFunctionType.PTZ_Load_Preset_1, FunctionCallback = url + "33" },
                    new CameraFunction { FunctionId = CameraFunctionType.PTZ_Load_Preset_2, FunctionCallback = url + "35" }
                }));

                var pipeName = $"KBD300A_Test_{Guid.NewGuid():N}";
                var server = new KBD300ASimulatorServer();
                using (var handler = new FullScreenCameraMessageHandler(1, 42, new Camera { Id = 42 }, null, new DisplayDto(), CameraMode.MortoGraphy, cameraFunctionRepository, Substitute.For<ICameraRegister>()))
                {
                    server.StartPipeServerAsync(pipeName, handler.ExecuteKbd300AMessage);
                    using (var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out))
                    {
                        await client.ConnectAsync(30000).ConfigureAwait(false);
                        await client.WriteAsync(Encoding.ASCII.GetBytes("2\\a\r\n")).ConfigureAwait(false);
                    }

                    Assert.That(await request.WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false), Is.EqualTo("GET /decoder_control.cgi?command=35 HTTP/1.1"));
                    server.Stop();
                }
            }
        }

        [Test]
        public async Task WithTwoCamerasTheSelectedOneIsMovedAndTheSecondOneTakesOverTheCommonPipe()
        {
            var pipeName = $"KBD300A_Test_{Guid.NewGuid():N}";
            var received = new System.Collections.Concurrent.BlockingCollection<string>();
            var first = new KBD300ASimulatorServer();
            var second = new KBD300ASimulatorServer();
            Func<string, bool> Receive(string camera) => message =>
            {
                received.Add($"{camera}: {message}");
                return true;
            };

            first.StartPipeServerAsync(pipeName, 1, Receive("first"));
            await SendAsync(pipeName, "Ta").ConfigureAwait(false);
            Assert.That(Take(received), Is.EqualTo("first: Ta"));

            second.StartPipeServerAsync(pipeName, 2, Receive("second"));
            await SendAsync(KBD300ASimulatorServer.GetCameraPipeName(pipeName, 2), @"2\a").ConfigureAwait(false);
            Assert.That(Take(received), Is.EqualTo(@"second: 2\a"));
            await SendAsync(pipeName, "~Ta").ConfigureAwait(false);
            Assert.That(Take(received), Is.EqualTo("first: ~Ta"));

            first.Stop();
            await SendAsync(pipeName, "sa").ConfigureAwait(false);
            Assert.That(Take(received), Is.EqualTo("second: sa"));
            second.Stop();
        }

        [Test]
        public void ACameraWindowWithoutAFreePipeCanBeClosed()
        {
            var pipeName = $"KBD300A_Test_{Guid.NewGuid():N}";
            using (new NamedPipeServerStream(pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
            {
                var server = new KBD300ASimulatorServer();
                server.StartPipeServerAsync(pipeName);
                System.Threading.Thread.Sleep(700);

                Assert.That(server.Stop, Throws.Nothing);
            }
        }

        [Test]
        public async Task AMessageBoxDoesNotHoldUpTheClosingOfTheCameraWindow()
        {
            var pipeName = $"KBD300A_Test_{Guid.NewGuid():N}";
            using (var messageBoxShown = new System.Threading.ManualResetEventSlim())
            using (var messageBoxClosed = new System.Threading.ManualResetEventSlim())
            {
                var server = new KBD300ASimulatorServer();
                server.StartPipeServerAsync(pipeName, message =>
                {
                    messageBoxShown.Set();
                    messageBoxClosed.Wait(60000);
                    return true;
                });
                await SendAsync(pipeName, @"9\a").ConfigureAwait(false);
                Assert.That(messageBoxShown.Wait(30000), Is.True);

                var stop = Task.Run(server.Stop);
                var stopped = await Task.WhenAny(stop, Task.Delay(30000)).ConfigureAwait(false) == stop;
                messageBoxClosed.Set();

                Assert.That(stopped, Is.True);
                Assert.That(stop.Exception, Is.Null);
            }
        }

        private static string Take(System.Collections.Concurrent.BlockingCollection<string> received)
        {
            return received.TryTake(out var message, 30000) ? message : null;
        }

        private static async Task SendAsync(string pipeName, string message)
        {
            using (var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out))
            {
                await client.ConnectAsync(30000).ConfigureAwait(false);
                await client.WriteAsync(Encoding.ASCII.GetBytes($"{message}\r\n")).ConfigureAwait(false);
            }
        }

        private static async Task<string> ReadRequestAsync(TcpListener listener)
        {
            using (var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false))
            using (var stream = client.GetStream())
            using (var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true))
            {
                var firstLine = await reader.ReadLineAsync().ConfigureAwait(false);
                while (!String.IsNullOrEmpty(await reader.ReadLineAsync().ConfigureAwait(false)))
                {
                    // The headers are not needed.
                }
                await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 0\r\n\r\n")).ConfigureAwait(false);
                return firstLine;
            }
        }
    }
}
