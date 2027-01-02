using CameraForms.Network.Commands;
using CameraForms.Services;
using LiveView.Core.Interfaces;
using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace CameraForms.Tests.Services
{
    [TestFixture]
    public class BaseCommandFactoryTests
    {
        private List<string> executed;
        private TestCommandFactory commandFactory;

        [SetUp]
        public void SetUp()
        {
            executed = new List<string>();
            commandFactory = new TestCommandFactory(executed);
        }

        [TestCase("UserLoggedIn|7")]
        [TestCase("UserLoggedOut")]
        public void TheLoginOfAnotherUserIsNotAnError(string message)
        {
            Assert.That(commandFactory.CreateCommands(message), Is.Empty);
        }

        [Test]
        public void AnUnknownMessageIsAnError()
        {
            var commands = commandFactory.CreateCommands("Something");

            Assert.That(commands, Has.Count.EqualTo(1));
            Assert.That(commands[0], Is.TypeOf<ShowErrorCommand>());
        }

        [Test]
        public void TheMessagesOfTheKeyboardAreExecuted()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(commandFactory.ExecuteKbd300AMessage("32La"), Is.True);
                Assert.That(commandFactory.ExecuteKbd300AMessage(@"3\a"), Is.True);
                Assert.That(commandFactory.ExecuteKbd300AMessage("Not implemented..."), Is.False);
                Assert.That(executed, Is.EqualTo(new[] { "PanToWest", "Preset 3" }));
            }
        }

        [TestCase("PanToWest", "StopPanAndTilt")]
        [TestCase("ZoomIn", "StopZoom")]
        public void AMovingCameraIsStoppedOnceWhenItsWindowIsClosed(string move, string stop)
        {
            Execute(move);

            commandFactory.StopMovingCamera();
            commandFactory.StopMovingCamera();

            Assert.That(executed, Is.EqualTo(new[] { move, stop }));
        }

        [Test]
        public void ACameraMovedByTheKeyboardIsStoppedWhenItsWindowIsClosed()
        {
            _ = commandFactory.ExecuteKbd300AMessage("32La");
            _ = commandFactory.ExecuteKbd300AMessage("Ta");

            commandFactory.StopMovingCamera();

            Assert.That(executed, Is.EqualTo(new[] { "PanToWest", "ZoomIn", "StopPanAndTilt", "StopZoom" }));
        }

        [Test]
        public void AMessageWithAMoveAndTheClosingStopsTheCamera()
        {
            commandFactory.OnClose = commandFactory.StopMovingCamera;

            Execute($"PanToWest{Environment.NewLine}Close");

            Assert.That(executed, Is.EqualTo(new[] { "PanToWest", "StopPanAndTilt" }));
        }

        [Test]
        public void ACameraThatDoesNotMoveGetsNoStop()
        {
            commandFactory.StopMovingCamera();
            Execute("PanToWest");
            Execute("StopPanAndTilt");
            Execute("ZoomIn");
            Execute("StopZoom");
            executed.Clear();

            commandFactory.StopMovingCamera();

            Assert.That(executed, Is.Empty);
        }

        [Test]
        public void TheWayToAPresetIsNotEndedByTheClosing()
        {
            Execute("PanToWest");
            _ = commandFactory.ExecuteKbd300AMessage(@"3\a");
            commandFactory.StopMovingCamera();
            Execute("ZoomIn");
            Execute("MoveToPresetZero");
            commandFactory.StopMovingCamera();

            Assert.That(executed, Is.EqualTo(new[] { "PanToWest", "Preset 3", "ZoomIn", "MoveToPresetZero" }));
        }

        [Test]
        public void WithoutPresetsACameraGoesOnMovingSoItIsStopped()
        {
            commandFactory = new TestCommandFactory(executed, hasPresets: false);

            Execute("PanToWest");
            Execute("MoveToPresetZero");
            commandFactory.StopMovingCamera();

            Assert.That(executed, Is.EqualTo(new[] { "PanToWest", "MoveToPresetZero", "StopPanAndTilt" }));
        }

        [Test]
        public void AStopThatFailsDoesNotPreventTheClosingAndTheOtherStop()
        {
            Execute("PanToWest");
            Execute("ZoomIn");
            commandFactory.Failing = "StopPanAndTilt";

            Assert.That(commandFactory.StopMovingCamera, Throws.Nothing);
            Assert.That(executed, Is.EqualTo(new[] { "PanToWest", "ZoomIn", "StopZoom" }));
        }

        private void Execute(string messages)
        {
            foreach (var command in commandFactory.CreateCommands(messages))
            {
                command.Execute();
            }
        }

        private sealed class TestCommandFactory : BaseCommandFactory
        {
            public TestCommandFactory(List<string> executed, bool hasPresets = true)
                : base(new Dictionary<string, Func<ICommand>>(), hasPresets ? preset => executed.Add($"Preset {preset}") : (Action<int>)null)
            {
                foreach (var name in new[] { "PanToWest", "ZoomIn", "StopPanAndTilt", "StopZoom", "MoveToPresetZero" })
                {
                    CommandMap.Add(name, () => new TestCommand(() =>
                    {
                        if (name == Failing)
                        {
                            throw new InvalidOperationException("The camera is not connected.");
                        }
                        executed.Add(name);
                    }));
                }
                CommandMap.Add("Close", () => new TestCommand(() => OnClose()));
            }

            public string Failing { get; set; }

            public Action OnClose { get; set; }
        }

        private sealed class TestCommand : ICommand
        {
            private readonly Action execute;

            public TestCommand(Action execute)
            {
                this.execute = execute;
            }

            public void Execute()
            {
                execute();
            }
        }
    }
}
