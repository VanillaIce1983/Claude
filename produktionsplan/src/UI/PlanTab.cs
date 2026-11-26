using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Text;
using System.Windows.Forms;
using Produktionsplan.Model;

namespace Produktionsplan.UI
{
    /// <summary>Tabelle mit Alt+Enter für einen Zeilenumbruch in der Zelle (wie in Excel).</summary>
    internal sealed class PlanGrid : DataGridView
    {
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (IsCurrentCellInEditMode && keyData == (Keys.Alt | Keys.Enter) && EditingControl is TextBox tb)
            {
                tb.SelectedText = "\r\n";
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    /// <summary>
    /// Reiter „Feinplanung“: die Tabelle der Excel-Liste mit allen 36 Spalten. Werte direkt in die Zelle tippen
    /// (Enter speichert sofort), Filter-Pfeil in jeder Überschrift wie beim Excel-Autofilter.
    /// </summary>
    internal sealed class PlanTab : UserControl
    {
        private const int FrozenColumns = 4;

        private readonly IAppHost host;
        private readonly PlanGrid grid;
        private readonly TextBox search;
        private readonly CheckBox onlyOpen;
        private readonly CheckBox onlyDepartment;
        private readonly Label summary;
        private readonly Panel banner;
        private readonly Label bannerText;
        private readonly Button undoButton;
        private readonly ContextMenuStrip cellMenu;
        private readonly ContextMenuStrip headerMenu;
        private readonly Timer searchTimer;
        private Font boldFont;

        private List<PlanRow> view = new List<PlanRow>();
        private readonly Dictionary<string, HashSet<string>> filters = new Dictionary<string, HashSet<string>>();
        private string sortKey;
        private bool sortDesc;
        private HashSet<Guid> onlyIds;
        private readonly List<List<CellChange>> undo = new List<List<CellChange>>();
        private CellChange pending;
        private bool rebuildPending;
        private int headerMenuColumn = -1;
        private HashSet<string> departmentKeys = new HashSet<string>();

        public PlanTab(IAppHost host)
        {
            this.host = host;
            BackColor = Theme.Window;
            Padding = new Padding(Theme.S(8), Theme.S(6), Theme.S(8), Theme.S(4));

            // ---------- Werkzeugleiste ----------
            search = new TextBox { Width = Theme.S(220), Margin = new Padding(Theme.S(3), Theme.S(5), Theme.S(3), Theme.S(3)) };
            Theme.SetCue(search, "Kunde, Produkt, Seriennr., Auftrag …");
            searchTimer = new Timer { Interval = 250 };
            searchTimer.Tick += (s, e) => { searchTimer.Stop(); Rebuild(); };
            search.TextChanged += (s, e) => { searchTimer.Stop(); searchTimer.Start(); };
            onlyOpen = new CheckBox { Text = "Nur offene Aufträge", AutoSize = true, Margin = new Padding(Theme.S(12), Theme.S(7), Theme.S(3), Theme.S(3)) };
            onlyOpen.CheckedChanged += (s, e) => Rebuild();
            onlyDepartment = new CheckBox { AutoSize = true, Margin = new Padding(Theme.S(8), Theme.S(7), Theme.S(3), Theme.S(3)) };
            onlyDepartment.CheckedChanged += (s, e) => Rebuild();
            var today = Theme.SecondaryButton("Heute");
            today.Click += (s, e) => ScrollToToday();
            var clear = Theme.SecondaryButton("Filter löschen");
            clear.Click += (s, e) => ClearFilters();
            var tip = new ToolTip();
            tip.SetToolTip(today, "Zum heutigen Datum springen (Strg+T)");
            tip.SetToolTip(onlyOpen, "Zeilen mit Kunde/Auftrag, die noch nicht ausgeliefert sind");
            tip.SetToolTip(onlyDepartment, "Offene Aufträge, bei denen der Schritt der gewählten Abteilung noch kein „x“ hat");

            var filtersPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Fill, Margin = new Padding(0) };
            filtersPanel.Controls.Add(Theme.FlowLabel("Suchen", search.PreferredHeight));
            filtersPanel.Controls.Add(search);
            filtersPanel.Controls.Add(onlyOpen);
            filtersPanel.Controls.Add(onlyDepartment);
            filtersPanel.Controls.Add(today);
            filtersPanel.Controls.Add(clear);

            var add = Theme.PrimaryButton("+ Zeile einfügen");
            add.Click += (s, e) => InsertRow();
            tip.SetToolTip(add, "Neue Zeile unter der markierten Zeile, gleiches Datum (Strg + Plus)");
            var copy = Theme.SecondaryButton("Zeile kopieren …");
            copy.Click += (s, e) => DuplicateRow();
            var edit = Theme.SecondaryButton("Bearbeiten …");
            edit.Click += (s, e) => EditRow();
            tip.SetToolTip(edit, "Alle Felder der Zeile in einem Fenster (Strg+E oder Doppelklick auf KW/Jahr/Tag)");
            var delete = Theme.SecondaryButton("Zeile löschen");
            delete.Click += (s, e) => DeleteRows();
            tip.SetToolTip(delete, "Markierte Zeilen löschen (Strg + Minus)");
            var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Top | AnchorStyles.Right, Margin = new Padding(0) };
            actions.Controls.Add(add);
            actions.Controls.Add(copy);
            actions.Controls.Add(edit);
            actions.Controls.Add(delete);

            var toolbar = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0), Padding = new Padding(0, 0, 0, Theme.S(4)) };
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            toolbar.Controls.Add(filtersPanel, 0, 0);
            toolbar.Controls.Add(actions, 1, 0);

