using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Produktionsplan.Model
{
    /// <summary>Ergebnis der Übernahme aus der Excel-Datei.</summary>
    public sealed class ImportResult
    {
        public PlanData Data { get; set; }

        /// <summary>Abteilung aus Zelle G1 der Feinplanung (Auswahl im Kopf).</summary>
        public string Department { get; set; } = "";

        public int OrderRows { get; set; }
        public int CommentCount { get; set; }

        /// <summary>Hinweise, z. B. Spalten oder Werte, die nicht wie erwartet übernommen wurden.</summary>
        public List<string> Notes { get; } = new List<string>();

        public string Summary
        {
            get
            {
                var lines = new List<string>
                {
                    "Feinplanung: " + Data.Rows.Count + " Zeilen (" + OrderRows + " mit Auftrag/Kunde), " + CommentCount + " Kommentare",
                    "Zeitraum: " + Dates.Format(Data.Rows.Where(r => r.Datum.HasValue).Select(r => r.Datum).DefaultIfEmpty().Min()) +
                        " bis " + Dates.Format(Data.Rows.Where(r => r.Datum.HasValue).Select(r => r.Datum).DefaultIfEmpty().Max()),
                    "Rohbau: " + Data.Rohbau.Count + " Zeilen",
                    "Dropdown: " + string.Join(", ", Data.Abteilungen),
                };
                foreach (ReportConfig c in Data.Reports)
                {
                    int hidden = c.HiddenKunden.Count + c.HiddenProdukte.Count;
                    if (hidden > 0) lines.Add(c.Name + ": " + c.HiddenKunden.Count + " Kunden und " + c.HiddenProdukte.Count + " Produkte ausgeblendet (wie in der Pivot-Tabelle)");
                }
                return string.Join("\n", lines);
            }
        }
    }

    /// <summary>
    /// Übernimmt die Excel-Datei „Produktionsplan_V5.xlsm“: alle Reiter mit Daten, Kommentaren, roter Schrift,
    /// gelb hinterlegten Zeilen und den ausgeblendeten Kunden/Produkten der Pivot-Tabellen.
    /// </summary>
    public static class ExcelImport
    {
        public const string SheetPlan = "Feinplanung";
        public const string SheetRohbau = "Rohbau";
        public const string SheetDropdown = "Dropdown";

        public static ImportResult Read(string path)
        {
            XlsxWorkbook wb = XlsxWorkbook.Open(path);
            ImportResult result = Read(wb);
            result.Data.Import = new ImportInfo
            {
                Datei = path,
                Am = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                Von = Environment.UserName,
            };
            return result;
        }

        public static ImportResult Read(XlsxWorkbook wb)
        {
            var data = new PlanData { Abteilungen = new List<string>() };
            var result = new ImportResult { Data = data };
            ReadPlan(wb, result);
            ReadRohbau(wb, result);
            ReadDropdown(wb, result);
            ReadPivotFilters(wb, result);
            data.Normalize();
            return result;
        }

        // ------------------------------------------------------------------
        // Feinplanung
        // ------------------------------------------------------------------

        private static void ReadPlan(XlsxWorkbook wb, ImportResult result)
        {
            XlsxSheet sheet = wb.Sheet(SheetPlan);
            string sheetName = SheetPlan;
            if (sheet == null)
            {
                // Anders benanntes Blatt: das erste mit der Spalte „Fertigstellung …“
                foreach (string n in wb.SheetNames)
                {
                    XlsxSheet s = wb.Sheet(n);
                    if (FindHeaderRow(s, out _) > 0) { sheet = s; sheetName = n; break; }
                }
            }
            if (sheet == null)
                throw new InvalidDataException("In der Datei gibt es kein Blatt „Feinplanung“ mit der Spalte „Fertigstellung Endmontagedatum“.");

            int headerRow, firstCol, lastRow, lastCol;
            XlsxTable table = wb.Tables(sheetName).FirstOrDefault(t => t.Columns.Any(c => PlanColumns.NormalizeHeader(c).StartsWith("fertigstellung", StringComparison.Ordinal)));
            if (table != null)
            {
                headerRow = table.FirstRow;
                firstCol = table.FirstCol;
                lastRow = table.LastRow - table.TotalsRows;
                lastCol = table.LastCol;
            }
            else
            {
                headerRow = FindHeaderRow(sheet, out firstCol);
                if (headerRow <= 0) throw new InvalidDataException("Die Überschrift „Fertigstellung Endmontagedatum“ wurde nicht gefunden.");
                firstCol = 0;
                lastRow = sheet.MaxRow;
                lastCol = sheet.MaxCol;
            }

            // Spalten über die Überschrift zuordnen (unabhängig von der Reihenfolge)
            var map = new Dictionary<int, PlanColumn>();
            // Vergleich ohne Leerzeichen und Groß-/Kleinschreibung („DISPO-Nr.\nKAMM“ = „DISPO-Nr. KAMM“)
            var byHeader = PlanColumns.All.Where(c => c.Key != PlanColumns.KeyGeaendert)
                                          .ToDictionary(c => Compact(c.Header), c => c);
            for (int col = firstCol; col <= lastCol; col++)
            {
                string header = sheet.Text(headerRow, col).Trim();
                if (header.Length == 0) continue;
                PlanColumn pc = byHeader.TryGetValue(Compact(header), out PlanColumn exact) ? exact : null;
                if (pc == null || map.ContainsValue(pc))
                {
                    result.Notes.Add("Spalte „" + header.Replace("\n", " ") + "“ der Feinplanung ist im Programm nicht vorgesehen und wurde nicht übernommen.");
                    continue;
                }
                map[col] = pc;
            }
            if (!map.Values.Any(c => c.Key == PlanColumns.KeyDatum))
                throw new InvalidDataException("Die Spalte „Fertigstellung Endmontagedatum (ohne Trocknung)“ wurde nicht gefunden.");

            var textInDate = new Dictionary<string, List<string>>();
            var rowByExcelRow = new Dictionary<int, PlanRow>();
            int sort = 1;
            for (int r = headerRow + 1; r <= lastRow; r++)
            {
                var row = new PlanRow { Sort = sort };
                bool any = false;
                foreach (KeyValuePair<int, PlanColumn> m in map)
                {
                    PlanColumn pc = m.Value;
                    if (!pc.Editable) continue; // KW, Jahr, Tag, Liefertermin KW rechnet das Programm selbst
                    XlsxCell cell = sheet.Get(r, m.Key);
                    if (cell == null) continue;
                    string value = CellText(cell, pc);
                    if (value.Length == 0) continue;
                    any = true;
                    if (pc.Kind == ColumnKind.MainDate && !Dates.TryParse(value, out _))
                    {
                        result.Notes.Add("Zeile " + r + ": „" + value + "“ in „" + pc.Title + "“ ist kein Datum – als Bemerkung übernommen.");
                        row.Bemerkungen2 = (row.Bemerkungen2 + "\n" + pc.Title + ": " + value).Trim();
                        continue;
                    }
                    if (pc.Kind == ColumnKind.Number && !Numbers.TryParse(value, out _))
                    {
                        result.Notes.Add("Zeile " + r + ": „" + value + "“ in „" + pc.Title + "“ ist keine Zahl – als Bemerkung übernommen.");
                        row.Bemerkungen2 = (row.Bemerkungen2 + "\n" + pc.Title + ": " + value).Trim();
                        continue;
                    }
                    pc.Set(row, value);
                    if (pc.Kind == ColumnKind.Date && !Dates.TryParse(value, out _))
                    {
                        if (!textInDate.TryGetValue(pc.Title, out List<string> l)) textInDate[pc.Title] = l = new List<string>();
                        l.Add(value);
                    }
                    // Rote Schrift
                    XlsxStyle st = wb.Style(cell.Style);
                    if (IsRed(st.FontRgb)) row.SetRed(pc.Key, true);
                }
                if (!any) continue;

                // Farbig hinterlegte Zeilen (Inventur, Betriebsruhe, Feiertage) nach der ersten Spalte
                XlsxCell first = sheet.Get(r, firstCol);
                if (first != null)
                {
                    string color = RowColorFor(wb.Style(first.Style));
                    if (color == RowColors.Grey && row.IsWeekend) color = "";
                    row.Hinterlegung = color;
                }
                result.Data.Rows.Add(row);
                rowByExcelRow[r] = row;
                sort++;
            }
            foreach (KeyValuePair<string, List<string>> t in textInDate)
            {
                string samples = string.Join(", ", t.Value.Distinct().Take(4).Select(v => "„" + v.Replace("\n", " ") + "“"));
                result.Notes.Add(t.Value.Count + " Einträge in „" + t.Key + "“ sind kein Datum und bleiben als Text stehen: " + samples);
            }
            result.OrderRows = result.Data.Rows.Count(x => x.IsOrder);

            // Kommentare
            foreach (XlsxComment c in wb.Comments(sheetName))
            {
                if (!rowByExcelRow.TryGetValue(c.Row, out PlanRow row)) continue;
                PlanColumn pc = map.TryGetValue(c.Col, out PlanColumn mapped) ? mapped : PlanColumns.Get(PlanColumns.KeyDatum);
                if (!pc.Editable) pc = PlanColumns.Get(PlanColumns.KeyDatum);
                CellComment existing = row.CommentFor(pc.Key);
                if (existing != null) { existing.Text += "\n" + c.Text; continue; }
                row.Kommentare.Add(new CellComment
                {
                    Spalte = pc.Key,
                    Autor = c.Author,
                    Am = c.Date.HasValue ? c.Date.Value.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) : "",
                    Text = c.Text,
                });
                result.CommentCount++;
            }

            // Abteilung aus G1 (Auswahl „Endmontage“ im Kopf)
            for (int col = 0; col < 12; col++)
            {
                string v = sheet.Text(1, col).Trim();
                if (v.Length > 0 && !v.Equals("Produktionsplan", StringComparison.OrdinalIgnoreCase) && !v.StartsWith("Stand", StringComparison.OrdinalIgnoreCase))
                {
                    result.Department = v;
                    break;
                }
            }
        }

        private static string Compact(string header) => PlanColumns.NormalizeHeader(header).Replace(" ", "");

        private static int FindHeaderRow(XlsxSheet sheet, out int col)
        {
            col = 0;
            for (int r = 1; r <= Math.Min(20, sheet.MaxRow); r++)
                for (int c = 0; c <= Math.Min(60, sheet.MaxCol); c++)
                    if (PlanColumns.NormalizeHeader(sheet.Text(r, c)).StartsWith("fertigstellung", StringComparison.Ordinal)) { col = c; return r; }
            return -1;
        }

        /// <summary>Zellwert als Text in der Form, in der ihn die Spalte speichert.</summary>
        private static string CellText(XlsxCell cell, PlanColumn pc)
        {
            if (cell.IsNumber)
            {
                double? n = cell.Number;
                if (!n.HasValue) return "";
                bool dateColumn = pc.IsDate || (pc.Kind == ColumnKind.Status && n.Value > 20000 && n.Value < 80000);
                if (dateColumn)
                {
                    DateTime? d = Dates.FromExcel(n.Value);
                    return d.HasValue ? Dates.Format(d) : Numbers.FromExcel(cell.Value);
                }
                return Numbers.FromExcel(cell.Value);
            }
            // Text: Leerzeichen am Ende jeder Zeile und am Rand weg („Goldhofer “ → „Goldhofer“)
            string[] lines = cell.Value.Replace("\r\n", "\n").Split('\n');
            return string.Join("\n", lines.Select(l => l.TrimEnd())).Trim();
        }

        private static bool IsRed(string rgb) => rgb == "FFFF0000" || rgb == "FFC00000" || rgb == "FFE60000";

        private static string RowColorFor(XlsxStyle st)
        {
            if (!st.HasFill) return "";
            switch (st.FillRgb)
            {
                case "FFFFFF00": return RowColors.Yellow;
                case "FFFFC000": return RowColors.Orange;
                case "FF92D050": case "FF00B050": case "FFC6EFCE": case "FFE2EFDA": return RowColors.Green;
                case "FF00B0F0": case "FFBDD7EE": case "FFDDEBF7": case "FF9BC2E6": return RowColors.Blue;
                case "FFFF0000": case "FFFFC7CE": return RowColors.Red;
                case "FFD9D9D9": case "FFBFBFBF": case "FFA6A6A6": case "FFAEAAAA": case "FFD0CECE": return RowColors.Grey;
            }
            // Designfarben: Hintergrund 2 / Text 1 abgedunkelt = grau
            if (st.FillTheme.HasValue && (st.FillTheme == 0 || st.FillTheme == 2) && st.FillTint < -0.1) return RowColors.Grey;
            if (st.FillTheme.HasValue && st.FillTheme == 1 && st.FillTint > 0.2) return RowColors.Grey;
            return "";
        }

        // ------------------------------------------------------------------
        // Rohbau
        // ------------------------------------------------------------------

        private static void ReadRohbau(XlsxWorkbook wb, ImportResult result)
        {
            XlsxSheet sheet = wb.Sheet(SheetRohbau);
            if (sheet == null) return;
            XlsxTable table = wb.Tables(SheetRohbau).FirstOrDefault(t => t.Columns.Any(c => PlanColumns.NormalizeHeader(c) == "kw"));
            int headerRow, lastRow, firstCol, lastCol;
            if (table != null)
            {
                headerRow = table.FirstRow; lastRow = table.LastRow - table.TotalsRows; firstCol = table.FirstCol; lastCol = table.LastCol;
            }
            else
            {
                headerRow = -1; firstCol = 0; lastCol = sheet.MaxCol; lastRow = sheet.MaxRow;
                for (int r = 1; r <= Math.Min(20, sheet.MaxRow) && headerRow < 0; r++)
                    if (PlanColumns.NormalizeHeader(sheet.Text(r, 0)) == "kw") headerRow = r;
                if (headerRow < 0) return;
            }
            int Col(string prefix)
            {
                for (int c = firstCol; c <= lastCol; c++)
                    if (PlanColumns.NormalizeHeader(sheet.Text(headerRow, c)).StartsWith(prefix, StringComparison.Ordinal)) return c;
                return -1;
            }
            int cKw = Col("kw"), cProd = Col("produkt"), cAnz = Col("anzahl"), cBen = Col("benötigt"), cVer = Col("verfügbar"), cUrl = Col("urlaub");
            int sort = 1;
            for (int r = headerRow + 1; r <= lastRow; r++)
            {
                var row = new RohbauRow
                {
                    Sort = sort,
                    KW = Plain(sheet.Get(r, cKw)),
                    Produkt = Plain(sheet.Get(r, cProd)),
                    Anzahl = Plain(sheet.Get(r, cAnz)),
                    Benoetigt = NumberOrFormula(sheet.Get(r, cBen)),
                    Verfuegbar = NumberOrFormula(sheet.Get(r, cVer)),
                    Urlaub = NumberOrFormula(sheet.Get(r, cUrl)),
                };
                if (row.KW.Length + row.Produkt.Length + row.Anzahl.Length + row.Benoetigt.Length + row.Verfuegbar.Length + row.Urlaub.Length == 0) continue;
                result.Data.Rohbau.Add(row);
                sort++;
            }
        }

        private static string Plain(XlsxCell c)
        {
            if (c == null) return "";
            return c.IsNumber ? Numbers.FromExcel(c.Value) : c.Value.Trim();
        }

        /// <summary>„=3*38“ bleibt als Rechnung „3*38“ erhalten, Verweise wie „=E7“ werden als Wert übernommen.</summary>
        private static string NumberOrFormula(XlsxCell c)
        {
            if (c == null) return "";
            if (c.Formula.Length > 0 && Formula.IsExpression(c.Formula)) return c.Formula.Trim().Replace('.', ',');
            return Plain(c);
        }

        // ------------------------------------------------------------------
        // Dropdown (Abteilungen)
        // ------------------------------------------------------------------

        private static void ReadDropdown(XlsxWorkbook wb, ImportResult result)
        {
            XlsxSheet sheet = wb.Sheet(SheetDropdown);
            if (sheet != null)
            {
                for (int r = 1; r <= sheet.MaxRow; r++)
                {
                    string v = sheet.Text(r, 0).Trim();
                    if (v.Length > 0) result.Data.Abteilungen.Add(v);
                }
            }
            if (result.Data.Abteilungen.Count == 0) result.Data.Abteilungen.AddRange(PlanData.DefaultDepartments);
        }

        // ------------------------------------------------------------------
        // Pivot-Tabellen: ausgeblendete Kunden und Produkte
        // ------------------------------------------------------------------

        private static void ReadPivotFilters(XlsxWorkbook wb, ImportResult result)
        {
            foreach (ReportDefinition def in ReportDefinition.All)
            {
                ReportConfig config = result.Data.Report(def.Name);
                foreach (XlsxPivot pivot in wb.Pivots(def.Name))
                {
                    foreach (XlsxPivotField f in pivot.Fields)
                    {
                        string field = PlanColumns.NormalizeHeader(f.Name) == "kunde" ? PivotFields.Kunde
                                     : PlanColumns.NormalizeHeader(f.Name) == "produkt" ? PivotFields.Produkt : null;
                        if (field == null || !def.ItemFilterFields.Contains(field) || f.HiddenItems.Count == 0) continue;
                        // Im Programm sind „ET“ und „ET “ (mit Leerzeichen) derselbe Eintrag. Es zählt, ob die Schreibweise
                        // ohne Leerzeichen ausgeblendet war; gibt es nur Schreibweisen mit Leerzeichen, ob alle ausgeblendet waren.
                        var variants = f.HiddenItems.Select(v => Tuple.Create(v, true))
                                        .Concat(f.VisibleItems.Select(v => Tuple.Create(v, false)))
                                        .GroupBy(t => Label(t.Item1), PivotFields.Comparer);
                        foreach (var g in variants)
                        {
                            var canonical = g.FirstOrDefault(t => (t.Item1 ?? "") == g.Key || (g.Key == PivotFields.Empty && (t.Item1 ?? "").Trim().Length == 0));
                            bool hidden = canonical != null ? canonical.Item2 : g.All(t => t.Item2);
                            if (hidden) config.Hidden(field).Add(g.Key);
                        }
                    }
                }
            }
        }

        private static string Label(string pivotItem)
        {
            string s = PivotFields.Clean(pivotItem);
            return s.Length == 0 || s.Equals("(leer)", StringComparison.OrdinalIgnoreCase) ? PivotFields.Empty : s;
        }
    }
}
