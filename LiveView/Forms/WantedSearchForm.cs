using LiveView.Services;
using Mtf.LanguageService;
using Mtf.Police.Database.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Forms
{
    /// <summary>Looks for the face of a picture among all wanted persons and shows the most alike ones. Nothing is stored about the searched picture.</summary>
    public sealed class WantedSearchForm : Form
    {
        private readonly float[] feature;
        private readonly int count;
        private readonly WantedPersonSource source;
        private readonly WantedPersonPictures pictures;
        private readonly Func<byte[], Task<float[]>> read;
        private readonly WantedFaceIndex index;
        private readonly CancellationTokenSource stopping = new CancellationTokenSource();
        private readonly ListView list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
        private readonly Label status = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = 40, Padding = new Padding(3), Text = Lng.Elem("Loading…") };
        private readonly Button stopButton = new Button { Text = Lng.Elem("Stop reading the pictures"), Dock = DockStyle.Bottom, Height = 30, Visible = false };
        private readonly Button chooseButton = new Button { Text = Lng.Elem("Choose"), Dock = DockStyle.Bottom, Height = 30, Enabled = false };

        public WantedSearchForm(float[] feature, int count, WantedPersonSource source, WantedPersonPictures pictures, Func<byte[], Task<float[]>> read, WantedFaceIndex index = null)
        {
            this.feature = feature;
            this.count = count;
            this.source = source;
            this.pictures = pictures;
            this.read = read;
            this.index = index ?? new WantedFaceIndex();

            Text = Lng.Elem("Wanted persons who look alike");
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(640, 480);
            MinimizeBox = false;
            ShowInTaskbar = false;
            list.Columns.Add(Lng.Elem("Name"), 180);
            list.Columns.Add(Lng.Elem("Crime"), 200);
            list.Columns.Add(Lng.Elem("Likeness"), 70);
            list.Columns.Add(Lng.Elem("Strength"), 140);
            list.SelectedIndexChanged += (sender, e) => chooseButton.Enabled = list.SelectedItems.Count > 0;
            list.DoubleClick += (sender, e) => Choose();
            chooseButton.Click += (sender, e) => Choose();
            stopButton.Click += (sender, e) => stopping.Cancel();

            var warning = new Label
            {
                Text = Lng.Elem("Similarity, not identification: among thousands of faces a stranger who looks alike is almost always found. Do not approach or accuse anybody because of this list."),
                Dock = DockStyle.Top,
                AutoSize = false,
                Height = 40,
                Padding = new Padding(3)
            };
            Controls.Add(list);
            Controls.Add(warning);
            Controls.Add(status);
            Controls.Add(stopButton);
            Controls.Add(chooseButton);
        }

        /// <summary>Null until one is chosen.</summary>
        public WantedPerson Person { get; private set; }

        /// <summary>Asked before the pictures are downloaded (their number); they take long for the whole list.</summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Func<int, bool> Confirm { get; set; }

        protected override async void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            try
            {
                var persons = await Task.Run(async () => source.IsAvailable ? await source.ReadAsync() : null);
                if (persons == null)
                {
                    ShowStatus(Lng.Elem("LiveView works without an SQL Server, so there is no database for the wanted persons."));
                    return;
                }

                // Who was not on the list of police.hu at its last update is not wanted any more.
                var listed = persons.Items.Where(person => person.LastSeenAt >= persons.UpdatedAt).ToList();
                if (listed.Count == 0)
                {
                    ShowStatus(Lng.Elem("The list is empty. Press Refresh to download it from police.hu (about 6 minutes)."));
                    return;
                }

                await ReadPicturesAsync(listed);
                if (!IsDisposed)
                {
                    ShowMatches(listed);
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                ShowStatus($"{Lng.Elem("The wanted persons cannot be searched.")} {exception.Message}");
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            stopping.Cancel();
            base.OnFormClosed(e);
        }

        private async Task ReadPicturesAsync(IReadOnlyList<WantedPerson> listed)
        {
            var missing = index.Missing(listed).Count;
            if (missing == 0 || !(Confirm ?? Ask)(missing))
            {
                return;
            }

            stopButton.Visible = true;
            var progress = new Progress<int>(done => ShowStatus($"{Lng.Elem("Reading the pictures of the wanted persons")}: {done}/{missing}"));
            try
            {
                await Task.Run(() => index.UpdateAsync(listed, pictures, read, progress, stopping.Token));
            }
            catch (OperationCanceledException)
            {
                // Those read so far are searched.
            }

            if (!IsDisposed)
            {
                stopButton.Visible = false;
            }
        }

        private bool Ask(int missing)
        {
            var text = Lng.Elem("The pictures of {0} persons have not been read yet. Reading them from police.hu takes about {1} minutes, it can be stopped and continued later. Read them now?");
            return MessageBox.Show(this, String.Format(text, missing, (missing / 60) + 1), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }

        private void ShowMatches(IReadOnlyList<WantedPerson> listed)
        {
            foreach (var match in index.Rank(feature, listed, count))
            {
                list.Items.Add(new ListViewItem(new[] { match.Person.Name, match.Person.CrimeDescription ?? String.Empty, match.Likeness.ToString("0.00"), Lng.Elem(match.StrengthName) }) { Tag = match.Person });
            }

            var unread = index.Missing(listed).Count;
            ShowStatus($"{Lng.Elem("Searched")}: {listed.Count - unread}/{listed.Count}");
        }

        private void ShowStatus(string text)
        {
            if (!IsDisposed)
            {
                status.Text = text;
            }
        }

        private void Choose()
        {
            if (list.SelectedItems.Count > 0)
            {
                Person = (WantedPerson)list.SelectedItems[0].Tag;
                DialogResult = DialogResult.OK;
            }
        }
    }
}
