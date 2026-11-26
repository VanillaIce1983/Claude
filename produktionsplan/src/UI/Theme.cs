using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Produktionsplan.Model;

namespace Produktionsplan.UI
{
    /// <summary>Farben und Bausteine. Die Status- und Ampelfarben sind die der bedingten Formatierung in der Excel-Liste.</summary>
    internal static class Theme
    {
        // KAMM-Blau
        public static readonly Color Accent = Color.FromArgb(0x2B, 0x3A, 0x8F);
        public static readonly Color AccentHover = Color.FromArgb(0x22, 0x2F, 0x78);
        public static readonly Color AccentDark = Color.FromArgb(0x18, 0x22, 0x5C);
        public static readonly Color AccentLight = Color.FromArgb(0xDD, 0xE3, 0xF5);
        public static readonly Color Window = Color.FromArgb(0xF3, 0xF5, 0xFA);
        public static readonly Color GridLine = Color.FromArgb(0xC8, 0xCF, 0xDC);
        public static readonly Color Selection = Color.FromArgb(0x9B, 0xC0, 0xF0);
        public static readonly Color Muted = Color.FromArgb(0x5F, 0x6B, 0x7A);
        public static readonly Color Border = Color.FromArgb(0xC5, 0xCC, 0xDA);

        // Bedingte Formatierung der Feinplanung (Designfarben „Office“)
        public static readonly Color StatusDone = Color.FromArgb(0xC6, 0xE0, 0xB4);      // „x“: Grün, heller 60 %
        public static readonly Color StatusProgress = Color.FromArgb(0xFF, 0xE6, 0x99);  // „in Bearbeitung“: Gold, heller 60 %
        public static readonly Color StatusReleased = Color.FromArgb(0x2F, 0x75, 0xB5);  // „FG“: Blau, dunkler 25 %
        public static readonly Color StatusNested = Color.FromArgb(0xFF, 0xC0, 0x00);    // „verschachtelt“: Orange
        public static readonly Color Weekend = Color.FromArgb(0xAE, 0xAA, 0xAA);         // Wochenende: Hintergrund 2, dunkler 25 %
        public static readonly Color RedText = Color.FromArgb(0xFF, 0x00, 0x00);
        public static readonly Color MaterialLate = Color.FromArgb(0xFF, 0x00, 0x00);    // Material kommt am/nach dem Endmontagetag
        public static readonly Color MaterialTight = Color.FromArgb(0xE0, 0x8A, 0x00);   // Material kommt weniger als 14 Tage vorher

        // Rohbau: wie „Gute/Schlechte“ Zellenformatvorlage in Excel
        public static readonly Color GoodBack = Color.FromArgb(0xC6, 0xEF, 0xCE);
        public static readonly Color GoodFore = Color.FromArgb(0x00, 0x61, 0x00);
        public static readonly Color BadBack = Color.FromArgb(0xFF, 0xC7, 0xCE);
        public static readonly Color BadFore = Color.FromArgb(0x9C, 0x00, 0x06);

        public const string FontName = "Segoe UI";

        /// <summary>Anzeigeskalierung (1,0 bei 100 %, 1,5 bei 150 %).</summary>
        public static float Scale { get; set; } = 1f;

        public static int S(int px) => (int)Math.Round(px * Scale);

        public static Font UiFont(float size, FontStyle style = FontStyle.Regular) => new Font(FontName, size, style, GraphicsUnit.Point);

        public static bool IsWindows => Environment.OSVersion.Platform == PlatformID.Win32NT;

        public static Color Shade(Color c, float factor = 0.86f)
        {
            if (c.IsEmpty) return Color.Empty;
            return Color.FromArgb(c.A, (int)(c.R * factor), (int)(c.G * factor), (int)(c.B * factor));
        }

        /// <summary>Mischt die Markierungsfarbe über eine Zellfarbe, damit markierte Statuszellen ihre Farbe behalten.</summary>
        public static Color Blend(Color baseColor, Color over, float amount = 0.45f)
        {
            if (baseColor.IsEmpty) return over;
            return Color.FromArgb(
                (int)(baseColor.R * (1 - amount) + over.R * amount),
                (int)(baseColor.G * (1 - amount) + over.G * amount),
                (int)(baseColor.B * (1 - amount) + over.B * amount));
        }

        public static void StatusColors(StatusKind kind, out Color back, out Color fore)
        {
            switch (kind)
            {
                case StatusKind.Done: back = StatusDone; fore = Color.Black; break;
                case StatusKind.InProgress: back = StatusProgress; fore = Color.Black; break;
                case StatusKind.Released: back = StatusReleased; fore = Color.White; break;
                case StatusKind.Nested: back = StatusNested; fore = Color.Black; break;
                default: back = Color.Empty; fore = Color.Empty; break;
            }
        }

        public static Color RowColor(string name)
        {
            switch (RowColors.Normalize(name))
            {
                case RowColors.Yellow: return Color.FromArgb(0xFF, 0xFF, 0x00);
                case RowColors.Grey: return Weekend;
                case RowColors.Green: return Color.FromArgb(0xC6, 0xEF, 0xCE);
                case RowColors.Blue: return Color.FromArgb(0xBD, 0xD7, 0xEE);
                case RowColors.Orange: return Color.FromArgb(0xF8, 0xCB, 0xAD);
                case RowColors.Red: return Color.FromArgb(0xFF, 0xC7, 0xCE);
                default: return Color.Empty;
            }
        }

