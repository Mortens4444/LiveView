using LiveView.Recording;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;

namespace LiveView.Recorder.Tests
{
    [TestFixture]
    public class RecorderSettingsEditorTests
    {
        private const string File = """
            // Written by hand.
            {
              "Port": 4446, // not the default
              "Cameras": [
                {
                  "Id": 1, // the gate
                  "Name": "Kapu, őrség",
                  "record": true,
                  "Tracking": { "HomeUrl": "http://192.0.2.1/", "BottomExitUrls": [ "a", "b" ] },
                  "Folder": "D:\\Kapu",
                },
                { "Name": "Udvar", "Id": 2, "Sound": true }
              ]
            }
            """;

        [Test]
        public void OnlyTheSwitchesOfTheCameraAreChanged()
        {
            var expected = File.Replace("\"record\": true", "\"record\": false", StringComparison.Ordinal);

            Assert.That(Set(File, 1, false), Is.EqualTo(expected));
            Assert.That(Set(expected, 1, true), Is.EqualTo(File), "back");
        }

        [Test]
        public void AMissingSwitchIsAddedInTheFormatOfTheFile()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Set(File, 1, true, true, true), Is.EqualTo(File.Replace("\"Id\": 1,", "\"Id\": 1," + Separator(File) + "\"Continuous\": true," + Separator(File) + "\"Sound\": true,", StringComparison.Ordinal)));
                Assert.That(Set(File, 2, false), Is.EqualTo(File.Replace("\"Id\": 2, \"Sound\": true", "\"Id\": 2, \"Record\": false, \"Sound\": false", StringComparison.Ordinal)));
                Assert.That(Set(File, 2, true, false, true), Is.EqualTo(File), "nothing has changed");
            }
        }

        [Test]
        public void TheLoginOfAKnownCameraIsReplacedAndTheRestStays()
        {
            const string url = "rtsp://192.0.2.1:554/stream?a=1&b=2";
            var withLogin = File.Replace("\"record\": true,", "\"record\": true, \"url\": \"rtsp://192.0.2.1/old\", /* of the gate */ \"Password\": \"old\",", StringComparison.Ordinal);

            var changed = RecorderSettingsEditor.SetCamera(withLogin, 1, new RecorderCameraSettings { Record = true, Name = "Other", Url = url, UserName = "operator", Password = "se\\c\"ret" });

            var camera = RecorderSettings.Parse(changed).Cameras[0];
            using (Assert.EnterMultipleScope())
            {
                Assert.That((camera.Name, camera.Url, camera.UserName, camera.Password, camera.Folder), Is.EqualTo(("Kapu, őrség", url, "operator", "se\\c\"ret", "D:\\Kapu")));
                Assert.That(changed, Does.Contain("// the gate").And.Contain("/* of the gate */").And.Not.Contain("/old").And.Not.Contain("\"old\""));
                Assert.That(RecorderSettings.Parse(changed).Cameras[1].Fingerprint, Is.EqualTo(RecorderSettings.Parse(File).Cameras[1].Fingerprint));
                Assert.That(Set(changed, 1, true), Is.EqualTo(changed), "the login stays when it is not told");
            }
        }

        [TestCase(File)]
        [TestCase("{}")]
        [TestCase("{ \"Port\": 4446 }")]
        [TestCase("{ \"Cameras\": null }")]
        [TestCase("{ \"Cameras\": [], \"Port\": 4446 }")]
        [TestCase("{ \"Cameras\": [ { \"Id\": 3 }, ] }")]
        [TestCase("{\r\n  \"cameras\": [\r\n    { \"Id\": 3 }\r\n  ]\r\n}\r\n")]
        public void ANewCameraIsAdded(string json)
        {
            var before = RecorderSettings.Parse(json);

            var after = RecorderSettings.Parse(RecorderSettingsEditor.SetCamera(json, 9, new RecorderCameraSettings
            {
                Record = true, Sound = true, Name = "Új \"kamera\"", Url = "http://192.0.2.9/videostream.cgi?user=operator&pwd=secret", UserName = "operator", Password = "se\\cret"
            }));

            var camera = after.Cameras.Last();
            using (Assert.EnterMultipleScope())
            {
                Assert.That((camera.Id, camera.Name, camera.Url, camera.UserName, camera.Password), Is.EqualTo((9, "Új \"kamera\"", "http://192.0.2.9/videostream.cgi?user=operator&pwd=secret", "operator", "se\\cret")));
                Assert.That((camera.Record, camera.Continuous, camera.Sound), Is.EqualTo((true, false, true)));
                Assert.That(after.Cameras.SkipLast(1).Select(item => item.Fingerprint), Is.EqualTo(before.Cameras.Select(item => item.Fingerprint)));
                Assert.That(after.Port, Is.EqualTo(before.Port));
            }
        }

        [TestCase("{ \"Cameras\": [ { \"Id\": 1 } ]", 1, "http://192.0.2.1/")]
        [TestCase("{ \"Cameras\": [ { \"Id\": 1 }, { \"Id\": 1 } ] }", 1, "http://192.0.2.1/")]
        [TestCase("{}", 1, null, Description = "The recorder does not know the camera, and nobody told its URL.")]
        [TestCase("{}", 1, "mms://192.0.2.1/")]
        [TestCase("{ \"Cameras\": [ { \"Id\": 1 } ] }", 1, "mms://192.0.2.1/", Description = "A known camera cannot get a stream that cannot be recorded.")]
        public void AnInvalidChangeIsRefused(string json, int id, string url)
        {
            Assert.That(() => RecorderSettingsEditor.SetCamera(json, id, new RecorderCameraSettings { Record = true, Url = url }), Throws.TypeOf<InvalidDataException>());
        }

        private static string Set(string json, int id, bool record, bool continuous = false, bool sound = false)
        {
            return RecorderSettingsEditor.SetCamera(json, id, new RecorderCameraSettings { Record = record, Continuous = continuous, Sound = sound });
        }

        private static string Separator(string json)
        {
            return (json.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n") + "      ";
        }
    }
}
