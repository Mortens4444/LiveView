using Android.Content;
using Android.Media;
using Android.Media.Audiofx;
using LiveView.Agent.Maui.Interfaces;
using LiveView.Core.Services.Net;

namespace LiveView.Agent.Maui;

/// <summary>
/// The microphone and the loudspeaker as a video call uses them: the phone removes the sound of its loudspeaker from the one of its microphone, so the other
/// side does not hear itself. The headset is used when there is one.
/// </summary>
public sealed class CallSound : ICallSound
{
    private const int BytesPerSample = 2;

    /// <summary>
    /// 40 ms: a smaller piece would only be more messages.
    /// </summary>
    private const int PieceBytes = CallCipher.SampleRate / 25 * BytesPerSample;

    /// <summary>
    /// The playing starts so much later (120 ms), so that a piece that comes a little late does not interrupt it.
    /// </summary>
    private const int StartFrames = CallCipher.SampleRate * 12 / 100;

    /// <summary>
    /// When so much is waiting (400 ms), the new pieces are left out: the voice would fall behind.
    /// </summary>
    private const int MaxWaitingFrames = CallCipher.SampleRate * 40 / 100;

    private readonly object playing = new();
    private readonly Action<byte[]> captured;
    private readonly AudioManager audioManager;
    private readonly Mode previousMode;
    private readonly AudioFocusRequestClass? focusRequest;
    private readonly AudioRecord microphone;
    private readonly AudioTrack loudspeaker;
    private readonly AcousticEchoCanceler? echoCanceler;
    private readonly NoiseSuppressor? noiseSuppressor;
    private uint writtenFrames;
    private volatile bool stopping;

    /// <exception cref="InvalidOperationException">The microphone cannot be used now.</exception>
    public CallSound(Action<byte[]> captured)
    {
        this.captured = captured;
        audioManager = (AudioManager)Android.App.Application.Context.GetSystemService(Context.AudioService)!;
        previousMode = audioManager.Mode;
        audioManager.Mode = Mode.InCommunication;
        try
        {
            var attributes = new AudioAttributes.Builder()
                .SetUsage(AudioUsageKind.VoiceCommunication)!
                .SetContentType(AudioContentType.Speech)!
                .Build()!;
            if (OperatingSystem.IsAndroidVersionAtLeast(26))
            {
                // The music stops during the call.
                focusRequest = new AudioFocusRequestClass.Builder(AudioFocus.GainTransient).SetAudioAttributes(attributes)!.Build()!;
                audioManager.RequestAudioFocus(focusRequest);
            }

            UseLoudspeaker();
            microphone = CreateMicrophone();
            loudspeaker = CreateLoudspeaker(attributes);
            if (AcousticEchoCanceler.IsAvailable)
            {
                echoCanceler = AcousticEchoCanceler.Create(microphone.AudioSessionId);
                echoCanceler?.SetEnabled(true);
            }

            if (NoiseSuppressor.IsAvailable)
            {
                noiseSuppressor = NoiseSuppressor.Create(microphone.AudioSessionId);
                noiseSuppressor?.SetEnabled(true);
            }

            loudspeaker.Play();
            microphone.StartRecording();
            if (microphone.RecordingState != RecordState.Recording)
            {
                throw new InvalidOperationException("the microphone is used by another app.");
            }
        }
        catch
        {
            Release();
            throw;
        }

        new Thread(Capture) { IsBackground = true, Name = "Microphone of the call" }.Start();
    }

    public void Play(byte[] samples)
    {
        lock (playing)
        {
            if (stopping)
            {
                return;
            }

            // Both counters go around at 32 bits.
            var waiting = (int)(writtenFrames - (uint)loudspeaker.PlaybackHeadPosition);
            if (waiting >= MaxWaitingFrames)
            {
                return;
            }

            if (waiting <= 0)
            {
                Write(new byte[StartFrames * BytesPerSample]);
            }

            Write(samples);
        }
    }

    public void Dispose()
    {
        // The thread of the microphone releases everything: it may be reading now.
        stopping = true;
    }

