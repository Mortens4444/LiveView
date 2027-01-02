using Database.Enums;
using Database.Models;
using LiveView.Core.Services;
using LiveView.Core.Services.MotionRecording;
using Mtf.Permissions.Enums;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CameraForms.Tests.Services
{
    [TestFixture]
    public class MotionPopupPtzTests
    {
        private static readonly Camera Yard = new Camera { Id = 1, CameraName = "Yard", IpAddress = "192.0.2.1" };
        private static readonly Camera Gate = new Camera { Id = 2, CameraName = "Gate", IpAddress = "192.0.2.2" };

        /// <summary>The commands that were sent: "camera name: URL".</summary>
        private List<string> sent;
        private List<CameraFunction> functions;
        private HashSet<CameraFunctionType> refused;
        private int functionReads;
        private MotionPopupPtz popupPtz;

        [SetUp]
        public void SetUp()
        {
            sent = new List<string>();
            refused = new HashSet<CameraFunctionType>();
            functionReads = 0;
            functions = new List<CameraFunction>();
            foreach (var camera in new[] { Yard, Gate })
            {
                AddFunction(camera, CameraFunctionType.PTZ_Right, "right");
                AddFunction(camera, CameraFunctionType.PTZ_Up, "up");
                AddFunction(camera, CameraFunctionType.PTZ_Up_And_Left, "upleft");
                AddFunction(camera, CameraFunctionType.PTZ_Zoom_In, "zoomin");
                AddFunction(camera, CameraFunctionType.PTZ_Load_Preset_0, "preset0");
                AddFunction(camera, CameraFunctionType.PTZ_Stop, "stop");
            }

            popupPtz = new MotionPopupPtz(
                camera =>
                {
                    functionReads++;
                    return functions.Where(function => function.CameraId == camera.Id).ToList();
                },
                camera => url => sent.Add($"{camera.CameraName}: {url}"),
                function => !refused.Contains(function));
        }

        [Test]
        public void WithoutAPopupNothingIsSent()
        {
            Assert.That(popupPtz.Send("PanToEast"), Is.False, "The Control Center tells the user to open a camera.");
            Assert.That(popupPtz.Send("StopPanAndTilt"), Is.False);
            Assert.That(sent, Is.Empty);
        }

        [Test]
        public void TheCameraOfThePopupIsMovedAndStopped()
        {
            popupPtz.SetPopups(new[] { Yard });

            Assert.That(popupPtz.Send("PanToEast"), Is.True);
            Assert.That(popupPtz.Send("StopPanAndTilt"), Is.True);

            Assert.That(sent, Is.EqualTo(new[] { "Yard: http://192.0.2.1/right", "Yard: http://192.0.2.1/stop" }));
        }

        [TestCase("TiltToNorth", "up")]
        [TestCase("PanToWestAndTiltToNorth", "upleft")]
        [TestCase("ZoomIn", "zoomin")]
        [TestCase("MoveToPresetZero", "preset0")]
        public void EveryPtzCommandSendsTheCustomCommandOfTheCamera(string message, string expected)
        {
            popupPtz.SetPopups(new[] { Yard });

            Assert.That(popupPtz.Send(message), Is.True);

            Assert.That(sent, Is.EqualTo(new[] { $"Yard: http://192.0.2.1/{expected}" }));
        }

        [Test]
        public void TheTopmostPopupGetsTheCommands()
        {
            popupPtz.SetPopups(new[] { Yard, Gate });
            _ = popupPtz.Send("PanToEast");
            _ = popupPtz.Send("StopPanAndTilt");

            // The user clicked on the popup of the yard.
            popupPtz.SetPopups(new[] { Gate, Yard });
            _ = popupPtz.Send("TiltToNorth");

            Assert.That(sent, Is.EqualTo(new[] { "Gate: http://192.0.2.2/right", "Gate: http://192.0.2.2/stop", "Yard: http://192.0.2.1/up" }));
        }

        [Test]
        public void AStopIsSentOnlyAfterAMove()
        {
            popupPtz.SetPopups(new[] { Yard });

            Assert.That(popupPtz.Send("StopPanAndTilt"), Is.True);
            Assert.That(popupPtz.Send("StopZoom"), Is.True);

            Assert.That(sent, Is.Empty, "A stop would stop a camera that somebody else moves, or that goes to a preset.");
        }

        [Test]
        public void AMoveIsStoppedOnlyOnce()
        {
            popupPtz.SetPopups(new[] { Yard });

            _ = popupPtz.Send("ZoomIn");
            _ = popupPtz.Send("StopZoom");
            _ = popupPtz.Send("StopPanAndTilt");

            Assert.That(sent, Is.EqualTo(new[] { "Yard: http://192.0.2.1/zoomin", "Yard: http://192.0.2.1/stop" }));
        }

        [Test]
        public void GoingToAPresetIsNotStopped()
        {
            popupPtz.SetPopups(new[] { Yard });

            _ = popupPtz.Send("MoveToPresetZero");
            _ = popupPtz.Send("StopPanAndTilt");
            popupPtz.SetPopups(Array.Empty<Camera>());

            Assert.That(sent, Is.EqualTo(new[] { "Yard: http://192.0.2.1/preset0" }));
        }

        [Test]
        public void ACameraIsStoppedWhenItsPopupIsClosedWhileItMoves()
        {
            popupPtz.SetPopups(new[] { Yard });
            _ = popupPtz.Send("PanToEast");

            popupPtz.SetPopups(Array.Empty<Camera>());

            Assert.That(sent.Last(), Is.EqualTo("Yard: http://192.0.2.1/stop"), "The stop of the joystick has no camera any more.");
            Assert.That(popupPtz.Send("StopPanAndTilt"), Is.False);
            Assert.That(sent, Has.Count.EqualTo(2));
        }

        [Test]
        public void ACameraIsStoppedWhenAnotherPopupComesAboveItWhileItMoves()
        {
            popupPtz.SetPopups(new[] { Yard });
            _ = popupPtz.Send("PanToEast");

            popupPtz.SetPopups(new[] { Yard, Gate });
            _ = popupPtz.Send("StopPanAndTilt");

            Assert.That(sent, Is.EqualTo(new[] { "Yard: http://192.0.2.1/right", "Yard: http://192.0.2.1/stop" }), "The stop of the joystick must not go to the gate: it was not moved.");
        }

        [Test]
        public void AMovingCameraGoesOnWhenAPopupAppearsBelowItOrAnotherOneIsClosed()
        {
            popupPtz.SetPopups(new[] { Gate, Yard });
            _ = popupPtz.Send("PanToEast");

            popupPtz.SetPopups(new[] { Yard });
            popupPtz.SetPopups(new[] { Gate, Yard });

            Assert.That(sent, Is.EqualTo(new[] { "Yard: http://192.0.2.1/right" }));
        }

        [Test]
        public void ACameraIsStoppedWhenTheCommandsGoToAFullScreenCamera()
        {
            popupPtz.SetPopups(new[] { Yard });
            _ = popupPtz.Send("PanToEast");

            popupPtz.Release();
            popupPtz.Release();

            Assert.That(sent, Is.EqualTo(new[] { "Yard: http://192.0.2.1/right", "Yard: http://192.0.2.1/stop" }));
        }

        [Test]
        public void ACommandTheUserMustNotUseIsNotSent()
        {
            refused.Add(CameraFunctionType.PTZ_Right);
            popupPtz.SetPopups(new[] { Yard });

            Assert.That(popupPtz.Send("PanToEast"), Is.True, "There is a camera: the Control Center must not tell the user to open one.");
            _ = popupPtz.Send("StopPanAndTilt");

            Assert.That(sent, Is.Empty);
        }

        [Test]
        public void ThePermissionsAreTheOnesOfThePtzButtons()
        {
            var popupPtzOfPanOnly = new MotionPopupPtz(
                camera => functions.Where(function => function.CameraId == camera.Id),
                camera => url => sent.Add(url),
                function => PtzPermission.MayUse(function, permission => permission == CameraManagementPermissions.Pan));
            popupPtzOfPanOnly.SetPopups(new[] { Yard });

            _ = popupPtzOfPanOnly.Send("TiltToNorth");
            _ = popupPtzOfPanOnly.Send("PanToWestAndTiltToNorth");
            _ = popupPtzOfPanOnly.Send("ZoomIn");
            _ = popupPtzOfPanOnly.Send("MoveToPresetZero");
            _ = popupPtzOfPanOnly.Send("PanToEast");

            Assert.That(sent, Is.EqualTo(new[] { "http://192.0.2.1/right" }));
        }

        [Test]
        public void ACameraWithoutTheCustomCommandGetsNothing()
        {
            _ = functions.RemoveAll(function => function.CameraId == Yard.Id && function.FunctionId != CameraFunctionType.PTZ_Up);
            AddFunction(Yard, CameraFunctionType.PTZ_Zoom_In, " ");
            popupPtz.SetPopups(new[] { Yard });

            Assert.That(popupPtz.Send("PanToEast"), Is.True);
            Assert.That(popupPtz.Send("ZoomIn"), Is.True);
            Assert.That(sent, Is.Empty);

            // It has no stop command either.
            _ = popupPtz.Send("TiltToNorth");
            _ = popupPtz.Send("StopPanAndTilt");
            Assert.That(sent, Is.EqualTo(new[] { "Yard: http://192.0.2.1/up" }));
        }

        [TestCase("Close")]
        [TestCase("ShowPreviousGrid")]
        [TestCase("")]
        [TestCase("no such command")]
        public void AnythingElseThanAPtzCommandIsNotHandled(string message)
        {
            popupPtz.SetPopups(new[] { Yard });

            Assert.That(popupPtz.Send(message), Is.False);
            Assert.That(sent, Is.Empty);
        }

        [Test]
        public void TheCustomCommandsAreReadOnceForAPopupAndAgainForTheNextOne()
        {
            popupPtz.SetPopups(new[] { Yard });
            Assert.That(functionReads, Is.Zero, "A popup that is not moved needs no commands.");

            _ = popupPtz.Send("PanToEast");
            _ = popupPtz.Send("StopPanAndTilt");
            popupPtz.SetPopups(new[] { Gate, Yard });
            _ = popupPtz.Send("TiltToNorth");
            Assert.That(functionReads, Is.EqualTo(1));

            // The popup is closed, the command is changed, and the camera moves again.
            popupPtz.SetPopups(new[] { Gate });
            functions.Single(function => function.CameraId == Yard.Id && function.FunctionId == CameraFunctionType.PTZ_Up).FunctionCallback = "http://{ip_address}/up2";
            popupPtz.SetPopups(new[] { Gate, Yard });
            _ = popupPtz.Send("TiltToNorth");

            Assert.That(sent.Last(), Is.EqualTo("Yard: http://192.0.2.1/up2"));
            Assert.That(functionReads, Is.EqualTo(2));
        }

        private void AddFunction(Camera camera, CameraFunctionType function, string path)
        {
            functions.Add(new CameraFunction
            {
                CameraId = camera.Id,
                FunctionId = function,
                FunctionCallback = String.IsNullOrWhiteSpace(path) ? path : $"http://{{ip_address}}/{path}"
            });
        }
    }
}
