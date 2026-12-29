using AxVIDEOCONTROL4Lib;
using LiveView.Core.Services;
using LiveView.Core.Services.VideoControl;
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LiveView.VideoControl
{
    /// <summary>
    /// Asks one video server for its cameras and recorder status, then ends. It ends without disconnecting: disconnecting from the event of the control hangs it.
    /// </summary>
    internal static class VideoServerQuery
    {
        public static int Run()
        {
            var request = MessageProtocol.Read<VideoServerRequest>(Console.OpenStandardInput());
            if (request == null)
            {
                return 1;
            }

            using (var output = Console.OpenStandardOutput())
            {
                var answered = false;
                void Answer(VideoServerAnswer answer)
                {
                    if (!answered)
                    {
                        answered = true;
                        MessageProtocol.Write(output, answer);
                        Application.ExitThread();
                    }
                }

                // The control needs a window handle and a message loop, but nothing is shown.
                using (var form = new Form())
                using (var server = new AxVideoServer())
                using (var timeout = new Timer { Interval = Math.Max(request.TimeoutMs, 1) })
                {
                    ((ISupportInitialize)server).BeginInit();
                    form.Controls.Add(server);
                    ((ISupportInitialize)server).EndInit();
                    _ = form.Handle;
                    _ = server.Handle;

                    server.onConnect += (sender, e) => Answer(Read(server));
                    server.onConnectFailed += (sender, e) => Answer(new VideoServerAnswer { ErrorCode = e.errorCode });
                    timeout.Tick += (sender, e) => Answer(new VideoServerAnswer { ErrorCode = VideoServerAnswer.NoAnswer });
                    timeout.Start();
                    try
                    {
                        server.Connect(request.Address, request.Username, request.Password);
                    }
                    catch (COMException ex)
                    {
                        Console.Error.WriteLine(ex);
                        return 1;
                    }

                    if (!answered)
                    {
                        Application.Run();
                    }

                    // Disposing a connected or connecting control can hang: the answer is out, so the process just ends.
                    output.Flush();
                    Environment.Exit(0);
                }
            }

            return 0;
        }

        private static VideoServerAnswer Read(AxVideoServer server)
        {
            var answer = new VideoServerAnswer { RecorderStatus = VideoValue.From(server.RecorderStatus()) };
            for (var i = 0; i < server.NumberOfCameras; i++)
            {
                answer.Cameras.Add(new VideoServerCameraInfo
                {
                    Guid = server.GetCameraID(i),
                    Name = server.GetCameraName(i),
                    Status = VideoValue.From(server.GetCameraStatus(i))
                });
            }

            return answer;
        }
    }
}
