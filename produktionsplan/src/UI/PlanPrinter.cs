using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.Linq;
using System.Windows.Forms;
using Produktionsplan.Model;

namespace Produktionsplan.UI
{
    /// <summary>
    /// Druckt die angezeigten Zeilen der Feinplanung quer auf DIN A4, auf Seitenbreite verkleinert,
    /// mit Titel „Produktionsplan – Abteilung – Stand“ und den Spaltenüberschriften auf jeder Seite (wie die Drucktitel in Excel).
    /// </summary>
    internal static class PlanPrinter
    {
        public static void Print(IWin32Window owner, IList<PlanRow> rows, IList<PlanColumn> columns, IList<int> widths, string title, ICollection<string> departmentKeys)
        {
            if (rows.Count == 0)
            {
                MessageBox.Show(owner, "Es sind keine Zeilen zum Drucken angezeigt.", "Drucken", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var doc = new PrintDocument { DocumentName = "Produktionsplan" };
            doc.DefaultPageSettings.Landscape = true;
            doc.DefaultPageSettings.Margins = new Margins(40, 40, 40, 40);
            using (var pd = new PrintDialog { Document = doc, UseEXDialog = true, AllowSomePages = false })
            {
                if (pd.ShowDialog(owner) != DialogResult.OK) return;
            }
            int next = 0;
            int page = 0;
            doc.BeginPrint += (s, e) => { next = 0; page = 0; };
            doc.PrintPage += (s, e) =>
            {
                page++;
                next = PrintPage(e, rows, columns, widths, title, departmentKeys, next, page);
                e.HasMorePages = next < rows.Count;
            };
            using (var preview = new PrintPreviewDialog { Document = doc, WindowState = FormWindowState.Maximized, UseAntiAlias = true })
            {
                preview.ShowDialog(owner);
            }
        }

        private static int PrintPage(PrintPageEventArgs e, IList<PlanRow> rows, IList<PlanColumn> columns, IList<int> widths, string title,
            ICollection<string> departmentKeys, int start, int page)
        {
            Graphics g = e.Graphics;
            Rectangle area = e.MarginBounds;
            // Pixelbreiten (bei 96 dpi) in 1/100 Zoll umrechnen und auf Seitenbreite verkleinern
            float total = widths.Sum(w => w / Theme.Scale) * 100f / 96f;
            float scale = Math.Min(1f, area.Width / total);

            using (var titleFont = new Font(Theme.FontName, 12f, FontStyle.Bold))
            using (var small = new Font(Theme.FontName, 8f))
            {
                g.DrawString(title, titleFont, Brushes.Black, area.Left, area.Top);
                var right = new StringFormat { Alignment = StringAlignment.Far };
                g.DrawString("Seite " + page, small, Brushes.Black, new RectangleF(area.Left, area.Top + 4, area.Width, 20), right);
            }
            float y = area.Top + 26;

            var state = g.Save();
            g.TranslateTransform(area.Left, y);
            g.ScaleTransform(scale, scale);
            float pageHeight = (area.Bottom - y) / scale;
            float[] w = widths.Select(x => x / Theme.Scale * 100f / 96f).ToArray();
            const float headerHeight = 54f;
            const float rowHeight = 26f;

            using (var font = new Font(Theme.FontName, 7.5f))
            using (var bold = new Font(Theme.FontName, 7.5f, FontStyle.Bold))
            using (var headerFont = new Font(Theme.FontName, 7f, FontStyle.Bold))
            using (var gridPen = new Pen(Color.FromArgb(0xA0, 0xA8, 0xB8), 0.5f))
            {
                var wrap = new StringFormat { Trimming = StringTrimming.EllipsisWord, LineAlignment = StringAlignment.Center };
                var center = new StringFormat(wrap) { Alignment = StringAlignment.Center };
                // Überschriften
                float x = 0;
                for (int c = 0; c < columns.Count; c++)
                {
                    var rect = new RectangleF(x, 0, w[c], headerHeight);
                    Color back = departmentKeys.Contains(columns[c].Key) ? CellLook.DepartmentHeader : Theme.Accent;
                    using (var b = new SolidBrush(back)) g.FillRectangle(b, rect);
                    g.DrawRectangle(gridPen, rect.X, rect.Y, rect.Width, rect.Height);
                    g.DrawString(columns[c].DisplayHeader, headerFont, Brushes.White, Inset(rect), center);
                    x += w[c];
                }
                float yy = headerHeight;
                int i = start;
                PlanRow previous = start > 0 ? rows[start - 1] : null;
                while (i < rows.Count && yy + rowHeight <= pageHeight)
                {
                    PlanRow r = rows[i];
                    x = 0;
                    for (int c = 0; c < columns.Count; c++)
                    {
                        var rect = new RectangleF(x, yy, w[c], rowHeight);
                        CellLook.For(r, columns[c], departmentKeys, out Color back, out Color fore, out bool isBold);
                        if (!back.IsEmpty) using (var b = new SolidBrush(back)) g.FillRectangle(b, rect);
                        g.DrawRectangle(gridPen, rect.X, rect.Y, rect.Width, rect.Height);
                        string text = columns[c].Get(r);
                        if (text.Length > 0)
                            using (var tb = new SolidBrush(fore.IsEmpty ? Color.Black : fore))
                                g.DrawString(text, isBold ? bold : font, tb, Inset(rect), columns[c].Kind == ColumnKind.Status ? center : wrap);
                        x += w[c];
                    }
                    if (previous != null && previous.KwText != r.KwText)
                        using (var kw = new Pen(Theme.Accent, 1.5f)) g.DrawLine(kw, 0, yy, x, yy);
                    previous = r;
                    yy += rowHeight;
                    i++;
                }
                g.Restore(state);
                return i;
            }
        }

        private static RectangleF Inset(RectangleF r) => new RectangleF(r.X + 2, r.Y + 1, Math.Max(1, r.Width - 4), Math.Max(1, r.Height - 2));
    }
}
