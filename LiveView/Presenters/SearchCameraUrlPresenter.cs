using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Core.Enums;
using LiveView.Dto;
using LiveView.Extensions;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Models.Network;
using LiveView.Services;
using LiveView.Services.Network;
using Microsoft.Extensions.Logging;
using Mtf.LanguageService;
using Mtf.MessageBoxes;
using Mtf.MessageBoxes.Models;
using Mtf.Permissions.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Presenters
{
    public class SearchCameraUrlPresenter : BasePresenter
    {
        private const string All = "All";
        private readonly SearchCameraUrlService searchCameraUrlService;

        private ISearchCameraUrlView view;
        private readonly IUserRepository userRepository;
        private readonly PermissionManager<User> permissionManager;
        private readonly ILogger<SearchCameraUrlForm> logger;
        private readonly User user;

        /// <summary>The URL of the last successful search (with the tokens of the list), and what the camera answered to it.</summary>
        private string foundUrl;
        private CameraUrlAnswer foundAnswer;

        public SearchCameraUrlPresenter(SearchCameraUrlDependencies dependencies)
            : base(dependencies)
        {
            userRepository = dependencies.UserRepository;
            permissionManager = dependencies.PermissionManager;
            logger = dependencies.Logger;
            user = userRepository.Select(permissionManager.CurrentUser.Tag.Id);

            searchCameraUrlService = new SearchCameraUrlService();
        }

        public new void SetView(IView view)
        {
            base.SetView(view);
            this.view = view as ISearchCameraUrlView;
        }

        public override void Load()
        {
            GetAllManufacturers();
            view.CbManufacturer.SelectedIndex = 0;
            _ = SearchForHostsAsync();
        }

        /// <summary>Starts with the data of the camera whose properties are open.</summary>
        public void SetCamera(NetCamera camera)
        {
            view.CbIpAddress.Text = camera.IpAddress;
            if (!String.IsNullOrEmpty(camera.Username) || !String.IsNullOrEmpty(camera.Password))
            {
                view.TbUsername.Text = camera.Username;
                view.TbPassword.Text = camera.Password;
            }

            var index = view.CbManufacturer.FindStringExact(camera.Manufacturer);
            if (index > 0)
            {
                view.CbManufacturer.SelectedIndex = index;
            }
        }

        public void GetAllManufacturers()
        {
            view.CbManufacturer.Items.Clear();
            view.CbManufacturer.Items.Add(Lng.Elem(All));
            var manufacturers = SearchCameraUrlService.GetManufacturers();
            foreach (var manufacturer in manufacturers)
            {
                AddManufacturer(manufacturer);
            }
        }

        public void AddCameraUrls(List<string> cameraUrls)
        {
            view.CbCameraUrls.Items.Clear();
            foreach (var cameraUrl in cameraUrls)
            {
                view.CbCameraUrls.Items.Add(cameraUrl);
            }
        }

        public void AddManufacturer(string manufacturerName)
        {
            view.CbManufacturer.Items.Add(manufacturerName);
        }

        public void GetCamerasByManufacturer()
        {
            var manufacturer = view.CbManufacturer.SelectedItem.ToString();

            var cameras = manufacturer == Lng.Elem(All) ?
                searchCameraUrlService.GetAllCameraUrls() :
                searchCameraUrlService.GetCameraUrls(manufacturer);

            AddCameraUrls(cameras);
        }

        /// <summary>Tries the URLs of the list (the selected one first) and selects the one that shows the picture of the camera.</summary>
        public void Search()
        {
            var timeoutMs = (int)view.NudTimeout.Value;
            var startIndex = view.CbCameraUrls.SelectedIndex;
            var cameraUrls = view.CbCameraUrls.Items.Cast<string>().ToList();
            var camera = GetNetCamera();
            if (String.IsNullOrWhiteSpace(camera.IpAddress))
            {
                ShowError("Enter the IP address of the camera.");
                return;
            }

            (int Index, CameraUrlAnswer Answer) result = (-1, CameraUrlAnswer.NoAnswer);
            Exception exception = null;
            WaitForm.ExecuteAction(progress =>
            {
                try
                {
                    // The URLs are shown with placeholders: the password must not be on the screen.
                    result = SearchCameraUrlService.Find(camera, cameraUrls, startIndex, timeoutMs, (count, index) => progress.Report(new ProgressReport
                    {
                        Percentage = count,
                        StatusMessage = $"{Lng.Elem("URL")}: {SearchCameraUrlService.GetStreamUrl(camera, cameraUrls[index])}"
                    }));
                }
                catch (Exception ex)
                {
                    exception = ex;
                }
            }, 0, cameraUrls.Count, Lng.Elem("Please wait…"));

            if (exception != null)
            {
                logger.LogException(exception);
                ShowError(exception);
                return;
            }

            ShowResult(result.Index, result.Answer);
        }

        /// <summary>Selects the found URL and tells what the camera answered.</summary>
        public void ShowResult(int index, CameraUrlAnswer answer)
        {
            foundUrl = null;
            if (index < 0)
            {
                ShowError(GetNotFoundMessage(answer));
                return;
            }

            view.CbCameraUrls.SelectedIndex = index;
            foundUrl = view.CbCameraUrls.SelectedItem.ToString();
            foundAnswer = answer;

            var url = SearchCameraUrlService.GetStreamUrl(GetNetCamera(), foundUrl);
            var message = answer == CameraUrlAnswer.Image
                ? Lng.Elem("The camera has only a still picture at these URLs, no video")
                : Lng.Elem("Camera URL found");
            ShowInfo($"{message}: {url}");
        }

        private static string GetNotFoundMessage(CameraUrlAnswer answer)
        {
            switch (answer)
            {
                case CameraUrlAnswer.Unauthorized:
                    return "The camera refused the username or the password. (The search stops after a few refused logins, because many cameras lock themselves after more.)";
                case CameraUrlAnswer.NoAnswer:
                    return "The camera does not answer. Check its IP address (with the port when it is not the usual one, e.g. 192.168.0.10:8080), or increase the timeout.";
                default:
                    return "The camera answers, but it has no picture at these URLs. Choose another manufacturer.";
            }
        }

        /// <summary>Gives the selected URL, the manufacturer and the login data to the camera properties. False when no URL is selected.</summary>
        public bool UseUrl(NetCamera camera)
        {
            var url = view.CbCameraUrls.SelectedItem?.ToString();
            if (String.IsNullOrEmpty(url))
            {
                ShowError("Select a camera URL.");
                return false;
            }

            var selected = GetNetCamera();
            camera.IpAddress = selected.IpAddress;
            camera.Username = selected.Username;
            camera.Password = selected.Password;
            camera.StreamUrl = SearchCameraUrlService.GetStreamUrl(selected, url);
            camera.Mode = url == foundUrl ? GetMode(foundAnswer, camera.Mode) : null;
            if (view.CbManufacturer.SelectedIndex > 0)
            {
                camera.Manufacturer = view.CbManufacturer.SelectedItem.ToString();
            }
            return true;
        }

        /// <summary>The mode that shows the found stream: the actual one when it can, null when it is not a video.</summary>
        private static CameraMode? GetMode(CameraUrlAnswer answer, CameraMode? actual)
        {
            switch (answer)
            {
                case CameraUrlAnswer.Mjpeg:
                    return CameraMode.MortoGraphy;
                case CameraUrlAnswer.Stream:
                    return actual == CameraMode.Vlc || actual == CameraMode.FFMpeg || actual == CameraMode.OpenCvSharp || actual == CameraMode.OpenCvSharp4 ? actual : CameraMode.FFMpeg;
                default:
                    return null;
            }
        }

        private NetCamera GetNetCamera()
        {
            return new NetCamera
            {
                IpAddress = view.CbIpAddress.Text.Trim(),
                Username = view.TbUsername.Text,
                Password = view.TbPassword.Text,
                Channel = (int)view.NudChannel.Value,
                Width = (int)view.NudWidth.Value,
                Height = (int)view.NudHeight.Value,
            };
        }

        public void CopyUrlToClipboard()
        {
            var camera = GetNetCamera();
            var url = SearchCameraUrlService.ModifyUrl(camera, view.CbCameraUrls.SelectedItem?.ToString() ?? String.Empty);
            if (String.IsNullOrEmpty(url))
            {
                ShowError("Select a camera URL to copy.");
                return;
            }

            Clipboard.SetText(url);
        }

        public Task SearchForHostsAsync()
        {
            return Task.Run(() => HostDiscoveryService.Discovery(OnHostDiscovered));
        }

        private void OnHostDiscovered(HostDiscoveryResult result)
        {
            view.InvokeAction(() =>
            {
                view.CbIpAddress.Items.Add(result);
            });
        }
    }
}
