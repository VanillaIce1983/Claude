using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Produktionsplan.Model;

namespace Produktionsplan.UI
{
    /// <summary>
    /// Auswahlliste wie der Filter-Pfeil in Excel: Sortieren, Suchen, Häkchen für jeden Wert, „(Alle auswählen)“.
    /// Wird für den Autofilter der Feinplanung, die Seitenfelder und die Kunden-/Produktauswahl der Auswertungen benutzt.
    /// </summary>
    internal sealed class FilterPopup
    {
        public const string AllText = "(Alle auswählen)";

        public sealed class Options
        {
            public string Title { get; set; } = "";
            public IList<string> Values { get; set; } = new List<string>();

            /// <summary>Angehakte Werte; null = alle.</summary>
            public ISet<string> Selected { get; set; }

            /// <summary>Nur einen Wert erlauben (Seitenfeld ohne „Mehrere Elemente“) – hier immer Mehrfachauswahl.</summary>
            public bool ShowSort { get; set; }
            public string SortAscText { get; set; } = "Aufsteigend sortieren (A → Z)";
            public string SortDescText { get; set; } = "Absteigend sortieren (Z → A)";

            /// <summary>Neue Auswahl; null = alle angehakt (Filter aufheben).</summary>
            public Action<HashSet<string>> Apply { get; set; }
            public Action<bool> Sort { get; set; }
            public Action ClearSort { get; set; }
            public string ClearSortText { get; set; } = "Sortierung aufheben (nach Datum)";
            public bool CanClearSort { get; set; }
        }

        public static void Show(Control owner, Point screenLocation, Options o)
        {
            var values = o.Values.ToList();
            var check = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (string v in values) check[v] = o.Selected == null || o.Selected.Contains(v);

            var drop = new ToolStripDropDown { AutoClose = true, Padding = new Padding(0), DropShadowEnabled = true };
            var panel = new TableLayoutPanel
            {
                ColumnCount = 1,
                AutoSize = false,
                BackColor = Color.White,
                Padding = new Padding(Theme.S(6)),
                Size = new Size(Theme.S(300), Theme.S(o.ShowSort ? 420 : 380)),
            };
            panel.RowStyles.Clear();

            if (!string.IsNullOrEmpty(o.Title))
            {
                panel.Controls.Add(new Label { Text = o.Title, AutoSize = true, Font = Theme.UiFont(9.5f, FontStyle.Bold), Margin = new Padding(Theme.S(2), Theme.S(2), 0, Theme.S(4)) });
                panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }
            if (o.ShowSort)
            {
                foreach (var item in new[]
                {
                    Tuple.Create(o.SortAscText, (Action)(() => o.Sort?.Invoke(false)), true),
                    Tuple.Create(o.SortDescText, (Action)(() => o.Sort?.Invoke(true)), true),
                    Tuple.Create(o.ClearSortText, (Action)(() => o.ClearSort?.Invoke()), o.CanClearSort),
                })
                {
                    if (!item.Item3) continue;
                    var link = new LinkLabel
                    {
                        Text = item.Item1,
                        AutoSize = true,
                        LinkColor = Theme.Accent,
                        LinkBehavior = LinkBehavior.HoverUnderline,
                        Margin = new Padding(Theme.S(2), Theme.S(2), 0, Theme.S(2)),
                        Font = Theme.UiFont(9.5f),
                    };
                    Action act = item.Item2;
                    link.LinkClicked += (s, e) => { drop.Close(); act(); };
                    panel.Controls.Add(link);
                    panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                }
            }

            var search = new TextBox { Dock = DockStyle.Fill, Margin = new Padding(Theme.S(2), Theme.S(4), Theme.S(2), Theme.S(4)), Font = Theme.UiFont(9.5f) };
            Theme.SetCue(search, "Suchen");
            panel.Controls.Add(search);
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var list = new CheckedListBox
            {
                Dock = DockStyle.Fill,
                CheckOnClick = true,
                IntegralHeight = false,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.UiFont(9.5f),
                HorizontalScrollbar = true,
            };
            panel.Controls.Add(list);
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, Theme.S(4), 0, 0) };
            var ok = Theme.PrimaryButton("OK");
            var cancel = Theme.SecondaryButton("Abbrechen");
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            panel.Controls.Add(buttons);
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            bool filling = false;
            List<string> shown = values;
            void Fill()
            {
                filling = true;
                list.BeginUpdate();
                list.Items.Clear();
                string q = search.Text.Trim();
                shown = q.Length == 0 ? values : values.Where(v => v.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
                list.Items.Add(AllText, shown.Count > 0 && shown.All(v => check[v]) ? CheckState.Checked
                                        : shown.Any(v => check[v]) ? CheckState.Indeterminate : CheckState.Unchecked);
                foreach (string v in shown) list.Items.Add(Display(v), check[v]);
                list.EndUpdate();
                filling = false;
            }
            list.ItemCheck += (s, e) =>
            {
                if (filling) return;
                bool on = e.NewValue == CheckState.Checked;
                if (e.Index == 0)
                {
                    foreach (string v in shown) check[v] = on;
                    list.BeginInvoke(new Action(Fill));
                }
                else
                {
                    check[shown[e.Index - 1]] = on;
                    list.BeginInvoke(new Action(() =>
                    {
                        filling = true;
                        list.SetItemCheckState(0, shown.All(v => check[v]) ? CheckState.Checked : shown.Any(v => check[v]) ? CheckState.Indeterminate : CheckState.Unchecked);
                        filling = false;
                    }));
                }
            };
            search.TextChanged += (s, e) => Fill();
            search.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ok.PerformClick(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; drop.Close(); }
                else if (e.KeyCode == Keys.Down && list.Items.Count > 0) { list.Focus(); list.SelectedIndex = 0; }
            };
            ok.Click += (s, e) =>
            {
                drop.Close();
                // Bei aktiver Suche gilt wie in Excel nur, was zur Suche passt und angehakt ist
                IEnumerable<string> pool = search.Text.Trim().Length > 0 ? shown : values;
                var selected = new HashSet<string>(pool.Where(v => check[v]), StringComparer.Ordinal);
                bool all = selected.Count == values.Count;
                o.Apply?.Invoke(all ? null : selected);
            };
            cancel.Click += (s, e) => drop.Close();

            Fill();
            var host = new ToolStripControlHost(panel) { Margin = new Padding(0), Padding = new Padding(0), AutoSize = false, Size = panel.Size };
            drop.Items.Add(host);
            drop.Opened += (s, e) => search.Focus();
            drop.Show(screenLocation);
        }

        private static string Display(string value)
        {
            if (value.Length == 0) return PivotFields.Empty;
            string v = value.Replace("\r\n", " ⏎ ").Replace("\n", " ⏎ ");
            return v.Length > 90 ? v.Substring(0, 90) + "…" : v;
        }
    }
}
