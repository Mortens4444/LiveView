using LiveView.Core.Services;
using LiveView.Core.Services.FaceMatch;
using NUnit.Framework;
using OpenCvSharp;
using System;
using System.IO;

namespace LiveView.FaceMatch.Tests
{
    [TestFixture]
    public class FaceMatchTests
    {
        // The numbers of the original (imageto3d/faceid/score.py).
        [TestCase(0.339, "good", null, 50.0)]
        [TestCase(0.308, "good", 12.0, 50.0)]
        [TestCase(0.280, "tiny", 12.0, 50.0)]
        [TestCase(1.0, "good", null, 99.0)]
        [TestCase(-1.0, "good", null, 1.0)]
        public void Percent_FollowsTheCurveOfTheClass(double likeness, string quality, double? yearsApart, double expected)
        {
            Assert.That(Score.Percent(likeness, quality, yearsApart), Is.EqualTo(expected).Within(1e-6));
        }

        [Test]
        public void Similarity_FindsTheTurnAndTheScale()
        {
            // The template itself, turned by 90 degrees and doubled: going back is half the size, turned back.
            var template = new[] { new Point2d(38.2946, 51.6963), new Point2d(73.5318, 51.5014), new Point2d(56.0252, 71.7366), new Point2d(41.5493, 92.3655), new Point2d(70.7299, 92.2041) };
            var moved = Array.ConvertAll(template, p => new Point2d(-2 * p.Y, 2 * p.X));
            var m = FaceAlignment.Similarity(moved);
            for (var i = 0; i < template.Length; i++)
            {
                Assert.That((m[0] * moved[i].X) + (m[1] * moved[i].Y) + m[2], Is.EqualTo(template[i].X).Within(1e-6));
                Assert.That((m[3] * moved[i].X) + (m[4] * moved[i].Y) + m[5], Is.EqualTo(template[i].Y).Within(1e-6));
            }
        }

        [Test]
        public void Match_SaysWhenThereIsNoFace()
        {
            using (var matcher = new FaceMatcher())
            using (var black = new Mat(200, 200, MatType.CV_8UC3, Scalar.Black))
            {
                var picture = black.ImEncode(".png");
                var result = matcher.Match(new FaceMatchRequest { PictureA = picture, PictureB = picture });
                Assert.That(result.Error, Is.EqualTo("No face was found on picture A."));
            }
        }

        [Test]
        public void Protocol_CarriesTheRequest()
        {
            using (var stream = new MemoryStream())
            {
                MessageProtocol.Write(stream, new FaceMatchRequest { PictureA = new byte[] { 1, 2 }, AgeB = 30 });
                stream.Position = 0;
                var read = MessageProtocol.Read<FaceMatchRequest>(stream);
                Assert.That(read.PictureA, Is.EqualTo(new byte[] { 1, 2 }));
                Assert.That(read.AgeB, Is.EqualTo(30));
                Assert.That(MessageProtocol.Read<FaceMatchRequest>(stream), Is.Null);
            }
        }
    }
}
