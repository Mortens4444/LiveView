using LiveView.Core.Services;
using LiveView.Services.Serial;
using Microsoft.Extensions.Logging;
using Mtf.Joystick;
using System;
using System.Threading;

namespace LiveView.Services
{
    /// <summary>
    /// The stick (or the steering wheel) and the D-pad send PTZ commands. The joystick may be plugged in, unplugged and plugged in again while LiveView runs.
    /// The dead zone is about 15% of the way: a wheel does not turn back exactly to its middle.
    /// </summary>
    public sealed class JoystickConnection : IDisposable
    {
        private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(3);

        private readonly Action<string> send;
        private readonly ILogger logger;
        private readonly DeviceSearch search = new DeviceSearch(WinAPI.GetInputDevices);
        private readonly ConnectionKeeper connectionKeeper;

        /// <summary>The joystick that is being read; null when there is none.</summary>
        private object session;

        /// <param name="send">Sends a PTZ command to the camera; called on the thread that reads the joystick.</param>
        /// <param name="connectionChanged">Called in the background with false when the joystick was lost, and with true when it works (again).</param>
        public JoystickConnection(Action<string> send, Action<bool> connectionChanged, ILogger logger)
        {
            this.send = send ?? throw new ArgumentNullException(nameof(send));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            if (connectionChanged == null)
            {
                throw new ArgumentNullException(nameof(connectionChanged));
            }

            connectionKeeper = new ConnectionKeeper(
                () => IsConnected,
                () =>
                {
                    if (search.IsDue())
                    {
                        Open();
                    }
                },
                () =>
                {
                    logger.LogWarning("The joystick was disconnected.");
                    search.Restart();
                    JoystickHandler.StopJoystick();
                    connectionChanged(false);
                },
                () =>
                {
                    logger.LogInformation("The joystick was connected.");
                    connectionChanged(true);
                },
                CheckInterval);
        }

        public bool IsConnected => Volatile.Read(ref session) != null;

        /// <summary>Returns false when there is no joystick now; from then on it is opened in the background when it is plugged in.</summary>
        public bool Connect()
        {
            Open();
            connectionKeeper.Start();
            return IsConnected;
        }

        public void Dispose()
        {
            connectionKeeper.Dispose();
            JoystickHandler.StopJoystick();
        }

        private void Open()
        {
            var joystickPtz = new JoystickPtz(send);
            var rest = new JoystickRest();
            var current = new object();

            void Move(int deltaX, int deltaY)
            {
                var state = JoystickHandler.State;
                if (rest.IsReached)
                {
                    var hats = state?.PointOfViewControllers;
                    joystickPtz.Update(deltaX, deltaY, hats?.Length > 0 ? hats[0] : JoystickPtz.HatAtRest);
                }
                else if (state != null && rest.Add(state.X, state.Y))
                {
                    _ = JoystickHandler.CalibrateJoystick();
                }
            }

            Volatile.Write(ref session, current);
            var isOpen = JoystickHandler.InitializeJoystick(
                continuePulling: () => true,
                getDeltaModifier: () => 10,
                getMinimumDelta: () => 500,
                restAction: Move,
                forwardOrBackwardAction: Move,
                forwardWithLeftTurnAction: Move,
                forwardWithRightTurnAction: Move,
                backwardWithLeftTurnAction: Move,
                backwardWithRightTurnAction: Move,
                turnLeftOrRightAction: Move,
                afterPullingAction: () =>
                {
                    _ = Interlocked.CompareExchange(ref session, null, current);
                    joystickPtz.Update(0, 0);
                },
                errorAction: ex => logger.LogWarning(ex, "The joystick cannot be read."));
            if (!isOpen)
            {
                _ = Interlocked.CompareExchange(ref session, null, current);
            }
        }
    }
}
