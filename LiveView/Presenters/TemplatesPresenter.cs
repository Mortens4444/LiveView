using Database.Interfaces;
using Database.Models;
using LiveView.Extensions;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using Microsoft.Extensions.Logging;
using Mtf.Permissions.Enums;
using Mtf.Windows.Forms.Extensions;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Windows.Forms;

namespace LiveView.Presenters
{
    public class TemplatesPresenter : BasePresenter
    {
        private ITemplatesView view;
        private readonly ITemplateRepository templateRepository;
        private readonly ITemplateProcessRepository templateProcessRepository;
        private readonly ILogger<Templates> logger;

        public TemplatesPresenter(TemplatesPresenterDependencies dependencies)
            : base(dependencies)
        {
            templateProcessRepository = dependencies.TemplateProcessRepository;
            templateRepository = dependencies.TemplateRepository;
            logger = dependencies.Logger;
        }

        public new void SetView(IView view)
        {
            base.SetView(view);
            this.view = view as ITemplatesView;
        }

        public void Delete()
        {
            var itemsToDelete = new List<ListViewItem>();
            foreach (ListViewItem selectedItem in view.LvTemplates.SelectedItems)
            {
                if (selectedItem.Tag is Template template)
                {
                    templateRepository.Delete(template.Id);
                    itemsToDelete.Add(selectedItem);
                }
            }
            foreach (var item in itemsToDelete)
            {
                view.LvTemplates.Items.Remove(item);
            }
            Globals.OnSequencesOrTemplatesChanged();
        }

        public void Save()
        {
            var templateId = templateRepository.InsertAndReturnId<int>(new Template
            {
                TemplateName = view.TbTemplateName.Text
            });
            //SaveCameraProcesses(templateId);
            SaveSequenceProcesses(templateId);
            logger.LogInfo(TemplateManagementPermissions.Create, "Template '{0}' has been saved.", view.TbTemplateName.Text);
            Load();
            Globals.OnSequencesOrTemplatesChanged();
        }

        /*private void SaveCameraProcesses(long templateId)
        {
            foreach (var cameraProcess in Globals.CameraProcesses)
            {
                templateProcessRepository.Insert(new TemplateProcess
                {
                    AgentId = sequenceProcessInfo.Agent?.Id,
                    TemplateId = templateId,
                    ProcessName = Database.Constants.CameraAppExe,
                    ProcessParameters = String.Concat(sequenceProcessInfo.Agent?.Id, ' ', sequenceProcessInfo.UserId, ' ', sequenceProcessInfo.SequenceId, ' ', sequenceProcessInfo.DisplayId, ' ', sequenceProcessInfo.IsMdi)
                });
            }

            logger.LogInfo(TemplateManagementPermissions.Update, $"Template '{0}' camera process(es) has been saved.", view.TbTemplateName.Text);
        }*/

        private void SaveSequenceProcesses(int templateId)
        {
            foreach (var sequenceProcess in Globals.SequenceProcesses)
            {
                var sequenceProcessInfo = sequenceProcess.Value;

                templateProcessRepository.Insert(new TemplateProcess
                {
                    AgentId = sequenceProcessInfo.Agent?.Id,
                    TemplateId = templateId,
                    ProcessName = Database.Constants.SequenceExe,
                    ProcessParameters = String.Concat(sequenceProcessInfo.Agent?.Id ?? 0, ' ', sequenceProcessInfo.UserId, ' ', sequenceProcessInfo.SequenceId, ' ', sequenceProcessInfo.DisplayId, ' ', sequenceProcessInfo.IsMdi)
                });
            }

            logger.LogInfo(TemplateManagementPermissions.Update, "Template '{0}' sequence process(es) has been saved.", view.TbTemplateName.Text);
        }

        public override void Load()
        {
            view.LvTemplates.AddItems(templateRepository.SelectAll(), template => new ListViewItem(template.TemplateName) { Tag = template });
        }
    }
}