    private void Write(byte[] samples)
    {
        var written = loudspeaker.Write(samples, 0, samples.Length, WriteMode.NonBlocking);
        if (written > 0)
        {
            writtenFrames += (uint)(written / BytesPerSample);
        }
    }

    private void Capture()
    {
        Android.OS.Process.SetThreadPriority(Android.OS.ThreadPriority.UrgentAudio);
        try
        {
            while (!stopping)
            {
                var piece = new byte[PieceBytes];
                var length = microphone.Read(piece, 0, piece.Length);
                if (length <= 0)
                {
                    // The phone took the microphone away, e.g. an ordinary phone call came. Silence keeps the call alive until it can be read again.
                    Thread.Sleep(40);
                }

                if (!stopping)
                {
                    captured(piece);
                }
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"The microphone of the call has stopped: {ex}");
        }
        finally
        {
            stopping = true;
            lock (playing)
            {
                Release();
            }
        }
    }

    private static AudioRecord CreateMicrophone()
    {
        var minimum = AudioRecord.GetMinBufferSize(CallCipher.SampleRate, ChannelIn.Mono, Android.Media.Encoding.Pcm16bit);
        var result = new AudioRecord(AudioSource.VoiceCommunication, CallCipher.SampleRate, ChannelIn.Mono, Android.Media.Encoding.Pcm16bit, Math.Max(minimum, PieceBytes * 4));
        if (result.State != State.Initialized)
        {
            result.Release();
            throw new InvalidOperationException("the microphone cannot be opened.");
        }

        return result;
    }

    private static AudioTrack CreateLoudspeaker(AudioAttributes attributes)
    {
        var format = new AudioFormat.Builder()
            .SetSampleRate(CallCipher.SampleRate)!
            .SetEncoding(Android.Media.Encoding.Pcm16bit)!
            .SetChannelMask(ChannelOut.Mono)!
            .Build()!;
        var minimum = AudioTrack.GetMinBufferSize(CallCipher.SampleRate, ChannelOut.Mono, Android.Media.Encoding.Pcm16bit);

        // Before Android 12 the playing starts when the buffer is full, so it cannot be longer than the first silence.
        var hasThreshold = OperatingSystem.IsAndroidVersionAtLeast(31);
        var length = (hasThreshold ? MaxWaitingFrames + StartFrames : StartFrames) * BytesPerSample;
        var result = new AudioTrack(attributes, format, Math.Max(minimum, length), AudioTrackMode.Stream, AudioManager.AudioSessionIdGenerate);
        if (hasThreshold)
        {
            result.SetStartThresholdInFrames(StartFrames);
        }

        return result;
    }

    /// <summary>
    /// The voice of a call would come from the small speaker at the ear.
    /// </summary>
    private void UseLoudspeaker()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            // Everything else among them is a headset, or something else that was connected to hear with it.
            var devices = audioManager.AvailableCommunicationDevices;
            var device = devices.FirstOrDefault(item => item.Type is not (AudioDeviceType.BuiltinSpeaker or AudioDeviceType.BuiltinEarpiece))
                ?? devices.FirstOrDefault(item => item.Type == AudioDeviceType.BuiltinSpeaker);
            if (device != null)
            {
                audioManager.SetCommunicationDevice(device);
            }
        }
        else
        {
#pragma warning disable CA1422, CS0618
            audioManager.SpeakerphoneOn = !audioManager.WiredHeadsetOn;
#pragma warning restore CA1422, CS0618
        }
    }

    private void Release()
    {
        echoCanceler?.Release();
        noiseSuppressor?.Release();
        microphone?.Release();
        loudspeaker?.Release();
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            audioManager.ClearCommunicationDevice();
        }
        else
        {
#pragma warning disable CA1422, CS0618
            audioManager.SpeakerphoneOn = false;
#pragma warning restore CA1422, CS0618
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(26) && focusRequest != null)
        {
            audioManager.AbandonAudioFocusRequest(focusRequest);
        }

        audioManager.Mode = previousMode;
    }
}
