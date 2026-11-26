using System;
using System.Drawing;
using System.Windows.Forms;
using Produktionsplan.Model;

namespace Produktionsplan.UI
{
    /// <summary>Kleine Eingabefenster.</summary>
    internal static class Prompt
    {
        private static Form NewDialog(string title)
        {
            return new Form
            {
                Text = title,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                Font = Theme.UiFont(9.5f),
                BackColor = Color.White,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(Theme.S(12)),
                Icon = Assets.AppIcon,
            };
        }

        private static FlowLayoutPanel Buttons(Form f, string okText, out Button ok)
        {
            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, Theme.S(10), 0, 0) };
            ok = Theme.PrimaryButton(okText);
            var cancel = Theme.SecondaryButton("Abbrechen");
            ok.DialogResult = DialogResult.OK;
            cancel.DialogResult = DialogResult.Cancel;
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            f.AcceptButton = ok;
            f.CancelButton = cancel;
            return buttons;
        }

        /// <summary>Eine Zeile Text; null bei Abbruch.</summary>
        public static string Show(IWin32Window owner, string title, string label, string value)
        {
            using (Form f = NewDialog(title))
            {
                var table = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
                var lbl = new Label { Text = label, AutoSize = true, MaximumSize = new Size(Theme.S(380), 0), Margin = new Padding(0, 0, 0, Theme.S(4)) };
                var box = new TextBox { Text = value ?? "", Width = Theme.S(360) };
                table.Controls.Add(lbl);
                table.Controls.Add(box);
                table.Controls.Add(Buttons(f, "OK", out _));
                f.Controls.Add(table);
                return f.ShowDialog(owner) == DialogResult.OK ? box.Text.Trim() : null;
            }
        }

        /// <summary>Mehrzeiliger Text (Kommentar); null bei Abbruch.</summary>
        public static string ShowMultiline(IWin32Window owner, string title, string label, string value)
        {
            using (Form f = NewDialog(title))
            {
                var table = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
                var lbl = new Label { Text = label, AutoSize = true, MaximumSize = new Size(Theme.S(420), 0), Margin = new Padding(0, 0, 0, Theme.S(4)) };
                var box = new TextBox
                {
                    Text = (value ?? "").Replace("\n", "\r\n"),
                    Multiline = true,
                    AcceptsReturn = true,
                    ScrollBars = ScrollBars.Vertical,
                    Width = Theme.S(420),
                    Height = Theme.S(140),
                };
                table.Controls.Add(lbl);
                table.Controls.Add(box);
                table.Controls.Add(Buttons(f, "Speichern", out _));
                f.Controls.Add(table);
                f.AcceptButton = null; // Enter = neue Zeile
                return f.ShowDialog(owner) == DialogResult.OK ? box.Text.Replace("\r\n", "\n").Trim() : null;
            }
        }

        /// <summary>Langer Text mit Bestätigung (z. B. Zusammenfassung der Excel-Übernahme).</summary>
        public static bool Confirm(IWin32Window owner, string title, string intro, string details, string okText)
        {
            using (Form f = NewDialog(title))
            {
                var table = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
                table.Controls.Add(new Label { Text = intro, AutoSize = true, MaximumSize = new Size(Theme.S(640), 0), Margin = new Padding(0, 0, 0, Theme.S(6)) });
                var box = new TextBox
                {
                    Text = (details ?? "").Replace("\n", "\r\n"),
                    Multiline = true,
                    ReadOnly = true,
                    ScrollBars = ScrollBars.Vertical,
                    Width = Theme.S(640),
                    Height = Theme.S(260),
                    BackColor = Theme.Window,
                    Font = Theme.UiFont(9f),
                };
                table.Controls.Add(box);
                table.Controls.Add(Buttons(f, okText, out Button ok));
                f.Controls.Add(table);
                f.Shown += (s, e) => ok.Focus();
                return f.ShowDialog(owner) == DialogResult.OK;
            }
        }
    }

    /// <summary>Zeile kopieren: Anzahl, Seriennummer hochzählen, Status mitkopieren.</summary>
    internal sealed class DuplicateDialog : Form
    {
        private readonly NumericUpDown count;
        private readonly CheckBox serial;
        private readonly CheckBox status;

        public DuplicateDialog(PlanRow source)
        {
            Text = "Zeile kopieren";
            Icon = Assets.AppIcon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            Font = Theme.UiFont(9.5f);
            BackColor = Color.White;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(Theme.S(12));

            var table = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
            table.Controls.Add(new Label { Text = "Kopien von „" + source.DisplayName + "“ direkt darunter einfügen.", AutoSize = true, MaximumSize = new Size(Theme.S(420), 0) });
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.S(8), 0, 0) };
            count = new NumericUpDown { Minimum = 1, Maximum = 200, Value = 1, Width = Theme.S(70) };
            row.Controls.Add(Theme.FlowLabel("Anzahl Kopien", count.PreferredHeight));
            row.Controls.Add(count);
            table.Controls.Add(row);
            bool hasNumber = PlanEdits.HasSerialNumber(source.Seriennummer);
            serial = new CheckBox
            {
                Text = hasNumber ? "Seriennummer hochzählen (" + source.Seriennummer.Split('\n')[0] + " → " + PlanEdits.NextSerial(source.Seriennummer).Split('\n')[0] + " …)" : "Seriennummer hochzählen (keine Nummer vorhanden)",
                Checked = hasNumber,
                Enabled = hasNumber,
                AutoSize = true,
                Margin = new Padding(Theme.S(3), Theme.S(8), 0, 0),
            };
            status = new CheckBox
            {
                Text = "Fertigungsstatus (x, in Bearbeitung …), Liefertermin und Versand mitkopieren",
                AutoSize = true,
                Margin = new Padding(Theme.S(3), Theme.S(4), 0, 0),
            };
            table.Controls.Add(serial);
            table.Controls.Add(status);
            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, Theme.S(10), 0, 0) };
            var ok = Theme.PrimaryButton("Kopieren");
            var cancel = Theme.SecondaryButton("Abbrechen");
            ok.DialogResult = DialogResult.OK;
            cancel.DialogResult = DialogResult.Cancel;
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            table.Controls.Add(buttons);
            Controls.Add(table);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        public int Count => (int)count.Value;
        public bool CountUpSerial => serial.Checked;
        public bool CopyStatus => status.Checked;
    }
}
