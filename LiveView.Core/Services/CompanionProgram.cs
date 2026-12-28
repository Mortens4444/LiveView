using LiveView.Core.Enums;
using Microsoft.Extensions.Logging;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace LiveView.Core.Services
{
    /// <summary>
    /// A program that LiveView starts when it is turned on in the general options: the web server and the agent of this computer.
    /// It runs in the job of LiveView: it stops with it (also when LiveView is killed). The server and camera management shows its state.
    /// </summary>
    public sealed class CompanionProgram
    {
        private const int MaxErrorLength = 4000;
        private const int StopTimeoutInMs = 5000;

        private static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(500);

        private readonly string name;
        private readonly object sync = new object();
        private CompanionProgramState state;
        private string error = String.Empty;
        private Process current;

        /// <param name="name">For the log, e.g. "web server".</param>
        public CompanionProgram(string name)
        {
            this.name = name;
        }

        /// <summary>Raised on any thread.</summary>
        public event EventHandler StateChanged;

        public CompanionProgramState State
        {
            get
            {
                lock (sync)
                {
                    return state;
                }
            }
        }

        /// <summary>Why it does not run, when its state is <see cref="CompanionProgramState.Failed"/>.</summary>
        public string Error
        {
            get
            {
                lock (sync)
                {
                    return error;
                }
            }
        }

        /// <summary>Starts it. When it stops while LiveView runs (e.g. its port is in use), the reason is written to the log.</summary>
        /// <param name="isAvailable">True when the started program can be used. Asked until then, it must not throw.</param>
        public void Start(ProcessStartInfo startInfo, Func<bool> isAvailable, ILogger logger)
        {
            var errors = new StringBuilder();
            var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            process.ErrorDataReceived += (sender, e) =>
            {
                lock (errors)
                {
                    if (e.Data != null && errors.Length < MaxErrorLength)
                    {
                        errors.AppendLine(e.Data);
                    }
                }
            };
            process.Exited += (sender, e) =>
            {
                lock (sync)
                {
                    if (current != process)
                    {
                        return; // Stop handles it, it must not be disposed while Stop waits for it.
                    }

                    current = null;
                }

                // Waits for the rest of the error output too.
                process.WaitForExit();
                string reason;
                lock (errors)
                {
                    reason = errors.ToString().Trim();
                }
                logger.LogError("The {Program} stopped, exit code: {ExitCode}. {Errors}", name, process.ExitCode, reason);
                Fail(reason.Length > 0 ? reason : $"Exit code: {process.ExitCode}");
                process.Dispose();
            };

            lock (sync)
            {
                current = process;
            }
            SetState(CompanionProgramState.Starting, String.Empty);
            try
            {
                if (!File.Exists(startInfo.FileName))
                {
                    throw new FileNotFoundException($"{Path.GetFileName(startInfo.FileName)} is not in the folder {Path.GetDirectoryName(startInfo.FileName)}.", startInfo.FileName);
                }

                process.Start();
                process.BeginErrorReadLine();
                X86CameraHost.AddToJob(process);
            }
            catch (Exception ex)
            {
                Fail(ex.Message);
                throw;
            }

            _ = WaitUntilAvailableAsync(isAvailable);
        }

        /// <summary>Stops it on purpose, and waits until it has stopped. Nothing happens when it does not run.</summary>
        public void Stop()
        {
            Process process;
            lock (sync)
            {
                process = current;
                current = null;
            }

            SetState(CompanionProgramState.NotStarted, String.Empty);
            if (process == null)
            {
                return;
            }

            try
            {
                process.Kill(true);
                process.WaitForExit(StopTimeoutInMs);
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is Win32Exception || ex is AggregateException)
            {
                // It has stopped by itself meanwhile, or it could not be started.
            }
            finally
            {
                process.Dispose();
            }
        }

        /// <summary>For a program that cannot be started, or has stopped.</summary>
        public void Fail(string reason)
        {
            SetState(CompanionProgramState.Failed, reason);
        }

        private async Task WaitUntilAvailableAsync(Func<bool> isAvailable)
        {
            while (State == CompanionProgramState.Starting)
            {
                if (isAvailable())
                {
                    // Not when it has stopped meanwhile.
                    SetState(CompanionProgramState.Running, String.Empty, CompanionProgramState.Starting);
                    return;
                }

                await Task.Delay(CheckInterval).ConfigureAwait(false);
            }
        }

        private void SetState(CompanionProgramState newState, string newError, CompanionProgramState? onlyFrom = null)
        {
            lock (sync)
            {
                if (onlyFrom.HasValue && state != onlyFrom)
                {
                    return;
                }

                state = newState;
                error = newError;
            }
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