            // ---------- Hinweisbalken für „Details aus einer Auswertung“ ----------
            banner = new Panel { Dock = DockStyle.Top, Height = Theme.S(30), BackColor = Color.FromArgb(0xFF, 0xF4, 0xCE), Visible = false, Padding = new Padding(Theme.S(8), 0, Theme.S(8), 0) };
            bannerText = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = Theme.UiFont(9.5f, FontStyle.Bold) };
            var bannerLink = new LinkLabel { Text = "Alle Zeilen anzeigen", Dock = DockStyle.Right, AutoSize = false, Width = Theme.S(210), TextAlign = ContentAlignment.MiddleRight, Font = Theme.UiFont(9.5f, FontStyle.Bold) };
            bannerLink.LinkClicked += (s, e) => { onlyIds = null; banner.Visible = false; Rebuild(); };
            banner.Controls.Add(bannerText);
            banner.Controls.Add(bannerLink);

            // ---------- Tabelle ----------
            grid = new PlanGrid { Dock = DockStyle.Fill, VirtualMode = true };
            Theme.StyleGrid(grid, host.Settings.FontSize);
            grid.MultiSelect = true;
            grid.AllowUserToResizeColumns = true;
            grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            grid.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            foreach (PlanColumn pc in PlanColumns.All)
            {
                var c = new DataGridViewTextBoxColumn
                {
                    Name = pc.Key,
                    HeaderText = pc.DisplayHeader,
                    SortMode = DataGridViewColumnSortMode.NotSortable,
                    ReadOnly = !pc.Editable,
                    MinimumWidth = Theme.S(30),
                    Frozen = pc.Index < FrozenColumns,
                };
                if (pc.Kind == ColumnKind.Number || pc.Key == PlanColumns.KeyLieferterminKw) c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                if (pc.Kind == ColumnKind.Status) c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                if (!pc.Editable) c.DefaultCellStyle.ForeColor = Color.FromArgb(0x40, 0x40, 0x40);
                grid.Columns.Add(c);
            }
            ApplyColumnLayout();
            ApplyFontSize(host.Settings.FontSize);

            grid.CellValueNeeded += Grid_CellValueNeeded;
            grid.CellValuePushed += Grid_CellValuePushed;
            grid.CellFormatting += Grid_CellFormatting;
            grid.CellPainting += Grid_CellPainting;
            grid.RowPostPaint += Grid_RowPostPaint;
            grid.CellToolTipTextNeeded += Grid_CellToolTipTextNeeded;
            grid.CellBeginEdit += Grid_CellBeginEdit;
            grid.CellValidating += Grid_CellValidating;
            grid.CellEndEdit += Grid_CellEndEdit;
            grid.EditingControlShowing += Grid_EditingControlShowing;
            grid.ColumnHeaderMouseClick += Grid_ColumnHeaderMouseClick;
            grid.CellMouseDown += Grid_CellMouseDown;
            grid.CellDoubleClick += Grid_CellDoubleClick;
            grid.KeyDown += Grid_KeyDown;
            grid.Scroll += (s, e) => grid.Invalidate();

            cellMenu = new ContextMenuStrip { Font = Theme.UiFont(9.5f) };
            headerMenu = new ContextMenuStrip { Font = Theme.UiFont(9.5f) };
            BuildMenus();

            // ---------- Fußzeile ----------
            var legend = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Fill, Margin = new Padding(0) };
            legend.Controls.Add(Swatch(Theme.StatusDone, "x"));
            legend.Controls.Add(Swatch(Theme.StatusProgress, "in Bearbeitung"));
            legend.Controls.Add(Swatch(Theme.StatusNested, "verschachtelt"));
            legend.Controls.Add(Swatch(Theme.StatusReleased, "FG (Freigabe)"));
            legend.Controls.Add(LegendText("Datum rot/orange: Material Endmontage zu spät/knapp", Theme.MaterialLate));
            summary = LegendText("", Color.Black);
            summary.Font = Theme.UiFont(9.5f, FontStyle.Bold);
            summary.Margin = new Padding(Theme.S(14), Theme.S(7), Theme.S(3), Theme.S(3));
            legend.Controls.Add(summary);

            undoButton = Theme.SecondaryButton("Rückgängig");
            undoButton.Click += (s, e) => Undo();
            undoButton.Enabled = false;
            tip.SetToolTip(undoButton, "Letzte eigene Änderung zurücknehmen (Strg+Z)");
            var history = Theme.SecondaryButton("Verlauf");
            history.Click += (s, e) => OpenFile(host.Store?.LogPath, "Es wurden noch keine Änderungen protokolliert.");
            tip.SetToolTip(history, "Wer hat wann was geändert (öffnet sich in Excel)");
            var calendar = Theme.SecondaryButton("Kalendertage ergänzen …");
            calendar.Click += (s, e) => FillCalendar();
            tip.SetToolTip(calendar, "Leere Zeilen für alle Tage anlegen, die noch fehlen – wie die Kalenderzeilen der Excel-Liste");
            var print = Theme.SecondaryButton("Drucken …");
            print.Click += (s, e) => Print();
            tip.SetToolTip(print, "Angezeigte Zeilen und Spalten drucken, Titel mit der gewählten Abteilung (ausgeblendete Spalten werden nicht gedruckt)");
            var export = Theme.SecondaryButton("Export für Excel");
            export.Click += (s, e) => ExportCsv();
            var quick = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Top | AnchorStyles.Right, Margin = new Padding(0) };
            quick.Controls.Add(undoButton);
            quick.Controls.Add(history);
            quick.Controls.Add(calendar);
            quick.Controls.Add(print);
            quick.Controls.Add(export);

            var footer = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, Theme.S(4), 0, 0) };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.Controls.Add(legend, 0, 0);
            footer.Controls.Add(quick, 1, 0);

            var gridFrame = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1), BackColor = Theme.Border };
            gridFrame.Controls.Add(grid);

            Controls.Add(gridFrame);
            Controls.Add(banner);
            Controls.Add(footer);
            Controls.Add(toolbar);
            gridFrame.BringToFront();

            host.DataChanged += (s, e) => Rebuild();
            host.DepartmentChanged += (s, e) => UpdateDepartment();
            UpdateDepartment();
        }

        // =====================================================================
        // Allgemeines
        // =====================================================================

        public bool IsEditing => grid.IsCurrentCellInEditMode || pending != null;

        public void EndEditing()
        {
            if (grid.IsCurrentCellInEditMode) grid.EndEdit();
            FlushPending();
        }

        public void FocusSearch()
        {
            search.Focus();
            search.SelectAll();
        }

        public void ApplyFontSize(float size)
        {
            grid.DefaultCellStyle.Font = Theme.UiFont(size);
            grid.ColumnHeadersDefaultCellStyle.Font = Theme.UiFont(size, FontStyle.Bold);
            boldFont?.Dispose();
            boldFont = Theme.UiFont(size, FontStyle.Bold);
            int line = Theme.LineHeight(grid.DefaultCellStyle.Font);
            grid.RowTemplate.Height = (int)Math.Round(line * 2.15);
            grid.ColumnHeadersHeight = (int)Math.Round(Theme.LineHeight(grid.ColumnHeadersDefaultCellStyle.Font) * 4.2) + Theme.S(17);
            int rows = grid.RowCount;
            grid.RowCount = 0;
            grid.RowCount = rows;
            grid.Invalidate();
        }

        private void ApplyColumnLayout()
        {
            foreach (PlanColumn pc in PlanColumns.All)
            {
                DataGridViewColumn c = grid.Columns[pc.Index];
                int? saved = host.Settings.ColumnWidth(pc.Key);
                c.Width = Theme.S(saved ?? DefaultWidth(pc));
                c.Visible = !host.Settings.HiddenColumns.Contains(pc.Key);
            }
        }

        private static int DefaultWidth(PlanColumn pc) => (int)Math.Round(Math.Min(pc.ExcelWidth, 40f) * 6.2 + 8);

        /// <summary>Spaltenbreiten und ausgeblendete Spalten in den Einstellungen merken.</summary>
        public void StoreColumnLayout()
        {
            foreach (PlanColumn pc in PlanColumns.All)
            {
                DataGridViewColumn c = grid.Columns[pc.Index];
                int w = (int)Math.Round(c.Width / Theme.Scale);
                if (Math.Abs(w - DefaultWidth(pc)) > 2) host.Settings.SetColumnWidth(pc.Key, w);
                else host.Settings.ColumnWidths.RemoveAll(x => x.StartsWith(pc.Key + "=", StringComparison.Ordinal));
            }
            host.Settings.HiddenColumns = PlanColumns.All.Where(pc => !grid.Columns[pc.Index].Visible).Select(pc => pc.Key).ToList();
        }

        private void UpdateDepartment()
        {
            string dep = host.Department;
            departmentKeys = new HashSet<string>(PlanColumns.ColumnsForDepartment(dep));
            onlyDepartment.Text = dep.Length > 0 ? "Nur offen in „" + dep + "“" : "Nur offen in Abteilung";
            onlyDepartment.Enabled = departmentKeys.Count > 0;
            if (!onlyDepartment.Enabled && onlyDepartment.Checked) onlyDepartment.Checked = false;
            grid.Invalidate();
            if (onlyDepartment.Checked) Rebuild();
        }

        private static PlanColumn Col(int index) => PlanColumns.Index(index);

        private PlanRow RowAt(int index) => index >= 0 && index < view.Count ? view[index] : null;

        private PlanRow CurrentRow() => grid.CurrentCell != null ? RowAt(grid.CurrentCell.RowIndex) : null;

        private List<PlanRow> SelectedRows()
        {
            var idx = new SortedSet<int>(grid.SelectedCells.Cast<DataGridViewCell>().Select(c => c.RowIndex));
            if (idx.Count == 0 && grid.CurrentCell != null) idx.Add(grid.CurrentCell.RowIndex);
            return idx.Select(RowAt).Where(r => r != null).ToList();
        }

        private List<DataGridViewCell> SelectedCells()
        {
            var cells = grid.SelectedCells.Cast<DataGridViewCell>().ToList();
            if (cells.Count == 0 && grid.CurrentCell != null) cells.Add(grid.CurrentCell);
            return cells.OrderBy(c => c.RowIndex).ThenBy(c => grid.Columns[c.ColumnIndex].DisplayIndex).ToList();
        }

        // =====================================================================
        // Anzeige: Filter, Sortierung, Aufbau
        // =====================================================================

        private IEnumerable<PlanRow> Passing(string excludeFilterKey)
        {
            IEnumerable<PlanRow> rows = host.Data.Sorted();
            if (onlyIds != null) rows = rows.Where(r => onlyIds.Contains(r.Id));
            if (onlyOpen.Checked) rows = rows.Where(r => r.IsOrder && !r.IsDelivered);
            if (onlyDepartment.Checked && departmentKeys.Count > 0)
            {
                List<PlanColumn> cols = departmentKeys.Select(PlanColumns.Get).ToList();
                rows = rows.Where(r => r.IsOrder && !r.IsDelivered && cols.Any(c => !Status.IsDone(c.Get(r))));
            }
            string q = search.Text.Trim();
            if (q.Length > 0)
            {
                string[] words = q.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                rows = rows.Where(r =>
                {
                    string hay = string.Join(" ", PlanColumns.All.Select(c => c.Get(r))).ToLowerInvariant();
                    return words.All(w => hay.Contains(w));
                });
            }
            foreach (KeyValuePair<string, HashSet<string>> f in filters)
            {
                if (f.Key == excludeFilterKey) continue;
                PlanColumn c = PlanColumns.Get(f.Key);
                HashSet<string> allowed = f.Value;
                rows = rows.Where(r => allowed.Contains(c.Get(r)));
            }
            return rows;
        }

        private IEnumerable<PlanRow> ApplySort(IEnumerable<PlanRow> rows)
        {
            PlanColumn c = PlanColumns.Get(sortKey);
            if (c == null) return rows;
            Func<PlanRow, IComparable> key;
            if (c.Key == PlanColumns.KeyDatum) key = r => r.Datum ?? DateTime.MaxValue;
            else if (c.Key == PlanColumns.KeyKw) key = r => r.Datum.HasValue ? Dates.IsoWeekYear(r.Datum.Value) * 100 + Dates.IsoWeek(r.Datum.Value) : int.MaxValue;
            else if (c.IsDate) key = r => SortValue(c.Get(r), true);
            else if (c.Kind == ColumnKind.Number || c.Key == PlanColumns.KeyLieferterminKw || c.Key == PlanColumns.KeyJahr) key = r => Numbers.ParseOrNull(c.Get(r)) ?? (sortDesc ? decimal.MinValue : decimal.MaxValue);
            else
            {
                // Leere Zellen ans Ende, sonst natürlich sortiert
                List<PlanRow> list = rows.ToList();
                IOrderedEnumerable<PlanRow> ordered = list.OrderBy(r => c.Get(r).Length == 0 ? 1 : 0);
                return sortDesc ? ordered.ThenByDescending(r => c.Get(r), NaturalComparer.Instance) : ordered.ThenBy(r => c.Get(r), NaturalComparer.Instance);
            }
            return sortDesc ? rows.OrderByDescending(key) : rows.OrderBy(key);
        }

        private static IComparable SortValue(string text, bool date)
        {
            if (date && Dates.TryParse(text, out DateTime d)) return d.Ticks;
            return text.Length == 0 ? long.MaxValue : long.MaxValue - 1;
        }

        /// <summary>Baut die Ansicht neu auf; Markierung und Bildlauf bleiben bei derselben Zeile.</summary>
        private void Rebuild()
        {
            if (grid.IsCurrentCellInEditMode) { rebuildPending = true; return; }
            rebuildPending = false;
            Guid? currentId = CurrentRow()?.Id;
            int currentCol = grid.CurrentCell?.ColumnIndex ?? PlanColumns.Get(PlanColumns.KeyKunde).Index;
            Guid? firstId = grid.FirstDisplayedScrollingRowIndex >= 0 ? RowAt(grid.FirstDisplayedScrollingRowIndex)?.Id : null;
            var selected = new HashSet<Tuple<Guid, int>>(grid.SelectedCells.Cast<DataGridViewCell>()
                .Where(c => RowAt(c.RowIndex) != null).Select(c => Tuple.Create(RowAt(c.RowIndex).Id, c.ColumnIndex)));

            view = ApplySort(Passing(null)).ToList();
            grid.RowCount = view.Count;

            var index = new Dictionary<Guid, int>();
            for (int i = 0; i < view.Count; i++) index[view[i].Id] = i;
            try
            {
                if (firstId.HasValue && index.TryGetValue(firstId.Value, out int fi)) grid.FirstDisplayedScrollingRowIndex = fi;
                if (currentId.HasValue && index.TryGetValue(currentId.Value, out int ci) && grid.Columns[currentCol].Visible)
                {
                    grid.CurrentCell = grid[currentCol, ci];
                    if (selected.Count > 1)
                        foreach (Tuple<Guid, int> s in selected)
                            if (index.TryGetValue(s.Item1, out int ri)) grid[s.Item2, ri].Selected = true;
                }
            }
            catch (InvalidOperationException) { }
            grid.Invalidate();
            UpdateSummary();
        }

        private void UpdateSummary()
        {
            List<PlanRow> all = host.Data.Rows;
            int open = all.Count(r => r.IsOrder && !r.IsDelivered);
            string text = all.Count.ToString("N0", Numbers.German) + " Zeilen · " + open + " offene Aufträge";
            bool filtered = view.Count != all.Count;
            if (filtered) text += " · angezeigt: " + view.Count.ToString("N0", Numbers.German);
            if (filters.Count > 0) text += " · Filter: " + string.Join(", ", filters.Keys.Select(k => PlanColumns.Get(k).Title));
            if (sortKey != null) text += " · sortiert nach " + PlanColumns.Get(sortKey).Title + (sortDesc ? " (absteigend)" : "");
            summary.Text = text;
            summary.ForeColor = filtered ? Theme.AccentDark : Color.Black;
            undoButton.Enabled = undo.Count > 0;
        }

        public void ClearFilters()
        {
            filters.Clear();
            sortKey = null;
            onlyIds = null;
            banner.Visible = false;
            search.Text = "";
            searchTimer.Stop();
            onlyOpen.Checked = false;
            onlyDepartment.Checked = false;
            Rebuild();
        }

        /// <summary>Nur bestimmte Zeilen zeigen (Doppelklick auf einen Wert einer Auswertung, wie „Details anzeigen“ in Excel).</summary>
        public void ShowOnly(IEnumerable<Guid> ids, string caption)
        {
            EndEditing();
            filters.Clear();
            sortKey = null;
            search.Text = "";
            searchTimer.Stop();
            onlyOpen.Checked = false;
            onlyDepartment.Checked = false;
            onlyIds = new HashSet<Guid>(ids);
            bannerText.Text = caption + " – " + onlyIds.Count + " Zeilen";
            banner.Visible = true;
            Rebuild();
            if (view.Count > 0)
            {
                grid.FirstDisplayedScrollingRowIndex = 0;
                grid.CurrentCell = grid[PlanColumns.Get(PlanColumns.KeyKunde).Index, 0];
            }
            grid.Focus();
        }

        public void ScrollToToday()
        {
            if (view.Count == 0) return;
            DateTime today = DateTime.Today;
            int idx = view.FindIndex(r => r.Datum.HasValue && r.Datum.Value >= today);
            if (idx < 0) idx = view.Count - 1;
            try
            {
                int col = PlanColumns.Get(PlanColumns.KeyKunde).Index;
                if (grid.Columns[col].Visible) grid.CurrentCell = grid[col, idx];
                grid.FirstDisplayedScrollingRowIndex = Math.Max(0, idx - 2);
            }
            catch (InvalidOperationException) { }
            grid.Focus();
        }

        private void SelectRow(Guid id, string key)
        {
            int idx = view.FindIndex(r => r.Id == id);
            if (idx < 0 && (filters.Count > 0 || onlyOpen.Checked || onlyDepartment.Checked || search.Text.Length > 0 || onlyIds != null))
            {
                ClearFilters();
                idx = view.FindIndex(r => r.Id == id);
            }
            if (idx < 0) return;
            PlanColumn c = PlanColumns.Get(key) ?? PlanColumns.Get(PlanColumns.KeyKunde);
            try
            {
                if (!grid.Columns[c.Index].Visible) c = PlanColumns.Get(PlanColumns.KeyDatum);
                grid.CurrentCell = grid[c.Index, idx];
            }
            catch (InvalidOperationException) { }
            grid.Focus();
        }

        // =====================================================================
        // Zellen anzeigen
        // =====================================================================

        private void Grid_CellValueNeeded(object sender, DataGridViewCellValueEventArgs e)
        {
            PlanRow r = RowAt(e.RowIndex);
            PlanColumn c = Col(e.ColumnIndex);
            if (r == null || c == null) return;
            e.Value = c.Get(r).Replace("\n", "\r\n");
        }

        private void Grid_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            PlanRow r = RowAt(e.RowIndex);
            PlanColumn c = Col(e.ColumnIndex);
            if (r == null || c == null) return;
            CellLook.For(r, c, departmentKeys, out Color back, out Color fore, out bool bold);
            e.CellStyle.BackColor = back.IsEmpty ? Color.White : back;
            if (!fore.IsEmpty) e.CellStyle.ForeColor = fore;
            e.CellStyle.SelectionBackColor = back.IsEmpty ? Theme.Selection : Theme.Blend(back, Theme.Selection, 0.55f);
            e.CellStyle.SelectionForeColor = fore.IsEmpty ? Color.Black : fore;
            if (bold) e.CellStyle.Font = boldFont;
        }

        private void Grid_CellPainting(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex == -1 && e.ColumnIndex >= 0)
            {
                PaintHeader(e);
                return;
            }
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            PlanRow r = RowAt(e.RowIndex);
            PlanColumn c = Col(e.ColumnIndex);
            if (r == null || c == null || r.Kommentare.Count == 0 || r.CommentFor(c.Key) == null) return;
            e.Paint(e.ClipBounds, DataGridViewPaintParts.All);
            Theme.PaintCommentMark(e.Graphics, e.CellBounds);
            e.Handled = true;
        }

        private void PaintHeader(DataGridViewCellPaintingEventArgs e)
        {
            PlanColumn c = Col(e.ColumnIndex);
            bool filtered = filters.ContainsKey(c.Key);
            bool dept = departmentKeys.Contains(c.Key);
            Color back = dept ? CellLook.DepartmentHeader : Theme.Accent;
            if (filtered) back = Theme.Shade(back, 0.7f);
            Rectangle r = e.CellBounds;
            using (var b = new SolidBrush(back)) e.Graphics.FillRectangle(b, r);
            using (var p = new Pen(Theme.Shade(back, 0.75f)))
            {
                e.Graphics.DrawLine(p, r.Right - 1, r.Top, r.Right - 1, r.Bottom - 1);
                e.Graphics.DrawLine(p, r.Left, r.Bottom - 1, r.Right - 1, r.Bottom - 1);
            }
            int glyph = Theme.S(13);
            // Text über die volle Breite, unten bleibt Platz für den Filter-Pfeil
            var text = new Rectangle(r.X + Theme.S(2), r.Y + Theme.S(2), r.Width - Theme.S(4), r.Height - glyph - Theme.S(4));
            TextRenderer.DrawText(e.Graphics, c.DisplayHeader, grid.ColumnHeadersDefaultCellStyle.Font, text, Color.White,
                TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            // Filter-Pfeil unten rechts wie in Excel; mit aktivem Filter ein Trichter
            int gx = r.Right - glyph, gy = r.Bottom - glyph - Theme.S(2);
            var box = new Rectangle(gx, gy, glyph - Theme.S(3), glyph - Theme.S(1));
            using (var bb = new SolidBrush(filtered ? Color.FromArgb(0xFF, 0xD9, 0x66) : Color.FromArgb(0xEE, 0xF1, 0xFA))) e.Graphics.FillRectangle(bb, box);
            using (var arrow = new SolidBrush(Theme.AccentDark))
            {
                int cx = box.X + box.Width / 2, cy = box.Y + box.Height / 2;
                int a = Math.Max(3, box.Width / 3);
                if (filtered)
                {
                    e.Graphics.FillPolygon(arrow, new[] { new Point(cx - a, cy - a + 1), new Point(cx + a + 1, cy - a + 1), new Point(cx + 1, cy + 1) });
                    e.Graphics.FillRectangle(arrow, cx, cy, 2, a);
                }
                else
                {
                    e.Graphics.FillPolygon(arrow, new[] { new Point(cx - a, cy - a / 2), new Point(cx + a + 1, cy - a / 2), new Point(cx, cy + a / 2 + 1) });
                }
            }
            if (sortKey == c.Key)
            {
                string s = sortDesc ? "▼" : "▲";
                TextRenderer.DrawText(e.Graphics, s, Theme.UiFont(7f), new Point(r.Right - glyph, r.Top + Theme.S(2)), Color.FromArgb(0xFF, 0xD9, 0x66));
            }
            e.Handled = true;
        }

        /// <summary>Linie zwischen den Kalenderwochen, damit die Wochen wie in Excel gut zu erkennen sind.</summary>
        private void Grid_RowPostPaint(object sender, DataGridViewRowPostPaintEventArgs e)
        {
            if (sortKey != null || e.RowIndex <= 0) return;
            PlanRow r = RowAt(e.RowIndex), prev = RowAt(e.RowIndex - 1);
            if (r == null || prev == null || r.KwText == prev.KwText) return;
            using (var p = new Pen(Theme.Accent, Math.Max(2, Theme.S(2))))
                e.Graphics.DrawLine(p, e.RowBounds.Left, e.RowBounds.Top, e.RowBounds.Right, e.RowBounds.Top);
        }

        private void Grid_CellToolTipTextNeeded(object sender, DataGridViewCellToolTipTextNeededEventArgs e)
        {
            PlanRow r = RowAt(e.RowIndex);
            PlanColumn c = Col(e.ColumnIndex);
            if (r == null || c == null) return;
            var parts = new List<string>();
            CellComment comment = r.CommentFor(c.Key);
            if (comment != null) parts.Add("Kommentar – " + comment.Display);
            if (c.Key == PlanColumns.KeyDatum)
            {
                string m = CellLook.MaterialTip(r);
                if (m.Length > 0) parts.Add(m);
            }
            string v = c.Get(r);
            if ((v.Length > 25 || v.Contains("\n")) && comment == null) parts.Add(v);
            if (c.Key == PlanColumns.KeyGeaendert && r.GeaendertAm.Length > 0) parts.Add("Zuletzt geändert: " + v);
            e.ToolTipText = string.Join("\n\n", parts);
        }

        // =====================================================================
        // Zellen bearbeiten
        // =====================================================================

        private void Grid_CellBeginEdit(object sender, DataGridViewCellCancelEventArgs e)
        {
            PlanColumn c = Col(e.ColumnIndex);
            if (RowAt(e.RowIndex) == null || c == null || !c.Editable) e.Cancel = true;
        }

        private void Grid_EditingControlShowing(object sender, DataGridViewEditingControlShowingEventArgs e)
        {
            if (!(e.Control is TextBox tb)) return;
            PlanColumn c = Col(grid.CurrentCell.ColumnIndex);
            tb.AutoCompleteMode = AutoCompleteMode.None;
            tb.AutoCompleteCustomSource = null;
            if (c == null) return;
            IEnumerable<string> suggestions = null;
            if (c.Kind == ColumnKind.Status) suggestions = Status.All;
            else if (c.Kind == ColumnKind.Text) suggestions = host.Data.DistinctValues(c);
            if (suggestions != null)
            {
                var src = new AutoCompleteStringCollection();
                src.AddRange(suggestions.ToArray());
                tb.AutoCompleteCustomSource = src;
                tb.AutoCompleteSource = AutoCompleteSource.CustomSource;
                tb.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            }
        }

        private void Grid_CellValidating(object sender, DataGridViewCellValidatingEventArgs e)
        {
            if (!grid.IsCurrentCellInEditMode) return;
            PlanColumn c = Col(e.ColumnIndex);
            if (c == null || !c.Editable) return;
            try
            {
                c.Normalize(Convert.ToString(e.FormattedValue));
                grid.Rows[e.RowIndex].ErrorText = "";
            }
            catch (FormatException ex)
            {
                e.Cancel = true;
                grid.Rows[e.RowIndex].ErrorText = ex.Message + " (Esc bricht ab)";
                SystemSounds.Beep.Play();
                ToolTipAt(ex.Message + "\nEsc bricht die Eingabe ab.");
            }
        }

        private void ToolTipAt(string text)
        {
            if (grid.CurrentCell == null) return;
            Rectangle rect = grid.GetCellDisplayRectangle(grid.CurrentCell.ColumnIndex, grid.CurrentCell.RowIndex, true);
            var tip = new ToolTip { IsBalloon = false, ToolTipTitle = "Eingabe prüfen", ToolTipIcon = ToolTipIcon.Warning };
            tip.Show(text, grid, rect.Left, rect.Bottom + Theme.S(2), 3500);
        }

        private void Grid_CellValuePushed(object sender, DataGridViewCellValueEventArgs e)
        {
            PlanRow r = RowAt(e.RowIndex);
            PlanColumn c = Col(e.ColumnIndex);
            if (r == null || c == null || !c.Editable) return;
            pending = new CellChange(r.Id, c.Key, Convert.ToString(e.Value) ?? "");
        }

        private void Grid_CellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            grid.Rows[e.RowIndex].ErrorText = "";
            // Erst nach dem Ereignis speichern, sonst stört der Neuaufbau die Tabelle.
            BeginInvoke(new Action(() =>
            {
                FlushPending();
                if (rebuildPending) Rebuild();
            }));
        }

        private void FlushPending()
        {
            CellChange p = pending;
            pending = null;
            if (p == null) return;
            PlanRow r = host.Data.Find(p.RowId);
            PlanColumn c = PlanColumns.Get(p.Key);
            if (r == null || c == null) { Rebuild(); return; }
            string normalized;
            try { normalized = c.Normalize(p.NewValue); }
            catch (FormatException) { Rebuild(); return; }
            if (normalized == c.Get(r)) { grid.InvalidateRow(grid.CurrentCell?.RowIndex ?? 0); return; }
            ApplyChanges(new List<CellChange> { p });
        }

        /// <summary>Speichert Zelländerungen (geprüft, protokolliert, rückgängig machbar).</summary>
        private bool ApplyChanges(List<CellChange> changes, bool recordUndo = true)
        {
            if (changes.Count == 0) return true;
            try
            {
                PlanEdits.Validate(changes);
            }
            catch (FormatException ex)
            {
                MessageBox.Show(FindForm(), ex.Message, "Eingabe prüfen", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            List<CellChange> applied = null;
            bool ok = host.Modify((d, log) => applied = PlanEdits.Apply(d, changes, log, host.UserName));
            if (ok && recordUndo && applied != null && applied.Count > 0)
            {
                undo.Add(applied);
                if (undo.Count > 100) undo.RemoveAt(0);
            }
            UpdateSummary();
            return ok;
        }

        public void Undo()
        {
            EndEditing();
            if (undo.Count == 0) return;
            List<CellChange> last = undo[undo.Count - 1];
            undo.RemoveAt(undo.Count - 1);
            List<CellChange> inverse = last.Select(c => c.Inverse()).Reverse().ToList();
            ApplyChanges(inverse, false);
            if (inverse.Count > 0) SelectRow(inverse[0].RowId, inverse[0].Key);
            UpdateSummary();
        }

        // =====================================================================
        // Tastatur und Maus
        // =====================================================================

        private void Grid_KeyDown(object sender, KeyEventArgs e)
        {
            if (grid.IsCurrentCellInEditMode) return;
            bool handled = true;
            switch (e.KeyData)
            {
                case Keys.Delete: ClearCells(); break;
                case Keys.Control | Keys.V: Paste(); break;
                case Keys.Shift | Keys.Insert: Paste(); break;
                case Keys.Control | Keys.Z: Undo(); break;
                case Keys.Control | Keys.D: FillDown(); break;
                case Keys.Control | Keys.Add:
                case Keys.Control | Keys.Oemplus:
                case Keys.Control | Keys.Shift | Keys.Oemplus: InsertRow(); break;
                case Keys.Control | Keys.Subtract:
                case Keys.Control | Keys.OemMinus: DeleteRows(); break;
                case Keys.Control | Keys.T: ScrollToToday(); break;
                case Keys.Control | Keys.E: EditRow(); break;
                case Keys.Shift | Keys.F2: EditComment(); break;
                default: handled = false; break;
            }
            if (handled) { e.Handled = true; e.SuppressKeyPress = true; }
        }

        private void Grid_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            PlanColumn c = Col(e.ColumnIndex);
            if (c.Editable && c.Kind != ColumnKind.LongText) grid.BeginEdit(true);
            else EditRow(c.Key);
        }

        private void Grid_CellMouseDown(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right || e.RowIndex < 0 || e.ColumnIndex < 0) return;
            EndEditing();
            DataGridViewCell cell = grid[e.ColumnIndex, e.RowIndex];
            if (!cell.Selected)
            {
                try { grid.CurrentCell = cell; } catch (InvalidOperationException) { return; }
            }
            UpdateCellMenu();
            cellMenu.Show(grid, grid.PointToClient(Cursor.Position));
        }

        private void Grid_ColumnHeaderMouseClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            EndEditing();
            if (e.Button == MouseButtons.Right)
            {
                headerMenuColumn = e.ColumnIndex;
                headerMenu.Show(grid, grid.PointToClient(Cursor.Position));
                return;
            }
            if (e.Button == MouseButtons.Left) ShowFilter(e.ColumnIndex);
        }

        private void ShowFilter(int columnIndex)
        {
            PlanColumn c = Col(columnIndex);
            List<string> values = Passing(c.Key).Select(r => c.Get(r)).Distinct(StringComparer.Ordinal).ToList();
            if (filters.TryGetValue(c.Key, out HashSet<string> current))
                foreach (string v in current) if (!values.Contains(v)) values.Add(v);
            values = SortValues(c, values);
            Rectangle rect = grid.GetCellDisplayRectangle(columnIndex, -1, false);
            Point at = grid.PointToScreen(new Point(Math.Max(0, Math.Min(rect.Left, grid.Width - Theme.S(300))), rect.Bottom));
            FilterPopup.Show(grid, at, new FilterPopup.Options
            {
                Title = c.Title,
                Values = values,
                Selected = current,
                ShowSort = true,
                SortAscText = c.IsDate || c.Kind == ColumnKind.Number ? "Nach Größe sortieren (aufsteigend)" : "Von A bis Z sortieren",
                SortDescText = c.IsDate || c.Kind == ColumnKind.Number ? "Nach Größe sortieren (absteigend)" : "Von Z bis A sortieren",
                CanClearSort = sortKey != null,
                Apply = sel =>
                {
                    if (sel == null) filters.Remove(c.Key); else filters[c.Key] = sel;
                    Rebuild();
                    grid.Invalidate();
                },
                Sort = desc => { sortKey = c.Key; sortDesc = desc; Rebuild(); },
                ClearSort = () => { sortKey = null; Rebuild(); },
            });
        }

        private static List<string> SortValues(PlanColumn c, List<string> values)
        {
            IOrderedEnumerable<string> o = values.OrderBy(v => v.Length == 0 ? 1 : 0);
            if (c.IsDate || c.Key == PlanColumns.KeyKw)
                return o.ThenBy(v => Dates.TryParse(v, out DateTime d) ? d : DateTime.MaxValue).ThenBy(v => v, NaturalComparer.Instance).ToList();
            return o.ThenBy(v => v, NaturalComparer.Instance).ToList();
        }

        // =====================================================================
        // Kontextmenüs
        // =====================================================================

        private ToolStripMenuItem statusMenu, todayItem, commentItem, commentDeleteItem, redItem, colorMenu, filterValueItem;

        private void BuildMenus()
        {
            statusMenu = new ToolStripMenuItem("Status setzen");
            foreach (string s in Status.All)
            {
                string value = s;
                string label = s == Status.Done ? "x  (erledigt)" : s == Status.Released ? "FG  (Freigabe)" : s;
                statusMenu.DropDownItems.Add(label, null, (o, e) => SetSelected(value, c => c.Kind == ColumnKind.Status));
            }
            statusMenu.DropDownItems.Add(new ToolStripSeparator());
            statusMenu.DropDownItems.Add("leeren", null, (o, e) => SetSelected("", c => c.Kind == ColumnKind.Status));
            cellMenu.Items.Add(statusMenu);
            todayItem = new ToolStripMenuItem("Heutiges Datum eintragen", null, (o, e) => SetSelected(Dates.Format(DateTime.Today), c => c.IsDate));
            cellMenu.Items.Add(todayItem);
            cellMenu.Items.Add(new ToolStripSeparator());
            cellMenu.Items.Add(new ToolStripMenuItem("Kopieren", null, (o, e) => CopySelection()) { ShortcutKeyDisplayString = "Strg+C" });
            cellMenu.Items.Add(new ToolStripMenuItem("Einfügen", null, (o, e) => Paste()) { ShortcutKeyDisplayString = "Strg+V" });
            cellMenu.Items.Add(new ToolStripMenuItem("Inhalt löschen", null, (o, e) => ClearCells()) { ShortcutKeyDisplayString = "Entf" });
            cellMenu.Items.Add(new ToolStripMenuItem("Nach unten ausfüllen", null, (o, e) => FillDown()) { ShortcutKeyDisplayString = "Strg+D" });
            cellMenu.Items.Add(new ToolStripMenuItem("Rückgängig", null, (o, e) => Undo()) { ShortcutKeyDisplayString = "Strg+Z" });
            cellMenu.Items.Add(new ToolStripSeparator());
            cellMenu.Items.Add(new ToolStripMenuItem("Zeile bearbeiten …", null, (o, e) => EditRow()) { ShortcutKeyDisplayString = "Strg+E", Font = Theme.UiFont(9.5f, FontStyle.Bold) });
            cellMenu.Items.Add(new ToolStripMenuItem("Zeile einfügen (darunter)", null, (o, e) => InsertRow()) { ShortcutKeyDisplayString = "Strg++" });
            cellMenu.Items.Add("Zeile kopieren …", null, (o, e) => DuplicateRow());
            cellMenu.Items.Add(new ToolStripMenuItem("Zeile löschen", null, (o, e) => DeleteRows()) { ShortcutKeyDisplayString = "Strg+-" });
            cellMenu.Items.Add(new ToolStripSeparator());
            commentItem = new ToolStripMenuItem("Kommentar …", null, (o, e) => EditComment()) { ShortcutKeyDisplayString = "Umschalt+F2" };
            commentDeleteItem = new ToolStripMenuItem("Kommentar löschen", null, (o, e) => DeleteComment());
            redItem = new ToolStripMenuItem("Schrift rot", null, (o, e) => ToggleRed());
            colorMenu = new ToolStripMenuItem("Zeile hinterlegen");
            colorMenu.DropDownItems.Add("keine Farbe", null, (o, e) => SetRowColor(""));
            foreach (string c in RowColors.All)
            {
                string name = c;
                var item = new ToolStripMenuItem(c, ColorBox(Theme.RowColor(c)), (o, e) => SetRowColor(name));
                colorMenu.DropDownItems.Add(item);
            }
            cellMenu.Items.Add(commentItem);
            cellMenu.Items.Add(commentDeleteItem);
            cellMenu.Items.Add(redItem);
            cellMenu.Items.Add(colorMenu);
            cellMenu.Items.Add(new ToolStripSeparator());
            filterValueItem = new ToolStripMenuItem("Nach diesem Wert filtern", null, (o, e) => FilterByCurrentValue());
            cellMenu.Items.Add(filterValueItem);
            cellMenu.Items.Add("Alle Filter löschen", null, (o, e) => ClearFilters());

            headerMenu.Items.Add("Filter …", null, (o, e) => { if (headerMenuColumn >= 0) ShowFilter(headerMenuColumn); });
            headerMenu.Items.Add("Filter dieser Spalte löschen", null, (o, e) =>
            {
                if (headerMenuColumn < 0) return;
                filters.Remove(Col(headerMenuColumn).Key);
                Rebuild();
            });
            headerMenu.Items.Add("Alle Filter löschen", null, (o, e) => ClearFilters());
            headerMenu.Items.Add(new ToolStripSeparator());
            headerMenu.Items.Add("Spalte ausblenden", null, (o, e) =>
            {
                if (headerMenuColumn < 0) return;
                if (grid.Columns.Cast<DataGridViewColumn>().Count(c => c.Visible) <= 1) return;
                grid.Columns[headerMenuColumn].Visible = false;
                StoreColumnLayout();
            });
            headerMenu.Items.Add("Alle Spalten einblenden", null, (o, e) =>
            {
                foreach (DataGridViewColumn c in grid.Columns) c.Visible = true;
                StoreColumnLayout();
            });
            headerMenu.Items.Add("Spaltenbreiten zurücksetzen", null, (o, e) =>
            {
                host.Settings.ColumnWidths.Clear();
                foreach (PlanColumn pc in PlanColumns.All) grid.Columns[pc.Index].Width = Theme.S(DefaultWidth(pc));
            });
        }

        private static Image ColorBox(Color c)
        {
            var bmp = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                using (var b = new SolidBrush(c)) g.FillRectangle(b, 1, 1, 14, 14);
                g.DrawRectangle(Pens.Gray, 1, 1, 13, 13);
            }
            return bmp;
        }

        private void UpdateCellMenu()
        {
            List<DataGridViewCell> cells = SelectedCells();
            List<PlanColumn> cols = cells.Select(c => Col(c.ColumnIndex)).Distinct().ToList();
            statusMenu.Enabled = cols.Any(c => c.Kind == ColumnKind.Status);
            todayItem.Enabled = cols.Any(c => c.IsDate);
            PlanRow r = CurrentRow();
            PlanColumn cc = grid.CurrentCell != null ? Col(grid.CurrentCell.ColumnIndex) : null;
            bool hasComment = r != null && cc != null && r.CommentFor(cc.Key) != null;
            commentItem.Text = hasComment ? "Kommentar bearbeiten …" : "Kommentar einfügen …";
            commentItem.Enabled = r != null && cc != null;
            commentDeleteItem.Enabled = hasComment;
            redItem.Checked = r != null && cc != null && r.IsRed(cc.Key);
            filterValueItem.Enabled = r != null && cc != null;
        }

        // =====================================================================
        // Aktionen auf markierten Zellen
        // =====================================================================

        private void SetSelected(string value, Func<PlanColumn, bool> which)
        {
            EndEditing();
            var changes = new List<CellChange>();
            foreach (DataGridViewCell cell in SelectedCells())
            {
                PlanRow r = RowAt(cell.RowIndex);
                PlanColumn c = Col(cell.ColumnIndex);
                if (r == null || c == null || !c.Editable || !which(c)) continue;
                changes.Add(new CellChange(r.Id, c.Key, value));
            }
            ApplyChanges(changes);
        }

        private void ClearCells()
        {
            EndEditing();
            var changes = new List<CellChange>();
            foreach (DataGridViewCell cell in SelectedCells())
            {
                PlanRow r = RowAt(cell.RowIndex);
                PlanColumn c = Col(cell.ColumnIndex);
                if (r == null || c == null || !c.Editable || c.Get(r).Length == 0) continue;
                if (c.Kind == ColumnKind.MainDate) continue; // das Datum hält die Zeile im Kalender
                changes.Add(new CellChange(r.Id, c.Key, ""));
            }
            ApplyChanges(changes);
        }

        private void CopySelection()
        {
            DataObject content = grid.GetClipboardContent();
            if (content != null) Clipboard.SetDataObject(content);
        }

        /// <summary>Einfügen aus der Zwischenablage, auch mehrere Zellen aus Excel (Tabulator-getrennt).</summary>
        private void Paste()
        {
            EndEditing();
            if (grid.CurrentCell == null) return;
            string text;
            try { text = Clipboard.GetText(); } catch (Exception) { return; }
            if (string.IsNullOrEmpty(text)) return;
            List<List<string>> table = ClipboardTable.Parse(text);
            if (table.Count == 0) return;
            List<DataGridViewColumn> visible = grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).OrderBy(c => c.DisplayIndex).ToList();
            var changes = new List<CellChange>();
            List<DataGridViewCell> cells = SelectedCells();
            if (table.Count == 1 && table[0].Count == 1 && cells.Count > 1)
            {
                // Ein Wert in viele markierte Zellen
                foreach (DataGridViewCell cell in cells)
                {
                    PlanRow r = RowAt(cell.RowIndex);
                    PlanColumn c = Col(cell.ColumnIndex);
                    if (r != null && c.Editable) changes.Add(new CellChange(r.Id, c.Key, table[0][0]));
                }
            }
            else
            {
                // Links oben in der Markierung beginnen
                int top = cells.Min(c => c.RowIndex);
                DataGridViewCell anchor = cells.Where(x => x.RowIndex == top).OrderBy(x => grid.Columns[x.ColumnIndex].DisplayIndex).First();
                int leftPos = visible.FindIndex(c => c.Index == anchor.ColumnIndex);
                if (leftPos < 0) leftPos = 0;
                int skipped = 0;
                for (int i = 0; i < table.Count; i++)
                {
                    PlanRow r = RowAt(top + i);
                    if (r == null) { skipped += table[i].Count; continue; }
                    for (int j = 0; j < table[i].Count; j++)
                    {
                        if (leftPos + j >= visible.Count) { skipped++; continue; }
                        PlanColumn c = Col(visible[leftPos + j].Index);
                        if (!c.Editable) { skipped++; continue; }
                        changes.Add(new CellChange(r.Id, c.Key, table[i][j]));
                    }
                }
                if (skipped > 0 && changes.Count == 0)
                {
                    MessageBox.Show(FindForm(), "Hier kann nichts eingefügt werden (berechnete Spalten wie KW, Jahr, Tag werden vom Programm ausgefüllt).",
                        "Einfügen", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }
            ApplyChanges(changes);
        }

        /// <summary>Strg+D wie in Excel: den obersten Wert jeder markierten Spalte nach unten kopieren.</summary>
        private void FillDown()
        {
            EndEditing();
            List<DataGridViewCell> cells = SelectedCells();
            var changes = new List<CellChange>();
            foreach (IGrouping<int, DataGridViewCell> col in cells.GroupBy(c => c.ColumnIndex))
            {
                PlanColumn c = Col(col.Key);
                if (!c.Editable) continue;
                List<DataGridViewCell> list = col.OrderBy(x => x.RowIndex).ToList();
                PlanRow source = list.Count == 1 ? RowAt(list[0].RowIndex - 1) : RowAt(list[0].RowIndex);
                if (source == null) continue;
                string value = c.Get(source);
                foreach (DataGridViewCell cell in list.Count == 1 ? list : list.Skip(1))
                {
                    PlanRow r = RowAt(cell.RowIndex);
                    if (r != null) changes.Add(new CellChange(r.Id, c.Key, value));
                }
            }
            ApplyChanges(changes);
        }

        private void FilterByCurrentValue()
        {
            PlanRow r = CurrentRow();
            if (r == null || grid.CurrentCell == null) return;
            PlanColumn c = Col(grid.CurrentCell.ColumnIndex);
            filters[c.Key] = new HashSet<string>(StringComparer.Ordinal) { c.Get(r) };
            Rebuild();
        }

        // =====================================================================
        // Zeilen
        // =====================================================================

        public void InsertRow()
        {
            EndEditing();
            PlanRow current = CurrentRow();
            Guid afterId = current?.Id ?? Guid.Empty;
            DateTime? date = current?.Datum ?? DateTime.Today;
            PlanRow created = null;
            if (host.Modify((d, log) =>
            {
                PlanRow after = afterId != Guid.Empty ? d.Find(afterId) : null;
                created = d.InsertRow(date, after);
                created.GeaendertAm = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
                created.GeaendertVon = host.UserName;
                log.Add(PlanEdits.Sheet, created.DisplayName, "Neue Zeile", "", "eingefügt");
            }) && created != null)
            {
                SelectRow(created.Id, PlanColumns.KeyKunde);
            }
        }

        private void DuplicateRow()
        {
            EndEditing();
            PlanRow r = CurrentRow();
            if (r == null) return;
            using (var dlg = new DuplicateDialog(r))
            {
                if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
                List<PlanRow> created = null;
                Guid id = r.Id;
                if (host.Modify((d, log) => created = PlanEdits.Duplicate(d, id, dlg.Count, dlg.CountUpSerial, dlg.CopyStatus, log, host.UserName))
                    && created != null && created.Count > 0)
                    SelectRow(created[0].Id, PlanColumns.KeySeriennummer);
            }
        }

        private void DeleteRows()
        {
            EndEditing();
            List<PlanRow> rows = SelectedRows();
            if (rows.Count == 0) return;
            List<PlanRow> withContent = rows.Where(r => !r.IsEmpty).ToList();
            string list = string.Join("\n", rows.Take(10).Select(r => "• " + r.DisplayName));
            if (rows.Count > 10) list += "\n• … und " + (rows.Count - 10) + " weitere";
            if (MessageBox.Show(FindForm(),
                    (rows.Count == 1 ? "Diese Zeile" : "Diese " + rows.Count + " Zeilen") + " wirklich löschen?\n\n" + list +
                    (withContent.Count > 0 ? "\n\nGelöschte Zeilen stehen im Verlauf und in der Tagessicherung." : ""),
                    "Zeilen löschen", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            var ids = new HashSet<Guid>(rows.Select(r => r.Id));
            host.Modify((d, log) =>
            {
                foreach (PlanRow x in d.Rows.Where(x => ids.Contains(x.Id)).ToList())
                {
                    d.Rows.Remove(x);
                    string content = string.Join(" | ", PlanColumns.Editable.Select(c => c.Get(x)).Where(v => v.Length > 0));
                    log.Add(PlanEdits.Sheet, x.DisplayName, "Zeile gelöscht", content, "");
                }
            });
        }

        public void EditRow(string focusKey = null)
        {
            EndEditing();
            PlanRow r = CurrentRow();
            if (r == null) return;
            using (var dlg = new RowDialog(host.Data, r.Clone(), focusKey))
            {
                if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
                ApplyChanges(dlg.Changes);
                SelectRow(r.Id, grid.CurrentCell != null ? Col(grid.CurrentCell.ColumnIndex).Key : null);
            }
        }

        private void FillCalendar()
        {
            EndEditing();
            List<DateTime> dates = host.Data.Rows.Where(r => r.Datum.HasValue).Select(r => r.Datum.Value).ToList();
            DateTime from = dates.Count > 0 ? dates.Min() : DateTime.Today;
            DateTime last = dates.Count > 0 ? dates.Max() : DateTime.Today;
            DateTime suggestion = new DateTime(Math.Max(last.Year, DateTime.Today.Year) + 1, 12, 31);
            string input = Prompt.Show(FindForm(), "Kalendertage ergänzen",
                "Für jeden Tag bis zu diesem Datum, der noch keine Zeile hat, wird eine leere Zeile angelegt (wie die Kalenderzeilen der Excel-Liste). " +
                "Bisher reicht der Plan vom " + Dates.Format(from) + " bis " + Dates.Format(last) + ".\n\nBis:", Dates.Format(suggestion));
            if (input == null) return;
            if (!Dates.TryParse(input, out DateTime to))
            {
                MessageBox.Show(FindForm(), "Bitte ein Datum eingeben, z. B. " + Dates.Format(suggestion) + ".", "Kalendertage ergänzen", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            int added = 0;
            host.Modify((d, log) =>
            {
                added = d.FillCalendar(from, to);
                if (added > 0) log.Add(PlanEdits.Sheet, "Kalender", "Kalendertage ergänzt", "", added + " Tage bis " + Dates.Format(to));
            });
            MessageBox.Show(FindForm(), added == 0 ? "Alle Tage bis " + Dates.Format(to) + " sind schon da." : added + " Tage angelegt.",
                "Kalendertage ergänzen", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // =====================================================================
        // Kommentare, rote Schrift, Zeilenfarbe
        // =====================================================================

        private void EditComment()
        {
            EndEditing();
            PlanRow r = CurrentRow();
            if (r == null || grid.CurrentCell == null) return;
            PlanColumn c = Col(grid.CurrentCell.ColumnIndex);
            if (!c.Editable) c = PlanColumns.Get(PlanColumns.KeyDatum);
            CellComment existing = r.CommentFor(c.Key);
            string text = Prompt.ShowMultiline(FindForm(), "Kommentar",
                "Kommentar zu „" + c.Title + "“ in " + r.DisplayName + (existing != null && existing.Autor.Length > 0 ? "\n(bisher von " + existing.Autor + (existing.Am.Length > 0 ? ", " + existing.Am : "") + ")" : "") +
                "\nLeer speichern = Kommentar löschen.", existing?.Text ?? "");
            if (text == null) return;
            SaveComment(r.Id, c.Key, text);
        }

        private void DeleteComment()
        {
            PlanRow r = CurrentRow();
            if (r == null || grid.CurrentCell == null) return;
            SaveComment(r.Id, Col(grid.CurrentCell.ColumnIndex).Key, "");
        }

        private void SaveComment(Guid id, string key, string text)
        {
            host.Modify((d, log) =>
            {
                PlanRow x = d.Find(id);
                if (x == null) return;
                CellComment old = x.CommentFor(key);
                string before = old?.Text ?? "";
                if (before == text) return;
                if (text.Length == 0) x.Kommentare.Remove(old);
                else
                {
                    if (old == null) { old = new CellComment { Spalte = key }; x.Kommentare.Add(old); }
                    old.Text = text;
                    old.Autor = host.UserName;
                    old.Am = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
                }
                log.Add(PlanEdits.Sheet, x.DisplayName, "Kommentar " + PlanColumns.Get(key).Title, before, text);
            });
        }

        private void ToggleRed()
        {
            EndEditing();
            var cells = SelectedCells().Select(c => Tuple.Create(RowAt(c.RowIndex), Col(c.ColumnIndex))).Where(t => t.Item1 != null).ToList();
            if (cells.Count == 0) return;
            bool makeRed = !cells.All(t => t.Item1.IsRed(t.Item2.Key));
            var targets = cells.Select(t => Tuple.Create(t.Item1.Id, t.Item2.Key)).ToList();
            host.Modify((d, log) =>
            {
                foreach (Tuple<Guid, string> t in targets)
                {
                    PlanRow x = d.Find(t.Item1);
                    if (x == null || x.IsRed(t.Item2) == makeRed) continue;
                    x.SetRed(t.Item2, makeRed);
                    log.Add(PlanEdits.Sheet, x.DisplayName, "Schrift " + PlanColumns.Get(t.Item2).Title, makeRed ? "schwarz" : "rot", makeRed ? "rot" : "schwarz");
                }
            });
        }

        private void SetRowColor(string color)
        {
            EndEditing();
            var ids = SelectedRows().Select(r => r.Id).ToList();
            host.Modify((d, log) =>
            {
                foreach (Guid id in ids)
                {
                    PlanRow x = d.Find(id);
                    if (x == null || x.Hinterlegung == color) continue;
                    log.Add(PlanEdits.Sheet, x.DisplayName, "Zeile hinterlegt", x.Hinterlegung, color);
                    x.Hinterlegung = color;
                }
            });
        }

        // =====================================================================
        // Export, Drucken, Verlauf
        // =====================================================================

        private List<PlanColumn> VisibleColumns() =>
            grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).OrderBy(c => c.DisplayIndex).Select(c => Col(c.Index)).ToList();

        private void ExportCsv()
        {
            EndEditing();
            using (var dlg = new SaveFileDialog
            {
                Title = "Feinplanung für Excel exportieren",
                Filter = "CSV für Excel (*.csv)|*.csv",
                FileName = "Feinplanung_" + DateTime.Now.ToString("yyyy-MM-dd") + ".csv",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            })
            {
                if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
                List<PlanColumn> cols = VisibleColumns();
                var sb = new StringBuilder();
                sb.AppendLine(Csv.Line(cols.Select(c => c.Title)));
                foreach (PlanRow r in view)
                    sb.AppendLine(Csv.Line(cols.Select(c => c.Get(r))));
                try
                {
                    File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
                    if (MessageBox.Show(FindForm(), "Exportiert: " + view.Count + " Zeilen nach\n" + dlg.FileName + "\n\nJetzt öffnen?", "Export",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                        OpenFile(dlg.FileName, null);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(FindForm(), "Export fehlgeschlagen:\n" + ex.Message, "Export", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void Print()
        {
            EndEditing();
            List<PlanColumn> cols = VisibleColumns();
            List<int> widths = cols.Select(c => grid.Columns[c.Index].Width).ToList();
            string title = "Produktionsplan" + (host.Department.Length > 0 ? " – " + host.Department : "") + "   ·   Stand: " + Dates.Format(DateTime.Today);
            PlanPrinter.Print(FindForm(), view, cols, widths, title, departmentKeys);
        }

        private void OpenFile(string path, string missingMessage)
        {
            if (path == null || !File.Exists(path))
            {
                if (missingMessage != null)
                    MessageBox.Show(FindForm(), missingMessage + (path != null ? "\n\nGespeichert wird hier:\n" + path : ""), "Produktionsplan", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(FindForm(), "Die Datei konnte nicht geöffnet werden:\n" + path + "\n\n" + ex.Message, "Produktionsplan", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static Control Swatch(Color back, string text)
        {
            var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            p.Controls.Add(new Label { AutoSize = false, Size = new Size(Theme.S(16), Theme.S(16)), BackColor = back, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(Theme.S(3), Theme.S(7), Theme.S(2), Theme.S(3)) });
            p.Controls.Add(LegendText(text, Color.Black));
            return p;
        }

        private static Label LegendText(string text, Color fore) => new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = fore,
            Margin = new Padding(Theme.S(2), Theme.S(7), Theme.S(10), Theme.S(3)),
            Font = Theme.UiFont(9f),
        };

        // =====================================================================
        // Starttest
        // =====================================================================

        /// <summary>Für den Starttest: eine Statusänderung über denselben Weg wie die Eingabe speichern und rückgängig machen.</summary>
        internal string SelfTestEdit()
        {
            PlanRow r = host.Data.Sorted().FirstOrDefault(x => x.IsOrder);
            if (r == null) return "keine Auftragszeile";
            string before = r.Lasern;
            string target = before == Status.InProgress ? Status.Done : Status.InProgress;
            if (!ApplyChanges(new List<CellChange> { new CellChange(r.Id, "Lasern", target) })) return "Speichern fehlgeschlagen";
            string after = host.Store.Load().Find(r.Id)?.Lasern;
            if (after != target) return "Wert nicht gespeichert: " + after;
            Undo();
            string restored = host.Store.Load().Find(r.Id)?.Lasern;
            if (restored != before) return "Rückgängig fehlgeschlagen: " + restored;
            return "ok";
        }
    }

    /// <summary>Text aus der Zwischenablage (Tabulator-getrennt wie aus Excel) in Zeilen und Zellen zerlegen.</summary>
    internal static class ClipboardTable
    {
        public static List<List<string>> Parse(string text)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            int i = 0;
            text = text.Replace("\r\n", "\n").Replace('\r', '\n');
            while (i < text.Length)
            {
                char ch = text[i];
                if (quoted)
                {
                    if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i += 2; continue; }
                    if (ch == '"') { quoted = false; i++; continue; }
                    cell.Append(ch);
                    i++;
                    continue;
                }
                if (ch == '"' && cell.Length == 0) { quoted = true; i++; continue; }
                if (ch == '\t') { row.Add(cell.ToString()); cell.Clear(); i++; continue; }
                if (ch == '\n')
                {
                    row.Add(cell.ToString());
                    cell.Clear();
                    rows.Add(row);
                    row = new List<string>();
                    i++;
                    continue;
                }
                cell.Append(ch);
                i++;
            }
            if (cell.Length > 0 || row.Count > 0)
            {
                row.Add(cell.ToString());
                rows.Add(row);
            }
            return rows;
        }
    }
}
