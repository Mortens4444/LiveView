using LiveView.Recording;
using LiveView.Services;
using NUnit.Framework;
using System;
using System.Drawing;
using System.IO;
using System.Linq;

namespace LiveView.Tests.Services
{
    [TestFixture]
    public class VncRecorderTests
    {
        private string folder;
        private DateTime now;
        private VncRecorder recorder;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), $"LiveView.VncRecorderTests.{Guid.NewGuid():N}");
            now = new DateTime(2026, 12, 28, 10, 0, 0);
            recorder = new VncRecorder(folder, "pc:1", () => now);
        }

        [TearDown]
        public void TearDown()
        {
            recorder.Dispose();
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void ThePicturesAreInOneVideo()
        {
            Write(64, 5);
            Assert.That(recorder.Duration, Is.EqualTo(TimeSpan.FromSeconds(2)));
            Assert.That(recorder.FilePath, Is.EqualTo(Path.Combine(folder, "pc_1 2026-12-28 10-00-00.000.avi")));
            Assert.That(File.Exists(recorder.FilePath), Is.False, "not finished yet");

            recorder.Dispose();

            Assert.That(Directory.GetFiles(folder), Is.EqualTo(new[] { recorder.FilePath }));
            Assert.That(ReadHeader(recorder.FilePath, 16), Is.EqualTo(5), "pictures");
            Assert.That(ReadHeader(recorder.FilePath, 0), Is.EqualTo(500000), "microseconds between two pictures");
        }

        [Test]
        public void AScreenOfAnotherSizeIsInANewVideo()
        {
            Write(64, 2);
            Write(128, 3);
            recorder.Dispose();

            var videos = Directory.GetFiles(folder).OrderBy(path => path, StringComparer.Ordinal).ToList();
            Assert.That(videos.Select(Path.GetFileName), Is.EqualTo(new[] { "pc_1 2026-12-28 10-00-00.000.avi", "pc_1 2026-12-28 10-00-01.000.avi" }));
            Assert.That(videos.Select(video => ReadHeader(video, 16)), Is.EqualTo(new[] { 2, 3 }), "pictures");
            Assert.That(videos.Select(video => ReadHeader(video, 32)), Is.EqualTo(new[] { 64, 128 }), "width");
        }

        [Test]
        public void NothingIsWrittenBeforeTheFirstPictureAndAfterTheEnd()
        {
            recorder.Dispose();
            Write(64, 1);

            Assert.That(Directory.Exists(folder), Is.False);
            Assert.That(recorder.FilePath, Is.Null);
        }

        [Test]
        public void AFolderThatCannotBeWrittenIsAnError()
        {
            File.WriteAllText(folder, "a file has the name of the folder");
            try
            {
                Assert.That(() => Write(64, 1), Throws.InstanceOf<IOException>());
                Assert.That(recorder.Dispose, Throws.Nothing);
            }
            finally
            {
                File.Delete(folder);
            }
        }

        private void Write(int width, int count)
        {
            using (var picture = new Bitmap(width, 48))
            {
                for (var i = 0; i < count; i++)
                {
                    recorder.Write(picture);
                    now = now.AddSeconds(0.5);
                }
            }
        }

        /// <summary>A number of the main AVI header.</summary>
        private static int ReadHeader(string path, int offset)
        {
            var data = File.ReadAllBytes(path);
            var avih = System.Text.Encoding.ASCII.GetString(data).IndexOf("avih", StringComparison.Ordinal);
            return (int)BitConverter.ToUInt32(data, avih + 8 + offset);
        }
    }
}
