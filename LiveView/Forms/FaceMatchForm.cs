using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Core.Services;
using LiveView.Core.Services.FaceMatch;
using LiveView.Services;
using Mtf.LanguageService;
using Mtf.Permissions.Services;
using Mtf.Police.Database.Models;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Forms
{
    /// <summary>
    /// Are the persons of two pictures the same? Each picture comes from a file or from a camera, the second one also from the list of the wanted persons (LiveView.FaceMatch.exe compares them, see <see cref="FaceMatchProcess"/>).
    /// </summary>
    public sealed class FaceMatchForm : Form
    {
        private readonly FaceMatchProcess faceMatchProcess;
        private readonly Side[] sides;
        private readonly WantedPersonPictures personPictures;
        private readonly WantedPersonSource personSource;
        private readonly IGeneralOptionsRepository generalOptionsRepository;
        private readonly Button compareButton = new Button { Text = Lng.Elem("Compare"), AutoSize = true, Enabled = false, Anchor = AnchorStyles.None };
        private readonly Label result = new Label { Dock = DockStyle.Fill, AutoSize = false, TextAlign = ContentAlignment.MiddleCenter };
        private readonly TextBox notes = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
        private readonly CheckBox shapeCheckBox = new CheckBox
        {
            Text = Lng.Elem("Head turn and face proportions too (MediaPipe sends usage metrics, not the pictures, to Google)"),
            AutoSize = true,
            Anchor = AnchorStyles.None
        };

        public const int DefaultMatchCount = 10;

        private bool isComparing;

        public FaceMatchForm(MapObjectPictures cameraPictures, ICameraRepository cameraRepository, PermissionManager<User> permissionManager, FaceMatchProcess faceMatchProcess,
            WantedPersonPictures personPictures = null, WantedPersonSource personSource = null,
            IGeneralOptionsRepository generalOptionsRepository = null)
        {
            this.personPictures = personPictures ?? new WantedPersonPictures();
            this.personSource = personSource ?? new WantedPersonSource();
            this.generalOptionsRepository = generalOptionsRepository;
            this.faceMatchProcess = faceMatchProcess;

            Text = Lng.Elem("Face match");
            Icon = Icon.FromHandle(Properties.Resources.magnifier.GetHicon());
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(900, 700);
            MinimumSize = new Size(700, 550);
            result.Font = new Font(Font.FontFamily, 16, FontStyle.Bold);

            var cameras = cameraRepository.SelectAll().Where(camera => CameraPermissionChecker.MayView(permissionManager.CurrentUser, camera)).OrderBy(camera => camera.CameraName).ToArray();
            sides = new[] { new Side("Picture A", cameras, cameraPictures, PictureChanged), new Side("Picture B", cameras, cameraPictures, PictureChanged) };
            sides[1].OfferWantedPersons(this.personPictures, this.personSource);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 6, Padding = new Padding(6) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(sides[0].Panel, 0, 0);
            layout.Controls.Add(sides[1].Panel, 1, 0);
            var shapeRow = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.None, WrapContents = false };
            var privacyLink = new LinkLabel { Text = Lng.Elem("What is sent?"), AutoSize = true, Margin = new Padding(3, 5, 3, 3) };
            privacyLink.LinkClicked += (sender, e) => ShowPrivacyNotice();
            shapeRow.Controls.Add(shapeCheckBox);
            shapeRow.Controls.Add(privacyLink);
            Span(layout, shapeRow, 1);
            Span(layout, compareButton, 2);
            Span(layout, result, 3);
            Span(layout, notes, 4);
            Span(layout, new Label
            {
                Text = Lng.Elem("An estimate for a person to weigh: not an identification, not a forensic expert's opinion, and not evidence by itself. The pictures stay on this machine."),
                AutoSize = true,
                Dock = DockStyle.Fill
            }, 5);
            Controls.Add(layout);

            compareButton.Click += CompareButton_Click;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var side in sides)
                {
                    side.Dispose();
                }

                faceMatchProcess.Dispose();
            }

            base.Dispose(disposing);
        }

        private void ShowPrivacyNotice()
        {
            var text = Lng.Elem("When the box is ticked, Google's MediaPipe library sends metrics about the performance and use of its functions to Google. The pictures and the data of the faces are not sent, they are processed on this computer. Google uses the metrics to measure, debug and improve MediaPipe. Ticking the box is your consent; to withdraw it, clear the box and close this window.");
            var question = Lng.Elem("Open Google's privacy notice for MediaPipe in the browser?");
            if (MessageBox.Show(this, $"{text}{Environment.NewLine}{Environment.NewLine}{question}", Lng.Elem("Face match"), MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
            {
                Process.Start(new ProcessStartInfo("https://goo.gle/mediapipe-privacy") { UseShellExecute = true });
            }
        }

        private static void Span(TableLayoutPanel layout, Control control, int row)
        {
            layout.Controls.Add(control, 0, row);
            layout.SetColumnSpan(control, 2);
        }

        private void PictureChanged()
        {
            result.Text = String.Empty;
            notes.Text = String.Empty;
            compareButton.Enabled = !isComparing && sides[0].Picture != null; // without picture B: the wanted persons are searched
        }

        private async void CompareButton_Click(object sender, EventArgs e)
        {
            var (a, b) = (sides[0], sides[1]);
            if (b.Picture == null)
            {
                await SearchWantedPersonsAsync();
                return;
            }

            var request = new FaceMatchRequest
            {
                PictureA = a.Picture,
                PictureB = b.Picture,
                FaceA = a.FaceIndex,
                FaceB = b.FaceIndex,
                AgeA = a.Age,
                AgeB = b.Age,
                YearA = a.Year,
                YearB = b.Year,
                Shape = shapeCheckBox.Checked
            };
            isComparing = true;
            compareButton.Enabled = false;
            result.Text = Lng.Elem("The faces are being compared…");
            notes.Text = String.Empty;
            try
            {
                var answer = await faceMatchProcess.MatchAsync(request);
                if (!IsDisposed && request.PictureA == a.Picture && request.PictureB == b.Picture)
                {
                    Show(answer);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException)
            {
                if (!IsDisposed)
                {
                    result.Text = Lng.Elem(ex.Message);
                }
            }
            finally
            {
                isComparing = false;
                if (!IsDisposed)
                {
                    compareButton.Enabled = a.Picture != null;
                }
            }
        }

        private async Task SearchWantedPersonsAsync()
        {
            var a = sides[0];
            var picture = a.Picture;
            isComparing = true;
            compareButton.Enabled = false;
            result.Text = Lng.Elem("The wanted persons are being searched…");
            notes.Text = String.Empty;
            try
            {
                var answer = await faceMatchProcess.MatchAsync(new FaceMatchRequest { PictureA = picture, FaceA = a.FaceIndex, FeatureOnly = true });
                if (IsDisposed || picture != a.Picture)
                {
                    return;
                }

                if (answer.Error != null)
                {
                    result.Text = Lng.Elem(answer.Error);
                    return;
                }

                a.ShowFaces(answer.CropA, answer.CountA);
                result.Text = String.Empty;
                var count = generalOptionsRepository?.Get(Setting.WantedPersonMatchCount, DefaultMatchCount) ?? DefaultMatchCount;
                using (var search = new WantedSearchForm(answer.Feature, count, personSource, personPictures,
                    async content => (await faceMatchProcess.MatchAsync(new FaceMatchRequest { PictureA = content, FeatureOnly = true })).Feature))
                {
                    if (search.ShowDialog(this) == DialogResult.OK)
                    {
                        await sides[1].ShowWantedPersonAsync(personPictures, search.Person);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException)
            {
                if (!IsDisposed)
                {
                    result.Text = Lng.Elem(ex.Message);
                }
            }
            finally
            {
                isComparing = false;
                if (!IsDisposed)
                {
                    compareButton.Enabled = a.Picture != null;
                }
            }
        }

        private void Show(FaceMatchResult answer)
        {
            if (answer.Error != null)
            {
                result.Text = Lng.Elem(answer.Error);
                return;
            }

            result.Text = $"{answer.Percent.ToString("0.#", CultureInfo.CurrentCulture)} % — {Lng.Elem(answer.Band)}";
            notes.Text = String.Join(Environment.NewLine, answer.Notes.Select(note => String.Format(CultureInfo.CurrentCulture, Lng.Elem(note.Text), note.Values.Cast<object>().ToArray())));
            sides[0].ShowFaces(answer.CropA, answer.CountA);
            sides[1].ShowFaces(answer.CropB, answer.CountB);
        }

        /// <summary>One of the two pictures with what is known about it.</summary>
        private sealed class Side : IDisposable
        {
            private readonly MapObjectPictures cameraPictures;
            private readonly Action changed;
            private readonly PictureBox box = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle };
            private readonly PictureBox face = new PictureBox { Size = new Size(96, 96), SizeMode = PictureBoxSizeMode.Zoom };
            private readonly ComboBox cameraList = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160, DisplayMember = nameof(Camera.CameraName) };
            private readonly NumericUpDown faceNumber = new NumericUpDown { Minimum = 1, Maximum = 8, Width = 45 };
            private readonly TextBox age = new TextBox { Width = 40 };
            private readonly TextBox year = new TextBox { Width = 50 };
            private readonly FlowLayoutPanel tools = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
            private readonly string title;
            private CameraPictureSource source;

            public Side(string title, Camera[] cameras, MapObjectPictures cameraPictures, Action changed)
            {
                this.cameraPictures = cameraPictures;
                this.changed = changed;

                var open = new Button { Text = Lng.Elem("Open file…"), AutoSize = true };
                open.Click += (sender, e) => OpenFile();
                var take = new Button { Text = Lng.Elem("Take picture"), AutoSize = true };
                take.Click += (sender, e) => TakePicture();
                cameraList.Items.AddRange(cameras);
                cameraList.SelectedIndexChanged += (sender, e) => OpenCamera();

                tools.Controls.AddRange(new Control[] { open, cameraList, take });
                tools.SetFlowBreak(take, true);
                tools.Controls.AddRange(new Control[] { Caption("Age on the picture"), age, Caption("Year taken"), year, Caption("Face"), faceNumber, face });

                this.title = Lng.Elem(title);
                Panel = new GroupBox { Text = this.title, Dock = DockStyle.Fill };
                Panel.Controls.Add(box);
                Panel.Controls.Add(tools);
            }

            public Control Panel { get; }

            /// <summary>Null until a picture is chosen.</summary>
            public byte[] Picture { get; private set; }

            public int FaceIndex => (int)faceNumber.Value - 1;

            public double? Age => Double.TryParse(age.Text, out var value) ? value : null;

            public int? Year => Int32.TryParse(year.Text, out var value) ? value : null;

            public void ShowFaces(byte[] crop, int count)
            {
                faceNumber.Maximum = Math.Max(count, 1);
                SetImage(face, crop);
            }

            /// <summary>The public picture of a chosen person is downloaded from police.hu, it is not stored.</summary>
            public void OfferWantedPersons(WantedPersonPictures pictures, WantedPersonSource persons)
            {
                var button = new Button { Text = Lng.Elem("Wanted persons"), AutoSize = true };
                button.Click += async (sender, e) =>
                {
                    using (var picker = new WantedPersonPicker(persons))
                    {
                        if (picker.ShowDialog(Panel.FindForm()) != DialogResult.OK)
                        {
                            return;
                        }

                        button.Enabled = false;
                        await ShowWantedPersonAsync(pictures, picker.Person);
                        button.Enabled = true;
                    }
                };
                var clear = new Button { Text = Lng.Elem("Clear"), AutoSize = true };
                clear.Click += (sender, e) => SetPicture(null);
                tools.Controls.Add(clear);
                tools.Controls.SetChildIndex(clear, 2);
                tools.Controls.Add(button);
                tools.Controls.SetChildIndex(button, 1);
            }

            public async Task ShowWantedPersonAsync(WantedPersonPictures pictures, WantedPerson person)
            {
                try
                {
                    var content = await pictures.DownloadAsync(person, CancellationToken.None);
                    if (Panel.IsDisposed)
                    {
                        return;
                    }

                    if (content == null)
                    {
                        MessageBox.Show(Panel, Lng.Elem("There is no picture of this person on police.hu."), Lng.Elem("Face match"));
                    }
                    else
                    {
                        SetPicture(content, person.Name);
                    }
                }
                catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
                {
                    if (!Panel.IsDisposed)
                    {
                        MessageBox.Show(Panel, $"{Lng.Elem("The picture cannot be downloaded from police.hu.")} {exception.Message}", Lng.Elem("Face match"));
                    }
                }
            }

            public void Dispose()
            {
                source?.Dispose();
                box.Image?.Dispose();
                face.Image?.Dispose();
            }

            private static Label Caption(string text)
            {
                return new Label { Text = Lng.Elem(text), AutoSize = true, Margin = new Padding(6, 6, 0, 0) };
            }

            private void OpenFile()
            {
                using (var dialog = new OpenFileDialog { Filter = "JPEG, PNG, WebP|*.jpg;*.jpeg;*.png;*.webp" })
                {
                    if (dialog.ShowDialog(Panel) == DialogResult.OK)
                    {
                        SetPicture(File.ReadAllBytes(dialog.FileName));
                    }
                }
            }

            /// <summary>The camera is watched from now on, so there is a picture to take.</summary>
            private void OpenCamera()
            {
                source?.Dispose();
                source = cameraList.SelectedItem is Camera camera ? cameraPictures.Open(MapActionType.OpenCamera, camera.Id) : null;
            }

            private void TakePicture()
            {
                var picture = source?.Latest;
                if (picture != null && source.Message == null)
                {
                    SetPicture(picture);
                }
                else
                {
                    MessageBox.Show(Panel, Lng.Elem(source?.Message ?? "Choose a camera and wait for its picture."), Lng.Elem("Face match"));
                }
            }

            private void SetPicture(byte[] picture, string name = null)
            {
                // The name of the person stays with the picture, and only with that one.
                Panel.Text = name == null ? title : $"{title}: {name}";
                Picture = picture;
                faceNumber.Value = 1;
                SetImage(box, picture);
                SetImage(face, null);
                changed();
            }

            /// <summary>Windows Forms cannot show every format (WebP): then the box stays empty, the compared face is still shown.</summary>
            private static void SetImage(PictureBox target, byte[] content)
            {
                var old = target.Image;
                target.Image = null;
                if (content != null)
                {
                    try
                    {
                        using (var stream = new MemoryStream(content))
                        using (var image = Image.FromStream(stream))
                        {
                            target.Image = new Bitmap(image);
                        }
                    }
                    catch (ArgumentException)
                    {
                        // Not a format Windows Forms knows.
                    }
                }

                old?.Dispose();
            }
        }
    }
}
