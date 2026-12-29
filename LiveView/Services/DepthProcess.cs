using LiveView.Core.Services;
using LiveView.Core.Services.Depth;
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
    /// Runs LiveView.Depth.exe, the program that calculates how far the things on a picture are. It is started for the first picture, and it runs until this is disposed:
    /// it needs some seconds to load its model. When it stops, it is started again for the next picture.
    /// </summary>
    public sealed class DepthProcess : IDisposable
    {
        private readonly SemaphoreSlim turn = new SemaphoreSlim(1, 1);
        private readonly object sync = new object();
        private readonly ILogger logger;
        private readonly string fileName;
        private Process process;
        private bool disposed;

        public DepthProcess(ILogger logger, string fileName = null)
        {
            this.logger = logger;
            this.fileName = fileName ?? Path.Combine(Application.StartupPath, "LiveView.Depth.exe");
        }

        /// <exception cref="IOException">The program cannot be started or has stopped.</exception>
        public async Task<DepthResult> CalculateAsync(DepthRequest request)
        {
            await turn.WaitAsync().ConfigureAwait(false);
            try
            {
                return await Task.Run(() => Calculate(request)).ConfigureAwait(false);
            }
            finally
            {
                turn.Release();
            }
        }

        /// <summary>A calculation that is running ends with an exception.</summary>
        public void Dispose()
        {
            lock (sync)
            {
                disposed = true;
                Stop();
            }
        }

        private DepthResult Calculate(DepthRequest request)
        {
            var current = GetProcess();
            try
            {
                var input = current.StandardInput.BaseStream;
                request.Write(input);
                input.Flush();
                return DepthResult.Read(current.StandardOutput.BaseStream);
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is ObjectDisposedException || ex is InvalidOperationException)
            {
                lock (sync)
                {
                    if (!disposed)
                    {
                        logger.LogError(ex, "The program that calculates the depth of the pictures has stopped.");
                        Stop();
                    }
                }

                throw new IOException("The program that calculates the depth of the pictures has stopped.", ex);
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
                        logger.LogWarning("LiveView.Depth: {Message}", e.Data);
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
