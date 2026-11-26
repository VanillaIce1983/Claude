using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Windows.Forms.DataVisualization.Charting;
using Produktionsplan.Model;

namespace Produktionsplan.UI
{
    /// <summary>
    /// Reiter für eine Auswertung (früher Pivot-Tabelle): Eingelagert, Versandliste Vorschau, Versandliste, Kapazitätsplanung.
    /// Oben die Berichtsfilter wie die Seitenfelder in Excel, darunter die Tabelle. Doppelklick auf einen Wert zeigt die Zeilen
    /// in der Feinplanung (wie „Details anzeigen“ in Excel). Die Auswertung rechnet immer mit dem aktuellen Stand – kein „Aktualisieren“ nötig.
    /// </summary>
    internal sealed class ReportTab : UserControl
    {
        private readonly IAppHost host;
        private readonly ReportDefinition def;
        private readonly Dictionary<string, HashSet<string>> page;
        private readonly Dictionary<string, Button> pageButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> itemButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, FlowLayoutPanel> slicers = new Dictionary<string, FlowLayoutPanel>();
        private readonly DataGridView grid;
        private readonly Label total;
        private readonly Chart barChart;
        private readonly Chart pieChart;
        private Font boldFont;

        private List<PlanRow> currentRows = new List<PlanRow>();
        private CrossTab cross;
        private List<OutlineLine> lines;
        private List<string[]> linePaths;

        public ReportTab(IAppHost host, ReportDefinition def)
        {
            this.host = host;
            this.def = def;
            page = Pivot.DefaultPage(def);
            BackColor = Theme.Window;
            Padding = new Padding(Theme.S(8), Theme.S(6), Theme.S(8), Theme.S(4));

            // ---------- Berichtsfilter (Seitenfelder) ----------
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(0, 0, 0, Theme.S(4)) };
            var caption = new Label { Text = def.Name, AutoSize = true, Font = Theme.UiFont(12f, FontStyle.Bold), ForeColor = Theme.AccentDark, Margin = new Padding(Theme.S(2), Theme.S(4), Theme.S(16), 0) };
            bar.Controls.Add(caption);
            foreach (PageField p in def.PageFields)
            {
                var b = Theme.SecondaryButton("");
                b.MinimumSize = new Size(Theme.S(110), 0);
                string field = p.Field;
                b.Click += (s, e) => ShowPageFilter(field, b);
                bar.Controls.Add(Theme.FlowLabel(PivotFields.Caption(p.Field), Theme.S(30)));
                bar.Controls.Add(b);
                pageButtons[p.Field] = b;
            }
            if (!def.Slicers)
            {
                foreach (string f in def.ItemFilterFields)
                {
                    var b = Theme.SecondaryButton("");
                    string field = f;
                    b.Click += (s, e) => ShowItemFilter(field, b);
                    bar.Controls.Add(Theme.FlowLabel(f == PivotFields.Kunde ? "Kunden" : "Produkte", Theme.S(30)));
                    bar.Controls.Add(b);
                    itemButtons[f] = b;
                }
            }
            var reset = Theme.SecondaryButton("Filter zurücksetzen");
            reset.Click += (s, e) => { foreach (KeyValuePair<string, HashSet<string>> kv in Pivot.DefaultPage(def)) page[kv.Key] = kv.Value; RefreshView(); };
            new ToolTip().SetToolTip(reset, "Berichtsfilter wieder wie voreingestellt (z. B. Jahr = aktuelles Jahr)");
            bar.Controls.Add(reset);

            var hint = new Label { Dock = DockStyle.Top, AutoSize = true, ForeColor = Theme.Muted, Font = Theme.UiFont(9f), Padding = new Padding(Theme.S(2), 0, 0, Theme.S(4)),
                Text = def.Hint + "  Doppelklick auf einen Wert zeigt die Zeilen in der Feinplanung." };

