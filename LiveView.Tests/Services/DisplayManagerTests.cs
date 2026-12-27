using LiveView.Core.Dto;
using LiveView.Core.Services;
using NUnit.Framework;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace LiveView.Tests.Services
{
    [TestFixture]
    public class DisplayManagerTests
    {
        private static readonly Size DrawnSize = new Size(400, 200);

        [Test]
        public void DisplaysLeftOfAndAboveThePrimaryOneAreInsideTheDrawnArea()
        {
            var bounds = GetBounds(Create(1, 0, 0), Create(2, -1920, -200), Create(3, 1920, 100));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(bounds.Values.Min(b => b.Left), Is.GreaterThanOrEqualTo(0));
                Assert.That(bounds.Values.Min(b => b.Top), Is.GreaterThanOrEqualTo(0));
                Assert.That(bounds.Values.Max(b => b.Right), Is.LessThanOrEqualTo(DrawnSize.Width));
                Assert.That(bounds.Values.Max(b => b.Bottom), Is.LessThanOrEqualTo(DrawnSize.Height));
                Assert.That(bounds["2"].Left, Is.LessThan(bounds["1"].Left));
                Assert.That(bounds["1"].Left, Is.LessThan(bounds["3"].Left));
                Assert.That(bounds["2"].Top, Is.LessThan(bounds["1"].Top));
            }
        }

        [Test]
        public void DisplaysOfAnAgentAreNextToTheOnesOfThisComputer()
        {
            var bounds = GetBounds(Create(1, 0, 0), Create(1, -1920, 0, "agent"), Create(2, 0, 0, "agent"));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(bounds["1agent"].Left, Is.GreaterThanOrEqualTo(bounds["1"].Right));
                Assert.That(bounds["2agent"].Left, Is.GreaterThan(bounds["1agent"].Left));
                Assert.That(bounds.Values.Max(b => b.Right), Is.LessThanOrEqualTo(DrawnSize.Width));
            }
        }

        [Test]
        public void NoDisplaysHaveNoBounds()
        {
            Assert.That(GetBounds(), Is.Empty);
        }

        private static Dictionary<string, Rectangle> GetBounds(params DisplayDto[] displays)
        {
            return new DisplayManager().GetScaledDisplayBounds(displays.ToList(), DrawnSize);
        }

        private static DisplayDto Create(int id, int x, int y, string host = null)
        {
            return new DisplayDto { DeviceName = $@"\\.\DISPLAY{id}", X = x, Y = y, Width = 1920, Height = 1080, MaxWidth = 1920, MaxHeight = 1080, Host = host };
        }
    }
}
