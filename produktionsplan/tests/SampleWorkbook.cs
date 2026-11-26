using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;

namespace Produktionsplan.Tests
{
    /// <summary>
    /// Schreibt eine kleine Excel-Datei im Aufbau von „Produktionsplan_V5.xlsm“ mit erfundenen Daten:
    /// Feinplanung als Tabelle mit Kalenderzeilen, Kommentaren, roter Schrift und gelber Zeile, Rohbau mit Formeln,
    /// Dropdown und eine Pivot-Tabelle mit ausgeblendeten Kunden/Produkten. Für die Tests und den Starttest auf Windows.
    /// </summary>
    internal static class SampleWorkbook
    {
        public static readonly string[] Headers =
        {
            "KW", "Jahr", "Tag", "Fertigstellung Endmontagedatum (ohne Trocknung)", "Auftragseingang Kunde", "Rahmenvertrag", "Auftrag", "Menge",
            "Kunde", "Artikel-Nr. Kamm", "Produkt", "Zeichnungsnummer", "Seriennummer", "Farbe", "Ausstattung", "DISPO-Nr.\nKAMM",
            "Material-Wareneingang KAMM ROHBAU", "Material-Wareneingang KAMM ENDMONTAGE", "Bestätigter Termin\nKUNDE\n(AB offen)",
            "1. Verschiebung\nBestätigter Termin\nKUNDE", "2. Verschiebung\nBestätigter Termin\nKUNDE", "Laufmappe (FG=Freigabe,\n x= LM raus)",
            "Bemerkungen", "Bemerkungen 2", "Lasern", "Blech", "Manuelle Fertigung", "Rohbau", "Schleifen", "Beschichtung", "Endmontage", "Versand",
            "Liefertermin abgehend", "Liefertermin KW", "Eingelagert", "Ausgeliefert",
        };

        private const int StyleRed = 1, StyleYellow = 2, StyleGrey = 3;

        /// <summary>Beispieldatei; der Kalender beginnt am Montag <paramref name="start"/> und läuft acht Wochen.</summary>
        public static byte[] Create() => Create(new DateTime(2026, 10, 26));

