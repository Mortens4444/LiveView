using Database.Models;
using LiveView.Network.Commands;
using LiveView.Presenters;
using LiveView.Services;
using LiveView.Services.Network;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;

namespace LiveView.Tests.Services
{
    [TestFixture]
    public class ServiceTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);

        [Test]
        public void RepeatedErrorIsLoggedOnceInTheInterval()
        {
            var filter = new RepeatedErrorFilter(TimeSpan.FromMinutes(10));
            var error = new InvalidOperationException("error");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(filter.ShouldLog("check", error, Now), Is.True);
                Assert.That(filter.ShouldLog("check", new InvalidOperationException("error"), Now.AddMinutes(9)), Is.False);
                Assert.That(filter.ShouldLog("other check", error, Now), Is.True);
                Assert.That(filter.ShouldLog("check", new InvalidOperationException("other error"), Now), Is.True);
                Assert.That(filter.ShouldLog("check", error, Now.AddMinutes(10)), Is.True);
            }
        }

        [Test]
        public void CameraIsRestartedALimitedNumberOfTimes()
        {
            var limiter = new RestartLimiter(2, TimeSpan.FromMinutes(10));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(limiter.TryRestart("camera", Now), Is.True);
                Assert.That(limiter.TryRestart("camera", Now.AddMinutes(1)), Is.True);
                Assert.That(limiter.TryRestart("camera", Now.AddMinutes(2)), Is.False);
                Assert.That(limiter.TryRestart("other camera", Now.AddMinutes(2)), Is.True);
                Assert.That(limiter.TryRestart("camera", Now.AddMinutes(10)), Is.True, "The first restart is older than the interval.");
                Assert.That(limiter.TryRestart("camera", Now.AddMinutes(10)), Is.False);
            }
        }

        [Test]
        public void ServerStartGivesUpWhenThePortIsInUse()
        {
            using var other = new TcpListener(IPAddress.Loopback, 0);
            other.Start();
            var port = ((IPEndPoint)other.LocalEndpoint).Port;
            var attempts = 0;

            var error = ServerStarter.TryStart(() =>
            {
                attempts++;
                using var server = new TcpListener(IPAddress.Loopback, port);
                server.Start();
            }, 3, TimeSpan.FromMilliseconds(10));

            Assert.That(error, Is.Not.Null);
            Assert.That(attempts, Is.EqualTo(3));
        }

        [Test]
        public void ServerStartIsRepeatedUntilThePortIsFree()
        {
            var attempts = 0;

            var error = ServerStarter.TryStart(() =>
            {
                if (++attempts < 3)
                {
                    throw new SocketException((int)SocketError.AddressAlreadyInUse);
                }
            }, 10, TimeSpan.FromMilliseconds(10));

            Assert.That(error, Is.Null);
            Assert.That(attempts, Is.EqualTo(3));
        }

        [TestCase("Data Source=server;Initial Catalog=LiveView;User ID=user;Password=secret;Encrypt=False;Pooling=False", false, false, false)]
        [TestCase("Server=server;Database=LiveView;UID=user;PWD=secret;Encrypt=Strict", false, true, true)]
        [TestCase("Data Source=server;Initial Catalog=LiveView;Trusted_Connection=SSPI;Encrypt=Optional", true, false, true)]
        public void ConnectionStringIsRead(string connectionString, bool integratedSecurity, bool encrypt, bool pooling)
        {
            var settings = ConnectionStringParts.Parse(connectionString);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(settings.DataSource, Is.EqualTo("server"));
                Assert.That(settings.DatabaseName, Is.EqualTo("LiveView"));
                Assert.That(settings.IntegratedSecurity, Is.EqualTo(integratedSecurity));
                Assert.That(settings.Username, Is.EqualTo(integratedSecurity ? String.Empty : "user"));
                Assert.That(settings.Password, Is.EqualTo(integratedSecurity ? String.Empty : "secret"));
                Assert.That(settings.Encrypt, Is.EqualTo(encrypt));
                Assert.That(settings.Pooling, Is.EqualTo(pooling));
            }
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("this is not a connection string")]
        [TestCase("Unknown Keyword=1")]
        public void InvalidConnectionStringIsEmpty(string connectionString)
        {
            var settings = ConnectionStringParts.Parse(connectionString);

            Assert.That(settings.DataSource, Is.Empty);
            Assert.That(settings.IntegratedSecurity, Is.False);
        }

        [TestCase("")]
        [TestCase(null)]
        [TestCase(";")]
        [TestCase("without end point")]
        public void AgentWithoutCamerasHasNoVideoSources(string cameraServers)
        {
            Assert.That(VideoCaptureSourcesResponseReceivedCommand.Parse(cameraServers), Is.Empty);
        }

        [Test]
        public void VideoSourcesOfAnAgentAreRead()
        {
            var videoSources = VideoCaptureSourcesResponseReceivedCommand.Parse("webcam=10.0.0.1:1000;a=b=10.0.0.1:1001;webcam=10.0.0.1:1002");

            Assert.That(videoSources, Is.EqualTo(new Dictionary<string, string> { ["webcam"] = "10.0.0.1:1002", ["a=b"] = "10.0.0.1:1001" }));
        }

        [Test]
        public void GridNumberIsThePlaceOfTheGridInTheSequence()
        {
            var grids = new[]
            {
                new SequenceGrid { GridId = 30, Number = 3 },
                new SequenceGrid { GridId = 10, Number = 1 },
                new SequenceGrid { GridId = 20, Number = 2 }
            };

            Assert.That(ControlCenterPresenter.GetGridNumber(grids, 20), Is.EqualTo(2));
            Assert.That(ControlCenterPresenter.GetGridNumber(grids, 30), Is.EqualTo(3));
        }
    }
}
