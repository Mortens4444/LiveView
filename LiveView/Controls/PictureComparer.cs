using LiveView.Dto;
using LiveView.Services;
using Mtf.LanguageService;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace LiveView.Controls
{
    /// <summary>
    /// Two pictures side by side or on each other, for the eyes of the operator: they can be moved (left button), rotated (right button), zoomed (wheel), and made brighter.
    /// The program does not compare them, it says nothing about how similar they are.
    /// </summary>
    public sealed class PictureComparer : UserControl
    {
        private const float DegreesPerPixel = 0.3f;

        private readonly Side[] sides;
        private readonly Canvas canvas = new Canvas { Dock = DockStyle.Fill, BackColor = Color.FromArgb(32, 32, 32), ForeColor = Color.White };
        private readonly CheckBox together = new CheckBox { Text = Lng.Elem("Change both together"), AutoSize = true, Margin = new Padding(6, 6, 12, 3) };
        private readonly CheckBox overlay = new CheckBox { Text = Lng.Elem("On each other"), AutoSize = true, Margin = new Padding(6, 6, 3, 3) };
        private readonly TrackBar opacity = CreateTrackBar(0, 100, 50);
        private (int Side, Point Position)? drag;
        private bool updating;

        public PictureComparer()
        {
            Size = new Size(800, 500);
            sides = new[] { new Side(), new Side() };
            var tables = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, RowCount = 1 };
            foreach (var side in sides)
            {
                tables.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
                tables.Controls.Add(CreateSliders(side));
            }

            opacity.Width = 200;
            opacity.Enabled = false;
            opacity.ValueChanged += (sender, e) => canvas.Invalidate();
            overlay.CheckedChanged += (sender, e) =>
            {
                opacity.Enabled = overlay.Checked;
                canvas.Invalidate();
            };
            var tools = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
            tools.Controls.AddRange(new Control[] { together, overlay, opacity });

            canvas.Paint += Canvas_Paint;
            canvas.Resize += (sender, e) => canvas.Invalidate();
            canvas.MouseDown += (sender, e) =>
            {
                canvas.Focus();
                drag = (GetSideAt(e.Location), e.Location);
                canvas.Invalidate();
            };
            canvas.MouseUp += (sender, e) => EndMove();
            canvas.MouseCaptureChanged += (sender, e) => EndMove();
            canvas.MouseMove += Canvas_MouseMove;
            canvas.MouseWheel += Canvas_MouseWheel;
            canvas.MouseDoubleClick += (sender, e) => Change(GetSideAt(e.Location), view => default);

            Controls.Add(canvas);
            Controls.Add(tools);
            Controls.Add(tables);
        }

        /// <summary>Shows the picture on the left (0) or on the right (1) side. The control disposes it. Null: no picture, the text tells why.</summary>
        /// <param name="keepView">The next picture of the same camera: it is shown as the previous one.</param>
        public void SetPicture(int side, Bitmap picture, string title, string message = "", bool keepView = false)
        {
            var target = sides[side];
            target.Picture?.Dispose();
            target.Picture = picture;
            target.Title = title;
            target.Message = message;
            if (!keepView)
            {
                target.View = default;
                ShowValues();
            }

            canvas.Invalidate();
        }

        public PictureView GetView(int side)
        {
            return sides[side].View;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var side in sides)
                {
                    side.Picture?.Dispose();
                    side.Picture = null;
                }
            }

            base.Dispose(disposing);
        }

        private static TrackBar CreateTrackBar(int minimum, int maximum, int value)
        {
            return new TrackBar { AutoSize = false, Height = 26, TickStyle = TickStyle.None, Minimum = minimum, Maximum = maximum, SmallChange = 1, LargeChange = 10, Value = value, Margin = Padding.Empty };
        }

        private TableLayoutPanel CreateSliders(Side side)
        {
            var result = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, Margin = Padding.Empty };
            for (var i = 0; i < 2; i++)
            {
                result.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                result.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            }

            void Add(string text, float minimum, float maximum, float unit, Func<PictureView, float> get, Func<PictureView, float, PictureView> change)
            {
                var slider = CreateTrackBar((int)(minimum / unit), (int)(maximum / unit), 0);
                slider.Dock = DockStyle.Fill;
                slider.ValueChanged += (sender, e) =>
                {
                    if (!updating)
                    {
                        // The other side gets the same change, not the same value: what was already adjusted between them stays.
                        var difference = slider.Value * unit - get(side.View);
                        Change(Array.IndexOf(sides, side), view => change(view, difference));
                    }
                };
                side.ShowValues += () => slider.Value = Math.Clamp((int)MathF.Round(get(side.View) / unit), slider.Minimum, slider.Maximum);
                result.Controls.Add(new Label { Text = Lng.Elem(text), AutoSize = true, Anchor = AnchorStyles.Left });
                result.Controls.Add(slider);
            }

            Add("Zoom", PictureView.MinimumZoom, PictureView.MaximumZoom, 0.05f, view => view.Zoom, (view, value) => view.ZoomAt(value, 0, 0));
            Add("Brightness", -1, 1, 0.01f, view => view.Brightness, (view, value) => view.ChangeColors(value, 0));
            Add("Rotation", -180, 180, 1, view => view.Angle, (view, value) => view.Rotate(value));
            Add("Contrast", -1, 1, 0.01f, view => view.Contrast, (view, value) => view.ChangeColors(0, value));
            return result;
        }

        private void Change(int side, Func<PictureView, PictureView> change)
        {
            foreach (var target in together.Checked ? sides : new[] { sides[side] })
            {
                target.View = change(target.View);
            }

            ShowValues();
            canvas.Invalidate();
        }

        private void ShowValues()
        {
            updating = true;
            foreach (var side in sides)
            {
                side.ShowValues();
            }

            updating = false;
        }

        private Rectangle GetPlace(int side)
        {
            var area = canvas.ClientRectangle;
            return overlay.Checked ? area : new Rectangle(side * (area.Width / 2), 0, area.Width / 2, area.Height);
        }

        /// <summary>When the pictures are on each other, the upper (right) one is moved onto the other.</summary>
        private int GetSideAt(Point point)
        {
            return overlay.Checked || point.X >= canvas.ClientSize.Width / 2 ? 1 : 0;
        }

        private void EndMove()
        {
            if (drag != null)
            {
                drag = null;
                canvas.Invalidate();
            }
        }

        private void Canvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (drag == null)
            {
                return;
            }

            var (side, position) = drag.Value;
            var x = e.X - position.X;
            var y = e.Y - position.Y;
            drag = (side, e.Location);
            if (e.Button == MouseButtons.Left)
            {
                var height = (float)Math.Max(1, canvas.ClientSize.Height);
                Change(side, view => view.Move(x / height, y / height));
            }
            else if (e.Button == MouseButtons.Right)
            {
                Change(side, view => view.Rotate(x * DegreesPerPixel));
            }
        }

        private void Canvas_MouseWheel(object sender, MouseEventArgs e)
        {
            var side = GetSideAt(e.Location);
            var place = GetPlace(side);
            if (place.Height > 0)
            {
                var x = (e.X - place.X - place.Width / 2f) / place.Height;
                var y = (e.Y - place.Height / 2f) / place.Height;
                Change(side, view => view.ZoomAt(e.Delta / 480f, x, y));
            }
        }

        private void Canvas_Paint(object sender, PaintEventArgs e)
        {
            for (var i = 0; i < sides.Length; i++)
            {
                PicturePainter.Paint(e.Graphics, sides[i].Picture, GetPlace(i), sides[i].View, overlay.Checked && i == 1 ? opacity.Value / 100f : 1, drag != null);
            }

            for (var i = 0; i < sides.Length; i++)
            {
                PaintTexts(e.Graphics, sides[i], i);
            }

            if (!overlay.Checked)
            {
                var middle = canvas.ClientSize.Width / 2;
                e.Graphics.DrawLine(SystemPens.ControlDark, middle, 0, middle, canvas.ClientSize.Height);
            }
        }

        private void PaintTexts(Graphics graphics, Side side, int index)
        {
            // The texts are always in their own halves.
            var width = canvas.ClientSize.Width / 2;
            var place = new Rectangle(index * width + 4, 0, width - 8, canvas.ClientSize.Height);
            if (side.Picture == null && !String.IsNullOrEmpty(side.Message))
            {
                TextRenderer.DrawText(graphics, side.Message, Font, place, canvas.ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }

            if (!String.IsNullOrEmpty(side.Title))
            {
                const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
                var size = TextRenderer.MeasureText(graphics, side.Title, Font, place.Size, Flags);
                using (var background = new SolidBrush(Color.FromArgb(160, Color.Black)))
                {
                    graphics.FillRectangle(background, index * width, 0, width, size.Height + 6);
                }

                TextRenderer.DrawText(graphics, side.Title, Font, new Rectangle(place.X, 3, place.Width, size.Height), canvas.ForeColor, Flags);
            }
        }

        private sealed class Side
        {
            public Bitmap Picture { get; set; }

            public string Title { get; set; }

            public string Message { get; set; }

            public PictureView View { get; set; }

            /// <summary>Moves the sliders to the values of <see cref="View"/>.</summary>
            public Action ShowValues { get; set; }
        }

        private sealed class Canvas : Control
        {
            public Canvas()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            }
        }
    }
}