        public static byte[] Create(DateTime start)
        {
            start = start.Date.AddDays(-(((int)start.DayOfWeek + 6) % 7));
            var plan = new Sheet();
            plan.Set(1, 0, "Produktionsplan");
            plan.Set(1, 6, "Endmontage");
            plan.Set(1, 34, "Stand:");
            for (int c = 0; c < Headers.Length; c++) plan.Set(3, c, Headers[c]);

            var customers = new[] { "Kunde A", "Kunde B", "Kunde C", "Kunde D" };
            var products = new[] { "AB010", "BC020", "CD030", "DE040" };
            int row = 4;
            int serial = 100;
            int order = 22600700;
            var rnd = new Random(7);
            for (int day = 0; day < 56; day++)
            {
                DateTime d = start.AddDays(day);
                bool weekend = d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday;
                if (weekend)
                {
                    CalendarRow(plan, row++, d, StyleGrey);
                    continue;
                }
                if (day == 10)
                {
                    // Hinweiszeile wie „Inventur“ in Excel: gelb hinterlegt
                    CalendarRow(plan, row, d, StyleYellow);
                    plan.Set(row, 12, "Inventur", StyleYellow);
                    row++;
                    continue;
                }
                int count = day % 3 == 0 ? 0 : 1 + rnd.Next(2);
                if (count == 0) { CalendarRow(plan, row++, d, 0); continue; }
                for (int k = 0; k < count; k++)
                {
                    int ci = (day + k) % customers.Length;
                    bool past = d < start.AddDays(21);
                    bool current = !past && d < start.AddDays(30);
                    Formulas(plan, row, d);
                    plan.Set(row, 3, Serial(d));
                    plan.Set(row, 4, Serial(d.AddDays(-60)));
                    plan.SetNumber(row, 6, order + ci);
                    plan.SetNumber(row, 7, 1);
                    plan.Set(row, 8, customers[ci] + (ci == 0 && k == 1 ? " " : "")); // Leerzeichen am Ende wie „Goldhofer “
                    plan.SetNumber(row, 9, 13000 + ci);
                    plan.Set(row, 10, products[ci]);
                    plan.Set(row, 11, products[ci] + " 000 00-A");
                    plan.Set(row, 12, products[ci] + " " + (serial++).ToString("000", CultureInfo.InvariantCulture) + (ci == 1 ? "\n(Los " + (day / 7 + 1) + ")" : ""));
                    plan.Set(row, 13, ci % 2 == 0 ? "RAL 9010 seidengl. Pulver" : "RAL 9005 glatt glänzend");
                    if (ci == 2) plan.Set(row, 14, "Klimaanlage,\nLED-Arbeitsscheinwerfer");
                    plan.SetNumber(row, 15, 400 + day);
                    plan.Set(row, 16, Serial(d.AddDays(-30)));
                    if (day == 22) plan.Set(row, 17, "-");
                    else plan.Set(row, 17, Serial(d.AddDays(day % 5 == 1 ? -5 : day % 5 == 2 ? 1 : -20)));
                    plan.Set(row, 18, Serial(d.AddDays(10)));
                    if (ci == 3) plan.Set(row, 19, Serial(d.AddDays(24)), StyleRed);
                    plan.Set(row, 21, "x");
                    if (ci == 1) plan.Set(row, 22, "AB Kunde: " + (order + ci));
                    string[] steps = { "x", "x", "x", "x", "x", "x", "x" };
                    if (current) steps = new[] { "x", "x", "x", "In Bearbeitung", "", "", "" };
                    else if (!past) steps = new[] { day % 2 == 0 ? "verschachtelt" : "", "", "", "", "", "", "" };
                    for (int s = 0; s < steps.Length; s++) if (steps[s].Length > 0) plan.Set(row, 24 + s, s == 0 && past ? "X" : steps[s]);
                    if (past)
                    {
                        plan.Set(row, 31, k == 0 ? "x" : null);
                        if (k == 1) plan.Set(row, 31, Serial(d.AddDays(3)));
                        plan.Set(row, 32, Serial(d.AddDays(3)));
                        plan.Set(row, 33, "=WEEKNUM(Tabelle1[[#This Row],[Liefertermin abgehend]])");
                        if (ci == 1 && day > 14) plan.Set(row, 34, "x");
                        else plan.Set(row, 35, "x");
                    }
                    row++;
                }
                // Ersatzteile (ET) wie in der echten Liste: in der Versandliste Vorschau ausgeblendet
                if (day % 9 == 4)
                {
                    Formulas(plan, row, d);
                    plan.Set(row, 3, Serial(d));
                    plan.SetNumber(row, 6, order + 50);
                    plan.SetNumber(row, 7, 10);
                    plan.Set(row, 8, "Kunde B");
                    plan.Set(row, 10, day % 2 == 0 ? "ET" : "ET ");
                    plan.Set(row, 12, "Halter Außenspiegel");
                    row++;
                }
            }
            // Vorplanung wie „GH050?“ in Excel (rote Schrift, ohne Kunde)
            DateTime later = start.AddDays(70);
            Formulas(plan, row, later);
            plan.Set(row, 3, Serial(later));
            plan.Set(row, 10, "AB010?", StyleRed);
            int last = row;

            var comments = new List<Tuple<string, string, string>>
            {
                Tuple.Create("T" + FirstOrderRow(plan, 3), "Max Muster", "Terminverschiebung Wunsch Kunde"),
                Tuple.Create("N" + FirstOrderRow(plan, 1), "tc={11111111-2222-3333-4444-555555555555}", "[Kommentarthread]\n\nKommentar:\n    Farbänderung bestätigt"),
            };

            var rohbau = new Sheet();
            rohbau.Set(1, 0, "Kapazitätsplanung Rohbau");
            string[] rh = { "KW", "Produkt ", "Anzahl", "Benötigte Kapa. In (h)", "Verfügbare Stunden in (h)", "Differenz", "Urlaub Mitarbeiter", "Stunden Differnz" };
            for (int c = 0; c < rh.Length; c++) rohbau.Set(4, c, rh[c]);
            object[][] rr =
            {
                new object[] { 12, "AB010", 4, 110, "=3*38|114", null },
                new object[] { 13, "AB010", 4, 110, "=3*32|96", null },
                new object[] { 14, "BC020", 3, 137, "=96/2|48", 38 },
                new object[] { 14, "Drehsitz", 8, 24, "=E7|48", null },
                new object[] { 15, "x", "x", null, 114, null },
            };
            for (int i = 0; i < rr.Length; i++)
            {
                int r = 5 + i;
                rohbau.SetNumber(r, 0, Convert.ToDouble(rr[i][0]));
                rohbau.Set(r, 1, (string)rr[i][1]);
                if (rr[i][2] is string sx) rohbau.Set(r, 2, sx); else rohbau.SetNumber(r, 2, Convert.ToDouble(rr[i][2]));
                if (rr[i][3] != null) rohbau.SetNumber(r, 3, Convert.ToDouble(rr[i][3]));
                if (rr[i][4] is string f) { string[] p = f.Split('|'); rohbau.SetFormula(r, 4, p[0].Substring(1), double.Parse(p[1], CultureInfo.InvariantCulture)); }
                else rohbau.SetNumber(r, 4, Convert.ToDouble(rr[i][4]));
                rohbau.SetFormula(r, 5, "Tabelle13[[#This Row],[Verfügbare Stunden in (h)]]-Tabelle13[[#This Row],[Benötigte Kapa. In (h)]]", 0);
                if (rr[i][5] != null) rohbau.SetNumber(r, 6, Convert.ToDouble(rr[i][5]));
                rohbau.SetFormula(r, 7, "Tabelle13[[#This Row],[Differenz]]-Tabelle13[[#This Row],[Urlaub Mitarbeiter]]", 0);
            }
            int rohbauLast = 5 + rr.Length; // Ergebniszeile
            rohbau.SetFormula(rohbauLast, 5, "SUBTOTAL(109,Tabelle13[Differenz])", 0);

            var dropdown = new Sheet();
            string[] deps = { "Blech", "Manuelle Fertigung", "Rohbau", "Oberfläche ", "Endmontage" };
            for (int i = 0; i < deps.Length; i++) dropdown.Set(2 + i, 0, deps[i]);

            var files = new Dictionary<string, string>();
            string[] sheetNames = { "Feinplanung", "Eingelagert", "Versandliste Vorschau", "Versandliste", "Kapazitätsplanung", "Dropdown", "Rohbau" };
            files["[Content_Types].xml"] = ContentTypes(sheetNames.Length);
            files["_rels/.rels"] = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>";
            var wb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>");
            var wbRels = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            for (int i = 0; i < sheetNames.Length; i++)
            {
                wb.Append("<sheet name=\"" + X(sheetNames[i]) + "\" sheetId=\"" + (i + 1) + "\" r:id=\"rId" + (i + 1) + "\"/>");
                wbRels.Append("<Relationship Id=\"rId" + (i + 1) + "\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet" + (i + 1) + ".xml\"/>");
            }
            wb.Append("</sheets><pivotCaches><pivotCache cacheId=\"1\" r:id=\"rId20\"/></pivotCaches></workbook>");
            wbRels.Append("<Relationship Id=\"rId10\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
            wbRels.Append("<Relationship Id=\"rId11\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/sharedStrings\" Target=\"sharedStrings.xml\"/>");
            wbRels.Append("<Relationship Id=\"rId12\" Type=\"http://schemas.microsoft.com/office/2017/10/relationships/person\" Target=\"persons/person.xml\"/>");
            wbRels.Append("<Relationship Id=\"rId20\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/pivotCacheDefinition\" Target=\"pivotCache/pivotCacheDefinition1.xml\"/>");
            wbRels.Append("</Relationships>");
            files["xl/workbook.xml"] = wb.ToString();
            files["xl/_rels/workbook.xml.rels"] = wbRels.ToString();
            files["xl/styles.xml"] = Styles;

            var shared = new List<string>();
            files["xl/worksheets/sheet1.xml"] = plan.Xml(shared, true);
            files["xl/worksheets/sheet3.xml"] = new Sheet().Xml(shared, false);
            files["xl/worksheets/sheet2.xml"] = new Sheet().Xml(shared, false);
            files["xl/worksheets/sheet4.xml"] = new Sheet().Xml(shared, false);
            files["xl/worksheets/sheet5.xml"] = new Sheet().Xml(shared, false);
            files["xl/worksheets/sheet6.xml"] = dropdown.Xml(shared, false);
            files["xl/worksheets/sheet7.xml"] = rohbau.Xml(shared, false);
            files["xl/sharedStrings.xml"] = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" count=\"" + shared.Count + "\" uniqueCount=\"" + shared.Count + "\">" +
                string.Concat(shared.Select(s => "<si><t xml:space=\"preserve\">" + X(s.Replace("\n", "_x000a_")) + "</t></si>")) + "</sst>";

            // Feinplanung: Tabelle, Kommentare (alt und als Thread)
            files["xl/worksheets/_rels/sheet1.xml.rels"] = Rels(
                Tuple.Create("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/table", "../tables/table1.xml"),
                Tuple.Create("rId2", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/comments", "../comments1.xml"),
                Tuple.Create("rId3", "http://schemas.microsoft.com/office/2017/10/relationships/threadedComment", "../threadedComments/threadedComment1.xml"));
            files["xl/tables/table1.xml"] = Table("Tabelle1", "A3:AJ" + last, Headers, 0);
            files["xl/comments1.xml"] = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><comments xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><authors>" +
                string.Concat(comments.Select(c => "<author>" + X(c.Item2) + "</author>")) + "</authors><commentList>" +
                string.Concat(comments.Select((c, i) => "<comment ref=\"" + c.Item1 + "\" authorId=\"" + i + "\"><text><r><t xml:space=\"preserve\">" + X(c.Item3) + "</t></r></text></comment>")) +
                "</commentList></comments>";
            files["xl/threadedComments/threadedComment1.xml"] = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><ThreadedComments xmlns=\"http://schemas.microsoft.com/office/spreadsheetml/2018/threadedcomments\">" +
                "<threadedComment ref=\"" + comments[1].Item1 + "\" dT=\"2026-08-12T07:16:36.12\" personId=\"{AAAAAAAA-0000-0000-0000-000000000001}\" id=\"{11111111-2222-3333-4444-555555555555}\"><text>Farbänderung bestätigt</text></threadedComment></ThreadedComments>";
            files["xl/persons/person.xml"] = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><personList xmlns=\"http://schemas.microsoft.com/office/spreadsheetml/2018/threadedcomments\"><person displayName=\"Berta Beispiel\" id=\"{AAAAAAAA-0000-0000-0000-000000000001}\"/></personList>";

            // Rohbau: Tabelle mit Ergebniszeile
            files["xl/worksheets/_rels/sheet7.xml.rels"] = Rels(Tuple.Create("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/table", "../tables/table2.xml"));
            files["xl/tables/table2.xml"] = Table("Tabelle13", "A4:H" + rohbauLast, rh, 1);

            // Versandliste Vorschau: Pivot-Tabelle mit ausgeblendetem Kunden „Kunde D“, Produkt „ET“ (aber nicht „ET “) und (leer)
            files["xl/worksheets/_rels/sheet3.xml.rels"] = Rels(Tuple.Create("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/pivotTable", "../pivotTables/pivotTable1.xml"));
            files["xl/pivotTables/_rels/pivotTable1.xml.rels"] = Rels(Tuple.Create("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/pivotCacheDefinition", "../pivotCache/pivotCacheDefinition1.xml"));
            files["xl/pivotCache/pivotCacheDefinition1.xml"] = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><pivotCacheDefinition xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><cacheFields count=\"3\">" +
                "<cacheField name=\"Jahr\"><sharedItems><s v=\"2026\"/></sharedItems></cacheField>" +
                "<cacheField name=\"Kunde\"><sharedItems containsBlank=\"1\"><s v=\"Kunde A\"/><s v=\"Kunde B\"/><s v=\"Kunde C\"/><s v=\"Kunde D\"/><m/><s v=\"Kunde A \"/></sharedItems></cacheField>" +
                "<cacheField name=\"Produkt\"><sharedItems containsBlank=\"1\"><s v=\"AB010\"/><s v=\"ET\"/><s v=\"ET \"/><m/><s v=\"AB010?\"/></sharedItems></cacheField>" +
                "</cacheFields></pivotCacheDefinition>";
            files["xl/pivotTables/pivotTable1.xml"] = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><pivotTableDefinition xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" name=\"PivotTable1\"><pivotFields count=\"3\">" +
                "<pivotField><items><item x=\"0\"/></items></pivotField>" +
                "<pivotField axis=\"axisCol\"><items><item x=\"0\"/><item x=\"1\"/><item x=\"2\"/><item h=\"1\" x=\"3\"/><item h=\"1\" x=\"4\"/><item x=\"5\"/><item t=\"default\"/></items></pivotField>" +
                "<pivotField axis=\"axisCol\"><items><item x=\"0\"/><item h=\"1\" x=\"1\"/><item x=\"2\"/><item h=\"1\" x=\"3\"/><item h=\"1\" x=\"4\"/></items></pivotField>" +
                "</pivotFields></pivotTableDefinition>";

            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    foreach (KeyValuePair<string, string> f in files)
                    {
                        ZipArchiveEntry e = zip.CreateEntry(f.Key, CompressionLevel.Fastest);
                        using (var w = new StreamWriter(e.Open(), new UTF8Encoding(false))) w.Write(f.Value);
                    }
                }
                return ms.ToArray();
            }
        }