        public static Button PrimaryButton(string text)
        {
            var b = BaseButton(text);
            b.BackColor = Accent;
            b.ForeColor = Color.White;
            b.FlatAppearance.BorderColor = Accent;
            b.FlatAppearance.MouseOverBackColor = AccentHover;
            b.FlatAppearance.MouseDownBackColor = AccentDark;
            b.Font = UiFont(9.5f, FontStyle.Bold);
            return b;
        }

        public static Button SecondaryButton(string text)
        {
            var b = BaseButton(text);
            b.BackColor = Color.White;
            b.ForeColor = Color.FromArgb(0x1B, 0x1B, 0x1B);
            b.FlatAppearance.BorderColor = Border;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(0xE8, 0xEC, 0xF8);
            b.FlatAppearance.MouseDownBackColor = Color.FromArgb(0xD0, 0xD8, 0xF2);
            return b;
        }

        private static Button BaseButton(string text)
        {
            var b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(S(8), S(2), S(8), S(2)),
                Margin = new Padding(S(3), S(3), S(3), S(3)),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false,
                Font = UiFont(9.5f),
            };
            b.FlatAppearance.BorderSize = 1;
            return b;
        }

        /// <summary>Beschriftung, die in einer FlowLayoutPanel-Zeile mittig zu einem Eingabefeld steht.</summary>
        public static Label FlowLabel(string text, int height, float size = 9.5f)
        {
            var l = new Label
            {
                Text = text,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Height = height,
                Margin = new Padding(S(8), S(3), S(2), S(3)),
                Font = UiFont(size),
            };
            l.Width = TextRenderer.MeasureText(text, l.Font).Width + S(4);
            return l;
        }

        public static Label Hint(string text, int width)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                MaximumSize = new Size(width, 0),
                ForeColor = Muted,
                Font = UiFont(9f),
                Margin = new Padding(S(3), S(4), S(3), S(4)),
            };
        }

        public static void StyleGrid(DataGridView g, float fontSize)
        {
            g.BackgroundColor = Color.White;
            g.BorderStyle = BorderStyle.None;
            g.GridColor = GridLine;
            g.CellBorderStyle = DataGridViewCellBorderStyle.Single;
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            g.ColumnHeadersDefaultCellStyle.BackColor = Accent;
            g.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Accent;
            g.ColumnHeadersDefaultCellStyle.SelectionForeColor = Color.White;
            g.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
            g.ColumnHeadersDefaultCellStyle.Padding = new Padding(S(2), 0, S(2), 0);
            g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            g.RowHeadersVisible = false;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.AllowUserToResizeRows = false;
            g.AllowUserToOrderColumns = false;
            g.SelectionMode = DataGridViewSelectionMode.CellSelect;
            g.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
            g.DefaultCellStyle.SelectionBackColor = Selection;
            g.DefaultCellStyle.SelectionForeColor = Color.Black;
            g.DefaultCellStyle.Padding = new Padding(S(2), 0, S(2), 0);
            g.ShowCellToolTips = true;
            g.StandardTab = false;
            g.ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText;
            g.DefaultCellStyle.Font = UiFont(fontSize);
            g.ColumnHeadersDefaultCellStyle.Font = UiFont(fontSize, FontStyle.Bold);
            EnableDoubleBuffer(g);
        }

        public static int LineHeight(Font f) => TextRenderer.MeasureText("Ag", f).Height;

        public static void EnableDoubleBuffer(Control c)
        {
            try
            {
                typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(c, true, null);
            }
            catch (Exception) { }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        /// <summary>Grauer Hinweistext in einem leeren Textfeld (nur unter Windows).</summary>
        public static void SetCue(TextBox box, string text)
        {
            if (!IsWindows) return;
            void Apply()
            {
                try { SendMessage(box.Handle, 0x1501, (IntPtr)1, text); } catch (Exception) { }
            }
            if (box.IsHandleCreated) Apply();
            box.HandleCreated += (s, e) => Apply();
        }

        /// <summary>Kleines Dreieck oben rechts in der Zelle wie bei Excel-Kommentaren.</summary>
        public static void PaintCommentMark(Graphics g, Rectangle cell)
        {
            int n = S(7);
            var pts = new[] { new Point(cell.Right - n - 1, cell.Top), new Point(cell.Right - 1, cell.Top), new Point(cell.Right - 1, cell.Top + n) };
            using (var b = new SolidBrush(Color.FromArgb(0xD0, 0x00, 0x00))) g.FillPolygon(b, pts);
        }
    }

    internal static class Assets
    {
        private static Icon icon;
        private static Image logo;

        public static Icon AppIcon
        {
            get
            {
                if (icon == null)
                {
                    try
                    {
                        using (Stream s = typeof(Assets).Assembly.GetManifestResourceStream("Produktionsplan.app.ico"))
                            icon = s != null ? new Icon(s) : SystemIcons.Application;
                    }
                    catch (Exception)
                    {
                        icon = SystemIcons.Application;
                    }
                }
                return icon;
            }
        }

        public static Image Logo
        {
            get
            {
                if (logo == null)
                {
                    try
                    {
                        using (Stream s = typeof(Assets).Assembly.GetManifestResourceStream("Produktionsplan.logo.png"))
                        {
                            if (s != null)
                            {
                                using (var tmp = Image.FromStream(s)) logo = new Bitmap(tmp);
                            }
                        }
                    }
                    catch (Exception) { }
                    if (logo == null) logo = AppIcon.ToBitmap();
                }
                return logo;
            }
        }
    }
}
