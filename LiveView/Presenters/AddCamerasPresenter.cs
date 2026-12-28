using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Services;
using Database.Services.PasswordHashers;
using CameraForms.Services;
using LiveView.Core.Services.Net;
using LiveView.Dto;
using LiveView.Extensions;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Models.VideoServer;
using LiveView.Services;
using LiveView.Services.VideoServer;
using Microsoft.Extensions.Logging;
using Mtf.Extensions.Interfaces;
using Mtf.LanguageService;
using Mtf.Permissions.Enums;
using Mtf.Windows.Forms.Extensions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using VideoServer = Database.Models.VideoServer;

namespace LiveView.Presenters
{
    public class AddCamerasPresenter : BasePresenter
    {
        private IAddCamerasView view;
        private readonly ICameraRepository cameraRepository;
        private readonly IVideoServerRepository videoServerRepository;
        private readonly IVideoSourceRepository videoSourceRepository;
        private readonly ILogger<AddCameras> logger;
        private const int CameraIconIndex = 0;

        /// <summary>The recorder index of the cameras that do not belong to the recorder of the video server.</summary>
        private const int NoRecorderIndex = -1;

        /// <summary>The camera that is neither on the video server nor on an agent (e.g. an IP camera with a stream URL): its properties are given after it has been added.</summary>
        private Camera otherCamera;

        /// <summary>The cameras the selected video server already has; they are in the right-hand list from the beginning.</summary>
        private List<Camera> storedCameras = new List<Camera>();

        public AddCamerasPresenter(AddCamerasPresenterDependencies dependencies)
            : base(dependencies)
        {
            cameraRepository = dependencies.CameraRepository;
            videoServerRepository = dependencies.VideoServerRepository;
            videoSourceRepository = dependencies.VideoSourceRepository;
            logger = dependencies.Logger;
        }

        public new void SetView(IView view)
        {
            base.SetView(view);
            this.view = view as IAddCamerasView;
        }

        public void AddAllCamera()
        {
            AddAllItemsFromListViewToAnother(view.ServerCameras, view.CamerasToView, item => ReferenceEquals(item.Tag, otherCamera) || IsInCamerasToView(item));
        }

        public void AddSelectedCamera()
        {
            AddSelectedItemsFromListViewToAnother(view.ServerCameras, view.CamerasToView, IsInCamerasToView);
        }

        private bool IsInCamerasToView(ListViewItem item)
        {
            return view.CamerasToViewHasElementWithGuid(((IHaveGuid)item.Tag).Guid);
        }

        public void RemoveAllCamera()
        {
            view.RemoveAllItem(view.CamerasToView);
        }

        public void RemoveSelectedCamera()
        {
            view.RemoveSelectedItems(view.CamerasToView);
        }

        public void LoadServers(VideoServer videoServer)
        {
            var videoServers = videoServerRepository.SelectAll();
            view.AddItems(view.VideoServers, videoServers);
            var index = videoServers.IndexOf(videoServer);
            view.SelectByIndex(view.VideoServers, index);
        }

        public async Task GetCamerasAsync()
        {
            var server = view.GetSelectedItem<VideoServer>(view.VideoServers);
            LoadStoredCameras(server);
            if (server == null)
            {
                return;
            }

            // They can be added also when the video server is not available.
            var otherCameras = GetCamerasOutsideOfTheServer(server, CameraListProvider.GetVideoSources(), Globals.AgentInfos.Values);
            ShowOfferedCameras(new List<VideoServerCamera>(), otherCameras);
            view.LblServerCameras.Text = Lng.Elem("Server cameras");

            var connectionTimeout = generalOptionsRepository.Get(Setting.MaximumTimeToWaitForAVideoServerIs, 500);
            var connectionResult = await VideoServerConnector.ConnectAsync(view.GetSelf<IVideoServerView>(), server, connectionTimeout);
            if (!Equals(server, view.GetSelectedItem<VideoServer>(view.VideoServers)))
            {
                return; // Another video server has been selected during the connection.
            }

            if (connectionResult.ErrorCode == VideoServerErrorHandler.Success)
            {
                ShowOfferedCameras(connectionResult.Cameras, otherCameras);
            }
            else
            {
                // Not an error: the "video server" may only hold together cameras that are not on a video server.
                view.LblServerCameras.Text = $"{Lng.Elem("Server cameras")} ({Lng.Elem("Not available")})";
            }
        }