        /// <summary>Erste Excel-Zeile mit Kunde, in der Kunde nummer <paramref name="nth"/> steht (für Kommentare).</summary>
        private static int FirstOrderRow(Sheet s, int nth)
        {
            int seen = 0;
            foreach (int r in s.Rows())
            {
                if (r < 4 || s.Text(r, 8).Length == 0) continue;
                if (++seen == nth) return r;
            }
            return 4;
        }

        private static void CalendarRow(Sheet s, int row, DateTime d, int style)
        {
            Formulas(s, row, d, style);
            s.Set(row, 3, Serial(d), style);
        }

        private static void Formulas(Sheet s, int row, DateTime d, int style = 0)
        {
            s.SetFormulaText(row, 0, "\"KW \"&_xlfn.ISOWEEKNUM(D" + row + ")", "KW " + System.Globalization.ISOWeek.GetWeekOfYear(d), style);
            s.SetFormulaText(row, 1, "TEXT(D" + row + ",\"JJJJ\")", d.Year.ToString(CultureInfo.InvariantCulture), style);
            s.SetFormulaText(row, 2, "TEXT(D" + row + ",\"TTTT\")", "x", style);
        }

        private static double Serial(DateTime d) => (d - new DateTime(1899, 12, 30)).TotalDays;

        private static string X(string s) => SecurityElement.Escape(s ?? "");

