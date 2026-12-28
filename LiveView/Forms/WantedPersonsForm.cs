using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Controls;
using LiveView.Core.Services;
using LiveView.Services;
using Mtf.Police.Database;
using Mtf.Police.Database.Models;
using Mtf.LanguageService;
using Mtf.Permissions.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace LiveView.Forms
{
    /// <summary>
    /// The list of the wanted persons (of police.hu, see <see cref="PoliceLists"/>), and the public picture of the selected one beside a picture that the operator chooses: of a camera, a file or the clipboard.
    /// The operator compares them, the program does not recognize anybody, and it stores neither the pictures nor what was looked at.
    /// </summary>
    public sealed class WantedPersonsForm : Form
    {
        private const int CameraSide = 0;
        private const int PersonSide = 1;

        private static readonly Icon WindowIcon = Icon.FromHandle(Properties.Resources.magnifier.GetHicon());

        private readonly MapObjectPictures cameraPictures;
        private readonly WantedPersonPictures personPictures;
        private readonly WantedPersonSource personSource;
        private readonly TextBox filterText = new TextBox { Anchor = AnchorStyles.Left | AnchorStyles.Right };
        private readonly Button refreshButton = new Button { Text = Lng.Elem("Refresh"), AutoSize = true, Enabled = false };
        private readonly ListView list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, VirtualMode = true };
        private readonly Label status = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = 68, Padding = new Padding(3) };
        private readonly PictureComparer comparer = new PictureComparer { Dock = DockStyle.Fill };
        private readonly ComboBox cameraList = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130, DisplayMember = nameof(Camera.CameraName), Margin = new Padding(3, 4, 3, 3) };
        private readonly Button liveButton = new Button { AutoSize = true, Enabled = false };
        private readonly Button pageButton = new Button { Text = Lng.Elem("Open on police.hu"), AutoSize = true, Enabled = false };
        private readonly Timer cameraTimer = new Timer { Interval = 200 };
        private readonly Timer filterTimer = new Timer { Interval = 200 };
        private WantedPersonFilter filter = new WantedPersonFilter(Array.Empty<WantedPerson>());
        private IReadOnlyList<WantedPerson> shownPersons = Array.Empty<WantedPerson>();
        private WantedPerson selectedPerson;
        private DateTime lastUpdate;
        private string listProblem;
        private string updateState;
        private bool filtering;
        private CancellationTokenSource download;
        private CameraPictureSource source;
        private byte[] shownPicture;
        private bool decoding;

        public WantedPersonsForm(MapObjectPictures cameraPictures, ICameraRepository cameraRepository, PermissionManager<User> permissionManager,
            WantedPersonPictures personPictures = null, WantedPersonSource personSource = null)
        {
            this.cameraPictures = cameraPictures;
            this.personPictures = personPictures ?? new WantedPersonPictures();
            this.personSource = personSource ?? new WantedPersonSource();

            Text = Lng.Elem("Wanted persons");
            Icon = WindowIcon;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1300, 740);
            MinimumSize = new Size(900, 450);
            KeyPreview = true;

            filterText.PlaceholderText = Lng.Elem("Name or crime");
            filterText.TextChanged += (sender, e) =>
            {
                filterTimer.Stop();
                filterTimer.Start();
            };
            filterTimer.Tick += (sender, e) => ShowPersons();
            refreshButton.Click += RefreshButton_Click;
            list.Columns.Add(Lng.Elem("Name"), 140);
            list.Columns.Add(Lng.Elem("Crime"), 130);
            list.Columns.Add(Lng.Elem("On the list"), 80);
            list.RetrieveVirtualItem += (sender, e) => e.Item = ToItem(shownPersons[e.ItemIndex]);
            list.SelectedIndexChanged += (sender, e) =>
            {
                if (!filtering)
                {
                    SelectPerson(list.SelectedIndices.Count == 0 ? null : shownPersons[list.SelectedIndices[0]]);
                }
            };
            list.DoubleClick += (sender, e) => OpenPage();

            cameraList.Items.AddRange(cameraRepository.SelectAll().Where(camera => CameraPermissionChecker.MayView(permissionManager.CurrentUser, camera)).OrderBy(camera => camera.CameraName).ToArray());
            cameraList.SelectedIndexChanged += (sender, e) => StartCamera();
            cameraTimer.Tick += CameraTimer_Tick;
            liveButton.Click += (sender, e) =>
            {
                if (source == null)
                {
                    StartCamera();
                }
                else
                {
                    StopCamera();
                }
            };
            pageButton.Click += (sender, e) => OpenPage();

            var cameraTools = CreateTools(new Label { Text = Lng.Elem("Camera"), AutoSize = true, Margin = new Padding(3, 8, 3, 3) }, cameraList, liveButton, CreateOpenButton(CameraSide), CreatePasteButton());
            var personTools = CreateTools(pageButton, CreateOpenButton(PersonSide));
            var tools = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 1 };
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            tools.Controls.Add(cameraTools);
            tools.Controls.Add(personTools);

            var listTools = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 1 };
            listTools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            listTools.ColumnStyles.Add(new ColumnStyle());
            listTools.Controls.Add(filterText);
            listTools.Controls.Add(refreshButton);

            var split = new SplitContainer { Dock = DockStyle.Fill, Size = ClientSize, SplitterDistance = 380, FixedPanel = FixedPanel.Panel1 };
            split.Panel1.Controls.Add(list);
            split.Panel1.Controls.Add(listTools);
            split.Panel1.Controls.Add(status);
            split.Panel2.Controls.Add(comparer);
            split.Panel2.Controls.Add(tools);
            Controls.Add(split);

            ShowLiveButton();
            comparer.SetPicture(CameraSide, null, String.Empty, Lng.Elem("Choose a camera or open a picture."));
            comparer.SetPicture(PersonSide, null, String.Empty, Lng.Elem("Choose a person from the list."));
        }

        protected override async void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            status.Text = Lng.Elem("Loading…");
            await ReadPersonsAsync();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyData == (Keys.Control | Keys.V) && !filterText.Focused)
            {
                Paste();
                e.Handled = true;
            }

            base.OnKeyDown(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                filterTimer.Dispose();
                cameraTimer.Dispose();
                source?.Dispose();
                source = null;
                download?.Cancel();
            }

            base.Dispose(disposing);
        }

        private async Task ReadPersonsAsync()
        {
            WantedList<WantedPerson> persons = null;
            string problem = null;
            WantedPersonFilter newFilter = null;
            var isAvailable = false;
            try
            {
                await Task.Run(async () =>
                {
                    isAvailable = personSource.IsAvailable;
                    persons = isAvailable ? await personSource.ReadAsync() : null;
                    newFilter = new WantedPersonFilter(persons?.Items ?? Array.Empty<WantedPerson>());
                });
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                problem = $"{Lng.Elem("The database of the wanted persons cannot be read.")} {exception.Message}";
            }

            if (IsDisposed)
            {
                return;
            }

            if (problem == null)
            {
                filter = newFilter;
                lastUpdate = persons?.UpdatedAt ?? default;

                // The person who is compared now may have newer data.
                selectedPerson = selectedPerson == null ? null : persons?.Items.FirstOrDefault(person => person.KoralRecordId == selectedPerson.KoralRecordId) ?? selectedPerson;
                problem = !isAvailable ? Lng.Elem("LiveView works without an SQL Server, so there is no database for the wanted persons.") :
                    persons.Items.Count == 0 ? Lng.Elem("The list is empty. Press Refresh to download it from police.hu (about 6 minutes).") : null;
            }

            listProblem = problem;
            refreshButton.Enabled = isAvailable;
            ShowPersons();
        }

        /// <summary>The download goes on when the window is closed.</summary>
        private async void RefreshButton_Click(object sender, EventArgs e)
        {
            refreshButton.Enabled = false;
            var isUpdating = true;
            ShowUpdateState(Lng.Elem("Refreshing…"));
            var progress = new Progress<WantedListProgress>(value =>
            {
                if (isUpdating)
                {
                    ShowUpdateState($"{Lng.Elem("Refreshing…")} {value.PageIndex + 1}/{value.TotalPages}");
                }
            });
            string problem = null;
            try
            {
                await Task.Run(() => personSource.UpdateAsync(progress));
            }
            catch (WantedListBusyException)
            {
                problem = Lng.Elem("The list is being refreshed already (perhaps by another program). Press Refresh again in some minutes.");
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                problem = $"{Lng.Elem("The list cannot be refreshed.")} {exception.Message}";
            }

            isUpdating = false;
            ShowUpdateState(problem);
            if (!IsDisposed)
            {
                await ReadPersonsAsync();
            }
        }

        private void ShowUpdateState(string text)
        {
            if (!IsDisposed)
            {
                updateState = text;
                ShowStatus();
            }
        }

        private void ShowStatus()
        {
            status.Text = $"{listProblem ?? $"{Lng.Elem("Wanted persons")}: {shownPersons.Count} ({lastUpdate.ToLocalTime():g})"}{Environment.NewLine}{updateState}";
        }

        private static FlowLayoutPanel CreateTools(params Control[] controls)
        {
            var result = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty };
            result.Controls.AddRange(controls);
            return result;
        }

        private Button CreateOpenButton(int side)
        {
            var result = new Button { Text = Lng.Elem("Open picture…"), AutoSize = true };
            result.Click += (sender, e) =>
            {
                using (var dialog = new OpenFileDialog { Filter = $"{Lng.Elem("Pictures")}|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp|{Lng.Elem("All files")}|*.*" })
                {
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                    {
                        OpenFile(side, dialog.FileName);
                    }
                }
            };
            return result;
        }

        private Button CreatePasteButton()
        {
            var result = new Button { Text = Lng.Elem("Paste"), AutoSize = true };
            result.Click += (sender, e) => Paste();
            return result;
        }

        private void OpenFile(int side, string fileName)
        {
            byte[] content;
            try
            {
                content = File.ReadAllBytes(fileName);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                ShowOwnPicture(side, null, exception.Message);
                return;
            }

            ShowOwnPicture(side, PicturePainter.Decode(content), Path.GetFileName(fileName));
        }

        private void Paste()
        {
            using (var image = Clipboard.GetImage())
            {
                if (image != null)
                {
                    ShowOwnPicture(CameraSide, PicturePainter.Copy(image), Lng.Elem("Clipboard"));
                    return;
                }
            }

            // A file that was copied in the File Explorer.
            if (Clipboard.ContainsFileDropList())
            {
                OpenFile(CameraSide, Clipboard.GetFileDropList()[0]);
            }
        }

        /// <summary>Shows a picture that the operator has chosen, instead of the camera or of the selected person.</summary>
        private void ShowOwnPicture(int side, Bitmap picture, string title)
        {
            if (side == CameraSide)
            {
                cameraList.SelectedIndex = -1;
            }
            else
            {
                list.SelectedIndices.Clear();
                SelectPerson(null);
            }

            comparer.SetPicture(side, picture, title, Lng.Elem("The picture cannot be read."));
        }

        private void StartCamera()
        {
            StopCamera();
            if (cameraList.SelectedItem is Camera camera)
            {
                source = cameraPictures.Open(MapActionType.OpenCamera, camera.Id);
                shownPicture = null;
                comparer.SetPicture(CameraSide, null, camera.CameraName, Lng.Elem(source == null ? "The picture of this camera cannot be shown here." : source.Message ?? String.Empty));
                cameraTimer.Enabled = source != null;
            }

            ShowLiveButton();
        }

        /// <summary>The last picture stays, that is the one to be compared.</summary>
        private void StopCamera()
        {
            cameraTimer.Stop();
            source?.Dispose();
            source = null;
            ShowLiveButton();
        }

        private void ShowLiveButton()
        {
            liveButton.Text = Lng.Elem(source == null ? "Live picture" : "Freeze");
            liveButton.Enabled = cameraList.SelectedItem != null;
        }

        private async void CameraTimer_Tick(object sender, EventArgs e)
        {
            var current = source;
            var latest = current?.LatestWithTime;
            if (current == null || decoding || (latest != null && ReferenceEquals(latest.Content, shownPicture)))
            {
                return;
            }

            var name = ((Camera)cameraList.SelectedItem).CameraName;
            shownPicture = latest?.Content;
            if (latest == null)
            {
                comparer.SetPicture(CameraSide, null, name, Lng.Elem(current.Message ?? String.Empty), true);
                return;
            }

            decoding = true;
            try
            {
                var picture = await Task.Run(() => PicturePainter.Decode(latest.Content));
                if (IsDisposed || current != source)
                {
                    // It was frozen: the picture that was seen at that time stays.
                    picture?.Dispose();
                }
                else if (picture != null)
                {
                    comparer.SetPicture(CameraSide, picture, $"{name}, {latest.TimeUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}", String.Empty, true);
                }
            }
            finally
            {
                decoding = false;
            }
        }

        private void ShowPersons()
        {
            filterTimer.Stop();

            // The selected person stays beside the camera, also when the filter hides the row.
            filtering = true;

            // The list asks for its old rows until it is empty, so the persons are changed only after that.
            list.SelectedIndices.Clear();
            list.VirtualListSize = 0;
            shownPersons = filter.Find(filterText.Text);
            list.VirtualListSize = shownPersons.Count;
            list.Invalidate();
            var index = selectedPerson == null ? -1 : shownPersons.ToList().IndexOf(selectedPerson);
            if (index >= 0)
            {
                list.SelectedIndices.Add(index);
                list.EnsureVisible(index);
            }

            filtering = false;
            ShowStatus();
        }

        private ListViewItem ToItem(WantedPerson person)
        {
            var result = new ListViewItem(new[] { person.Name, person.CrimeDescription ?? String.Empty, person.LastSeenAt.ToLocalTime().ToShortDateString() });
            if (person.LastSeenAt < lastUpdate)
            {
                // It was not on the list of police.hu at the last update.
                result.ForeColor = SystemColors.GrayText;
            }

            return result;
        }

        private async void SelectPerson(WantedPerson person)
        {
            if (person == selectedPerson)
            {
                return;
            }

            selectedPerson = person;
            pageButton.Enabled = person != null && WantedPersonPictures.GetPageUrl(person) != null;
            download?.Cancel();
            if (person == null)
            {
                comparer.SetPicture(PersonSide, null, String.Empty, Lng.Elem("Choose a person from the list."));
                return;
            }

            // The picture of the previous person must not be seen under this name.
            var title = $"{person.Name}{Environment.NewLine}{person.CrimeDescription}";
            comparer.SetPicture(PersonSide, null, title, Lng.Elem("Loading…"));
            using (var cancellation = new CancellationTokenSource())
            {
                download = cancellation;
                try
                {
                    // The persons that are only passed by with the arrow keys are not asked from police.hu.
                    await Task.Delay(250, cancellation.Token);
                    var content = await personPictures.DownloadAsync(person, cancellation.Token);
                    var picture = content == null ? null : await Task.Run(() => PicturePainter.Decode(content));
                    if (cancellation.IsCancellationRequested || IsDisposed)
                    {
                        picture?.Dispose();
                    }
                    else
                    {
                        comparer.SetPicture(PersonSide, picture, title, Lng.Elem(content == null ? "There is no picture of this person on police.hu." : "The picture cannot be read."));
                    }
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                {
                }
                catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
                {
                    if (!IsDisposed)
                    {
                        comparer.SetPicture(PersonSide, null, title, $"{Lng.Elem("The picture cannot be downloaded from police.hu.")} {exception.Message}");
                    }
                }
                finally
                {
                    if (download == cancellation)
                    {
                        download = null;
                    }
                }
            }
        }

        private void OpenPage()
        {
            var url = selectedPerson == null ? null : WantedPersonPictures.GetPageUrl(selectedPerson);
            if (url != null)
            {
                using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }))
                {
                }
            }
        }
    }
}
