using Camera.MAUI;
using LiveView.Agent.Maui.Enums.Network;
using LiveView.Agent.Maui.Services;

namespace LiveView.Agent.Maui
{
    /// <summary>
    /// The video call: the picture of LiveView is above the picture of the camera of the phone, the sound goes in both directions at the same time.
    /// </summary>
    public partial class MainPage
    {
        /// <summary>
        /// Read by the connector on a background thread.
        /// </summary>
        private volatile LiveViewCall? call;

        /// <summary>
        /// LiveView calls the phone, which rings.
        /// </summary>
        private bool isInvited;

        private volatile bool isInBackground;
        private Size callPictureSize;

        private async void CallButton_Clicked(object? sender, EventArgs e)
        {
            string? error = null;
            await RunExclusiveAsync(async () => error = call == null ? await StartCallAsync() : null);

            // After the operation: the camera could not be stopped in the background while the message is open.
            if (error != null)
            {
                await DisplayAlertAsync("Error", error, "OK");
            }
        }

        private async void EndCallButton_Clicked(object? sender, EventArgs e)
        {
            await RunExclusiveAsync(() => EndCallAsync("The phone refused the call."));
        }

        private void MuteButton_Clicked(object? sender, EventArgs e)
        {
            if (call is LiveViewCall current)
            {
                current.IsMuted = !current.IsMuted;
                ShowCall();
            }
        }

        /// <summary>
        /// Calls LiveView, or answers its call.
        /// </summary>
        /// <returns>The error, or null.</returns>
        private async Task<string?> StartCallAsync()
        {
            if (await Permissions.RequestAsync<Permissions.Microphone>() != PermissionStatus.Granted)
            {
                await EndCallAsync("The phone is not allowed to use its microphone.");
                return "The app is not allowed to use the microphone.";
            }

            // LiveView shows itself to the one who holds the phone.
            var running = cameraFeeds.Where(feed => feed.IsRunning).ToList();
            var camera = running.FirstOrDefault(feed => feed.Camera.Info.Position == CameraPosition.Front) ?? running.FirstOrDefault();
            if (liveViewConnector is not LiveViewConnector connector || camera == null)
            {
                await EndCallAsync("The camera of the phone is stopped.");
                return "The camera is stopped. Tap Start in the Settings.";
            }

            await StopVoiceAsync("Off");
            StopRinging();
            var newCall = new LiveViewCall(connector.Send, CallDevice.OpenSound, cameraStreamPassword, camera.Name);
            newCall.Answered += Call_Answered;
            newCall.Ended += Call_Ended;
            newCall.PictureArrived += Call_PictureArrived;
            call = newCall;
            ShowCall();
            await ShowSettingsAsync(false);
            await newCall.StartAsync();
            return null;
        }

        /// <param name="refusal">What LiveView shows when the phone has not answered its call.</param>
        private async Task EndCallAsync(string refusal)
        {
            if (call is LiveViewCall current)
            {
                await current.HangUpAsync();
            }
            else if (isInvited)
            {
                StopRinging();
                ShowCall();
                var connector = liveViewConnector;
                await Task.Run(() => connector?.Send($"{NetworkCommand.CallEnd}|{refusal}"));
            }
        }

        private void StopRinging()
        {
            isInvited = false;
            CallDevice.StopRinging();
        }

        /// <summary>
        /// On the receiving thread of the connection.
        /// </summary>
        private void LiveViewConnector_CallMessageArrived(object? sender, string[] message)
        {
            if (call is LiveViewCall current)
            {
                current.Receive(message);
            }
            else if (message[0] is nameof(NetworkCommand.CallInvite) or nameof(NetworkCommand.CallEnd))
            {
                MainThread.BeginInvokeOnMainThread(async () => await OnInvitationAsync(message[0] == nameof(NetworkCommand.CallInvite)));
            }
        }

