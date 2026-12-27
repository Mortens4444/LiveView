using LiveView.Core.Services.Pipe;
using Microsoft.Extensions.Logging;
using Mtf.HardwareKey.Enums;
using Mtf.Serial.CustomEventArgs;
using Mtf.Serial.SerialDevices;
using System;

namespace LiveView.Services.Serial
{
    /// <summary>A Pelco KBD300A keyboard on a COM port: it controls the full screen cameras like the simulator.</summary>
    public sealed class KBD300A : IDisposable
    {
        private readonly PelcoKbd300A pelcoKbd300A;
        private readonly Kbd300AForwarder forwarder;

        public KBD300A(string comPort, ILogger logger)
        {
            pelcoKbd300A = new PelcoKbd300A(comPort) { Logger = logger };
            pelcoKbd300A.CommandArrived += PelcoKbd300A_CommandArrived;
            forwarder = new Kbd300AForwarder(Database.Constants.PipeServerName);
        }

        /// <summary>Opens the port; throws when it does not exist or another program uses it.</summary>
        public void Connect()
        {
            pelcoKbd300A.Connect();
        }

        public void Dispose()
        {
            pelcoKbd300A.CommandArrived -= PelcoKbd300A_CommandArrived;
            pelcoKbd300A.Dispose();
            forwarder.Dispose();
        }

        private void PelcoKbd300A_CommandArrived(object sender, CommandArrivedEventArgs e)
        {
            // The same limit as in MainPresenter.SendMessageToFullScreenCamera.
            if (Globals.HardwareKey.LiveViewEdition != LiveViewEdition.Basic)
            {
                forwarder.Send(e.Command);
            }
        }
    }
}
