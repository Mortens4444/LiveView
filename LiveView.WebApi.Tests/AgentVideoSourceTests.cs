using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.WebApi.Services;
using NSubstitute;
using NUnit.Framework;
using System;

namespace LiveView.WebApi.Tests
{
    public class AgentVideoSourceTests
    {
        private static readonly AgentVideoSource Webcam = new AgentVideoSource("192.0.2.5", 4500);

        private IVideoSourceRepository videoSources;

        [SetUp]
        public void SetUp()
        {
            videoSources = Substitute.For<IVideoSourceRepository>();
            videoSources.SelectVideoSourceAndAgentInfoByName(Arg.Any<string>(), Arg.Any<string>()).Returns(new Tuple<Agent, VideoSource>(null, null));
            videoSources.SelectVideoSourceAndAgentInfoByName("192.0.2.5", "webcam")
                .Returns(new Tuple<Agent, VideoSource>(new Agent { ServerIp = Webcam.ServerIp }, new VideoSource { Port = Webcam.Port }));
            videoSources.SelectVideoSourceInfo(3).Returns(new Tuple<string, string>("192.0.2.5", "webcam"));
        }

        [Test]
        public void ItIsFoundByItsId()
        {
            Assert.That(Find(new Camera { FullscreenMode = CameraMode.VideoSource, VideoSourceId = 3 }), Is.EqualTo(Webcam));
        }

        [Test]
        public void ItIsFoundByItsName()
        {
            Assert.That(Find(new Camera { FullscreenMode = CameraMode.VideoSource, StreamUrl = "192.0.2.5|webcam" }), Is.EqualTo(Webcam));
        }

        [TestCase("192.0.2.5|another webcam")]
        [TestCase("webcam")]
        [TestCase("")]
        [TestCase(null)]
        public void AnUnknownOrWrongNameIsNotFound(string streamUrl)
        {
            Assert.That(Find(new Camera { FullscreenMode = CameraMode.VideoSource, StreamUrl = streamUrl }), Is.Null);
        }

        [Test]
        public void ACameraThatShowsItsOwnStreamHasNone()
        {
            Assert.That(Find(new Camera { FullscreenMode = CameraMode.MortoGraphy, VideoSourceId = 3, StreamUrl = "192.0.2.5|webcam" }), Is.Null);
        }

        private AgentVideoSource Find(Camera camera) => AgentVideoSource.Find(camera, videoSources);
    }
}
