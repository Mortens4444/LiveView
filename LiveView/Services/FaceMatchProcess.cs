using LiveView.Core.Services;
using LiveView.Core.Services.FaceMatch;
using Microsoft.Extensions.Logging;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Services
{
    /// <summary>
    /// Runs LiveView.FaceMatch.exe, the program that compares the faces of two pictures. It is started for the first comparison, and it runs until this is disposed:
    /// it needs some seconds to load its model. When it stops, it is started again for the next comparison.
    /// </summary>
    public sealed class FaceMatchProcess : IDisposable
    {
        private readonly SemaphoreSlim turn = new SemaphoreSlim(1, 1);
        private readonly object sync = new object();
        private readonly ILogger logger;
        private readonly string fileName;
        private Process process;
        private bool disposed;

        public FaceMatchProcess(ILogger logger, string fileName = null)
        {
            this.logger = logger;
            this.fileName = fileName ?? Path.Combine(Application.StartupPath, "LiveView.FaceMatch.exe");
        }

        /// <exception cref="IOException">The program cannot be started or has stopped.</exception>
        public async Task<FaceMatchResult> MatchAsync(FaceMatchRequest request)
        {
            await turn.WaitAsync().ConfigureAwait(false);
            try
            {
                return await Task.Run(() => Match(request)).ConfigureAwait(false);
            }
            finally
            {
                turn.Release();
            }
        }

        /// <summary>A comparison that is running ends with an exception.</summary>
        public void Dispose()
        {
            lock (sync)
            {
                disposed = true;
                Stop();
            }
        }

        private FaceMatchResult Match(FaceMatchRequest request)
        {
            var current = GetProcess();
            try
            {
                var input = current.StandardInput.BaseStream;
                MessageProtocol.Write(input, request);
                return MessageProtocol.Read<FaceMatchResult>(current.StandardOutput.BaseStream) ?? throw new IOException("No answer.");
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is System.Text.Json.JsonException || ex is ObjectDisposedException || ex is InvalidOperationException)
            {
                lock (sync)
                {
                    if (!disposed)
                    {
                        logger.LogError(ex, "The program that compares the faces has stopped.");
                        Stop();
                    }
                }

                throw new IOException("The program that compares the faces has stopped.", ex);
            }
        }

        private Process GetProcess()
        {
            lock (sync)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                if (process != null && !process.HasExited)
                {
                    return process;
                }

                Stop();
                var started = new Process
                {
                    StartInfo = new ProcessStartInfo(fileName) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true }
                };
                started.ErrorDataReceived += (sender, e) =>
                {
                    if (!String.IsNullOrWhiteSpace(e.Data))
                    {
                        logger.LogWarning("LiveView.FaceMatch: {Message}", e.Data);
                    }
                };
                try
                {
                    started.Start();
                    started.BeginErrorReadLine();
                    X86CameraHost.AddToJob(started);
                }
                catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException)
                {
                    // It is not there, or it has stopped at once.
                    started.Dispose();
                    logger.LogError(ex, "{FileName} cannot be started.", fileName);
                    throw new IOException($"{Path.GetFileName(fileName)}: {ex.Message}", ex);
                }

                process = started;
                return process;
            }
        }

        /// <summary>Callers must hold the lock.</summary>
        private void Stop()
        {
            if (process == null)
            {
                return;
            }

            try
            {
                process.Kill();
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is Win32Exception)
            {
                // It has stopped already.
            }

            process.Dispose();
            process = null;
        }
    }
}
