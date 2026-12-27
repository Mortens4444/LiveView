using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Services.PasswordHashers;
using LiveView.Core.Services;
using LiveView.Extensions;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Services;
using Microsoft.Extensions.Logging;
using Mtf.Extensions;
using Mtf.LanguageService;
using Mtf.Permissions.Enums;
using Mtf.Windows.Forms.Extensions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Presenters
{
    public class CameraPropertiesPresenter : BasePresenter
    {
        private ICameraPropertiesView view;
        private readonly ICameraRepository cameraRepository;
        private readonly ICameraFunctionRepository cameraFunctionRepository;
        private readonly IAgentRepository agentRepository;
        private readonly IVideoSourceRepository videoSourceRepository;
        private readonly ILogger<CameraProperties> logger;

        public CameraPropertiesPresenter(CameraPropertiesPresenterDependencies dependencies)
            : base(dependencies)
        {
            agentRepository = dependencies.AgentRepository;
            videoSourceRepository = dependencies.VideoSourceRepository;
            cameraRepository = dependencies.CameraRepository;
            cameraFunctionRepository = dependencies.CameraFunctionRepository;
            logger = dependencies.Logger;
        }

        public new void SetView(IView view)
        {
            base.SetView(view);
            this.view = view as ICameraPropertiesView;
        }

        public void Save()
        {
            view.Camera.CameraName = view.TbCameraName.Text;
            view.Camera.IpAddress = view.TbCameraIpAddress.Text;
            view.Camera.EncryptedUsername = CameraPasswordCryptor.UsernameEncrypt(view.TbCameraUsername.Text);
            view.Camera.EncryptedPassword = CameraPasswordCryptor.PasswordEncrypt(view.TbCameraPassword.Password);
            view.Camera.StreamUrl = view.TbStreamUrl.Text;
            view.Camera.StreamId = (int)view.NudStreamId.Value;
            view.Camera.FullscreenMode = (CameraMode)Enum.Parse(typeof(CameraMode), view.CbFullscreenMode.SelectedItem.ToString());
            view.Camera.VideoSourceId = (view.CbVideoSources.SelectedItem as VideoSource)?.Id;
            view.Camera.MotionPopup = view.ChkMotionPopup.Checked;

            cameraRepository.Update(view.Camera);
            logger.LogInfo(CameraManagementPermissions.Update, "Camera '{0}' properties has been changed.", view.Camera.CameraName);
        }

        public override void Load()
        {
            var fullscreenModes = EnumExtensions.GetEnabledValues<CameraMode>()
                .Select(mode => Lng.Elem(mode.GetDescription()));
            view.AddItems(view.CbFullscreenMode, fullscreenModes);
            
            var cameraFunctionTypes = Enum.GetValues(typeof(CameraFunctionType))
                .Cast<CameraFunctionType>()
                .Select(cameraFunctionType => cameraFunctionType.GetDescription());
            view.AddItems(view.CbCameraFunctionType, cameraFunctionTypes);
            view.CbCameraFunctionType.SelectFirst();

            view.CbVideoSources.AddItems(videoSourceRepository.SelectAll());
            view.CbVideoSources.SelectedIndexChanged += (object sender, EventArgs e) =>
            {
                if (view.CbVideoSources.SelectedItem is VideoSource videoSource)
                {
                    var agent = agentRepository.Select(videoSource.AgentId);
                    if (agent != null)
                    {
                        view.TbStreamUrl.Text = $"{agent.ServerIp}|{videoSource.Name}";
                    }
                }
            };

            view.TbCameraName.Text = view.Camera.CameraName;
            view.TbCameraGuid.Text = view.Camera.Guid;
            view.TbCameraIpAddress.Text = view.Camera.IpAddress;
            view.TbCameraUsername.Text = view.Camera.Username;
            view.TbCameraPassword.Password = CameraPasswordCryptor.PasswordDecrypt(view.Camera.EncryptedPassword);
            view.TbStreamUrl.Text = view.Camera.StreamUrl;
            view.NudStreamId.Value = view.Camera.StreamId ?? 0;
            view.ChkMotionPopup.Checked = view.Camera.MotionPopup;

            view.CbFullscreenMode.SelectedIndexChanged += (object sender, EventArgs e) =>
            {
                view.CbVideoSources.Visible = view.CbFullscreenMode.SelectedItem.ToString() == CameraMode.VideoSource.ToString();
                view.LblVideoSources.Visible = view.CbVideoSources.Visible;
            };

            if (Enum.TryParse(view.Camera.FullscreenMode.ToString(), out CameraMode cameraMode))
            {
                view.CbFullscreenMode.SelectedItem = cameraMode.ToString();
            }
            else
            {
                view.CbFullscreenMode.SelectedIndex = 0;
            }
            if (view.Camera.VideoSourceId.HasValue)
            {
                foreach (VideoSource item in view.CbVideoSources.Items)
                {
                    if (item.Id == view.Camera.VideoSourceId.Value)
                    {
                        view.CbVideoSources.SelectedItem = item;
                        break;
                    }
                }
            }

            view.LvCameraFunctions.AddItems(cameraFunctionRepository.SelectWhere(new { CameraId = view.Camera.Id }),
                cameraFunction =>
                {
                    var result = new ListViewItem(cameraFunction.FunctionId.ToString())
                    {
                        Tag = cameraFunction,
                        ImageIndex = PlayImageIndex
                    };
                    result.SubItems.Add(cameraFunction.FunctionCallback);
                    result.SubItems.Add(GetCameraFunctionParametersString(cameraFunction));
                    return result;
                });
        }

        public void ShowSearchCameraUrlForm()
        {
            ShowForm<SearchCameraUrlForm>();
        }

        public void AddNewCameraFunction()
        {
            var cameraFunction = new CameraFunction
            {
                CameraId = view.Camera.Id,
                FunctionId = (CameraFunctionType)view.CbCameraFunctionType.SelectedIndex,
                FunctionCallback = view.TbCameraFunctionCallback.Text
            };
            var parameters = view.TbCameraFunctionCallbackParameters.Text.Split(';');
            for (int i = 0; i < Math.Min(parameters.Length, 40); i++)
            {
                var propertyName = $"Param{i + 1}";
                var property = cameraFunction.GetType().GetProperty(propertyName);
                property?.SetValue(cameraFunction, parameters[i]);
            }
            // The id is needed to delete or run it before the form is opened again.
            cameraFunction.Id = cameraFunctionRepository.InsertAndReturnId<int>(cameraFunction);
            var listViewItem = new ListViewItem(cameraFunction.FunctionId.GetDescription())
            {
                Tag = cameraFunction,
                ImageIndex = PlayImageIndex
            };
            listViewItem.SubItems.Add(cameraFunction.FunctionCallback);
            listViewItem.SubItems.Add(CameraPropertiesPresenter.GetCameraFunctionParametersString(cameraFunction));
            view.LvCameraFunctions.Items.Add(listViewItem);
        }

        /// <summary>Moves the camera to a preset position: runs its "PTZ load preset N position" custom command (Custom commands tab).</summary>
        public void GoToPreset(int presetNumber)
        {
            if (!Enum.TryParse($"PTZ_Load_Preset_{presetNumber}", out CameraFunctionType functionType))
            {
                ShowError($"{Lng.Elem("There is no custom command for this preset number")}: {presetNumber}.");
                return;
            }

            var cameraFunction = GetCameraFunctions().FirstOrDefault(item => item.FunctionId == functionType);
            if (cameraFunction == null)
            {
                ShowError(GetMissingCameraFunctionMessage(functionType));
                return;
            }

            _ = RunCameraFunctionAsync(cameraFunction);
        }

        /// <summary>The play button of a command (see CameraProperties): the image of the list items.</summary>
        public const int PlayImageIndex = 0;

        /// <summary>Runs the command of a list item (its play button).</summary>
        public void RunCameraFunction(ListViewItem item)
        {
            if (item?.Tag is CameraFunction cameraFunction)
            {
                _ = RunCameraFunctionAsync(cameraFunction);
            }
            else if (item != null)
            {
                ShowError(Lng.Elem("This command is not saved yet: open the camera properties again to run it."));
            }
        }

        public void RunSelectedCameraFunctions()
        {
            foreach (ListViewItem item in view.LvCameraFunctions.SelectedItems)
            {
                if (item.Tag is CameraFunction cameraFunction)
                {
                    _ = RunCameraFunctionAsync(cameraFunction);
                }
            }
        }

        private Task RunCameraFunctionAsync(CameraFunction cameraFunction)
        {
            // The IP address, the username and the password of the form: a command can be tried before the camera is saved.
            var camera = new Camera
            {
                CameraName = view.Camera.CameraName,
                IpAddress = view.TbCameraIpAddress.Text,
                EncryptedUsername = CameraPasswordCryptor.UsernameEncrypt(view.TbCameraUsername.Text),
                EncryptedPassword = CameraPasswordCryptor.PasswordEncrypt(view.TbCameraPassword.Password)
            };
            return SendCameraFunctionAsync(cameraFunction, camera, logger);
        }

        /// <summary>The commands of the list (also the ones added now), or of the database when the list has none.</summary>
        private List<CameraFunction> GetCameraFunctions()
        {
            var listed = view.LvCameraFunctions.Items.Cast<ListViewItem>().Select(item => item.Tag).OfType<CameraFunction>().ToList();
            return listed.Count > 0 ? listed : cameraFunctionRepository.SelectWhere(new { CameraId = view.Camera.Id }).ToList();
        }

        public void DeleteSelectedCameraFunctions()
        {
            foreach (ListViewItem item in view.LvCameraFunctions.SelectedItems)
            {
                cameraFunctionRepository.Delete(((CameraFunction)item.Tag).Id);
            }
            view.RemoveSelectedItems(view.LvCameraFunctions);
        }

        public static string GetCameraFunctionParametersString(CameraFunction cameraFunction)
        {
            var parameters = new List<string>();

            for (int i = 1; i <= 40; i++)
            {
                var propertyName = $"Param{i}";
                var property = cameraFunction.GetType().GetProperty(propertyName);

                if (property != null)
                {
                    var value = property.GetValue(cameraFunction);
                    parameters.Add(value?.ToString() ?? String.Empty);
                }
            }

            return String.Join(";", parameters);
        }

        /// <summary>The exported list has the description (e.g. "Move PTZ up") or the name (PTZ_Up) of the command.</summary>
        public static CameraFunctionType GetFunctionType(string text)
        {
            foreach (CameraFunctionType functionType in Enum.GetValues(typeof(CameraFunctionType)))
            {
                if (text == functionType.ToString() || text == functionType.GetDescription())
                {
                    return functionType;
                }
            }

            throw new FormatException($"{Lng.Elem("Unknown camera command")}: '{text}'.");
        }

        public void ExportCustomFunctions()
        {
            view.SaveFileDialog.FileName = $"{view.Camera} {Lng.Elem("Custom functions")}.csv";
            if (view.SaveFileDialog.ShowDialog() == DialogResult.OK)
            {
                view.LvCameraFunctions.ExportItemsToCsv(view.SaveFileDialog.FileName);
            }
        }

        public void ImportCustomFunctions()
        {
            if (view.OpenFileDialog.ShowDialog() == DialogResult.OK)
            {
                var lines = new List<string>();
                using (var fileStream = new FileStream(view.OpenFileDialog.FileName, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    using (var streamReader = new StreamReader(fileStream))
                    {
                        while (!streamReader.EndOfStream)
                        {
                            lines.Add(streamReader.ReadLine());
                        }
                    }
                }

                foreach (var line in lines.Skip(1))
                {
                    var columns = line.Split(',');
                    var cameraFunction = new CameraFunction
                    {
                        CameraId = view.Camera.Id,
                        FunctionId = GetFunctionType(columns[0]),
                        FunctionCallback = columns[1]
                    };

                    var parameters = columns[2].Split(';');
                    for (int i = 0; i < Math.Min(parameters.Length, 40); i++)
                    {
                        var propertyName = $"Param{i + 1}";
                        var property = cameraFunction.GetType().GetProperty(propertyName);
                        property?.SetValue(cameraFunction, parameters[i]);
                    }

                    cameraFunctionRepository.Insert(cameraFunction);
                }

                view.LvCameraFunctions.ImportItemsFromCsv(view.OpenFileDialog.FileName);
                foreach (ListViewItem item in view.LvCameraFunctions.Items)
                {
                    item.ImageIndex = PlayImageIndex;
                }
            }
        }

        public void CreateQuickResponseCode()
        {
            var qrCode = CodeCrafter.CreateQuickResponseCode(view.TbStreamUrl.Text);
            view.PbStreamUrl.Image = qrCode;
        }
    }
}