        private static string Rels(params Tuple<string, string, string>[] rels) =>
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            string.Concat(rels.Select(r => "<Relationship Id=\"" + r.Item1 + "\" Type=\"" + r.Item2 + "\" Target=\"" + r.Item3 + "\"/>")) + "</Relationships>";

        private static string Table(string name, string reference, string[] columns, int totals) =>
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><table xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" id=\"1\" name=\"" + name + "\" displayName=\"" + name +
            "\" ref=\"" + reference + "\"" + (totals > 0 ? " totalsRowCount=\"" + totals + "\"" : "") + "><tableColumns count=\"" + columns.Length + "\">" +
            string.Concat(columns.Select((c, i) => "<tableColumn id=\"" + (i + 1) + "\" name=\"" + X(c.Replace("\n", "_x000a_")) + "\"/>")) + "</tableColumns></table>";

        private static string ContentTypes(int sheets)
        {
            var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
            sb.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            sb.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.ms-excel.sheet.macroEnabled.main+xml\"/>");
            for (int i = 1; i <= sheets; i++) sb.Append("<Override PartName=\"/xl/worksheets/sheet" + i + ".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            sb.Append("</Types>");
            return sb.ToString();
        }

        private const string Styles =
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
            "<fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><sz val=\"11\"/><color rgb=\"FFFF0000\"/><name val=\"Calibri\"/></font></fonts>" +
            "<fills count=\"4\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill>" +
            "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFFFFF00\"/><bgColor indexed=\"64\"/></patternFill></fill>" +
            "<fill><patternFill patternType=\"solid\"><fgColor theme=\"2\" tint=\"-0.249977111117893\"/><bgColor indexed=\"64\"/></patternFill></fill></fills>" +
            "<borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs>" +
            "<cellXfs count=\"4\"><xf fontId=\"0\" fillId=\"0\"/><xf fontId=\"1\" fillId=\"0\"/><xf fontId=\"0\" fillId=\"2\"/><xf fontId=\"0\" fillId=\"3\"/></cellXfs></styleSheet>";

