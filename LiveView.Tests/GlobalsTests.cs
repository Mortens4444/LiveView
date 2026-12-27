using LiveView.Core.Dto;
using LiveView.Core.Services;
using LiveView.Extensions;
using LiveView.Forms;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Windows.Forms;

namespace LiveView.Tests
{
    [TestFixture]
    [NonParallelizable]
    [Apartment(ApartmentState.STA)]
    public class GlobalsTests
    {
        private const string HostInfo = "10.0.0.1:4445";

        [TearDown]
        public void TearDown()
        {
            Globals.Agents.Clear();
            Globals.AgentPingTimes.Clear();
            Globals.VideoCaptureSources.Clear();
            DisplayManager.RemoteDisplays.Clear();
        }

        [Test]
        public void RemovingAnUnknownAgentRemovesItsPingTime()
        {
            Globals.AgentPingTimes[HostInfo] = DateTimeOffset.Now;

            Globals.RemoveAgent(HostInfo);
            Globals.RemoveAgent(null);

            Assert.That(Globals.AgentPingTimes, Is.Empty);
        }

        [Test]
        public void VideoSourcesAreRemovedBeforeTheAgent()
        {
            using var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
            Globals.Agents[HostInfo] = socket;
            Globals.AgentPingTimes[HostInfo] = DateTimeOffset.Now;
            Globals.VideoCaptureSources[socket] = new Dictionary<string, string> { ["webcam"] = "10.0.0.1:1000" };
            DisplayManager.RemoteDisplays.Add(new DisplayDto { AgentSocket = socket });
            var videoSourcesAtChange = -1;
            Globals.Agents.Changed += (sender, e) => videoSourcesAtChange = Globals.VideoCaptureSources.Count;

            Globals.RemoveAgent(HostInfo);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(videoSourcesAtChange, Is.Zero);
                Assert.That(Globals.Agents, Is.Empty);
                Assert.That(Globals.AgentPingTimes, Is.Empty);
                Assert.That(DisplayManager.RemoteDisplays, Is.Empty);
            }
        }

        [Test]
        public void ClosedSocketHasNoRemoteEndPoint()
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
            socket.Dispose();

            Assert.That(socket.GetRemoteEndPointOrNull(), Is.Null);
        }

        [TestCase(true, new[] { 1, 2 }, "A,D,B,C")]
        [TestCase(true, new[] { 2, 3 }, "A,B,C,D")]
        [TestCase(true, new[] { 0, 3 }, "A,B,C,D")]
        [TestCase(false, new[] { 1, 2 }, "B,C,A,D")]
        [TestCase(false, new[] { 0, 1 }, "A,B,C,D")]
        public void SelectedItemsOfAListAreMovedWithoutLosingAny(bool moveDown, int[] selectedIndexes, string expected)
        {
            using var listView = new ListView { MultiSelect = true };
            listView.Items.AddRange(new[] { "A", "B", "C", "D" }.Select(name => new ListViewItem(name) { Name = name }).ToArray());
            listView.CreateControl();
            _ = listView.Handle;
            foreach (var index in selectedIndexes)
            {
                listView.Items[index].Selected = true;
            }

            BaseView.MoveSelectedItems(listView, moveDown);

            Assert.That(String.Join(",", listView.Items.Cast<ListViewItem>().Select(item => item.Name)), Is.EqualTo(expected));
        }
    }
}
