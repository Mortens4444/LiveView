using LiveView.Core.Services;
using NUnit.Framework;
using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace CameraForms.Tests.Services
{
    [TestFixture]
    public class ProcessWindowTests
    {
        private static readonly IntPtr Handle = new IntPtr(42);

        private readonly ConcurrentQueue<bool> shown = new ConcurrentQueue<bool>();

        [SetUp]
        public void Setup()
        {
            shown.Clear();
        }

        [Test]
        public async Task HidesAWindowThatAppearsLater()
        {
            var searches = 0;
            var window = new ProcessWindow(() => Interlocked.Increment(ref searches) < 3 ? IntPtr.Zero : Handle, () => false, Show);

            await window.SetVisibleAsync(false).ConfigureAwait(false);

            Assert.That(shown, Is.EqualTo(new[] { false }));
        }

        [Test]
        public async Task TheHandleIsKeptBecauseAHiddenWindowCannotBeFound()
        {
            var searches = 0;
            var window = new ProcessWindow(() => Interlocked.Increment(ref searches) == 1 ? Handle : IntPtr.Zero, () => false, Show);

            await window.SetVisibleAsync(false).ConfigureAwait(false);
            await window.SetVisibleAsync(true).ConfigureAwait(false);

            Assert.That(shown, Is.EqualTo(new[] { false, true }));
        }

        [Test]
        public async Task TheLastRequestWinsWhileTheWindowIsWaitedFor()
        {
            var exists = false;
            var window = new ProcessWindow(() => Volatile.Read(ref exists) ? Handle : IntPtr.Zero, () => false, Show);

            var requests = new[] { window.SetVisibleAsync(false), window.SetVisibleAsync(true), window.SetVisibleAsync(false) };
            Volatile.Write(ref exists, true);
            await Task.WhenAll(requests).ConfigureAwait(false);

            Assert.That(shown, Is.Not.Empty.And.All.False);
        }

        [Test]
        public async Task AStoppedProcessIsNotWaitedFor()
        {
            var window = new ProcessWindow(() => IntPtr.Zero, () => true, Show);

            await window.SetVisibleAsync(false).ConfigureAwait(false);

            Assert.That(shown, Is.Empty);
        }

        private void Show(IntPtr window, bool visible)
        {
            Assert.That(window, Is.EqualTo(Handle));
            shown.Enqueue(visible);
        }
    }
}
