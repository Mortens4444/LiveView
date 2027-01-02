using CameraForms.Dto;
using Database.Models;
using LiveView.Core.Services;
using Mtf.Controls.Interfaces;
using System;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace CameraForms.Services
{
    public static class OsdSetter
    {
        private const int ClockIntervalInMs = 1000;

        /// <summary>The timers that keep the time on the pictures up to date.</summary>
        private static readonly ConditionalWeakTable<Form, Timer> Clocks = new ConditionalWeakTable<Form, Timer>();

        /// <param name="overlayTextChanged">Called with the new text every time the clock changes it, for a window that shows a copy of the overlay text.</param>
        public static void SetInfo(Form form, IVideoWindow videoWindow, GridCamera gridCamera, OsdSettings osdSettings, string text, Action<string> overlayTextChanged = null)
        {
            if (form == null)
            {
                throw new ArgumentNullException(nameof(form));
            }

            if (videoWindow == null)
            {
                throw new ArgumentNullException(nameof(videoWindow));
            }

            if (gridCamera == null)
            {
                return;
            }

            if (osdSettings != null)
            {
                videoWindow.OverlayFont = osdSettings.OverlayFont;
                videoWindow.OverlayBrush = osdSettings.FontBrush;
            }

            if (gridCamera.Frame)
            {
                form.FormBorderStyle = FormBorderStyle.FixedSingle;
                form.Text = text;
            }

            var overlayText = gridCamera.Osd && !gridCamera.Frame ? text : String.Empty;
            StopClock(form);
            if (gridCamera.ShowDateTime)
            {
                StartClock(form, videoWindow, overlayText, overlayTextChanged);
            }
            else
            {
                videoWindow.OverlayText = overlayText;
            }
        }

        private static void StartClock(Form form, IVideoWindow videoWindow, string overlayText, Action<string> overlayTextChanged)
        {
            var shownText = overlayText + DateUtils.GetNowFriendlyString();
            videoWindow.OverlayText = shownText;

            var clock = new Timer { Interval = ClockIntervalInMs };
            clock.Tick += (sender, e) =>
            {
                if (videoWindow.OverlayText != shownText)
                {
                    // Something else is written on the picture (e.g. that the user has no permission).
                    clock.Stop();
                    return;
                }

                shownText = overlayText + DateUtils.GetNowFriendlyString();
                videoWindow.OverlayText = shownText;
                overlayTextChanged?.Invoke(shownText);
                (videoWindow as Control)?.Invalidate(true);
            };
            Clocks.Add(form, clock);
            form.Disposed += (sender, e) => clock.Dispose();
            clock.Start();
        }

        /// <summary>The overlay text stays as it is.</summary>
        public static void StopClock(Form form)
        {
            if (Clocks.TryGetValue(form, out var clock))
            {
                clock.Dispose();
                _ = Clocks.Remove(form);
            }
        }
    }
}
