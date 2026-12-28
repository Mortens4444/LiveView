using LiveView.Agent.Maui.Enums.Network;
using LiveView.Core.Services.Net;
using Plugin.Maui.Audio;

namespace LiveView.Agent.Maui
{
    /// <summary>
    /// Sends one speech from the microphone of the phone to LiveView, which plays it on the sound output of its computer. The microphone is on only from
    /// <see cref="StartAsync"/> to <see cref="StopAsync"/>. The messages are described at <see cref="VoiceCipher"/>.
    /// </summary>
    public sealed class VoiceSender
    {
        private static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(5);

        private readonly LiveViewConnector connector;
        private readonly string password;
        private readonly IAudioStreamer microphone;
        private readonly TaskCompletionSource<string> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly object sync = new();
        private VoiceCipher? cipher;
        private bool speaking;
        private bool stopped;

        /// <param name="password">The camera stream password: the speech is encrypted with it.</param>
        public VoiceSender(LiveViewConnector connector, string password)
        {
            this.connector = connector;
            this.password = password;
            microphone = AudioManager.Current.CreateStreamer();
            microphone.Options.SampleRate = VoiceCipher.SampleRate;
            microphone.Options.Channels = ChannelType.Mono;
            microphone.Options.BitDepth = BitDepth.Pcm16bit;
        }

        /// <summary>
        /// Raised on a background thread with the reason when the speech cannot go on; <see cref="StopAsync"/> has to be called then too.
        /// </summary>
        public event EventHandler<string>? Failed;

        /// <summary>
        /// Asks LiveView, and turns the microphone on when it can play the speech.
        /// </summary>
        /// <exception cref="InvalidOperationException">LiveView cannot play it; the message tells the reason.</exception>
        /// <exception cref="OperationCanceledException"><see cref="StopAsync"/> was called meanwhile.</exception>
        public async Task StartAsync()
        {
            connector.VoiceAnswered += Connector_VoiceAnswered;
            connector.Disconnected += Connector_Disconnected;

            // Off the UI thread: the password is hashed.
            cipher = await Task.Run(() => VoiceCipher.Create(password));
            if (!await Task.Run(() => connector.Send($"{NetworkCommand.VoiceStart}|{cipher.Token}")))
            {
                throw new InvalidOperationException("The phone is not connected to LiveView.");
            }

            string error;
            try
            {
                error = await answer.Task.WaitAsync(AnswerTimeout);
            }
            catch (TimeoutException)
            {
                throw new InvalidOperationException("LiveView does not answer. Update it if it is older than this app.");
            }
            if (error.Length > 0)
            {
                throw new InvalidOperationException(error);
            }

            ThrowIfStopped();
            speaking = true;
            microphone.OnAudioCaptured += Microphone_OnAudioCaptured;
            await microphone.StartAsync();
            if (stopped)
            {
                // StopAsync came before the microphone was on, so it did not turn it off.
                await microphone.StopAsync();
                ThrowIfStopped();
            }
        }

        /// <summary>
        /// Turns the microphone off and ends the speech; it can be called after a failed <see cref="StartAsync"/> too.
        /// </summary>
        public async Task StopAsync()
        {
            stopped = true;
            connector.VoiceAnswered -= Connector_VoiceAnswered;
            connector.Disconnected -= Connector_Disconnected;
            microphone.OnAudioCaptured -= Microphone_OnAudioCaptured;
            try
            {
                if (microphone.IsStreaming)
                {
                    await microphone.StopAsync();
                }
            }
            finally
            {
                // Off the UI thread: the last piece of the sound may still be on its way on a slow network.
                await Task.Run(() =>
                {
                    lock (sync)
                    {
                        cipher?.Dispose();
                        cipher = null;
                    }
                    connector.Send($"{NetworkCommand.VoiceStop}|");
                });
            }
        }

        private void ThrowIfStopped()
        {
            if (stopped)
            {
                throw new OperationCanceledException("The speech is stopped.");
            }
        }

        private void Microphone_OnAudioCaptured(object? sender, AudioStreamEventArgs e)
        {
            lock (sync)
            {
                if (cipher != null && e.Audio.Length > 0)
                {
                    // A piece that cannot be sent is lost; the connector notices a lost connection.
                    connector.Send($"{NetworkCommand.VoiceData}|{cipher.Encrypt(e.Audio)}");
                }
            }
        }

        private void Connector_VoiceAnswered(object? sender, string error)
        {
            if (!answer.TrySetResult(error) && speaking && error.Length > 0)
            {
                Failed?.Invoke(this, error);
            }
        }

        private void Connector_Disconnected(object? sender, EventArgs e)
        {
            const string reason = "The connection to LiveView is lost.";
            if (!answer.TrySetResult(reason))
            {
                Failed?.Invoke(this, reason);
            }
        }
    }
}
