using Database.Enums;
using Database.Models;
using CameraForms.Dto;
using NUnit.Framework;
using Sequence.Dto;
using Sequence.Services;
using System.Drawing;

namespace Sequence.Tests.Services
{
    [TestFixture]
    public class CameraArgumentsTests
    {
        private static readonly Rectangle Cell = new Rectangle(-1920, 0, 960, 540);

        [Test]
        public void CameraIsGivenByItsId()
        {
            var camera = new FFMpegCameraInfo { GridCamera = new GridCamera { CameraId = 12, CameraMode = CameraMode.FFMpeg } };

            Assert.That(GridSequenceManager.GetCameraArguments(3, camera, Cell), Is.EqualTo("0 3 12 -1920 0 960 540 3"));
        }

        [Test]
        public void NameOfAVideoSourceStaysOneArgument()
        {
            var camera = new VideoCaptureSourceCameraInfo
            {
                GridCamera = new GridCamera { CameraMode = CameraMode.VideoSource },
                ServerIp = "192.168.0.10",
                VideoSourceName = "HD USB Camera"
            };

            Assert.That(GridSequenceManager.GetCameraArguments(3, camera, Cell), Is.EqualTo("0 3 \"192.168.0.10\" \"HD USB Camera\" -1920 0 960 540 1"));
        }
    }
}