        private void LiveViewConnector_Disconnected(object? sender, EventArgs e)
        {
            call?.OnDisconnected();
            MainThread.BeginInvokeOnMainThread(async () => await OnInvitationAsync(false));
        }

        /// <param name="isCalling">False: LiveView does not call any more.</param>
        private async Task OnInvitationAsync(bool isCalling)
        {
            if (call != null || isInvited == isCalling || (isCalling && !playing))
            {
                return;
            }

            if (!isCalling)
            {
                StopRinging();
                Log("LiveView called the phone, nobody answered.");
                ShowCall();
                return;
            }

            isInvited = true;
            CallDevice.StartRinging(isInBackground);
            ShowCall();

            // The buttons are on this page.
            while (Navigation.ModalStack.Count > 0)
            {
                await Navigation.PopModalAsync();
            }
        }

        private void Call_Answered(object? sender, EventArgs e)
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (ReferenceEquals(sender, call))
                {
                    Log("The call with LiveView has begun.");
                    ShowCall();
                    SetScreen();
                    SetBackgroundSending();
                }
            });
        }

        private void Call_Ended(object? sender, string reason)
        {
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                if (!ReferenceEquals(sender, call))
                {
                    return;
                }

                call = null;
                Log(reason.Length == 0 ? "The call with LiveView has ended." : $"The call with LiveView has ended: {reason}");
                ShowCall();
                SetScreen();
                SetBackgroundSending();
                if (reason.Length > 0 && !isInBackground)
                {
                    await DisplayAlertAsync("Call", reason, "OK");
                }
            });
        }

        /// <summary>
        /// On the receiving thread of the connection.
        /// </summary>
        private async void Call_PictureArrived(object? sender, byte[] picture)
        {
            try
            {
                if (!isInBackground)
                {
                    var size = picture.Length == 0 ? Size.Zero : await CallDevice.ShowPictureAsync(callPicture, picture);
                    await MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        if (ReferenceEquals(sender, call) && callPictureSize != size)
                        {
                            callPictureSize = size;
                            PlaceCallPanel();
                        }
                    });
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"The picture of LiveView cannot be shown: {ex.Message}");
            }

            await Task.Run(() => (sender as LiveViewCall)?.ConfirmPicture());
        }

        private void ShowCall()
        {
            var current = call;
            var isAnswered = current?.IsAnswered == true;
            callPanel.IsVisible = current != null || isInvited;
            callLabel.Text = isInvited ? "LiveView is calling" : isAnswered ? "Call with LiveView" : "Calling LiveView…";
            answerCallButton.IsVisible = isInvited;
            muteButton.IsVisible = isAnswered;
            muteButton.Text = current?.IsMuted == true ? "Unmute" : "Mute";
            endCallButton.Text = isInvited ? "Refuse" : "Hang up";
            if (!isAnswered)
            {
                callPictureSize = Size.Zero;
            }

            foreach (var feed in cameraFeeds)
            {
                feed.SetCall(isAnswered);
            }

            PlaceCallPanel();
            SetCallButtons();
        }

        private void SetCallButtons()
        {
            callButton.IsEnabled = playing && call == null && !isInvited;
            talkButton.IsEnabled = playing && call == null && !isInvited;
        }

        /// <summary>
        /// At most the half of the page: the rest shows the camera of the phone.
        /// </summary>
        private void PlaceCallPanel()
        {
            var (width, height) = (cameraView.Width, cameraView.Height);
            var isWide = width > height;
            callPanel.HorizontalOptions = isWide ? LayoutOptions.Start : LayoutOptions.Fill;
            callPanel.WidthRequest = isWide ? width / 2 : -1;
            callPicture.IsVisible = !callPictureSize.IsZero;
            if (callPicture.IsVisible && width > 0)
            {
                var pictureWidth = isWide ? width / 2 : width;
                callPicture.HeightRequest = Math.Min(pictureWidth * callPictureSize.Height / callPictureSize.Width, height * (isWide ? 0.7 : 0.5));
            }
        }
    }
}
