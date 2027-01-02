using LiveView.Recording;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Recorder
{
    /// <summary>
    /// The Kinect, read by a process of its own: this program, started with <see cref="Argument"/>. Only the end of a process frees the sensor surely
    /// (see <see cref="KinectColorCamera"/>), and the recorder has to let it go for other programs without stopping the other cameras.
    /// The process writes packets to its standard output: the kind (1 byte), the length (4 bytes) and the content. Not thread safe.
    /// </summary>
    internal sealed class KinectProcess : IKinectCamera
    {
        public const string Argument = "--kinect";

        internal const byte OpenedPacket = (byte)'O';
        internal const byte ErrorPacket = (byte)'E';
        internal const byte ImagePacket = (byte)'J';

        private const int MaxPacketLength = 16 * 1024 * 1024;

        private static readonly TimeSpan ImageTimeout = TimeSpan.FromMilliseconds(500);
        private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(5);

        /// <summary>After a change of the settings the stream that stops may still use the sensor when the new one starts.</summary>
        private static readonly TimeSpan SensorTimeout = TimeSpan.FromSeconds(10);
        private static readonly SemaphoreSlim Sensor = new SemaphoreSlim(1, 1);

        private readonly Func<ProcessStartInfo> createStartInfo;
        private readonly TimeSpan openTimeout;
        private bool hasSensor;
        private Process process;
        private Task<(byte Kind, byte[] Content)> nextPacket;

        /// <param name="createStartInfo">Another program for the tests.</param>
        /// <param name="openTimeout">The sensor needs 2 to 7 seconds.</param>
        public KinectProcess(Func<ProcessStartInfo> createStartInfo = null, TimeSpan? openTimeout = null)
        {
            this.createStartInfo = createStartInfo ?? (() => new ProcessStartInfo(Environment.ProcessPath, Argument));
            this.openTimeout = openTimeout ?? TimeSpan.FromSeconds(30);
        }

        public void Open()
        {
            if (process != null)
            {
                return;
            }

            hasSensor = hasSensor || Sensor.Wait(SensorTimeout);
            if (!hasSensor)
            {
                throw new IOException("another camera of the recorder uses the Kinect");
            }

            try
            {
                process = Start();
                var packet = ReadPacket(openTimeout) ?? throw new IOException("the Kinect does not answer");
                if (packet.Kind != OpenedPacket)
                {
                    throw new IOException("the process of the Kinect sent an unexpected answer");
                }
            }
            catch (IOException)
            {
                Dispose();
                throw;
            }
        }

        public byte[] Read(TimeSpan timeout)
        {
            if (process == null)
            {
                throw new InvalidOperationException("The Kinect is not open.");
            }

            return ReadPacket(timeout)?.Content;
        }

        public void Dispose()
        {
            if (process != null)
            {
                try
                {
                    process.Kill();
                    _ = process.WaitForExit(ExitTimeout);
                }
                catch (Exception ex) when (ex is InvalidOperationException || ex is Win32Exception)
                {
                    // It has ended already.
                }

                process.Dispose();
                process = null;
                nextPacket = null;
            }

            if (hasSensor)
            {
                hasSensor = false;
                _ = Sensor.Release();
            }
        }

        /// <summary>The program of the process: sends the images of the Kinect until it is ended by the recorder, or ends itself when the recorder is gone.</summary>
        public static int Run()
        {
            var watcher = new Thread(EndWithTheRecorder) { IsBackground = true };
            watcher.Start();
            using (var output = Console.OpenStandardOutput())
            {
                try
                {
                    var kinect = new KinectColorCamera();
                    kinect.Open();
                    WritePacket(output, OpenedPacket, Array.Empty<byte>());
                    while (true)
                    {
                        var jpeg = kinect.Read(ImageTimeout);
                        if (jpeg != null)
                        {
                            WritePacket(output, ImagePacket, jpeg);
                        }
                    }
                }
                catch (IOException ex)
                {
                    try
                    {
                        WritePacket(output, ErrorPacket, Encoding.UTF8.GetBytes(ex.Message));
                    }
                    catch (IOException)
                    {
                        // The recorder is gone.
                    }

                    return 1;
                }
            }
        }

        internal static void WritePacket(Stream output, byte kind, byte[] content)
        {
            var header = new byte[5];
            header[0] = kind;
            _ = BitConverter.TryWriteBytes(header.AsSpan(1), content.Length);
            output.Write(header);
            output.Write(content);
            output.Flush();
        }

        /// <exception cref="IOException">The stream ended, or it is not one of packets.</exception>
        internal static (byte Kind, byte[] Content) ReadPacket(Stream input)
        {
            var header = new byte[5];
            input.ReadExactly(header);
            var length = BitConverter.ToInt32(header, 1);
            if ((header[0] != OpenedPacket && header[0] != ErrorPacket && header[0] != ImagePacket) || length < 0 || length > MaxPacketLength)
            {
                throw new IOException("the process of the Kinect sent an unexpected answer");
            }

            var content = new byte[length];
            input.ReadExactly(content);
            return (header[0], content);
        }

        /// <returns>Null when nothing came in this time; the next call waits for the same packet.</returns>
        private (byte Kind, byte[] Content)? ReadPacket(TimeSpan timeout)
        {
            if (nextPacket == null)
            {
                var output = process.StandardOutput.BaseStream;
                nextPacket = Task.Run(() => ReadPacket(output));
            }

            if (Task.WaitAny(new Task[] { nextPacket }, timeout) < 0)
            {
                return null;
            }

            var finished = nextPacket;
            nextPacket = null;
            (byte Kind, byte[] Content) packet;
            try
            {
                packet = finished.GetAwaiter().GetResult();
            }
            catch (EndOfStreamException ex)
            {
                throw new IOException("the process of the Kinect ended unexpectedly", ex);
            }

            return packet.Kind == ErrorPacket ? throw new IOException(Encoding.UTF8.GetString(packet.Content)) : packet;
        }

        private Process Start()
        {
            var startInfo = createStartInfo();
            startInfo.UseShellExecute = false;
            startInfo.CreateNoWindow = true;
            startInfo.RedirectStandardInput = true;
            startInfo.RedirectStandardOutput = true;
            try
            {
                return Process.Start(startInfo);
            }
            catch (Win32Exception ex)
            {
                throw new IOException($"the process of the Kinect cannot be started: {ex.Message}", ex);
            }
        }

        /// <summary>Nothing is ever written to the standard input: it ends with the recorder. An ordinary exit could wait for the Kinect runtime.</summary>
        private static void EndWithTheRecorder()
        {
            using (var input = Console.OpenStandardInput())
            {
                try
                {
                    while (input.Read(new byte[1]) > 0)
                    {
                    }
                }
                catch (IOException)
                {
                    // The recorder is gone.
                }
            }

            using (var current = Process.GetCurrentProcess())
            {
                current.Kill();
            }
        }
    }
}
