using LiveView.Forms;
using LiveView.Services;
using Mtf.Police.Database;
using Mtf.Police.Database.Models;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Tests.Services
{
    [TestFixture, Apartment(ApartmentState.STA)]
    public class WantedPersonPickerTests
    {
        [Test]
        public void TheFilteredPersonCanBeChosen()
        {
            var source = Substitute.For<WantedPersonSource>();
            source.IsAvailable.Returns(true);
            source.ReadAsync().Returns(Task.FromResult(new WantedList<WantedPerson>(
                new[] { new WantedPerson("1", "Teszt Elek", null, null, DateTime.UtcNow), new WantedPerson("2", "Próba Béla", null, null, DateTime.UtcNow) }, DateTime.UtcNow)));
            WindowsFormsSynchronizationContext.AutoInstall = false;
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            using (var picker = new WantedPersonPicker(source) { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(-9000, -9000) })
            {
                picker.Show();
                var list = picker.Controls.OfType<ListView>().Single();
                var watch = Stopwatch.StartNew();
                while (list.VirtualListSize < 2 && watch.Elapsed < TimeSpan.FromSeconds(10))
                {
                    Application.DoEvents();
                }

                picker.Controls.OfType<TextBox>().Single().Text = "proba";
                Assert.That(list.VirtualListSize, Is.EqualTo(1));
                list.SelectedIndices.Add(0);
                typeof(WantedPersonPicker).GetMethod("Choose", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(picker, null);

                Assert.That(picker.Person?.Name, Is.EqualTo("Próba Béla"));
            }
        }
    }
}
