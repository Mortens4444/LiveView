using AxVIDEOCONTROL4Lib;
using Database.Models;
using Database.Services.PasswordHashers;
using System;

namespace LiveView.Services.VideoServer
{
    /// <summary>The motion measured by the ActiveX video control. Use it on the thread of the window of the control.</summary>
    public sealed class AxMotionSignal : IMotionSignal
    {
        private readonly AxVideoMotion axVideoMotion;
        private readonly Camera camera;
        private readonly Database.Models.VideoServer server;

        public AxMotionSignal(AxVideoMotion axVideoMotion, Camera camera, Database.Models.VideoServer server)
        {
            this.axVideoMotion = axVideoMotion ?? throw new ArgumentNullException(nameof(axVideoMotion));
            this.camera = camera ?? throw new ArgumentNullException(nameof(camera));
            this.server = server ?? throw new ArgumentNullException(nameof(server));
            axVideoMotion.onConnect += (sender, e) => Connected?.Invoke(this, EventArgs.Empty);
            axVideoMotion.onConnectFailed += (sender, e) => Disconnected?.Invoke(this, EventArgs.Empty);
            axVideoMotion.onDisconnect += (sender, e) => Disconnected?.Invoke(this, EventArgs.Empty);
        }

        public event EventHandler Connected;

        public event EventHandler Disconnected;

        public int Motion => axVideoMotion.Motion;

        public void Connect()
        {
            axVideoMotion.Connect(server.IpAddress, camera.Guid, server.Username, VideoServerPasswordCryptor.PasswordDecrypt(server.EncryptedPassword));
        }
    }
}
