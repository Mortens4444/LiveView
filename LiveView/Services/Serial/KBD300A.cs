using LiveView.Core.Services.Pipe;
using Microsoft.Extensions.Logging;
using Mtf.HardwareKey.Enums;
using Mtf.Serial.CustomEventArgs;
using Mtf.Serial.SerialDevices;
using System;
using System.IO.Ports;
using System.Linq;

namespace LiveView.Services.Serial
{
    /// <summary>
    /// A Pelco KBD300A keyboard on a COM port: it controls the full screen cameras like the simulator.
    /// It may be unplugged and plugged in again at any time, and it may be plugged in only after the start of LiveView.
    /// </summary>
    public sealed class KBD300A : IDisposable
    {
        private const string StopEverything = "sa";
        private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(3);

        private readonly PelcoKbd300A pelcoKbd300A;
        private readonly ConnectionKeeper connectionKeeper;
        private readonly Kbd300AForwarder forwarder;
        private readonly Func<string, bool> mayUse;
        private readonly ILogger logger;

        /// <summary>The port is in the list of the ports while it is open: when it disappears from there, the device was removed.</summary>
        private volatile bool isListed;

        /// <param name="mayUse">Whether the user who is logged in now may send the message, see <see cref="Kbd300APtz.MayUse"/>.</param>
        public KBD300A(string comPort, Func<string, bool> mayUse, ILogger logger)
        {
            this.mayUse = mayUse ?? throw new ArgumentNullException(nameof(mayUse));
            this.logger = logger;
            pelcoKbd300A = new PelcoKbd300A(comPort) { Logger = logger };
            pelcoKbd300A.CommandArrived += PelcoKbd300A_CommandArrived;
            forwarder = new Kbd300AForwarder(Database.Constants.PipeServerName);
            connectionKeeper = new ConnectionKeeper(IsConnected, Open, OnConnectionLost, OnConnectedAgain, CheckInterval);
        }

        /// <summary>
        /// Opens the port; throws when it does not exist or another program uses it. From then on a closed port is opened in the background
        /// as soon as it is possible, after an exception too.
        /// </summary>
        public void Connect()
        {
            try
            {
                Open();
            }
            finally
            {
                connectionKeeper.Start();
            }
        }

        public void Dispose()
        {
            connectionKeeper.Dispose();
            pelcoKbd300A.CommandArrived -= PelcoKbd300A_CommandArrived;
            pelcoKbd300A.Dispose();
            forwarder.Dispose();
        }

        private void Open()
        {
            pelcoKbd300A.Disconnect(); // The port of a removed device stays in use until it is closed.
            pelcoKbd300A.Connect();
            isListed = IsInPortList();
        }

        private bool IsConnected()
        {
            return pelcoKbd300A.IsOpen && (!isListed || IsInPortList());
        }

        private bool IsInPortList()
        {
            return SerialPort.GetPortNames().Contains(pelcoKbd300A.PortName, StringComparer.OrdinalIgnoreCase);
        }

        private void OnConnectionLost()
        {
            // The released joystick cannot send the stop any more. It does nothing with a camera that is not moving.
            forwarder.Send(StopEverything);
            logger?.LogWarning("The connection of the KBD300A keyboard ({PortName}) is lost. It is opened again when the keyboard is plugged in.", pelcoKbd300A.PortName);
        }

        private void OnConnectedAgain()
        {
            logger?.LogInformation("The KBD300A keyboard ({PortName}) is connected again.", pelcoKbd300A.PortName);
        }

        private void PelcoKbd300A_CommandArrived(object sender, CommandArrivedEventArgs e)
        {
            // The same limit as in MainPresenter.SendMessageToFullScreenCamera.
            if (Globals.HardwareKey.LiveViewEdition != LiveViewEdition.Basic && mayUse(e.Command))
            {
                forwarder.Send(e.Command);
            }
        }
    }
}
