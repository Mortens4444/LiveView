using Database.Services.PasswordHashers;
using LiveView.Core.Services;
using LiveView.Core.Services.VideoControl;
using LiveView.Models.VideoServer;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Services.VideoServer
{
    /// <summary>Asks a video server through LiveView.VideoControl.exe (the video control is 32-bit).</summary>
    public static class VideoServerConnector
    {
        private const int StartupMs = 10000; // the program's own start, above the server's timeout

        public static async Task<VideoServerConnectionResult> ConnectAsync(Database.Models.VideoServer server, int connectionTimeoutMs, ILogger logger = null, string fileName = null)
        {
            var request = new VideoServerRequest
            {
                Address = server.IpAddress,
                Username = server.Username,
                Password = VideoServerPasswordCryptor.PasswordDecrypt(server.EncryptedPassword),
                TimeoutMs = connectionTimeoutMs
            };

            try
            {
                var answer = await AskAsync(request, fileName ?? Path.Combine(Application.StartupPath, "LiveView.VideoControl.exe")).ConfigureAwait(true);
                var cameras = answer.Cameras.Select((camera, index) => new VideoServerCamera
                {
                    Index = index,
                    Guid = camera.Guid,
                    Name = camera.Name,
                    Status = VideoValue.ToObjects(camera.Status)
                }).ToList();
                var errorCode = answer.ErrorCode == VideoServerAnswer.NoAnswer ? VideoServerErrorHandler.TimeoutErrorCode : answer.ErrorCode;
                return new VideoServerConnectionResult(errorCode, cameras, VideoValue.ToObjects(answer.RecorderStatus));
            }
            catch (Exception ex) when (ex is IOException || ex is Win32Exception || ex is InvalidOperationException || ex is System.Text.Json.JsonException || ex is TimeoutException)
            {
                logger?.LogError(ex, "The video server {Address} cannot be asked.", server.IpAddress);
                return new VideoServerConnectionResult(VideoServerErrorHandler.UnknownErrorOccurred, new List<VideoServerCamera>(), null);
            }
        }

        private static async Task<VideoServerAnswer> AskAsync(VideoServerRequest request, string fileName)
        {
            var startInfo = new ProcessStartInfo(fileName, "server") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
            using (var process = Process.Start(startInfo))
            {
                X86CameraHost.AddToJob(process);
                try
                {
                    MessageProtocol.Write(process.StandardInput.BaseStream, request);
                    var reading = Task.Run(() => MessageProtocol.Read<VideoServerAnswer>(process.StandardOutput.BaseStream));
                    return await reading.WaitAsync(TimeSpan.FromMilliseconds(request.TimeoutMs + StartupMs)).ConfigureAwait(false)
                        ?? throw new IOException($"{Path.GetFileName(fileName)} gave no answer.");
                }
                finally
                {
                    if (!process.WaitForExit(2000))
                    {
                        process.Kill();
                    }
                }
            }
        }
    }
}
