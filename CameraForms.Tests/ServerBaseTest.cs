using Mtf.Network;
using NUnit.Framework;

namespace CameraForms.Tests
{
    public abstract class ServerBaseTest
    {
        protected static Server Server { get; }

        static ServerBaseTest()
        {
            // A free port: a running LiveView listens on 4444.
            Server = new Server();
            Server.Start();
        }

        [OneTimeTearDown]
        public void BaseTearDown()
        {
            Server?.Stop();
            Server?.Dispose();
        }
    }
}
