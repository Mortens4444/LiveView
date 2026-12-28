using CameraForms.Services;
using NUnit.Framework;

namespace CameraForms.Tests.Services
{
    [TestFixture]
    public class OwnScreenTests
    {
        [TestCase("http://127.0.0.1:4447/screen/1", ExpectedResult = true)]
        [TestCase("http://{username}:{password}@127.0.0.1:4447/screen/1", ExpectedResult = true)]
        [TestCase("http://localhost:4447/screens", ExpectedResult = true)]
        [TestCase("http://127.0.0.1:4447/screen/5", ExpectedResult = false, Description = "Another screen.")]
        [TestCase("http://127.0.0.1:4447/screen/11", ExpectedResult = false)]
        [TestCase("http://192.0.2.7:4447/screen/1", ExpectedResult = false, Description = "The screen of another computer.")]
        [TestCase("http://127.0.0.1:4448/video/screens", ExpectedResult = false)]
        [TestCase("127.0.0.1|0", ExpectedResult = false)]
        [TestCase(null, ExpectedResult = false)]
        public bool TheCameraOfTheScreenOfTheWindowIsFound(string url)
        {
            return OwnScreen.IsShownBy(url, @"\\.\DISPLAY1");
        }
    }
}