        /// <summary>
        /// The video sources and the IP cameras (screens, programs, video files) of the agents that no camera shows yet, or that are shown by a camera of this
        /// video server (then it is that camera), and one camera to be set up by hand.
        /// </summary>
        public List<Camera> GetCamerasOutsideOfTheServer(VideoServer server, IEnumerable<VideoSourceDto> videoSources, IEnumerable<AgentInfo> agents)
        {
            var result = new List<Camera>();
            foreach (var videoSource in videoSources)
            {
                var storedVideoSource = VideoSourceFinder.Find(videoSource, videoSourceRepository);
                var serverIp = storedVideoSource?.Item1?.ServerIp ?? videoSource.Agent.ServerIp;
                var cameras = VideoSourceCameras.Select(cameraRepository, videoSourceRepository, serverIp, videoSource.Name);
                if (cameras.Count == 0)
                {
                    var camera = CreateCamera(videoSource.Name);
                    camera.FullscreenMode = CameraMode.VideoSource;
                    camera.VideoSourceId = storedVideoSource?.Item2.Id;
                    camera.StreamUrl = $"{serverIp}|{videoSource.Name}";
                    result.Add(camera);
                }
                else
                {
                    result.AddRange(cameras.Where(camera => camera.VideoServerId == server.Id));
                }
            }

            var allCameras = cameraRepository.SelectAll();
            foreach (var agent in agents)
            {
                // Every program of an agent can be shared: then its address is only a pattern.
                foreach (var address in agent.ScreenAddresses.Where(address => !address.Contains('<')))
                {
                    var cameras = allCameras.Where(camera => ShowsAddress(camera, address)).ToList();
                    if (cameras.Count == 0)
                    {
                        result.Add(CreateCamera(agent, new Uri(address)));
                    }
                    else
                    {
                        result.AddRange(cameras.Where(camera => camera.VideoServerId == server.Id));
                    }
                }
            }

            otherCamera = CreateCamera(Lng.Elem("Camera"));
            result.Add(otherCamera);
            return result;
        }

