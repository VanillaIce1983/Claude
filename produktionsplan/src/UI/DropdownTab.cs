using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Produktionsplan.Model;

namespace Produktionsplan.UI
{
    /// <summary>
    /// Reiter „Dropdown“: die Auswahlliste der Abteilungen (in Excel Blatt „Dropdown“, benutzt von Zelle G1 der Feinplanung).
    /// </summary>
    internal sealed class DropdownTab : UserControl
    {
        private readonly IAppHost host;
        private readonly ListBox list;

        public DropdownTab(IAppHost host)
        {
            this.host = host;
            BackColor = Theme.Window;
            Padding = new Padding(Theme.S(12), Theme.S(10), Theme.S(12), Theme.S(10));

            var title = new Label { Text = "Dropdown – Abteilungen", AutoSize = true, Dock = DockStyle.Top, Font = Theme.UiFont(12f, FontStyle.Bold), ForeColor = Theme.AccentDark };
            var hint = new Label
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                MaximumSize = new Size(Theme.S(700), 0),
                ForeColor = Theme.Muted,
                Padding = new Padding(0, Theme.S(4), 0, Theme.S(8)),
                Text = "Diese Liste erscheint oben rechts unter „Abteilung“ (in Excel die Auswahl in Zelle G1 der Feinplanung). " +
                       "Die gewählte Abteilung steht im Titel des Ausdrucks, und ihre Spalten werden in der Feinplanung hervorgehoben " +
                       "(Oberfläche = Schleifen und Beschichtung). Die Liste gilt für alle Rechner.",
            };

            list = new ListBox { Width = Theme.S(320), Height = Theme.S(260), Font = Theme.UiFont(11f), IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle };
            list.DoubleClick += (s, e) => Rename();
            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Margin = new Padding(Theme.S(8), 0, 0, 0) };
            var add = Theme.PrimaryButton("+ Hinzufügen …");
            add.Click += (s, e) => Add();
            var rename = Theme.SecondaryButton("Umbenennen …");
            rename.Click += (s, e) => Rename();
            var remove = Theme.SecondaryButton("Entfernen");
            remove.Click += (s, e) => Remove();
            var up = Theme.SecondaryButton("Nach oben");
            up.Click += (s, e) => MoveItem(-1);
            var down = Theme.SecondaryButton("Nach unten");
            down.Click += (s, e) => MoveItem(+1);
            foreach (Button b in new[] { add, rename, remove, up, down }) { b.MinimumSize = new Size(Theme.S(140), 0); buttons.Controls.Add(b); }

            var row = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false };
            row.Controls.Add(list);
            row.Controls.Add(buttons);

            Controls.Add(row);
            Controls.Add(hint);
            Controls.Add(title);
            host.DataChanged += (s, e) => Fill();
        }

        private void Fill()
        {
            string selected = list.SelectedItem as string;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (string a in host.Data.Abteilungen) list.Items.Add(a);
            if (selected != null && list.Items.Contains(selected)) list.SelectedItem = selected;
            list.EndUpdate();
        }

        private void Add()
        {
            string name = Prompt.Show(FindForm(), "Abteilung hinzufügen", "Name der Abteilung:", "");
            if (string.IsNullOrWhiteSpace(name)) return;
            host.Modify((d, log) =>
            {
                if (d.Abteilungen.Contains(name, StringComparer.CurrentCultureIgnoreCase)) return;
                d.Abteilungen.Add(name);
                log.Add("Dropdown", name, "Abteilung", "", name);
            });
            list.SelectedItem = name;
        }

        private void Rename()
        {
            if (!(list.SelectedItem is string old)) return;
            string name = Prompt.Show(FindForm(), "Abteilung umbenennen", "Neuer Name für „" + old + "“:", old);
            if (string.IsNullOrWhiteSpace(name) || name == old) return;
            host.Modify((d, log) =>
            {
                int i = d.Abteilungen.FindIndex(a => a == old);
                if (i < 0) return;
                d.Abteilungen[i] = name;
                log.Add("Dropdown", old, "Abteilung umbenannt", old, name);
            });
            if (string.Equals(host.Settings.Abteilung, old, StringComparison.CurrentCultureIgnoreCase)) host.Settings.Abteilung = name;
            list.SelectedItem = name;
        }

        private void Remove()
        {
            if (!(list.SelectedItem is string old)) return;
            if (MessageBox.Show(FindForm(), "Abteilung „" + old + "“ aus der Liste entfernen?", "Dropdown", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            host.Modify((d, log) =>
            {
                if (d.Abteilungen.Remove(old)) log.Add("Dropdown", old, "Abteilung entfernt", old, "");
            });
        }

        private void MoveItem(int delta)
        {
            if (!(list.SelectedItem is string name)) return;
            host.Modify((d, log) =>
            {
                int i = d.Abteilungen.IndexOf(name);
                int j = i + delta;
                if (i < 0 || j < 0 || j >= d.Abteilungen.Count) return;
                d.Abteilungen[i] = d.Abteilungen[j];
                d.Abteilungen[j] = name;
            });
            list.SelectedItem = name;
        }
    }
}
