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

        private sealed class TestCommandFactory : BaseCommandFactory
        {
            public TestCommandFactory(List<string> executed)
                : base(new Dictionary<string, Func<ICommand>> { { "PanToWest", () => new TestCommand(executed, "PanToWest") } }, preset => executed.Add($"Preset {preset}"))
            {
            }
        }

        private sealed class TestCommand : ICommand
        {
            private readonly List<string> executed;
            private readonly string name;

            public TestCommand(List<string> executed, string name)
            {
                this.executed = executed;
                this.name = name;
            }

            public void Execute()
            {
                executed.Add(name);
            }
        }
    }
}
