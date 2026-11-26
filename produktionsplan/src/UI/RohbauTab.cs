using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Media;
using System.Windows.Forms;
using Produktionsplan.Model;

namespace Produktionsplan.UI
{
    /// <summary>
    /// Reiter „Rohbau“: Kapazitätsplanung Rohbau. Wie in der Excel-Tabelle werden Differenz und Stunden-Differenz berechnet,
    /// negative Werte rot und positive grün; in den Stundenspalten sind Rechnungen wie „3*38“ erlaubt.
    /// </summary>
    internal sealed class RohbauTab : UserControl
    {
        private const int CKw = 0, CProdukt = 1, CAnzahl = 2, CBenoetigt = 3, CVerfuegbar = 4, CDiff = 5, CUrlaub = 6, CStdDiff = 7;

        private static readonly string[] Headers =
        {
            "KW", "Produkt", "Anzahl", "Benötigte Kapa. In (h)", "Verfügbare Stunden in (h)", "Differenz", "Urlaub Mitarbeiter", "Stunden Differenz",
        };

        private readonly IAppHost host;
        private readonly DataGridView grid;
        private Font boldFont;
        private List<Guid> ids = new List<Guid>();
        private Tuple<Guid, int, string> pending;

        public RohbauTab(IAppHost host)
        {
            this.host = host;
            BackColor = Theme.Window;
            Padding = new Padding(Theme.S(12), Theme.S(8), Theme.S(12), Theme.S(6));

            var title = new Label { Text = "Kapazitätsplanung Rohbau", AutoSize = true, Dock = DockStyle.Top, Font = Theme.UiFont(13f, FontStyle.Bold), ForeColor = Theme.AccentDark };
            var hint = new Label
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ForeColor = Theme.Muted,
                Padding = new Padding(0, Theme.S(2), 0, Theme.S(6)),
                Text = "Differenz = Verfügbare Stunden − Benötigte Kapa.   ·   Stunden Differenz = Differenz − Urlaub Mitarbeiter.   " +
                       "In den Stundenspalten geht auch eine Rechnung, z. B. 3*38 (3 Mitarbeiter × 38 h). Enter speichert sofort.",
            };

            var add = Theme.PrimaryButton("+ Zeile anhängen");
            add.Click += (s, e) => AddRow(false);
            var insert = Theme.SecondaryButton("Zeile einfügen");
            insert.Click += (s, e) => AddRow(true);
            var delete = Theme.SecondaryButton("Zeile löschen");
            delete.Click += (s, e) => DeleteRows();
            var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Padding = new Padding(0, 0, 0, Theme.S(4)) };
            actions.Controls.Add(add);
            actions.Controls.Add(insert);
            actions.Controls.Add(delete);

            grid = new DataGridView { Dock = DockStyle.Fill };
            Theme.StyleGrid(grid, host.Settings.FontSize);
            grid.MultiSelect = true;
            grid.AllowUserToResizeColumns = true;
            int[] widths = { 80, 180, 80, 150, 160, 110, 140, 140 };
            for (int i = 0; i < Headers.Length; i++)
            {
                var c = new DataGridViewTextBoxColumn
                {
                    HeaderText = Headers[i],
                    Width = Theme.S(widths[i]),
                    SortMode = DataGridViewColumnSortMode.NotSortable,
                    ReadOnly = i == CDiff || i == CStdDiff,
                };
                if (i != CProdukt) c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                if (c.ReadOnly) c.DefaultCellStyle.Font = Theme.UiFont(host.Settings.FontSize, FontStyle.Bold);
                grid.Columns.Add(c);
            }
            ApplyFontSize(host.Settings.FontSize);
            grid.CellBeginEdit += (s, e) => { if (e.RowIndex >= ids.Count || grid.Columns[e.ColumnIndex].ReadOnly) e.Cancel = true; };
            grid.EditingControlShowing += Grid_EditingControlShowing;
            grid.CellValidating += Grid_CellValidating;
            grid.CellEndEdit += Grid_CellEndEdit;
            grid.KeyDown += Grid_KeyDown;

