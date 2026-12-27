using CameraForms.Network.Commands;
using LiveView.Core.Enums.Network;
using NUnit.Framework;
using Sequence.Services;
using System;

namespace Sequence.Tests.Services
{
    [TestFixture]
    public class SequenceCommandFactoryTests
    {
        [Test]
        public void TheCheckOfAnOlderServerIsIgnored()
        {
            var commands = SequenceCommandFactory.Create(null, null, null, null, $"{NetworkCommand.CheckSequenceProcess}{Environment.NewLine}");

            Assert.That(commands, Is.Empty);
        }

        [Test]
        public void AnUnknownMessageIsReported()
        {
            var commands = SequenceCommandFactory.Create(null, null, null, null, $"Something else{Environment.NewLine}");

            Assert.That(commands, Has.Count.EqualTo(1));
            Assert.That(commands[0], Is.TypeOf<ShowErrorCommand>());
        }
    }
}
