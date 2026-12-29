using LiveView.Services;
using Mtf.LanguageService;
using Mtf.Police.Database.Models;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Forms
{
    /// <summary>Chooses a person of the list of the wanted persons (see <see cref="PoliceLists"/>). The list is downloaded in the Wanted persons window, here it is only read.</summary>
    public sealed class WantedPersonPicker : Form
    {
        private readonly WantedPersonSource source;
        private readonly TextBox filterText = new TextBox { Dock = DockStyle.Top, PlaceholderText = Lng.Elem("Name or crime") };
        private readonly ListView list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, VirtualMode = true };
        private readonly Label status = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = 40, Padding = new Padding(3), Text = Lng.Elem("Loading…") };
        private readonly Button chooseButton = new Button { Text = Lng.Elem("Choose"), Dock = DockStyle.Bottom, Height = 30, Enabled = false };
        private WantedPersonFilter filter = new WantedPersonFilter(Array.Empty<WantedPerson>());
        private IReadOnlyList<WantedPerson> shownPersons = Array.Empty<WantedPerson>();

        public WantedPersonPicker(WantedPersonSource source)
        {
            this.source = source;
            Text = Lng.Elem("Wanted persons");
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(520, 560);
            MinimizeBox = false;
            ShowInTaskbar = false;

            list.Columns.Add(Lng.Elem("Name"), 200);
            list.Columns.Add(Lng.Elem("Crime"), 200);
            list.Columns.Add(Lng.Elem("On the list"), 90);
            list.RetrieveVirtualItem += (sender, e) =>
            {
                var person = shownPersons[e.ItemIndex];
                e.Item = new ListViewItem(new[] { person.Name, person.CrimeDescription ?? String.Empty, person.LastSeenAt.ToLocalTime().ToShortDateString() });
            };
            list.SelectedIndexChanged += (sender, e) => chooseButton.Enabled = list.SelectedIndices.Count > 0;
            list.DoubleClick += (sender, e) => Choose();
            chooseButton.Click += (sender, e) => Choose();
            filterText.TextChanged += (sender, e) => ShowPersons();
            AcceptButton = chooseButton;

            Controls.Add(list);
            Controls.Add(filterText);
            Controls.Add(status);
            Controls.Add(chooseButton);
        }

        /// <summary>Null until one is chosen.</summary>
        public WantedPerson Person { get; private set; }

        protected override async void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            try
            {
                var persons = await Task.Run(async () => source.IsAvailable ? (await source.ReadAsync()).Items.ToList() : null);
                if (IsDisposed)
                {
                    return;
                }

                filter = new WantedPersonFilter(persons ?? new List<WantedPerson>());
                ShowPersons();
                if (persons == null)
                {
                    status.Text = Lng.Elem("LiveView works without an SQL Server, so there is no database for the wanted persons.");
                }
                else if (persons.Count == 0)
                {
                    status.Text = Lng.Elem("The list is empty. Press Refresh to download it from police.hu (about 6 minutes).");
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                if (!IsDisposed)
                {
                    status.Text = $"{Lng.Elem("The database of the wanted persons cannot be read.")} {exception.Message}";
                }
            }
        }

        private void ShowPersons()
        {
            list.SelectedIndices.Clear();
            list.VirtualListSize = 0;
            shownPersons = filter.Find(filterText.Text);
            list.VirtualListSize = shownPersons.Count;
            chooseButton.Enabled = false;
            status.Text = $"{Lng.Elem("Wanted persons")}: {shownPersons.Count}";
        }

        private void Choose()
        {
            if (list.SelectedIndices.Count > 0)
            {
                Person = shownPersons[list.SelectedIndices[0]];
                DialogResult = DialogResult.OK;
            }
        }
    }
}
