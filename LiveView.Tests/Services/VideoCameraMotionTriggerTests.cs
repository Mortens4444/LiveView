using Database.Models;
using LiveView.Services.VideoServer;
using NUnit.Framework;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Tests.Services
{
    /// <summary>Without the ActiveX video control: with a video server that answers as the test wants. Everything runs on one thread, like on the UI thread of LiveView.</summary>
    [TestFixture]
    public class VideoCameraMotionTriggerTests
    {
        private const int ReconnectIntervalMs = 50;

        private static readonly Camera Yard = new Camera { Id = 1, CameraName = "Yard", MotionTrigger = 10, MotionTriggerMinimumLength = 0 };

        private FakeSignal signal;
        private List<Exception> errors;
        private int motions;
        private CancellationTokenSource cancellation;
        private SynchronizationContext originalContext;
        private QueueSynchronizationContext context;

        [SetUp]
        public void SetUp()
        {
            signal = new FakeSignal();
            errors = new List<Exception>();
            motions = 0;
            cancellation = new CancellationTokenSource();
            originalContext = SynchronizationContext.Current;
            context = new QueueSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(context);
        }

        [TearDown]
        public void TearDown()
        {
            cancellation.Cancel();
            Pump(300);
            SynchronizationContext.SetSynchronizationContext(originalContext);
            cancellation.Dispose();
        }

        [Test]
        public void AMotionThatIsLargeEnoughIsReported()
        {
            signal.OnConnect = signal.Connects;
            var connected = Connect();
            Wait(() => connected.IsCompleted);
            Assert.That(connected.Result, Is.True);

            signal.Motion = 10;
            Pump(400);
            Assert.That(motions, Is.Zero, "It has to be larger than the trigger.");

            signal.Motion = 11;
            Wait(() => motions > 0);
        }

        [Test]
        public void ACameraWithoutAMinimumLengthIsReportedToo()
        {
            signal.OnConnect = signal.Connects;
            signal.Motion = 50;
            _ = Connect(new Camera { Id = 2, MotionTrigger = 10 });

            Wait(() => motions > 0);
        }

        [Test]
        public void TheWatchingGoesOnAfterTheVideoServerWasRestarted()
        {
            signal.OnConnect = signal.Connects;
            _ = Connect();
            Wait(() => signal.Attempts == 1);

            signal.OnConnect = signal.Disconnects;
            signal.Motion = 50;
            signal.Disconnects();
            Wait(() => signal.Attempts >= 3);
            Pump(200);
            var motionsWhileDisconnected = motions;

            signal.OnConnect = signal.Connects;
            Wait(() => motions > motionsWhileDisconnected);
            var attempts = signal.Attempts;
            Pump(300);
            Assert.That(signal.Attempts, Is.EqualTo(attempts), "A connected server is left alone.");
        }

        [Test]
        public void AVideoServerThatIsNotAvailableAtTheStartIsTriedAgain()
        {
            signal.OnConnect = () => throw new InvalidOperationException("no control");
            var failed = Connect();
            Assert.That(failed.Exception?.InnerException, Is.TypeOf<InvalidOperationException>(), "The caller logs it.");

            signal.OnConnect = signal.Disconnects;
            var connected = Connect();
            Wait(() => connected.IsCompleted);
            Assert.That(connected.Result, Is.False);

            signal.OnConnect = () => throw new InvalidOperationException("no control");
            Wait(() => errors.Count >= 2);

            signal.OnConnect = signal.Connects;
            signal.Motion = 50;
            Wait(() => motions > 0);
        }

        [Test]
        public void AServerThatAnswersAfterTheTimeoutIsWatched()
        {
            var connected = Connect();
            Wait(() => connected.IsCompleted);
            Assert.That(connected.Result, Is.False);

            signal.Motion = 50;
            signal.Connects();
            Wait(() => motions > 0);
            Assert.That(signal.Attempts, Is.EqualTo(1));
        }

        private Task<bool> Connect(Camera camera = null)
        {
            return VideoCameraMotionTrigger.ConnectAsync(signal, camera ?? Yard, () => motions++, errors.Add, 200, ReconnectIntervalMs, cancellation.Token);
        }

        private void Wait(Func<bool> condition)
        {
            var stopwatch = Stopwatch.StartNew();
            while (!condition())
            {
                Assert.That(stopwatch.ElapsedMilliseconds, Is.LessThan(20000), "It did not happen in time.");
                Pump(20);
            }
        }

        private void Pump(int milliseconds)
        {
            var stopwatch = Stopwatch.StartNew();
            do
            {
                context.RunWaiting();
                Thread.Sleep(5);
            }
            while (stopwatch.ElapsedMilliseconds < milliseconds);
        }

        private sealed class QueueSynchronizationContext : SynchronizationContext
        {
            private readonly ConcurrentQueue<Action> waiting = new ConcurrentQueue<Action>();

            public override void Post(SendOrPostCallback d, object state) => waiting.Enqueue(() => d(state));

            public void RunWaiting()
            {
                while (waiting.TryDequeue(out var action))
                {
                    action();
                }
            }
        }

        private sealed class FakeSignal : IMotionSignal
        {
            public event EventHandler Connected;

            public event EventHandler Disconnected;

            public int Motion { get; set; }

            public int Attempts { get; private set; }

            /// <summary>What the video server answers to a connection; null: nothing.</summary>
            public Action OnConnect { get; set; }

            public void Connect()
            {
                Attempts++;
                OnConnect?.Invoke();
            }

            public void Connects() => Connected?.Invoke(this, EventArgs.Empty);

            public void Disconnects() => Disconnected?.Invoke(this, EventArgs.Empty);
        }
    }
}
