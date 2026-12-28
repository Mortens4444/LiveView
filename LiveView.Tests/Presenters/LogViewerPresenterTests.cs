using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Repositories.InMemory;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Presenters;
using Microsoft.Extensions.Logging;
using Mtf.Controls;
using Mtf.LanguageService;
using Mtf.Permissions.Services;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace LiveView.Tests.Presenters
{
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class LogViewerPresenterTests
    {
        [TestCase(LogType.Any, "exception,started,login")]
        [TestCase(LogType.Operation, "login")]
        [TestCase(LogType.Event, "")]
        [TestCase(LogType.Error, "exception")]
        [TestCase(LogType.Message, "started")]
        public void OnlyTheEntriesOfTheSelectedTypeAreListed(LogType logType, string expected)
        {
            var marker = Guid.NewGuid().ToString();
            var logs = new InMemoryLogRepository();
            logs.Insert(new LogEntry { Date = new DateTime(2001, 2, 1), UserId = 1, OperationId = 5, OtherInformation = marker + " login" });
            logs.Insert(new LogEntry { Date = new DateTime(2001, 2, 2), UserId = 1, OtherInformation = marker + " started" });
            logs.Insert(new LogEntry { Date = new DateTime(2001, 2, 3), UserId = 1, OtherInformation = marker + " exception" });

            var operations = Substitute.For<IOperationRepository>();
            operations.SelectAll().Returns(new ReadOnlyCollection<Operation>(new List<Operation> { new Operation { Id = 5, PermissionGroup = "UserManagementPermissions", PermissionValue = "Select" } }));
            var users = Substitute.For<IUserRepository>();
            users.SelectAllWithInactive().Returns(new ReadOnlyCollection<User>(new List<User>()));
            var options = Substitute.For<IGeneralOptionsRepository>();
            options.SelectAll().Returns(new ReadOnlyCollection<GeneralOption>(new List<GeneralOption>()));

            using (var list = new MtfListView())
            {
                var view = Substitute.For<ILogViewerView>();
                view.LvOperationsEventsAndErrors.Returns(list);
                view.GetLogEntryFilter().Returns(new LogEntryFilter { LogType = (int)logType, From = new DateTime(2001, 1, 1), To = new DateTime(2002, 1, 1), MaxRows = 10, OtherInformationPart = marker });
                var presenter = new LogViewerPresenter(new LogViewerPresenterDependencies(new PermissionManager<User>(), options, operations, logs, users, Substitute.For<ILogger<LogViewer>>()));
                presenter.SetView(view);

                presenter.Load();

                var texts = list.Items.Cast<ListViewItem>().Select(item => item.SubItems[4].Text.Split(' ').Last());
                Assert.That(String.Join(",", texts), Is.EqualTo(expected));
                view.Received(1).ShowResultCount(list.Items.Count);
                if (logType != LogType.Any && list.Items.Count > 0)
                {
                    Assert.That(list.Items[0].Text, Is.EqualTo(Lng.Elem(logType.ToString())));
                }
            }
        }

        [TestCase("2.0.0.8673+d2f90464c87a3bb4824fbb771d9e4c09180f1917", "2.0.0.8673 (d2f9046)")]
        [TestCase("2.0.0.8673", "2.0.0.8673")]
        public void TheAboutWindowShowsTheVersionAndTheCommit(string productVersion, string expected)
        {
            Assert.That(About.GetVersion(productVersion), Is.EqualTo(expected));
        }
    }
}