            var frame = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1), BackColor = Theme.Border };
            frame.Controls.Add(grid);
            Controls.Add(frame);
            Controls.Add(actions);
            Controls.Add(hint);
            Controls.Add(title);
            frame.BringToFront();

            host.DataChanged += (s, e) => Rebuild();
        }

        public bool IsEditing => grid.IsCurrentCellInEditMode || pending != null;

        public void EndEditing()
        {
            if (grid.IsCurrentCellInEditMode) grid.EndEdit();
            Flush();
        }

        public void ApplyFontSize(float size)
        {
            grid.DefaultCellStyle.Font = Theme.UiFont(size + 0.5f);
            grid.ColumnHeadersDefaultCellStyle.Font = Theme.UiFont(size, FontStyle.Bold);
            boldFont?.Dispose();
            boldFont = Theme.UiFont(size + 0.5f, FontStyle.Bold);
            int line = Theme.LineHeight(grid.DefaultCellStyle.Font);
            grid.RowTemplate.Height = (int)Math.Round(line * 1.6);
            foreach (DataGridViewRow r in grid.Rows) r.Height = grid.RowTemplate.Height;
            grid.ColumnHeadersHeight = (int)Math.Round(Theme.LineHeight(grid.ColumnHeadersDefaultCellStyle.Font) * 2.6);
        }

        private static string Raw(RohbauRow r, int col)
        {
            switch (col)
            {
                case CKw: return r.KW;
                case CProdukt: return r.Produkt;
                case CAnzahl: return r.Anzahl;
                case CBenoetigt: return r.Benoetigt;
                case CVerfuegbar: return r.Verfuegbar;
                case CUrlaub: return r.Urlaub;
                default: return "";
            }
        }

        private static bool IsHours(int col) => col == CBenoetigt || col == CVerfuegbar || col == CUrlaub;

        private static string Display(RohbauRow r, int col)
        {
            switch (col)
            {
                case CBenoetigt: return Numbers.Format(r.BenoetigtWert) is string b && b.Length > 0 ? b : r.Benoetigt;
                case CVerfuegbar: return Numbers.Format(r.VerfuegbarWert) is string v && v.Length > 0 ? v : r.Verfuegbar;
                case CUrlaub: return Numbers.Format(r.UrlaubWert) is string u && u.Length > 0 ? u : r.Urlaub;
                case CDiff: return Numbers.Format(r.Differenz);
                case CStdDiff: return Numbers.Format(r.StundenDifferenz);
                default: return Raw(r, col);
            }
        }

        private void Rebuild()
        {
            if (grid.IsCurrentCellInEditMode) return;
            int? currentRow = grid.CurrentCell?.RowIndex;
            int currentCol = grid.CurrentCell?.ColumnIndex ?? 0;
            int first = grid.FirstDisplayedScrollingRowIndex;
            List<RohbauRow> rows = host.Data.Rohbau.OrderBy(r => r.Sort).ToList();
            ids = rows.Select(r => r.Id).ToList();
            grid.Rows.Clear();
            var list = new List<DataGridViewRow>();
            foreach (RohbauRow r in rows)
            {
                var row = new DataGridViewRow { Height = grid.RowTemplate.Height };
                row.CreateCells(grid, Enumerable.Range(0, Headers.Length).Select(c => (object)Display(r, c)).ToArray());
                ColorCell(row.Cells[CDiff], r.Differenz);
                ColorCell(row.Cells[CStdDiff], r.StundenDifferenz);
                foreach (int c in new[] { CBenoetigt, CVerfuegbar, CUrlaub })
                    if (Formula.IsExpression(Raw(r, c))) row.Cells[c].ToolTipText = "= " + Raw(r, c);
                list.Add(row);
            }
            // Ergebniszeile wie die Ergebniszeile der Excel-Tabelle
            decimal sumDiff = rows.Sum(r => r.Differenz), sumStd = rows.Sum(r => r.StundenDifferenz);
            var total = new DataGridViewRow { Height = grid.RowTemplate.Height, ReadOnly = true };
            total.CreateCells(grid, "Ergebnis", "", "", "", "", Numbers.Format(sumDiff), "", Numbers.Format(sumStd));
            total.DefaultCellStyle.Font = boldFont;
            total.DefaultCellStyle.BackColor = Theme.AccentLight;
            ColorCell(total.Cells[CDiff], sumDiff);
            ColorCell(total.Cells[CStdDiff], sumStd);
            list.Add(total);
            grid.Rows.AddRange(list.ToArray());
            try
            {
                if (first >= 0 && first < grid.Rows.Count) grid.FirstDisplayedScrollingRowIndex = first;
                if (currentRow.HasValue && currentRow.Value < grid.Rows.Count) grid.CurrentCell = grid[currentCol, currentRow.Value];
            }
            catch (InvalidOperationException) { }
        }

        private static void ColorCell(DataGridViewCell cell, decimal value)
        {
            if (value < 0) { cell.Style.BackColor = Theme.BadBack; cell.Style.ForeColor = Theme.BadFore; }
            else if (value > 0) { cell.Style.BackColor = Theme.GoodBack; cell.Style.ForeColor = Theme.GoodFore; }
            cell.Style.SelectionBackColor = Theme.Blend(cell.Style.BackColor, Theme.Selection, 0.5f);
            cell.Style.SelectionForeColor = cell.Style.ForeColor.IsEmpty ? System.Drawing.Color.Black : cell.Style.ForeColor;
        }

        private RohbauRow RowAt(int index) => index >= 0 && index < ids.Count ? host.Data.FindRohbau(ids[index]) : null;

        private void Grid_EditingControlShowing(object sender, DataGridViewEditingControlShowingEventArgs e)
        {
            // Beim Bearbeiten die Rechnung zeigen, nicht das Ergebnis
            RohbauRow r = RowAt(grid.CurrentCell.RowIndex);
            if (r != null && e.Control is TextBox tb) { tb.Text = Raw(r, grid.CurrentCell.ColumnIndex); tb.SelectAll(); }
        }

        private void Grid_CellValidating(object sender, DataGridViewCellValidatingEventArgs e)
        {
            if (!grid.IsCurrentCellInEditMode || !IsHours(e.ColumnIndex)) return;
            if (!Formula.TryEvaluate(Convert.ToString(e.FormattedValue), out _))
            {
                e.Cancel = true;
                grid.Rows[e.RowIndex].ErrorText = "Bitte eine Zahl oder Rechnung eingeben, z. B. 114 oder 3*38 (Esc bricht ab).";
                SystemSounds.Beep.Play();
            }
        }

        private void Grid_CellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            grid.Rows[e.RowIndex].ErrorText = "";
            if (e.RowIndex >= ids.Count) return;
            pending = Tuple.Create(ids[e.RowIndex], e.ColumnIndex, (Convert.ToString(grid[e.ColumnIndex, e.RowIndex].Value) ?? "").Trim());
            BeginInvoke(new Action(Flush));
        }

        private void Flush()
        {
            Tuple<Guid, int, string> p = pending;
            pending = null;
            if (p == null) return;
            SetValue(p.Item1, p.Item2, p.Item3);
        }

        private void SetValue(Guid id, int col, string value)
        {
            RohbauRow current = host.Data.FindRohbau(id);
            if (current == null || Raw(current, col) == value) { Rebuild(); return; }
            if (IsHours(col)) value = value.TrimStart('=').Trim();
            host.Modify((d, log) =>
            {
                RohbauRow r = d.FindRohbau(id);
                if (r == null) return;
                string before = Raw(r, col);
                switch (col)
                {
                    case CKw: r.KW = value; break;
                    case CProdukt: r.Produkt = value; break;
                    case CAnzahl: r.Anzahl = value; break;
                    case CBenoetigt: r.Benoetigt = value; break;
                    case CVerfuegbar: r.Verfuegbar = value; break;
                    case CUrlaub: r.Urlaub = value; break;
                    default: return;
                }
                log.Add("Rohbau", "KW " + r.KW + " " + r.Produkt, Headers[col], before, value);
            });
        }

        private void Grid_KeyDown(object sender, KeyEventArgs e)
        {
            if (grid.IsCurrentCellInEditMode) return;
            if (e.KeyCode == Keys.Delete)
            {
                var cells = grid.SelectedCells.Cast<DataGridViewCell>().Where(c => c.RowIndex < ids.Count && !grid.Columns[c.ColumnIndex].ReadOnly).ToList();
                foreach (DataGridViewCell c in cells) SetValue(ids[c.RowIndex], c.ColumnIndex, "");
                e.Handled = true;
            }
        }

        private void AddRow(bool insertAbove)
        {
            EndEditing();
            RohbauRow current = grid.CurrentCell != null ? RowAt(grid.CurrentCell.RowIndex) : null;
            Guid? currentId = current?.Id;
            Guid newId = Guid.NewGuid();
            host.Modify((d, log) =>
            {
                List<RohbauRow> rows = d.Rohbau.OrderBy(r => r.Sort).ToList();
                RohbauRow anchor = currentId.HasValue ? d.FindRohbau(currentId.Value) : null;
                var row = new RohbauRow { Id = newId };
                if (insertAbove && anchor != null)
                {
                    int i = rows.IndexOf(anchor);
                    row.Sort = i > 0 ? (rows[i - 1].Sort + anchor.Sort) / 2 : anchor.Sort - 1;
                    row.KW = anchor.KW;
                }
                else
                {
                    RohbauRow last = rows.LastOrDefault();
                    row.Sort = (last?.Sort ?? 0) + 1;
                    row.KW = int.TryParse(last?.KW, out int kw) ? (kw % 53 + 1).ToString() : "";
                }
                d.Rohbau.Add(row);
                log.Add("Rohbau", "KW " + row.KW, "Neue Zeile", "", "");
            });
            int idx = ids.IndexOf(newId);
            if (idx >= 0) { grid.CurrentCell = grid[CProdukt, idx]; grid.Focus(); }
        }

        private void DeleteRows()
        {
            EndEditing();
            var rows = grid.SelectedCells.Cast<DataGridViewCell>().Select(c => c.RowIndex).Distinct().Select(RowAt).Where(r => r != null).ToList();
            if (rows.Count == 0) return;
            if (MessageBox.Show(FindForm(), (rows.Count == 1 ? "Die Zeile „KW " + rows[0].KW + " " + rows[0].Produkt + "“" : rows.Count + " Zeilen") + " löschen?",
                    "Rohbau", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            var del = new HashSet<Guid>(rows.Select(r => r.Id));
            host.Modify((d, log) =>
            {
                foreach (RohbauRow r in d.Rohbau.Where(r => del.Contains(r.Id)).ToList())
                {
                    d.Rohbau.Remove(r);
                    log.Add("Rohbau", "KW " + r.KW + " " + r.Produkt, "Zeile gelöscht", r.Anzahl + " / " + r.Benoetigt + " / " + r.Verfuegbar, "");
                }
            });
        }
    }
}
