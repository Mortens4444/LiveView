using Database.Interfaces;
using LiveView.Core.Enums.Network;
using LiveView.Core.Services;
using LiveView.Presenters;
using Microsoft.Extensions.Logging;
using Mtf.LanguageService;
using Mtf.MessageBoxes;
using Mtf.Permissions.Services;
using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace LiveView.Services.Template
{
    public class TemplateStarter
    {
        private readonly IAgentRepository agentRepository;
        private readonly ITemplateProcessRepository templateProcessRepository;
        private readonly ILogger logger;
        private readonly PermissionManager<Database.Models.User> permissionManager;
        private readonly CameraProcessStarter cameraProcessStarter;

        public TemplateStarter(PermissionManager<Database.Models.User> permissionManager, IAgentRepository agentRepository, ITemplateProcessRepository templateProcessRepository, ILogger logger)
        {
            this.permissionManager = permissionManager;
            this.logger = logger;
            this.agentRepository = agentRepository;
            this.templateProcessRepository = templateProcessRepository;
            cameraProcessStarter = new CameraProcessStarter(() => permissionManager.CurrentUser?.Tag.Id, message => ErrorBox.Show(Lng.Elem("General error"), Lng.Elem(message)), logger);
        }

        public void StartTemplate(Database.Models.Template template)
        {
            Task.Run(() =>
            {
                try
                {
                    foreach (var sequenceKey in Globals.SequenceProcesses.Keys)
                    {
                        ControlCenterPresenter.CloseSequence(sequenceKey);
                    }

                    foreach (var templateProcess in templateProcessRepository.SelectWhere(new { TemplateId = template.Id }))
                    {
                        TryStartProcess(template, templateProcess);
                    }
                }
                catch (Exception ex)
                {
                    HandleError(template, ex);
                }
            });
        }

        /// <summary>A process that cannot be started must not stop the start of the others.</summary>
        private void TryStartProcess(Database.Models.Template template, Database.Models.TemplateProcess templateProcess)
        {
            try
            {
                // The template contains the user who saved it, the processes belong to the one who is logged in.
                var userId = permissionManager.CurrentUser?.Tag.Id ?? 0;
                var parameters = ReplaceProcessParameter(templateProcess.ProcessParameters, 1, userId.ToString(CultureInfo.InvariantCulture));
                if (templateProcess.AgentId != null)
                {
                    StartOnAgent(templateProcess, parameters);
                }
                else if (templateProcess.ProcessName == Database.Constants.CameraAppExe)
                {
                    ControlCenterPresenter.CameraProcess = cameraProcessStarter.Start(parameters);
                }
                else
                {
                    ControlCenterPresenter.AddSequence(AppStarter.Start(templateProcess.ProcessName, parameters, logger));
                }
            }
            catch (Exception ex)
            {
                HandleError(template, ex);
            }
        }

        private void StartOnAgent(Database.Models.TemplateProcess templateProcess, string parameters)
        {
            var agent = agentRepository.Select(templateProcess.AgentId.Value);
            if (agent == null)
            {
                return;
            }

            var arguments = parameters.Split(' ');
            if (templateProcess.ProcessName == Database.Constants.SequenceExe)
            {
                var displayId = arguments[3];
                MainPresenter.SentToClient(agent.ToString(), NetworkCommand.KillOnDisplay, Database.Constants.SequenceExe, displayId);
            }
            MainPresenter.SentToClient(agent.ToString(), templateProcess.ProcessName, arguments);
        }

        private void HandleError(Database.Models.Template template, Exception exception)
        {
            var message = Lng.FormattedElem("The template '{0}' cannot be started completely.", args: template.TemplateName);
            logger.LogError(exception, message);
            ErrorBox.Show(Lng.Elem("General error"), $"{message}{Environment.NewLine}{exception.Message}");
        }

        public static string ReplaceProcessParameter(string parameters, int index, string newValue)
        {
            if (String.IsNullOrWhiteSpace(parameters))
            {
                return newValue;
            }

            var parts = parameters.Split(' ').ToList();
            while (parts.Count <= index)
            {
                parts.Add(String.Empty);
            }

            parts[index] = newValue;
            return String.Join(" ", parts);
        }
    }
}