        private sealed class Sheet
        {
            private readonly SortedDictionary<int, SortedDictionary<int, string>> cells = new SortedDictionary<int, SortedDictionary<int, string>>();
            private readonly Dictionary<long, string> texts = new Dictionary<long, string>();

            private void Put(int row, int col, string xmlInner, string attrs, string text)
            {
                if (!cells.TryGetValue(row, out SortedDictionary<int, string> r)) cells[row] = r = new SortedDictionary<int, string>();
                r[col] = "<c r=\"" + Ref(row, col) + "\"" + attrs + ">" + xmlInner + "</c>";
                texts[((long)row << 16) | (uint)col] = text ?? "";
            }

            public IEnumerable<int> Rows() => cells.Keys;

            public string Text(int row, int col) => texts.TryGetValue(((long)row << 16) | (uint)col, out string t) ? t : "";

            /// <summary>Text als gemeinsame Zeichenfolge (wie Excel) – markiert mit „s:“ und erst beim Schreiben nummeriert.</summary>
            public void Set(int row, int col, string text, int style = 0)
            {
                if (text == null) return;
                if (text.StartsWith("=", StringComparison.Ordinal)) { SetFormula(row, col, text.Substring(1), 0, style); return; }
                Put(row, col, "\u0001" + text + "\u0001", " t=\"s\"" + (style > 0 ? " s=\"" + style + "\"" : ""), text);
            }

