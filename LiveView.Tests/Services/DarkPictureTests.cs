using LiveView.Services.Coloring;
using NUnit.Framework;
using System.Drawing;

namespace LiveView.Tests.Services
{
    [TestFixture]
    public class DarkPictureTests
    {
        private static readonly Color Background = Color.FromArgb(32, 32, 32);

        [TestCase(false)]
        [TestCase(true)]
        public void TheWhitePaperIsDarkAndTheLinesAreLight(bool isTransparent)
        {
            using (var plan = CreatePlan(isTransparent ? Color.Transparent : Color.White))
            using (var dark = DarkPicture.Create(plan, Background))
            {
                Assert.That(dark.Size, Is.EqualTo(plan.Size));
                AssertColor(dark.GetPixel(5, 5), Background);
                AssertColor(dark.GetPixel(20, 50), Color.White);

                var red = dark.GetPixel(60, 50);
                Assert.That(red.R, Is.GreaterThan(red.G + 60).And.GreaterThan(red.B + 60), $"the red line stays red: {red}");
                Assert.That(plan.GetPixel(20, 50).ToArgb(), Is.EqualTo(Color.Black.ToArgb()), "the picture of the map itself does not change");
            }
        }

        [Test]
        public void APhotoIsNotInverted()
        {
            using (var photo = new Bitmap(100, 100))
            {
                using (var graphics = Graphics.FromImage(photo))
                {
                    graphics.Clear(Color.DarkOliveGreen);
                    graphics.FillRectangle(Brushes.White, 0, 0, 100, 30);
                }

                Assert.That(DarkPicture.Create(photo, Background), Is.Null);
            }
        }

        private static Bitmap CreatePlan(Color paper)
        {
            var plan = new Bitmap(100, 100);
            using (var graphics = Graphics.FromImage(plan))
            {
                graphics.Clear(paper);
                graphics.FillRectangle(Brushes.Black, 15, 0, 10, 100);
                graphics.FillRectangle(Brushes.Red, 55, 0, 10, 100);
            }

            return plan;
        }

        private static void AssertColor(Color color, Color expected)
        {
            Assert.That(new[] { color.R, color.G, color.B }, Is.EqualTo(new[] { expected.R, expected.G, expected.B }).Within(3));
        }
    }
}