            // ---------- Datenschnitte (Kapazitätsplanung) ----------
            Panel slicerArea = null;
            if (def.Slicers)
            {
                slicerArea = new TableLayoutPanel { Dock = DockStyle.Top, Height = Theme.S(190), ColumnCount = 2, Padding = new Padding(0, 0, 0, Theme.S(6)) };
                ((TableLayoutPanel)slicerArea).ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
                ((TableLayoutPanel)slicerArea).ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
                int col = 0;
                foreach (string f in def.ItemFilterFields)
                {
                    ((TableLayoutPanel)slicerArea).Controls.Add(BuildSlicer(f), col++, 0);
                }
            }

            // ---------- Tabelle ----------
            grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true };
            Theme.StyleGrid(grid, host.Settings.FontSize);
            grid.MultiSelect = true;
            grid.AllowUserToResizeColumns = true;
            grid.CellPainting += Grid_CellPainting;
            grid.Paint += Grid_Paint;
            grid.CellDoubleClick += Grid_CellDoubleClick;
            grid.Scroll += (s, e) => grid.Invalidate();
            grid.ColumnWidthChanged += (s, e) => grid.Invalidate();
            ApplyFontSize(host.Settings.FontSize);
            var gridFrame = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1), BackColor = Theme.Border };
            gridFrame.Controls.Add(grid);

            // ---------- Fußzeile ----------
            total = new Label { AutoSize = true, Font = Theme.UiFont(10f, FontStyle.Bold), Margin = new Padding(Theme.S(2), Theme.S(8), Theme.S(10), 0) };
            var export = Theme.SecondaryButton("Export für Excel");
            export.Click += (s, e) => ExportCsv();
            var footer = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, Padding = new Padding(0, Theme.S(4), 0, 0) };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.Controls.Add(total, 0, 0);
            footer.Controls.Add(export, 1, 0);

            Control center = gridFrame;
            if (def.Charts)
            {
                Control charts;
                try
                {
                    barChart = NewChart(true);
                    pieChart = NewChart(false);
                    var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, BackColor = Color.White };
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64));
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36));
                    table.Controls.Add(barChart, 0, 0);
                    table.Controls.Add(pieChart, 1, 0);
                    charts = table;
                }
                catch (Exception ex)
                {
                    // Ohne Diagramm-Bibliothek (z. B. unter Mono) bleibt die Tabelle voll nutzbar
                    barChart = null;
                    pieChart = null;
                    charts = new Label { Dock = DockStyle.Fill, BackColor = Color.White, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleCenter,
                        Text = "Die Diagramme können auf diesem Rechner nicht angezeigt werden (" + ex.GetType().Name + ")." };
                }
                var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, BackColor = Theme.Border, SplitterWidth = Theme.S(6) };
                split.Panel1.Controls.Add(gridFrame);
                split.Panel2.Controls.Add(charts);
                split.SizeChanged += (s, e) =>
                {
                    if (split.Height > Theme.S(200) && !splitPlaced) { split.SplitterDistance = (int)(split.Height * 0.5); splitPlaced = true; }
                };
                center = split;
            }

            Controls.Add(center);
            if (slicerArea != null) Controls.Add(slicerArea);
            Controls.Add(hint);
            Controls.Add(bar);
            Controls.Add(footer);
            center.BringToFront();

            host.DataChanged += (s, e) => RefreshView();
        }

        private bool splitPlaced;

        public void ApplyFontSize(float size)
        {
            grid.DefaultCellStyle.Font = Theme.UiFont(size);
            grid.ColumnHeadersDefaultCellStyle.Font = Theme.UiFont(size, FontStyle.Bold);
            boldFont?.Dispose();
            boldFont = Theme.UiFont(size, FontStyle.Bold);
            int line = Theme.LineHeight(grid.DefaultCellStyle.Font);
            grid.RowTemplate.Height = (int)Math.Round(line * 1.5);
            foreach (DataGridViewRow r in grid.Rows) r.Height = grid.RowTemplate.Height;
            grid.ColumnHeadersHeight = (int)Math.Round(Theme.LineHeight(grid.ColumnHeadersDefaultCellStyle.Font) * (def.Layout == ReportLayout.CrossTab ? 3.2 : 1.8));
        }

        private ReportConfig Config => host.Data.Reports.FirstOrDefault(r => r.Name == def.Name) ?? new ReportConfig { Name = def.Name };

        // =====================================================================
        // Berichtsfilter, Kunden-/Produktauswahl, Datenschnitte
        // =====================================================================

        private void ShowPageFilter(string field, Control anchor)
        {
            List<string> values = Pivot.Items(host.Data.Rows, field);
            page.TryGetValue(field, out HashSet<string> sel);
            if (sel != null) foreach (string v in sel) if (!values.Contains(v, PivotFields.Comparer)) values.Add(v);
            FilterPopup.Show(anchor, anchor.PointToScreen(new Point(0, anchor.Height)), new FilterPopup.Options
            {
                Title = PivotFields.Caption(field),
                Values = values,
                Selected = sel,
                Apply = s => { page[field] = s == null ? null : new HashSet<string>(s, PivotFields.Comparer); RefreshView(); },
            });
        }

        /// <summary>Alle Einträge eines Feldes unter den Berichtsfiltern – auch die, die gerade ausgeblendet sind (wie in Excel).</summary>
        private List<string> ItemsFor(string field)
        {
            List<PlanRow> rows = Pivot.Filter(host.Data.Rows, def, null, page);
            List<string> values = Pivot.Items(rows, field);
            foreach (string h in Config.Hidden(field)) if (!values.Contains(h, PivotFields.Comparer)) values.Add(h);
            return PivotFields.Order(field, new List<PlanRow>(), values);
        }

        private void ShowItemFilter(string field, Control anchor)
        {
            List<string> values = ItemsFor(field);
            var hidden = new HashSet<string>(Config.Hidden(field), PivotFields.Comparer);
            FilterPopup.Show(anchor, anchor.PointToScreen(new Point(0, anchor.Height)), new FilterPopup.Options
            {
                Title = (field == PivotFields.Kunde ? "Kunden" : "Produkte") + " in „" + def.Name + "“ (gilt für alle Rechner)",
                Values = values,
                Selected = new HashSet<string>(values.Where(v => !hidden.Contains(v)), StringComparer.Ordinal),
                Apply = sel => SaveHidden(field, values, sel),
            });
        }

        /// <summary>Speichert, welche Einträge ausgeblendet sind (in der Datendatei, wie der Filter der Pivot-Tabelle in Excel).</summary>
        private void SaveHidden(string field, IEnumerable<string> shownValues, ICollection<string> selected)
        {
            var values = new HashSet<string>(shownValues, PivotFields.Comparer);
            var sel = selected == null ? null : new HashSet<string>(selected, PivotFields.Comparer);
            host.Modify((d, log) =>
            {
                ReportConfig c = d.Report(def.Name);
                List<string> list = c.Hidden(field);
                string before = string.Join(", ", list);
                list.RemoveAll(v => values.Contains(v));
                if (sel != null) list.AddRange(values.Where(v => !sel.Contains(v)));
                c.Normalize();
                string after = string.Join(", ", c.Hidden(field));
                if (before != after) log.Add(def.Name, field == PivotFields.Kunde ? "Kunden" : "Produkte", "ausgeblendet", before, after);
            });
        }

        private Control BuildSlicer(string field)
        {
            var box = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(Theme.S(6)), Margin = new Padding(Theme.S(2)) };
            var head = new Panel { Dock = DockStyle.Top, Height = Theme.S(34) };
            var title = new Label { Text = field, Dock = DockStyle.Left, AutoSize = true, Font = Theme.UiFont(10f, FontStyle.Bold), Padding = new Padding(0, Theme.S(4), 0, 0) };
            var all = Theme.SecondaryButton("Alle");
            all.Click += (s, e) => SaveHidden(field, ItemsFor(field), null);
            new ToolTip().SetToolTip(all, "Filter löschen – alle anzeigen");
            var none = Theme.SecondaryButton("Keine");
            none.Click += (s, e) => SaveHidden(field, ItemsFor(field), new List<string>());
            var headButtons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0) };
            headButtons.Controls.Add(all);
            headButtons.Controls.Add(none);
            head.Controls.Add(title);
            head.Controls.Add(headButtons);
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true };
            box.Controls.Add(flow);
            box.Controls.Add(head);
            slicers[field] = flow;
            return box;
        }

        private void RefreshSlicers()
        {
            foreach (KeyValuePair<string, FlowLayoutPanel> s in slicers)
            {
                string field = s.Key;
                FlowLayoutPanel flow = s.Value;
                List<string> items = ItemsFor(field);
                var hidden = new HashSet<string>(Config.Hidden(field), PivotFields.Comparer);
                // Einträge ohne Daten unter den übrigen Filtern blass (wie im Excel-Datenschnitt)
                List<PlanRow> withOthers = Pivot.Filter(host.Data.Rows, def, Config, page, skipItemField: field);
                var withData = new HashSet<string>(withOthers.Select(r => PivotFields.Value(r, field)), PivotFields.Comparer);

                bool same = flow.Controls.Count == items.Count && flow.Controls.Cast<Control>().Select(c => (string)c.Tag).SequenceEqual(items);
                if (!same)
                {
                    flow.SuspendLayout();
                    foreach (Control c in flow.Controls.Cast<Control>().ToList()) c.Dispose();
                    flow.Controls.Clear();
                    foreach (string item in items)
                    {
                        var cb = new CheckBox
                        {
                            Text = item,
                            Tag = item,
                            Appearance = Appearance.Button,
                            FlatStyle = FlatStyle.Flat,
                            AutoSize = true,
                            MinimumSize = new Size(Theme.S(70), 0),
                            Margin = new Padding(Theme.S(2)),
                            TextAlign = ContentAlignment.MiddleCenter,
                            Font = Theme.UiFont(9f),
                            Cursor = Cursors.Hand,
                        };
                        cb.FlatAppearance.BorderColor = Theme.Border;
                        cb.FlatAppearance.CheckedBackColor = Color.FromArgb(0xC9, 0xD3, 0xF2);
                        string value = item;
                        cb.Click += (o, e) =>
                        {
                            var now = new HashSet<string>(ItemsFor(field).Where(v => !Config.Hidden(field).Contains(v, PivotFields.Comparer)), PivotFields.Comparer);
                            if (now.Contains(value)) now.Remove(value); else now.Add(value);
                            SaveHidden(field, ItemsFor(field), now);
                        };
                        flow.Controls.Add(cb);
                    }
                    flow.ResumeLayout();
                }
                foreach (CheckBox cb in flow.Controls.OfType<CheckBox>())
                {
                    string v = (string)cb.Tag;
                    cb.Checked = !hidden.Contains(v);
                    cb.ForeColor = withData.Contains(v) ? Color.Black : Color.FromArgb(0xA0, 0xA0, 0xA0);
                    cb.BackColor = cb.Checked ? Color.FromArgb(0xC9, 0xD3, 0xF2) : Color.White;
                }
            }
        }

        // =====================================================================
        // Auswertung berechnen und anzeigen
        // =====================================================================

        public void RefreshView()
        {
            foreach (KeyValuePair<string, Button> b in pageButtons)
            {
                page.TryGetValue(b.Key, out HashSet<string> sel);
                b.Value.Text = Pivot.SelectionText(sel) + "  ▾";
            }
            foreach (KeyValuePair<string, Button> b in itemButtons)
            {
                int n = Config.Hidden(b.Key).Count;
                b.Value.Text = (n == 0 ? "(Alle)" : n + " ausgeblendet") + "  ▾";
            }
            RefreshSlicers();

            currentRows = Pivot.Filter(host.Data.Rows, def, Config, page);
            int firstRow = grid.FirstDisplayedScrollingRowIndex;
            int firstCol = grid.FirstDisplayedScrollingColumnIndex;
            grid.SuspendLayout();
            grid.Rows.Clear();
            grid.Columns.Clear();
            if (def.Layout == ReportLayout.Outline) FillOutline(); else FillCross();
            grid.ResumeLayout();
            try
            {
                if (firstRow >= 0 && firstRow < grid.Rows.Count) grid.FirstDisplayedScrollingRowIndex = firstRow;
                if (firstCol >= 0 && firstCol < grid.Columns.Count) grid.FirstDisplayedScrollingColumnIndex = firstCol;
            }
            catch (InvalidOperationException) { }
            decimal? sum = Pivot.Sum(currentRows);
            total.Text = "Summe von Menge: " + (sum.HasValue ? Numbers.Format(sum) : "0") + "   ·   " + currentRows.Count + " Zeilen der Feinplanung";
            if (def.Charts) FillCharts();
        }

        private DataGridViewTextBoxColumn TextColumn(string header, int width, bool right)
        {
            var c = new DataGridViewTextBoxColumn { HeaderText = header, Width = Theme.S(width), SortMode = DataGridViewColumnSortMode.NotSortable };
            if (right) c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            return c;
        }

        private void FillOutline()
        {
            cross = null;
            lines = Pivot.Outline(currentRows, def.RowFields, def.Subtotals);
            linePaths = new List<string[]>();
            grid.Columns.Add(TextColumn("Zeilenbeschriftungen", 420, false));
            grid.Columns.Add(TextColumn("Summe von Menge", 140, true));
            grid.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            var path = new string[def.RowFields.Length];
            var rows = new List<DataGridViewRow>();
            foreach (OutlineLine l in lines)
            {
                if (!l.IsGrandTotal) path[l.Level] = l.Label;
                linePaths.Add(l.IsGrandTotal ? new string[0] : path.Take(l.Level + 1).ToArray());
                var row = new DataGridViewRow { Height = grid.RowTemplate.Height };
                row.CreateCells(grid, l.Label, Numbers.Format(l.Value));
                row.Cells[0].Style.Padding = new Padding(Theme.S(4 + 20 * l.Level), 0, 0, 0);
                if (l.IsGrandTotal || (l.HasChildren && l.Level == 0))
                {
                    row.DefaultCellStyle.Font = boldFont;
                    row.DefaultCellStyle.BackColor = l.IsGrandTotal ? Theme.AccentLight : Color.FromArgb(0xEE, 0xF1, 0xFA);
                }
                rows.Add(row);
            }
            grid.Rows.AddRange(rows.ToArray());
            grid.Columns[0].Width = Math.Max(Theme.S(300), Math.Min(Theme.S(700), lines.Select(l => TextRenderer.MeasureText(l.Label, grid.DefaultCellStyle.Font).Width + Theme.S(30 + 20 * l.Level)).DefaultIfEmpty(0).Max()));
        }

        private void FillCross()
        {
            lines = null;
            cross = Pivot.Cross(currentRows, def.RowFields[0], def.ColumnFields);
            var first = TextColumn(cross.RowCaption, 110, false);
            first.Frozen = true;
            grid.Columns.Add(first);
            foreach (CrossColumn c in cross.Columns)
            {
                int w = Math.Max(64, Math.Min(140, TextRenderer.MeasureText(c.Keys[c.Keys.Length - 1], grid.ColumnHeadersDefaultCellStyle.Font).Width / (int)Math.Max(1, Theme.Scale) + 16));
                grid.Columns.Add(TextColumn(string.Join("\n", c.Keys), w, true));
            }
            var totalCol = TextColumn("Gesamtergebnis", 110, true);
            totalCol.DefaultCellStyle.Font = boldFont;
            grid.Columns.Add(totalCol);

            var rows = new List<DataGridViewRow>();
            for (int i = 0; i < cross.RowLabels.Count; i++)
            {
                var values = new object[cross.Columns.Count + 2];
                values[0] = cross.RowLabels[i];
                for (int j = 0; j < cross.Columns.Count; j++) values[j + 1] = Numbers.Format(cross.Values[i, j]);
                values[values.Length - 1] = Numbers.Format(cross.RowTotals[i]);
                var row = new DataGridViewRow { Height = grid.RowTemplate.Height };
                row.CreateCells(grid, values);
                rows.Add(row);
            }
            var totals = new object[cross.Columns.Count + 2];
            totals[0] = "Gesamtergebnis";
            for (int j = 0; j < cross.Columns.Count; j++) totals[j + 1] = Numbers.Format(cross.ColumnTotals[j]);
            totals[totals.Length - 1] = Numbers.Format(cross.GrandTotal);
            var totalRow = new DataGridViewRow { Height = grid.RowTemplate.Height };
            totalRow.CreateCells(grid, totals);
            totalRow.DefaultCellStyle.Font = boldFont;
            totalRow.DefaultCellStyle.BackColor = Theme.AccentLight;
            rows.Add(totalRow);
            grid.Rows.AddRange(rows.ToArray());
        }

        // Kopfzeile der Kreuztabelle: oben Kunde (über alle Produkte des Kunden), unten Produkt
        private void Grid_CellPainting(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex != -1 || e.ColumnIndex < 0 || cross == null) return;
            Rectangle r = e.CellBounds;
            using (var b = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(b, r);
            Font f = grid.ColumnHeadersDefaultCellStyle.Font;
            const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            var lower = new Rectangle(r.X + 2, r.Y + r.Height / 2, r.Width - 4, r.Height / 2 - 2);
            using (var line = new Pen(Theme.Shade(Theme.Accent, 0.7f)))
            {
                e.Graphics.DrawLine(line, r.Right - 1, r.Top + (IsGroupEnd(e.ColumnIndex) ? 0 : r.Height / 2), r.Right - 1, r.Bottom);
                e.Graphics.DrawLine(line, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1);
            }
            if (e.ColumnIndex == 0)
            {
                TextRenderer.DrawText(e.Graphics, "Summe von Menge", f, new Rectangle(r.X + 2, r.Y + 2, r.Width - 4, r.Height / 2 - 2), Color.White, flags);
                TextRenderer.DrawText(e.Graphics, cross.RowCaption, f, lower, Color.White, flags);
            }
            else if (e.ColumnIndex == grid.Columns.Count - 1)
            {
                TextRenderer.DrawText(e.Graphics, "Gesamtergebnis", f, r, Color.White, flags);
            }
            else
            {
                CrossColumn c = cross.Columns[e.ColumnIndex - 1];
                TextRenderer.DrawText(e.Graphics, c.Keys[c.Keys.Length - 1], f, lower, Color.White, flags);
            }
            e.Handled = true;
        }

        private bool IsGroupEnd(int columnIndex)
        {
            if (cross == null || columnIndex <= 0 || columnIndex >= grid.Columns.Count - 2) return true;
            return !PivotFields.Comparer.Equals(cross.Columns[columnIndex - 1].Keys[0], cross.Columns[columnIndex].Keys[0]);
        }

        /// <summary>Kundennamen über die Spalten ihrer Produkte schreiben (nach dem Zeichnen der Zellen).</summary>
        private void Grid_Paint(object sender, PaintEventArgs e)
        {
            if (cross == null || cross.Columns.Count == 0 || grid.Columns.Count < 2) return;
            Rectangle frozen = grid.GetColumnDisplayRectangle(0, false);
            int left = frozen.Right;
            Font f = grid.ColumnHeadersDefaultCellStyle.Font;
            int top = 0, half = grid.ColumnHeadersHeight / 2;
            e.Graphics.SetClip(new Rectangle(left, top, grid.ClientSize.Width - left, half));
            int j = 0;
            while (j < cross.Columns.Count)
            {
                int k = j;
                while (k + 1 < cross.Columns.Count && PivotFields.Comparer.Equals(cross.Columns[k + 1].Keys[0], cross.Columns[j].Keys[0])) k++;
                Rectangle a = grid.GetColumnDisplayRectangle(j + 1, false);
                Rectangle b = grid.GetColumnDisplayRectangle(k + 1, false);
                if (a.Width > 0 || b.Width > 0)
                {
                    int x1 = a.Width > 0 ? a.Left : left;
                    int x2 = b.Width > 0 ? b.Right : grid.ClientSize.Width;
                    var rect = new Rectangle(x1, top, x2 - x1, half);
                    TextRenderer.DrawText(e.Graphics, cross.Columns[j].Keys[0], f, new Rectangle(rect.X + 3, rect.Y + 2, rect.Width - 6, rect.Height - 2), Color.White,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    using (var p = new Pen(Theme.Shade(Theme.Accent, 0.7f))) e.Graphics.DrawLine(p, rect.Left, half, rect.Right, half);
                }
                j = k + 1;
            }
            e.Graphics.ResetClip();
        }

        // =====================================================================
        // Details anzeigen (Doppelklick)
        // =====================================================================

        private void Grid_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            IEnumerable<PlanRow> rows = currentRows;
            string what;
            if (cross != null)
            {
                bool totalRow = e.RowIndex >= cross.RowLabels.Count;
                bool totalCol = e.ColumnIndex <= 0 || e.ColumnIndex > cross.Columns.Count;
                var parts = new List<string>();
                if (!totalRow)
                {
                    string label = cross.RowLabels[e.RowIndex];
                    rows = rows.Where(r => PivotFields.Comparer.Equals(PivotFields.Value(r, def.RowFields[0]), label));
                    parts.Add((def.RowFields[0] == PivotFields.LieferterminKW ? "Liefertermin KW " : "") + label);
                }
                if (!totalCol)
                {
                    CrossColumn c = cross.Columns[e.ColumnIndex - 1];
                    for (int k = 0; k < def.ColumnFields.Length; k++)
                    {
                        string f = def.ColumnFields[k], v = c.Keys[k];
                        rows = rows.Where(r => PivotFields.Comparer.Equals(PivotFields.Value(r, f), v));
                    }
                    parts.Add(string.Join(" ", c.Keys));
                }
                what = parts.Count > 0 ? string.Join(", ", parts) : "Gesamtergebnis";
            }
            else
            {
                string[] path = linePaths[e.RowIndex];
                for (int k = 0; k < path.Length; k++)
                {
                    string f = def.RowFields[k], v = path[k];
                    rows = rows.Where(r => PivotFields.Comparer.Equals(PivotFields.Value(r, f), v));
                }
                what = path.Length > 0 ? string.Join(" / ", path) : "Gesamtergebnis";
            }
            List<Guid> ids = rows.Select(r => r.Id).ToList();
            if (ids.Count == 0) return;
            host.ShowInPlan(ids, "Details aus „" + def.Name + "“: " + what);
        }

        // =====================================================================
        // Diagramme (Versandliste)
        // =====================================================================

        private static Chart NewChart(bool bar)
        {
            var chart = new Chart { Dock = DockStyle.Fill, BackColor = Color.White, Palette = ChartColorPalette.None };
            chart.PaletteCustomColors = new[]
            {
                Color.FromArgb(0x44, 0x72, 0xC4), Color.FromArgb(0xED, 0x7D, 0x31), Color.FromArgb(0xA5, 0xA5, 0xA5), Color.FromArgb(0xFF, 0xC0, 0x00),
                Color.FromArgb(0x5B, 0x9B, 0xD5), Color.FromArgb(0x70, 0xAD, 0x47), Color.FromArgb(0x26, 0x44, 0x78), Color.FromArgb(0x9E, 0x48, 0x0E),
                Color.FromArgb(0x63, 0x63, 0x63), Color.FromArgb(0x99, 0x73, 0x00), Color.FromArgb(0x25, 0x5E, 0x91), Color.FromArgb(0x43, 0x68, 0x2B),
                Color.FromArgb(0x69, 0x8E, 0xD0), Color.FromArgb(0xF1, 0x97, 0x5A), Color.FromArgb(0xB7, 0xB7, 0xB7), Color.FromArgb(0xFF, 0xCD, 0x33),
            };
            var area = new ChartArea("main") { BackColor = Color.White };
            area.AxisX.MajorGrid.Enabled = false;
            area.AxisY.MajorGrid.LineColor = Color.FromArgb(0xE0, 0xE0, 0xE0);
            area.AxisX.LabelStyle.Font = Theme.UiFont(8f);
            area.AxisY.LabelStyle.Font = Theme.UiFont(8f);
            area.AxisX.Interval = 1;
            area.AxisX.LabelStyle.Angle = -90;
            chart.ChartAreas.Add(area);
            var legend = new Legend("legend")
            {
                Docking = bar ? Docking.Right : Docking.Bottom,
                Font = Theme.UiFont(8f),
                IsTextAutoFit = false,
            };
            chart.Legends.Add(legend);
            if (!bar) chart.Titles.Add(new Title("Anteil je Kunde (Summe von Menge)", Docking.Top, Theme.UiFont(10f, FontStyle.Bold), Color.Black));
            else chart.Titles.Add(new Title("Menge je Liefertermin-KW", Docking.Top, Theme.UiFont(10f, FontStyle.Bold), Color.Black));
            return chart;
        }

        private void FillCharts()
        {
            if (cross == null || barChart == null) return;
            try
            {
                FillChartsCore();
            }
            catch (Exception)
            {
                // Diagramme sind Beiwerk; die Tabelle bleibt richtig
            }
        }

        private void FillChartsCore()
        {
            barChart.Series.Clear();
            for (int j = 0; j < cross.Columns.Count; j++)
            {
                var s = new Series(string.Join(" ", cross.Columns[j].Keys)) { ChartType = SeriesChartType.StackedColumn, ChartArea = "main", Legend = "legend" };
                for (int i = 0; i < cross.RowLabels.Count; i++)
                {
                    decimal? v = cross.Values[i, j];
                    int p = s.Points.AddXY(cross.RowLabels[i], v.HasValue ? (double)v.Value : 0);
                    s.Points[p].ToolTip = cross.RowLabels[i] + ": " + string.Join(" ", cross.Columns[j].Keys) + " = " + Numbers.Format(v);
                }
                barChart.Series.Add(s);
            }
            pieChart.Series.Clear();
            var pie = new Series("Kunden") { ChartType = SeriesChartType.Pie, ChartArea = "main", Legend = "legend" };
            pie["PieLabelStyle"] = "Outside";
            foreach (IGrouping<string, int> g in Enumerable.Range(0, cross.Columns.Count).GroupBy(j => cross.Columns[j].Keys[0], PivotFields.Comparer))
            {
                decimal sum = g.Sum(j => cross.ColumnTotals[j] ?? 0);
                if (sum == 0) continue;
                int p = pie.Points.AddXY(g.Key, (double)sum);
                pie.Points[p].Label = "#VALX: #VAL";
                pie.Points[p].LegendText = g.Key;
                pie.Points[p].ToolTip = g.Key + ": " + Numbers.Format(sum) + " (#PERCENT{P0})";
            }
            pieChart.Series.Add(pie);
        }

        // =====================================================================
        // Export
        // =====================================================================

        private void ExportCsv()
        {
            using (var dlg = new SaveFileDialog
            {
                Title = def.Name + " für Excel exportieren",
                Filter = "CSV für Excel (*.csv)|*.csv",
                FileName = def.Name.Replace(" ", "_") + "_" + DateTime.Now.ToString("yyyy-MM-dd") + ".csv",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            })
            {
                if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
                var sb = new StringBuilder();
                foreach (PageField p in def.PageFields)
                {
                    page.TryGetValue(p.Field, out HashSet<string> sel);
                    sb.AppendLine(Csv.Line(new[] { PivotFields.Caption(p.Field), sel == null ? "(Alle)" : string.Join(", ", sel) }));
                }
                sb.AppendLine();
                if (cross != null)
                {
                    sb.AppendLine(Csv.Line(new[] { cross.RowCaption }.Concat(cross.Columns.Select(c => string.Join(" ", c.Keys))).Concat(new[] { "Gesamtergebnis" })));
                }
                else
                {
                    sb.AppendLine(Csv.Line(new[] { "Zeilenbeschriftungen", "Summe von Menge" }));
                }
                foreach (DataGridViewRow r in grid.Rows)
                {
                    IEnumerable<string> cells = r.Cells.Cast<DataGridViewCell>().Select(c => Convert.ToString(c.Value) ?? "");
                    if (lines != null) cells = new[] { new string(' ', 2 * lines[r.Index].Level) + lines[r.Index].Label, Numbers.Format(lines[r.Index].Value) };
                    sb.AppendLine(Csv.Line(cells));
                }
                try
                {
                    File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
                    if (MessageBox.Show(FindForm(), "Exportiert nach\n" + dlg.FileName + "\n\nJetzt öffnen?", "Export", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                        Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    MessageBox.Show(FindForm(), "Export fehlgeschlagen:\n" + ex.Message, "Export", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