            public void Set(int row, int col, double number, int style = 0) => SetNumber(row, col, number, style);

            public void SetNumber(int row, int col, double number, int style = 0) =>
                Put(row, col, "<v>" + number.ToString("R", CultureInfo.InvariantCulture) + "</v>", style > 0 ? " s=\"" + style + "\"" : "", number.ToString(CultureInfo.InvariantCulture));

            public void SetFormula(int row, int col, string formula, double value, int style = 0) =>
                Put(row, col, "<f>" + X(formula) + "</f><v>" + value.ToString("R", CultureInfo.InvariantCulture) + "</v>", style > 0 ? " s=\"" + style + "\"" : "", value.ToString(CultureInfo.InvariantCulture));

            public void SetFormulaText(int row, int col, string formula, string value, int style = 0) =>
                Put(row, col, "<f>" + X(formula) + "</f><v>" + X(value) + "</v>", " t=\"str\"" + (style > 0 ? " s=\"" + style + "\"" : ""), value);

            public string Xml(List<string> shared, bool tablePart)
            {
                var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheetData>");
                foreach (KeyValuePair<int, SortedDictionary<int, string>> r in cells)
                {
                    sb.Append("<row r=\"" + r.Key + "\">");
                    foreach (string c in r.Value.Values)
                    {
                        int a = c.IndexOf('\u0001');
                        if (a < 0) { sb.Append(c); continue; }
                        int b = c.IndexOf('\u0001', a + 1);
                        string text = c.Substring(a + 1, b - a - 1);
                        int idx = shared.IndexOf(text);
                        if (idx < 0) { shared.Add(text); idx = shared.Count - 1; }
                        sb.Append(c.Substring(0, a) + "<v>" + idx + "</v>" + c.Substring(b + 1));
                    }
                    sb.Append("</row>");
                }
                sb.Append("</sheetData>");
                if (tablePart) sb.Append("<tableParts count=\"1\"><tablePart r:id=\"rId1\"/></tableParts>");
                sb.Append("</worksheet>");
                return sb.ToString();
            }

            private static string Ref(int row, int col)
            {
                string letters = "";
                int c = col + 1;
                while (c > 0) { int m = (c - 1) % 26; letters = (char)('A' + m) + letters; c = (c - 1) / 26; }
                return letters + row;
            }
        }
    }
}
