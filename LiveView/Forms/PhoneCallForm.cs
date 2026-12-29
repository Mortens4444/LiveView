using Database.Enums;
using Database.Interfaces;
using LiveView.Core.Services;
using LiveView.Core.Services.Sound;
using LiveView.Services;
using LiveView.Services.Calls;
using Microsoft.Extensions.Logging;
using Mtf.Extensions;
using Mtf.LanguageService;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace LiveView.Forms
{
    /// <summary>A video call with a phone (LiveView.Agent.Maui): the sound and the picture go in both directions at the same time, see <see cref="PhoneCalls"/>.</summary>
    public sealed class PhoneCallForm : Form
    {
        private const int PictureIntervalInMs = 40;
        private const int OwnPictureMargin = 12;

        private static readonly Icon WindowIcon = Icon.FromHandle(Properties.Resources.phone_call.GetHicon());

        private readonly PhoneCalls phoneCalls;
        private readonly Func<IReadOnlyList<CallablePhone>> getPhones;
        private readonly MapObjectPictures cameraPictures;
        private readonly Func<string> getCameraStreamPassword;
        private readonly IGeneralOptionsRepository generalOptionsRepository;
        private readonly ILogger logger;
        private readonly ComboBox phoneList = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220, Margin = new Padding(3, 5, 3, 3) };
        private readonly ComboBox ownCameraList = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190, Margin = new Padding(3, 5, 3, 3) };
        private readonly ComboBox microphoneList = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300, Margin = new Padding(3, 5, 3, 3) };
        private readonly Button callButton = CreateButton("Call");
        private readonly Button answerButton = CreateButton("Answer");
        private readonly Button hangUpButton = CreateButton("Hang up");
        private readonly CheckBox muteCheckBox = new CheckBox { Text = Lng.Elem("Mute the microphone"), AutoSize = true, Margin = new Padding(10, 8, 3, 3) };
        private readonly PictureBox phonePicture = new PictureBox { Dock = DockStyle.Fill, BackColor = Color.Black };
        private readonly PictureBox ownPicture = new PictureBox { Size = new Size(200, 150), BackColor = Color.Black, BorderStyle = BorderStyle.FixedSingle, Visible = false };
        private readonly Label status = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = 40, Padding = new Padding(6, 3, 6, 3), TextAlign = ContentAlignment.MiddleLeft };
        private readonly Timer timer = new Timer { Interval = 500 };
        private readonly SoundPlayer ringTone = CreateRingTone();
        private readonly CancellationTokenSource closed = new CancellationTokenSource();
        private PhoneCall call;
        private PhoneCallState? shownState;
        private DateTime talkingSince;
        private CameraPictureSource phoneSource;
        private volatile CameraPictureSource ownSource;
        private CameraPicturePainter phonePainter;
        private CameraPicturePainter ownPainter;

        /// <param name="getPhones">The phones that are connected now.</param>
        /// <param name="ownCameras">The cameras that the phone may see.</param>
        public PhoneCallForm(PhoneCalls phoneCalls, Func<IReadOnlyList<CallablePhone>> getPhones, IReadOnlyList<OwnCamera> ownCameras, MapObjectPictures cameraPictures, Func<string> getCameraStreamPassword, IGeneralOptionsRepository generalOptionsRepository, ILogger logger)
        {
            this.phoneCalls = phoneCalls;
            this.getPhones = getPhones;
            this.cameraPictures = cameraPictures;
            this.getCameraStreamPassword = getCameraStreamPassword;
            this.generalOptionsRepository = generalOptionsRepository;
            this.logger = logger;

            Text = Lng.Elem("Phone call");
            Icon = WindowIcon;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1020, 740);
            MinimumSize = new Size(560, 420);

            answerButton.BackColor = Color.FromArgb(46, 125, 50);
            hangUpButton.BackColor = Color.FromArgb(198, 40, 40);
            answerButton.ForeColor = hangUpButton.ForeColor = Color.White;
            var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(3, 2, 3, 2) };
            tools.Controls.AddRange(new Control[] { CreateLabel("Phone"), phoneList, callButton, answerButton, hangUpButton, muteCheckBox, CreateLabel("The phone sees"), ownCameraList, CreateLabel("Microphone"), microphoneList });
            phonePicture.Controls.Add(ownPicture);
            Controls.Add(phonePicture);
            Controls.Add(tools);
            Controls.Add(status);

            ownCameraList.Items.Add(new OwnCamera(0, Lng.Elem("No picture"), false));
            ownCameraList.Items.AddRange(ownCameras.ToArray<object>());
            ownCameraList.SelectedItem = OwnCamera.Choose(ownCameras, generalOptionsRepository.Get(Setting.PhoneCallCamera, String.Empty)) ?? ownCameraList.Items[0];
            ownCameraList.SelectedIndexChanged += OwnCameraList_SelectedIndexChanged;

            ShowMicrophones(generalOptionsRepository.Get(Setting.PhoneCallMicrophone, String.Empty));
            microphoneList.DropDown += (sender, e) => ShowMicrophones(phoneCalls.MicrophoneId);
            microphoneList.SelectionChangeCommitted += MicrophoneList_SelectionChangeCommitted;

            callButton.Click += (sender, e) => Call();
            answerButton.Click += (sender, e) => Answer();
            hangUpButton.Click += (sender, e) => HangUp();
            muteCheckBox.CheckedChanged += (sender, e) => SetMuted();
            phonePicture.SizeChanged += (sender, e) => PlaceOwnPicture();
            timer.Tick += (sender, e) => ShowState();
            phoneCalls.Changed += PhoneCalls_Changed;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            PlaceOwnPicture();
            call = phoneCalls.Current;
            ShowState();
            timer.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            HangUp();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !closed.IsCancellationRequested)
            {
                phoneCalls.Changed -= PhoneCalls_Changed;
                closed.Cancel(); // Not disposed: the sending of the pictures may still use it.
                timer.Dispose();
                ClosePictures();
                ringTone?.Dispose();
            }

            base.Dispose(disposing);
        }

        private static Button CreateButton(string text)
        {
            return new Button { Text = Lng.Elem(text), AutoSize = true, MinimumSize = new Size(90, 28), FlatStyle = FlatStyle.Flat };
        }

        private static Label CreateLabel(string text)
        {
            return new Label { Text = Lng.Elem(text), AutoSize = true, Margin = new Padding(6, 9, 0, 3) };
        }

        private static SoundPlayer CreateRingTone()
        {
            var fileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Ring01.wav");
            return File.Exists(fileName) ? new SoundPlayer(fileName) : null;
        }

        private void PlaceOwnPicture()
        {
            ownPicture.Location = new Point(phonePicture.Width - ownPicture.Width - OwnPictureMargin, phonePicture.Height - ownPicture.Height - OwnPictureMargin);
        }

        /// <summary>On any thread.</summary>
        private void PhoneCalls_Changed(object sender, PhoneCall changedCall)
        {
            try
            {
                BeginInvoke(() =>
                {
                    // The end of an earlier call does not matter any more.
                    if (!IsDisposed && (changedCall.State != PhoneCallState.Ended || changedCall == call))
                    {
                        call = changedCall;
                        ShowState();
                    }
                });
            }
            catch (InvalidOperationException)
            {
                // The window is not shown yet (then it asks for the call itself), or it has just been closed.
            }
        }

        private void Call()
        {
            if (phoneList.SelectedItem is CallablePhone phone)
            {
                // Sending may wait for the network.
                _ = Task.Run(() => phoneCalls.Call(phone.Socket));
            }
        }

        private void Answer()
        {
            if (call is PhoneCall answered)
            {
                answerButton.Enabled = false;
                _ = Task.Run(() => phoneCalls.Answer(answered));
            }
        }

        private void HangUp()
        {
            if (call is PhoneCall ended)
            {
                _ = Task.Run(() => phoneCalls.HangUp(ended));
            }
        }

        private void SetMuted()
        {
            if (call != null)
            {
                call.IsMuted = muteCheckBox.Checked;
            }
        }

        private void OwnCameraList_SelectedIndexChanged(object sender, EventArgs e)
        {
            generalOptionsRepository.Set(Setting.PhoneCallCamera, ((OwnCamera)ownCameraList.SelectedItem).Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (shownState == PhoneCallState.Talking)
            {
                OpenOwnPicture();
            }
        }

        /// <summary>Lists what is plugged in now. The default one is used when the chosen one is not there.</summary>
        private void ShowMicrophones(string chosenId)
        {
            IReadOnlyList<Microphone> microphones = Array.Empty<Microphone>();
            try
            {
                microphones = SoundCapture.GetMicrophones();
            }
            catch (COMException ex)
            {
                logger.LogError(ex, "The microphones cannot be listed.");
            }

            var defaultName = microphones.FirstOrDefault(microphone => microphone.IsDefault)?.Name;
            microphoneList.Items.Clear();
            microphoneList.Items.Add(new Microphone(String.Empty, defaultName == null ? Lng.Elem("Default") : $"{Lng.Elem("Default")}: {defaultName}", true));
            microphoneList.Items.AddRange(microphones.ToArray<object>());
            microphoneList.SelectedItem = microphones.FirstOrDefault(microphone => microphone.Id == chosenId) ?? microphoneList.Items[0];
            phoneCalls.MicrophoneId = ((Microphone)microphoneList.SelectedItem).Id;
        }

        private void MicrophoneList_SelectionChangeCommitted(object sender, EventArgs e)
        {
            phoneCalls.MicrophoneId = ((Microphone)microphoneList.SelectedItem).Id;
            generalOptionsRepository.Set(Setting.PhoneCallMicrophone, phoneCalls.MicrophoneId);
        }

        private void ShowState()
        {
            var state = call?.State;
            if (state != shownState)
            {
                shownState = state;
                OnStateChanged(state);
            }

            if (state == null || state == PhoneCallState.Ended)
            {
                ShowPhones();
            }

            status.Text = GetStatus(state);
        }

        private void OnStateChanged(PhoneCallState? state)
        {
            var isRinging = state == PhoneCallState.Ringing;
            var isCall = state != null && state != PhoneCallState.Ended;
            phoneList.Enabled = !isCall;
            callButton.Visible = !isCall;
            answerButton.Visible = isRinging;
            answerButton.Enabled = isRinging;
            hangUpButton.Visible = isCall;
            hangUpButton.Text = Lng.Elem(isRinging ? "Refuse" : "Hang up");
            TopMost = isRinging;

            if (isRinging)
            {
                if (ringTone == null)
                {
                    SystemSounds.Exclamation.Play();
                }

                ringTone?.PlayLooping();
                SelectPhone(call);
                Activate();
            }
            else
            {
                ringTone?.Stop();
            }

            if (state == PhoneCallState.Talking)
            {
                talkingSince = DateTime.UtcNow;
                SetMuted();
                OpenPhonePicture();
                OpenOwnPicture();
                var talkingCall = call;
                _ = Task.Run(() => SendPicturesAsync(talkingCall, closed.Token));
            }
            else
            {
                ClosePictures();
            }
        }

        private string GetStatus(PhoneCallState? state)
        {
            var phoneName = call == null ? null : getPhones().FirstOrDefault(phone => phone.Socket == call.Phone)?.Name ?? call.Address;
            switch (state)
            {
                case PhoneCallState.Calling:
                    return $"{Lng.Elem("The phone rings…")} {phoneName}";
                case PhoneCallState.Ringing:
                    return $"{Lng.Elem("A phone calls LiveView:")} {phoneName}";
                case PhoneCallState.Talking:
                    var parts = new[]
                    {
                        $"{phoneName}  {DateTime.UtcNow - talkingSince:hh\\:mm\\:ss}",
                        phoneSource?.Message is string message ? $"{Lng.Elem("The picture of the phone")}: {Lng.Elem(message)}" : null,
                        call.MicrophoneError is string error ? $"{Lng.Elem("The phone cannot hear this computer, the microphone does not work:")} {error}" : null
                    };
                    return String.Join("   ", parts.Where(part => part != null));
                default:
                    var reason = call == null ? String.Empty : call.EndReason.Length == 0 ? $"{Lng.Elem("The call has ended.")} " : $"{Lng.Elem(call.EndReason)} ";
                    return reason + Lng.Elem(phoneList.Items.Count == 0
                        ? "No phone is connected. Start the camera in the LiveView Agent app of the phone; the app has to be at least version 1.0.17."
                        : "Choose a phone and call it, or tap Call in the app of the phone.");
            }
        }

        private void ShowPhones()
        {
            var phones = getPhones();
            if (!phones.SequenceEqual(phoneList.Items.Cast<CallablePhone>()))
            {
                var selected = (phoneList.SelectedItem as CallablePhone)?.Name;
                phoneList.Items.Clear();
                phoneList.Items.AddRange(phones.ToArray<object>());
                phoneList.SelectedItem = phones.FirstOrDefault(phone => phone.Name == selected) ?? phones.FirstOrDefault();
            }

            callButton.Enabled = phoneList.SelectedItem != null;
        }

        private void SelectPhone(PhoneCall ringing)
        {
            ShowPhones();
            phoneList.SelectedItem = phoneList.Items.Cast<CallablePhone>().FirstOrDefault(phone => phone.Socket == ringing.Phone);
        }

        private void OpenPhonePicture()
        {
            var (phone, cameraName) = (call.Phone, call.CameraName);
            phoneSource = CameraPictureSource.Open(call.Address.GetIpAddressFromEndPoint(), cameraName, () => GetPort(phone, cameraName), getCameraStreamPassword, logger);
            phonePainter = new CameraPicturePainter(phonePicture, phoneSource, PictureIntervalInMs);
        }

        /// <summary>Null when the phone does not share this camera any more.</summary>
        private static int? GetPort(Socket phone, string cameraName)
        {
            return Globals.VideoCaptureSources.TryGetValue(phone, out var cameras) && cameras.TryGetValue(cameraName, out var endPoint) ? endPoint.GetPortFromEndPoint() : null;
        }

        private void OpenOwnPicture()
        {
            CloseOwnPicture();
            var camera = (OwnCamera)ownCameraList.SelectedItem;
            var source = camera.Id == 0 ? null : cameraPictures.Open(MapActionType.OpenCamera, camera.Id);
            if (source != null)
            {
                ownPainter = new CameraPicturePainter(ownPicture, source, PictureIntervalInMs);
                ownSource = source;
                ownPicture.Visible = true;
            }
        }

        private void CloseOwnPicture()
        {
            ownSource = null;
            ownPainter?.Dispose();
            ownPainter = null;
            ownPicture.Visible = false;
        }

        private void ClosePictures()
        {
            CloseOwnPicture();
            phonePainter?.Dispose();
            phonePainter = null;
            phoneSource = null;
        }

        private async Task SendPicturesAsync(PhoneCall talkingCall, CancellationToken cancellationToken)
        {
            byte[] sent = null;
            while (talkingCall.State == PhoneCallState.Talking && !cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(PictureIntervalInMs, CancellationToken.None).ConfigureAwait(false);
                var picture = ownSource?.Latest;
                if (ReferenceEquals(picture, sent) || !phoneCalls.CanSendPicture(talkingCall))
                {
                    continue;
                }

                // An empty one tells the phone that there is no picture any more.
                sent = picture;
                if ((picture == null ? Array.Empty<byte>() : CallPicture.Shrink(picture)) is byte[] small)
                {
                    phoneCalls.SendPicture(talkingCall, small);
                }
            }
        }
    }
}