        private static bool ShowsAddress(Camera camera, string address)
        {
            // Without the user name and the password, which are placeholders or real ones.
            var url = camera.StreamUrl?.Replace(CameraUrl.IpAddressPlaceholder, camera.IpAddress, StringComparison.OrdinalIgnoreCase);
            return url != null && String.Equals(Regex.Replace(url, "//[^/]*@", "//"), address, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The user name and the password are those of the screen cameras. LiveView knows the password only of the agent of this computer.</summary>
        private Camera CreateCamera(AgentInfo agent, Uri address)
        {
            var path = address.AbsolutePath.TrimStart('/');
            var result = CreateCamera($"{agent.HostName} {Uri.UnescapeDataString(path).Replace('/', ' ')}".Trim());
            result.FullscreenMode = CameraMode.MortoGraphy;
            result.IpAddress = address.Host;
            result.StreamUrl = $"{Uri.UriSchemeHttp}://{CameraUrl.UsernamePlaceholder}:{CameraUrl.PasswordPlaceholder}@{CameraUrl.IpAddressPlaceholder}:{address.Port}/{path}";
            result.EncryptedUsername = CameraPasswordCryptor.UsernameEncrypt(ScreenCameras.UserName);
            var password = LocalAgentStarter.IsOnThisComputer(agent) ? LocalAgentStarter.GetScreenCamerasPassword(generalOptionsRepository) : String.Empty;
            if (password.Length > 0)
            {
                result.EncryptedPassword = CameraPasswordCryptor.PasswordEncrypt(password);
            }
            return result;
        }

        private static Camera CreateCamera(string name)
        {
            return new Camera
            {
                CameraName = name,
                Guid = Guid.NewGuid().ToString(),
                RecorderIndex = NoRecorderIndex
            };
        }

        public void ShowOfferedCameras(IEnumerable<VideoServerCamera> serverCameras, IEnumerable<Camera> otherCameras)
        {
            var items = serverCameras
                .Select(camera => new ListViewItem(camera.Name, CameraIconIndex) { Tag = camera, ToolTipText = camera.Guid })
                .Concat(otherCameras.Select(camera => new ListViewItem(GetOfferedName(camera), CameraIconIndex) { Tag = camera, ToolTipText = camera.StreamUrl ?? camera.Guid }))
                .ToList();
            view.ServerCameras.AddItems(items, item => item);
        }

        private string GetOfferedName(Camera camera)
        {
            if (ReferenceEquals(camera, otherCamera))
            {
                return Lng.Elem("Other camera (its properties have to be set)");
            }

            if (camera.StreamUrl?.Contains('|') == true)
            {
                return camera.StreamUrl.Replace("|", " - ");
            }

            return camera.Id == 0 && camera.EncryptedPassword == null ? $"{camera.CameraName} ({Lng.Elem("its password has to be set")})" : camera.CameraName;
        }

        /// <summary>Shows the cameras the video server already has in the right-hand list.</summary>
        public void LoadStoredCameras(VideoServer server)
        {
            storedCameras = server == null ? new List<Camera>() : cameraRepository.SelectWhere(new { VideoServerId = server.Id }).ToList();
            view.CamerasToView.AddItems(storedCameras, camera => new ListViewItem(camera.CameraName, CameraIconIndex)
            {
                Tag = camera,
                ToolTipText = camera.Guid
            });
        }

        /// <summary>
        /// Stores the new cameras of the right-hand list and deletes the ones removed from it. The others are not touched:
        /// their settings, permissions and places in the grids belong to their row in the database.
        /// </summary>
        public void SaveCameras()
        {
            var videoServer = view.GetSelectedItem<VideoServer>(view.VideoServers);
            if (videoServer == null)
            {
                ShowError("No video server has been selected.");
                return;
            }

            var tags = view.GetItems(view.CamerasToView).Cast<ListViewItem>().OrderBy(item => item.Text).Select(item => item.Tag).ToList();
            var keptIds = tags.OfType<Camera>().Select(camera => camera.Id).ToHashSet();
            // A camera that was removed from the list, then added again from the video server, is still the same camera.
            var guids = tags.OfType<VideoServerCamera>().Select(camera => camera.Guid).ToHashSet();
            var removedCameras = storedCameras.Where(camera => !keptIds.Contains(camera.Id) && !guids.Contains(camera.Guid)).ToList();
            var storedGuids = storedCameras.Select(camera => camera.Guid).ToHashSet();
            var newCameras = tags.OfType<VideoServerCamera>().Where(camera => !storedGuids.Contains(camera.Guid))
                .Select(camera => new Camera { CameraName = camera.Name, Guid = camera.Guid, RecorderIndex = camera.Index })
                .Concat(tags.OfType<Camera>().Where(camera => camera.Id == 0))
                .ToList();

            var obstacle = CameraDeletion.GetObstacle(cameraRepository, removedCameras);
            if (obstacle != null)
            {
                logger.LogWarning(obstacle);
                ShowError(obstacle);
                return;
            }

            if (removedCameras.Count > 0 && !ShowConfirm(Lng.Elem("Confirmation"),
                $"{Lng.Elem("The cameras removed from the list will be deleted with their settings and permissions:")} {String.Join(", ", removedCameras.Select(camera => camera.CameraName))}"))
            {
                return;
            }

            foreach (var removedCamera in removedCameras)
            {
                cameraRepository.Delete(removedCamera.Id);
                logger.LogInfo(CameraManagementPermissions.Delete, "Camera '{0}' has been deleted.", removedCamera);
            }

            foreach (var newCamera in newCameras)
            {
                newCamera.VideoServerId = videoServer.Id;
                cameraRepository.Insert(newCamera);
                logger.LogInfo(CameraManagementPermissions.Create, "Camera '{0}' has been added to the grid.", newCamera);
            }
            view.Close();
        }
    }
}
