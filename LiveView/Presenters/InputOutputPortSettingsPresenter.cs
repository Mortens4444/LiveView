using Database.Enums;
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
using System.Linq;
using System.Windows.Forms;

namespace LiveView.Presenters
{
    public class InputOutputPortSettingsPresenter : BasePresenter
    {
        private IInputOutputPortSettingsView view;
        private readonly IUserEventRepository userEventRepository;
        private readonly IInputOutputPortRepository inputOutputPortRepository;
        private readonly IInputOutputPortLogRepository inputOutputPortsLogRepository;
        private readonly IInputOutputPortRuleRepository inputOutputPortsRuleRepository;
        private readonly ILogger<InputOutputPortSettings> logger;

        public InputOutputPortSettingsPresenter(InputOutputPortSettingsPresenterDependencies dependencies)
            : base(dependencies)
        {
            userEventRepository = dependencies.UserEventRepository;
            inputOutputPortRepository = dependencies.InputOutputPortRepository;
            inputOutputPortsLogRepository = dependencies.InputOutputPortsLogRepository;
            inputOutputPortsRuleRepository = dependencies.InputOutputPortsRuleRepository;
            logger = dependencies.Logger;
        }

        public new void SetView(IView view)
        {
            base.SetView(view);
            this.view = view as IInputOutputPortSettingsView;
        }

        public void AddRule()
        {
            if (!(view.CbInputOutputDevice.SelectedItem is InputOutputPort port))
            {
                ShowError("No I/O device has been selected.");
                return;
            }

            if (!(view.CbOperationOrEvent.SelectedItem is UserEvent userEvent))
            {
                ShowError("No event has been selected.");
                return;
            }

            inputOutputPortsRuleRepository.Insert(new InputOutputPortRule
            {
                DeviceId = port.DeviceId,
                PortNumber = port.PortNumber,
                ZeroSignalled = view.ChkZeroSignalled.Checked,
                UserEventId = userEvent.Id
            });
            logger.LogInfo(IODeviceManagementPermissions.Update, "I/O device '{0}' rule has been created.", port.Name);
            LoadRules();
        }

        public override void Load()
        {
            var events = userEventRepository.SelectAll();
            view.AddItems(view.CbOperationOrEvent, events);

            var inputOutputPorts = inputOutputPortRepository.SelectAll();
            view.LvInputOutputDevices.AddItems(inputOutputPorts, (InputOutputPort port) =>
            {
                var result = new ListViewItem(port.DeviceId.ToString())
                {
                    Tag = port
                };
                result.SubItems.Add(port.PortNumber.ToString());
                result.SubItems.Add(port.Name);
                result.SubItems.Add(port.FriendlyName);
                result.SubItems.Add(port.MaxCount.ToString());
                result.SubItems.Add(port.MinTriggerTime.ToString());
                return result;
            });

            view.AddItems(view.CbInputOutputDevice, inputOutputPorts);
            view.AddItems(view.CbOutputInputOutputPort, inputOutputPorts.Where(p => p.Direction == PortDirection.Output));
            LoadRules();
        }

        private void LoadRules()
        {
            var ports = inputOutputPortRepository.SelectAll();
            var userEvents = userEventRepository.SelectAll();
            view.LvInputOutputPortRules.AddItems(inputOutputPortsRuleRepository.SelectAll(), (InputOutputPortRule rule) =>
            {
                var result = new ListViewItem(rule.DeviceId.ToString())
                {
                    Tag = rule
                };
                result.SubItems.Add(ports.FirstOrDefault(port => port.DeviceId == rule.DeviceId && port.PortNumber == rule.PortNumber)?.ToString() ?? rule.PortNumber.ToString());
                result.SubItems.Add(userEvents.FirstOrDefault(userEvent => userEvent.Id == rule.UserEventId)?.ToString() ?? rule.OperationId?.ToString() ?? String.Empty);
                result.SubItems.Add(rule.ZeroSignalled.ToString());
                return result;
            });
        }

        public void ChangePortSettings()
        {
            if (ShowDialog<InputOutputPortEditor>())
            {

            }
        }

        public void DeleteRules()
        {
            foreach (ListViewItem item in view.LvInputOutputPortRules.SelectedItems)
            {
                if (item.Tag is InputOutputPortRule inputOutputPortsRule)
                {
                    inputOutputPortsRuleRepository.Delete(inputOutputPortsRule.Id);
                }
            }
            logger.LogInfo(IODeviceManagementPermissions.Update, "I/O device rules have been deleted.");

            LoadRules();
        }
    }
}
