using LiveView.Forms;
using LiveView.Services.Coloring;
using Microsoft.Extensions.Logging;
using Mtf.Controls;
using Mtf.Permissions.Services;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace LiveView.Tests.Forms
{
    /// <summary>The empty lists take no room in the main window and in the Control Center.</summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class EmptyPartsTests
    {
        private IServiceProvider serviceProvider;

        [SetUp]
        public void SetUp()
        {
            serviceProvider = Substitute.For<IServiceProvider>();
            serviceProvider.GetService(typeof(PermissionManager<Database.Models.User>)).Returns(new PermissionManager<Database.Models.User>());
            serviceProvider.GetService(typeof(ILogger<ControlCenter>)).Returns(Substitute.For<ILogger<ControlCenter>>());
        }

        [TestCase(false, false, "pCameras pDisplays pFullScreenCameraController pLogo")]
        [TestCase(true, false, "pCameras pDisplays pFullScreenCameraController pLogo pSequences")]
        [TestCase(false, true, "pCameras pDisplays pFullScreenCameraController pLogo pTemplates")]
        public void TheControlCenterShowsOnlyWhatThereIs(bool hasSequences, bool hasTemplates, string expected)
        {
            using (var form = new ControlCenter(serviceProvider))
            {
                form.ShowLists(hasSequences, hasTemplates);
                Assert.That(GetPanels(form), Is.EqualTo(expected));

                form.ShowActiveSequence(true);
                Assert.That(GetPanels(form), Is.EqualTo("pActiveSequence " + expected));
            }
        }

        [Test]
        public void TheCamerasGetTheRoomOfTheEmptyListsOfTheControlCenter()
        {
            using (var form = new ControlCenter(serviceProvider))
            {
                form.ShowLists(true, true);
                form.ShowActiveSequence(true);
                var cameras = form.Controls.Find("pCameras", true).Single();
                var height = cameras.Height;

                form.ShowLists(false, false);
                form.ShowActiveSequence(false);
                _ = form.Handle;
                form.PerformLayout();

                Assert.That(cameras.Height, Is.GreaterThan(height + 300));
            }
        }

        [Test]
        public void TheHeightsOfTheControlCenterAreRestored()
        {
            using (var form = new ControlCenter(serviceProvider))
            using (var restarted = new ControlCenter(serviceProvider))
            {
                var original = form.SectionHeights;
                form.SectionHeights = "150;200;90";
                restarted.SectionHeights = form.SectionHeights;
                Assert.That(restarted.SectionHeights, Is.EqualTo("150;200;90"));

                foreach (var broken in new[] { null, String.Empty, "x;;", "0;-5;100000" })
                {
                    restarted.SectionHeights = broken;
                    Assert.That(restarted.SectionHeights, Is.EqualTo("150;200;90"), broken);
                }

                Assert.That(original, Is.Not.EqualTo("150;200;90"));
            }
        }

        [Test]
        public void AfterTheLoginOnlyTheLogoutIsShown()
        {
            using (var form = new MainForm(serviceProvider))
            {
                Assert.That((IsShown(form, "pLeft"), IsShown(form, "gbPrimaryLogon"), IsShown(form, "gbUserEvents"), IsShown(form, "pRightBottom")), Is.EqualTo((true, true, false, false)));

                form.LvUserEvents.Items.Add("Default");
                form.ShowUsedParts("operator");
                Assert.That(IsShown(form, "pLeft"), Is.False);
                Assert.That(GetLogout(form), Is.EqualTo((true, "operator")));

                form.LvUserEvents.Items.Add("Night");
                form.ShowUsedParts("operator");
                Assert.That((IsShown(form, "pLeft"), IsShown(form, "gbPrimaryLogon"), IsShown(form, "gbUserEvents")), Is.EqualTo((true, false, true)));

                form.ShowUsedParts(null);
                Assert.That((IsShown(form, "gbPrimaryLogon"), GetLogout(form).IsAvailable), Is.EqualTo((true, false)));
            }
        }

        [Test]
        public void TheLightColorsOfTheDesignerBecomeDark()
        {
            using (var form = new Form())
            {
                var list = new MtfListView { BackColor = Color.Silver, AlternatingColorEven = Color.LightBlue };
                var marked = new Panel { BackColor = Color.Gold };
                var picture = new PictureBox { BackColor = Color.WhiteSmoke };
                form.Controls.AddRange(new Control[] { list, marked, picture });

                DarkMode.Colorize(form);

                Assert.That(list.BackColor, Is.EqualTo(SystemColors.Window));
                Assert.That(list.AlternatingColorEven.GetBrightness(), Is.LessThan(0.3));
                Assert.That((marked.BackColor, picture.BackColor), Is.EqualTo((Color.Gold, Color.WhiteSmoke)), "a color with a meaning and a picture stay");
            }
        }

        private static (bool IsAvailable, string User) GetLogout(Form form)
        {
            var item = form.Controls.Find("msMenu", true).OfType<MenuStrip>().Single().Items["tsmiLogout"];
            return (item.Available, item.Text.Split('(', ')')[1]);
        }

        private static string GetPanels(Form form)
        {
            return String.Join(" ", form.Controls.Find("pMain", true).Single().Controls.OfType<Panel>().Where(IsShown).Select(panel => panel.Name).OrderBy(name => name, StringComparer.Ordinal));
        }

        private static bool IsShown(Form form, string name)
        {
            return IsShown(form.Controls.Find(name, true).Single());
        }

        /// <summary>Visible is false in a form that is not shown; this is its own state.</summary>
        private static bool IsShown(Control control)
        {
            return (bool)typeof(Control).GetMethod("GetState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(control, new[] { Enum.Parse(typeof(Control).Assembly.GetType("System.Windows.Forms.Control+States"), "Visible") });
        }
    }
}
