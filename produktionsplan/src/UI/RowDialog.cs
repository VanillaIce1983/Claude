using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Media;
using System.Windows.Forms;
using Produktionsplan.Model;

namespace Produktionsplan.UI
{
    /// <summary>Alle Felder einer Zeile der Feinplanung in einem Fenster (praktisch für lange Texte wie die Ausstattung).</summary>
    internal sealed class RowDialog : Form
    {
        private readonly PlanRow row;
        private readonly Dictionary<string, Control> inputs = new Dictionary<string, Control>();
        private readonly ErrorProvider errors = new ErrorProvider { BlinkStyle = ErrorBlinkStyle.NeverBlink };

        /// <summary>Geänderte Felder (nach OK).</summary>
        public List<CellChange> Changes { get; } = new List<CellChange>();

        public RowDialog(PlanData data, PlanRow row, string focusKey)
        {
            this.row = row;
            Text = "Zeile bearbeiten – " + row.DisplayName;
            Icon = Assets.AppIcon;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Font = Theme.UiFont(9.5f);
            BackColor = Color.White;
            Size = new Size(Theme.S(980), Theme.S(760));
            MinimumSize = new Size(Theme.S(700), Theme.S(400));

            var info = new Label
            {
                Dock = DockStyle.Top,
                AutoSize = false,
                Height = Theme.S(30),
                Padding = new Padding(Theme.S(12), Theme.S(6), Theme.S(12), 0),
                BackColor = Theme.AccentLight,
                Font = Theme.UiFont(9.5f, FontStyle.Bold),
                Text = (row.Datum.HasValue ? row.KwText + " · " + row.JahrText + " · " + row.TagText : "ohne Datum") +
                       (row.LieferterminKwText.Length > 0 ? "   ·   Liefertermin KW " + row.LieferterminKwText : "") +
                       (row.GeaendertAm.Length > 0 ? "   ·   zuletzt geändert " + PlanColumns.Get(PlanColumns.KeyGeaendert).Get(row) : ""),
            };

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(Theme.S(12), Theme.S(8), Theme.S(12), Theme.S(8)) };
            var table = new TableLayoutPanel { ColumnCount = 4, AutoSize = true, Dock = DockStyle.Top };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.S(190)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.S(190)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            int pos = 0;
            foreach (PlanColumn c in PlanColumns.Editable)
            {
                bool multi = c.Kind == ColumnKind.LongText || c.Key == PlanColumns.KeySeriennummer || c.Key == "Farbe";
                var label = new Label
                {
                    Text = c.Title,
                    AutoSize = false,
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleRight,
                    Margin = new Padding(Theme.S(4), Theme.S(3), Theme.S(6), Theme.S(3)),
                    ForeColor = row.IsRed(c.Key) ? Theme.RedText : Color.Black,
                };
                if (multi) label.TextAlign = ContentAlignment.TopRight;
                Control input;
                string value = c.Get(row).Replace("\n", "\r\n");
                if (c.Kind == ColumnKind.Status || c.Key == PlanColumns.KeyKunde || c.Key == PlanColumns.KeyProdukt || c.Key == "Rahmenvertrag")
                {
                    var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Anchor = AnchorStyles.Left | AnchorStyles.Right, Text = value, Margin = new Padding(Theme.S(2), Theme.S(3), Theme.S(8), Theme.S(3)) };
                    IEnumerable<string> items = c.Kind == ColumnKind.Status ? Status.All : data.DistinctValues(c);
                    combo.Items.AddRange(items.Cast<object>().ToArray());
                    combo.AutoCompleteSource = AutoCompleteSource.ListItems;
                    combo.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
                    combo.Text = value;
                    input = combo;
                }
                else
                {
                    var box = new TextBox { Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, Text = value, Margin = new Padding(Theme.S(2), Theme.S(3), Theme.S(8), Theme.S(3)) };
                    if (multi)
                    {
                        box.Multiline = true;
                        box.AcceptsReturn = true;
                        box.ScrollBars = ScrollBars.Vertical;
                        box.Height = Theme.S(c.Kind == ColumnKind.LongText ? 78 : 46);
                    }
                    if (c.IsDate) Theme.SetCue(box, "TT.MM.JJJJ");
                    input = box;
                }
                CellComment comment = row.CommentFor(c.Key);
                if (comment != null)
                {
                    var tip = new ToolTip();
                    tip.SetToolTip(input, "Kommentar – " + comment.Display);
                    label.Text += " ◤";
                    label.ForeColor = Color.FromArgb(0xC0, 0x00, 0x00);
                }
                // Lange Texte über die ganze Breite
                if (c.Kind == ColumnKind.LongText)
                {
                    if (pos % 2 == 1) pos++;
                    table.Controls.Add(label, 0, pos / 2);
                    table.Controls.Add(input, 1, pos / 2);
                    table.SetColumnSpan(input, 3);
                    pos += 2;
                }
                else
                {
                    table.Controls.Add(label, (pos % 2) * 2, pos / 2);
                    table.Controls.Add(input, (pos % 2) * 2 + 1, pos / 2);
                    pos++;
                }
                inputs[c.Key] = input;
            }
            scroll.Controls.Add(table);

            if (row.Kommentare.Count > 0)
            {
                var comments = new Label
                {
                    Dock = DockStyle.Top,
                    AutoSize = true,
                    MaximumSize = new Size(Theme.S(900), 0),
                    Padding = new Padding(Theme.S(4), Theme.S(10), 0, 0),
                    ForeColor = Theme.Muted,
                    Text = "Kommentare (Rechtsklick auf die Zelle → Kommentar):\n" +
                           string.Join("\n", row.Kommentare.Select(k => "• " + PlanColumns.Get(k.Spalte)?.Title + ": " + k.Display.Replace("\n", " "))),
                };
                scroll.Controls.Add(comments);
                comments.BringToFront();
                table.BringToFront();
            }

            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(Theme.S(8)) };
            var ok = Theme.PrimaryButton("Speichern");
            var cancel = Theme.SecondaryButton("Abbrechen");
            cancel.DialogResult = DialogResult.Cancel;
            ok.Click += (s, e) => Accept();
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            buttons.Controls.Add(new Label { Text = "Alt+Enter oder Enter in mehrzeiligen Feldern = neue Zeile", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, Theme.S(8), Theme.S(20), 0) });

            Controls.Add(scroll);
            Controls.Add(info);
            Controls.Add(buttons);
            AcceptButton = null;
            CancelButton = cancel;
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyData == (Keys.Control | Keys.Enter) || e.KeyData == (Keys.Control | Keys.S)) { e.SuppressKeyPress = true; Accept(); } };

            if (focusKey != null && inputs.TryGetValue(focusKey, out Control f)) Shown += (s, e) => { f.Focus(); if (f is TextBox tb) tb.SelectionStart = tb.TextLength; };
        }

        private void Accept()
        {
            Changes.Clear();
            errors.Clear();
            Control firstError = null;
            foreach (PlanColumn c in PlanColumns.Editable)
            {
                Control input = inputs[c.Key];
                string text = input.Text.Replace("\r\n", "\n");
                try
                {
                    string normalized = c.Normalize(text);
                    if (normalized != c.Get(row)) Changes.Add(new CellChange(row.Id, c.Key, normalized));
                }
                catch (FormatException ex)
                {
                    errors.SetError(input, ex.Message);
                    if (firstError == null) firstError = input;
                }
            }
            if (firstError != null)
            {
                SystemSounds.Beep.Play();
                firstError.Focus();
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
