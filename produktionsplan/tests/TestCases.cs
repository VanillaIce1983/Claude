using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Produktionsplan.Model;

namespace Produktionsplan.Tests
{
    internal static partial class Program
    {
        private static void Basics_()
        {
            Equal(1, Dates.IsoWeek(new DateTime(2026, 1, 1)), "KW 01.01.2026");
            Equal(53, Dates.IsoWeek(new DateTime(2026, 12, 31)), "KW 31.12.2026");
            Equal(53, Dates.IsoWeek(new DateTime(2027, 1, 1)), "KW 01.01.2027 (gehört zu 2026)");
            Equal(1, Dates.IsoWeek(new DateTime(2027, 1, 4)), "KW 04.01.2027");
            Equal(45, Dates.IsoWeek(new DateTime(2026, 11, 2)), "KW 02.11.2026");
            Equal(2026, Dates.IsoWeekYear(new DateTime(2027, 1, 1)), "ISO-Jahr 01.01.2027");
            Equal("Montag", Dates.WeekdayName(new DateTime(2026, 11, 2)), "Wochentag");
            Equal("Sonntag", Dates.WeekdayName(new DateTime(2026, 11, 8)), "Sonntag");
            Check(Dates.TryParse("2.11.2026", out DateTime d) && d == new DateTime(2026, 11, 2), "2.11.2026");
            Check(Dates.TryParse("02.11.26", out d) && d == new DateTime(2026, 11, 2), "02.11.26");
            Check(Dates.TryParse("15.1.", out d) && d == new DateTime(2026, 1, 15), "15.1. = dieses Jahr");
            Check(Dates.TryParse("2026-11-02", out d) && d == new DateTime(2026, 11, 2), "ISO-Datum");
            Check(!Dates.TryParse("31.02.2026", out _), "31.02. ungültig");
            Check(!Dates.TryParse("-", out _), "„-“ ist kein Datum");
            Check(!Dates.TryParse("2.11", out _), "2.11 ohne Punkt ist eine Zahl");
            Equal(new DateTime(2026, 11, 2), Dates.FromExcel(46328.5), "Excel-Datum");
            Check(Numbers.TryParse("1,5", out decimal? n) && n == 1.5m, "1,5");
            Check(Numbers.TryParse("-14", out n) && n == -14m, "negativ");
            Check(Numbers.TryParse("", out n) && n == null, "leer");
            Check(!Numbers.TryParse("x", out _), "x ist keine Zahl");
            Equal("22401025", Numbers.FromExcel("22401025"), "Auftragsnummer aus Excel");
            Equal("41,5", Numbers.FromExcel("41.5"), "Kommazahl aus Excel");
            Equal("x", Status.Normalize(" X "), "X → x");
            Equal("in Bearbeitung", Status.Normalize("IN BEARBEITUNG"), "in Bearbeitung");
            Equal(StatusKind.Released, Status.Classify("fg"), "FG");
            Equal(StatusKind.Nested, Status.Classify("Verschachtelt"), "verschachtelt");
            Equal(StatusKind.None, Status.Classify("13.08.2025"), "Datum ist kein Status");
            Check(NaturalComparer.Instance.Compare("GH050 9", "GH050 10") < 0, "natürliche Sortierung");
            Check(NaturalComparer.Instance.Compare("KW 2", "KW 10") < 0, "KW 2 vor KW 10");
            Equal("\"a;b\"", Csv.Escape("a;b"), "CSV");
        }

        private static void Columns_()
        {
            Equal(37, PlanColumns.All.Count, "36 Excel-Spalten + Geändert");
            for (int i = 0; i < SampleWorkbook.Headers.Length; i++)
                Equal(PlanColumns.NormalizeHeader(SampleWorkbook.Headers[i]), PlanColumns.NormalizeHeader(PlanColumns.All[i].Header), "Überschrift Spalte " + (i + 1));
            PlanColumn datum = PlanColumns.Get(PlanColumns.KeyDatum);
            Equal("15.11.2026", datum.Normalize("15.11."), "Datum ergänzt Jahr");
            Check(Throws(() => datum.Normalize("bald")), "Endmontagedatum muss ein Datum sein");
            PlanColumn mat = PlanColumns.Get(PlanColumns.KeyMaterialEndmontage);
            Equal("-", mat.Normalize("-"), "Text in Datumsspalte bleibt");
            Equal("03.02.2027", mat.Normalize("3.2.27"), "Datum vereinheitlicht");
            Check(Throws(() => PlanColumns.Get(PlanColumns.KeyMenge).Normalize("viele")), "Menge muss Zahl sein");
            Equal("8", PlanColumns.Get(PlanColumns.KeyMenge).Normalize("8,0"), "Menge 8");
            PlanColumn lasern = PlanColumns.Get("Lasern");
            Equal("x", lasern.Normalize("X"), "Status x");
            Equal("in Bearbeitung", lasern.Normalize("in bearbeitung"), "Status in Bearbeitung");
            Equal("13.08.2026", PlanColumns.Get("Versand").Normalize("13.8.26"), "Versand mit Datum");
            Equal("Kunde A", PlanColumns.Get(PlanColumns.KeyKunde).Normalize("Kunde A  "), "Leerzeichen am Ende weg");
            Check(Throws(() => PlanColumns.Get(PlanColumns.KeyKw).Normalize("KW 3")), "KW ist berechnet");

            var r = new PlanRow { Datum = new DateTime(2026, 11, 2), LieferterminAbgehend = "01.01.2027" };
            Equal("KW 45", r.KwText, "KW-Text");
            Equal("2026", r.JahrText, "Jahr");
            Equal("Montag", r.TagText, "Tag");
            Equal("53", r.LieferterminKwText, "Liefertermin-KW nach ISO (Excel-KALENDERWOCHE hätte 1 ergeben)");
            Equal("", new PlanRow().LieferterminKwText, "ohne Liefertermin leer statt 0");
            r.MaterialEndmontage = "02.11.2026";
            Equal(2, r.MaterialWarning, "Material am Endmontagetag = rot");
            r.MaterialEndmontage = "25.10.2026";
            Equal(1, r.MaterialWarning, "Material 8 Tage vorher = orange");
            r.MaterialEndmontage = "20.10.2026";
            Equal(1, r.MaterialWarning, "13 Tage vorher = orange");
            r.MaterialEndmontage = "19.10.2026";
            Equal(0, r.MaterialWarning, "14 Tage vorher = ok");
            r.MaterialEndmontage = "-";
            Equal(0, r.MaterialWarning, "„-“ = keine Warnung");
            CollectionEqual(new[] { "Schleifen", "Beschichtung" }, PlanColumns.ColumnsForDepartment("Oberfläche "), "Oberfläche");
            CollectionEqual(new[] { "Endmontage" }, PlanColumns.ColumnsForDepartment("Endmontage"), "Endmontage");
            CollectionEqual(new[] { "ManuelleFertigung" }, PlanColumns.ColumnsForDepartment("Manuelle Fertigung"), "Manuelle Fertigung");
            r.SetRed("Kunde", true);
            r.SetRed("Datum", true);
            Equal("Datum,Kunde", r.Rot, "rote Spalten in Spaltenreihenfolge");
            r.SetRed("Datum", false);
            Check(r.IsRed("Kunde") && !r.IsRed("Datum"), "rot wieder weg");
            Check(new PlanRow { Datum = DateTime.Today }.IsEmpty, "leere Kalenderzeile");
            Check(new PlanRow { Kunde = "X", Auftrag = "1" }.IsOrder, "Auftragszeile");
        }

        private static void Formula_()
        {
            Check(Formula.TryEvaluate("3*38", out decimal? v) && v == 114, "3*38");
            Check(Formula.TryEvaluate("=96/2", out v) && v == 48, "=96/2");
            Check(Formula.TryEvaluate("4*27,5", out v) && v == 110, "4*27,5");
            Check(Formula.TryEvaluate("(1+2)*3", out v) && v == 9, "Klammern");
            Check(Formula.TryEvaluate("114", out v) && v == 114, "Zahl");
            Check(Formula.TryEvaluate("", out v) && v == null, "leer");
            Check(!Formula.TryEvaluate("E7", out _), "Zellbezug geht nicht");
            Check(!Formula.TryEvaluate("3*", out _), "unvollständig");
            Check(!Formula.TryEvaluate("1/0", out _), "Division durch 0");
            Check(Formula.IsExpression("3*38") && !Formula.IsExpression("114") && !Formula.IsExpression("-14"), "IsExpression");
            var row = new RohbauRow { Benoetigt = "110", Verfuegbar = "3*32" };
            Equal(-14m, row.Differenz, "Differenz 96 − 110");
            row.Urlaub = "38";
            Equal(-52m, row.StundenDifferenz, "Stunden Differenz");
            Equal(114m, new RohbauRow { Produkt = "x", Anzahl = "x", Verfuegbar = "114" }.Differenz, "leer zählt 0 (wie in Excel)");
        }

        private static void Serial_()
        {
            Equal("TR220 069", PlanEdits.NextSerial("TR220 068"), "hochzählen");
            Equal("SC350 100", PlanEdits.NextSerial("SC350 099"), "mit führenden Nullen");
            Equal("GH050 638\n(Los 95)", PlanEdits.NextSerial("GH050 637\n(Los 95)"), "Los in Zeile 2 bleibt");
            Equal("Betriebsruhe", PlanEdits.NextSerial("Betriebsruhe"), "ohne Zahl unverändert");
            Check(PlanEdits.HasSerialNumber("KI070 165") && !PlanEdits.HasSerialNumber("Inventur"), "HasSerialNumber");
        }

        private static ImportResult SampleImport() => ExcelImport.Read(XlsxWorkbook.Open(SampleWorkbook.Create()));

        private static void Import_()
        {
            ImportResult res = SampleImport();
            PlanData d = res.Data;
            Console.WriteLine("  " + res.Summary.Replace("\n", "\n  "));
            Check(d.Rows.Count > 60, "Zeilen übernommen: " + d.Rows.Count);
            Equal(56, d.Rows.Where(r => r.Datum.HasValue).Select(r => r.Datum.Value).Where(x => x < new DateTime(2026, 12, 21)).Distinct().Count(), "jeder Kalendertag hat eine Zeile");
            Equal("Endmontage", res.Department, "Abteilung aus G1");
            CollectionEqual(new[] { "Blech", "Manuelle Fertigung", "Rohbau", "Oberfläche", "Endmontage" }, d.Abteilungen, "Dropdown (Leerzeichen entfernt)");
            Check(d.Rows.All(r => r.Kunde == r.Kunde.Trim()), "Kunden ohne Leerzeichen am Ende");
            Check(d.Rows.Any(r => r.Kunde == "Kunde A"), "Kunde A");
            PlanRow first = d.Sorted().First(r => r.IsOrder);
            Equal(new DateTime(2026, 10, 27), first.Datum, "erstes Endmontagedatum");
            Equal(Dates.Format(first.Datum.Value.AddDays(-60)), first.Auftragseingang, "Auftragseingang als Datum");
            Check(first.Auftrag.StartsWith("226007", StringComparison.Ordinal), "Auftragsnummer als Text: " + first.Auftrag);
            Equal(1m, first.Menge, "Menge");
            Equal("x", first.Lasern, "„X“ → „x“");
            Check(d.Rows.Any(r => r.Rohbau == "in Bearbeitung"), "„In Bearbeitung“ vereinheitlicht");
            Check(d.Rows.Any(r => Dates.TryParse(r.Versand, out _)), "Versand mit Datum");
            Check(d.Rows.Any(r => r.MaterialEndmontage == "-"), "„-“ im Materialdatum bleibt");
            Check(res.Notes.Any(n => n.Contains("ENDMONTAGE") && n.Contains("„-“")), "Hinweis auf Text im Datumsfeld");
            PlanRow inventur = d.Rows.Single(r => r.Seriennummer == "Inventur");
            Equal(RowColors.Yellow, inventur.Hinterlegung, "Inventur gelb");
            Check(d.Rows.Where(r => r.IsWeekend).All(r => r.Hinterlegung == ""), "Wochenenden ohne gespeicherte Farbe (grau kommt vom Datum)");
            Check(d.Rows.Any(r => r.IsRed("Verschiebung1")), "rote Schrift übernommen");
            PlanRow forecast = d.Rows.Single(r => r.Produkt == "AB010?");
            Check(forecast.IsRed("Produkt") && !forecast.IsOrder, "Vorplanung rot und kein Auftrag");
            Check(d.Rows.Any(r => r.Seriennummer.Contains("\n(Los")), "Zeilenumbruch in Seriennummer");
            Check(d.Rows.Any(r => r.Ausstattung == "Klimaanlage,\nLED-Arbeitsscheinwerfer"), "Zeilenumbruch in Ausstattung");
            List<CellComment> comments = d.Rows.SelectMany(r => r.Kommentare).ToList();
            Equal(2, comments.Count, "Kommentare");
            Check(comments.Any(c => c.Spalte == "Verschiebung1" && c.Autor == "Max Muster" && c.Text == "Terminverschiebung Wunsch Kunde"), "alter Kommentar");
            Check(comments.Any(c => c.Spalte == "Farbe" && c.Autor == "Berta Beispiel" && c.Text == "Farbänderung bestätigt" && c.Am == "12.08.2026 07:16"), "Kommentarthread mit Person und Datum");
            Equal(5, d.Rohbau.Count, "Rohbau ohne Ergebniszeile");
            Equal("3*38", d.Rohbau[0].Verfuegbar, "Rechnung bleibt erhalten");
            Equal(114m, d.Rohbau[0].VerfuegbarWert, "Rechnung ergibt 114");
            Equal("48", d.Rohbau[3].Verfuegbar, "Zellbezug =E7 als Wert");
            Equal("x", d.Rohbau[4].Anzahl, "Text in Anzahl");
            Equal("38", d.Rohbau[2].Urlaub, "Urlaub");
            ReportConfig vorschau = d.Report(ReportDefinition.VorschauName);
            CollectionEqual(new[] { "(Leer)", "Kunde D" }, vorschau.HiddenKunden, "ausgeblendete Kunden (Kunde A bleibt sichtbar)");
            CollectionEqual(new[] { "(Leer)", "AB010?", "ET" }, vorschau.HiddenProdukte, "„ET“ ausgeblendet, obwohl „ET “ sichtbar war");
            Check(!d.Report(ReportDefinition.VersandlisteName).HiddenProdukte.Any(), "Versandliste ohne Pivot: nichts ausgeblendet");
            Check(Throws(() => XlsxWorkbook.Open(new byte[] { 1, 2, 3 })), "keine Excel-Datei");
        }

        private static void Pivot_()
        {
            PlanData d = SampleImport().Data;
            ReportDefinition vorschau = ReportDefinition.Get(ReportDefinition.VorschauName);
            List<PlanRow> rows = Pivot.Filter(d.Rows, vorschau, d.Report(vorschau.Name), Pivot.DefaultPage(vorschau));
            Check(rows.All(r => r.JahrText == "2026"), "Jahr 2026 voreingestellt");
            Check(rows.All(r => r.Kunde != "Kunde D" && r.Produkt != "ET" && r.Kunde.Length > 0), "ausgeblendete Einträge fehlen");
            CrossTab t = Pivot.Cross(rows, PivotFields.KW, vorschau.ColumnFields);
            Equal(Pivot.Sum(rows), t.GrandTotal, "Gesamtergebnis = Summe");
            Equal(t.GrandTotal, t.RowTotals.Aggregate((decimal?)0, (a, b) => a + (b ?? 0)), "Zeilensummen");
            Equal(t.GrandTotal, t.ColumnTotals.Aggregate((decimal?)0, (a, b) => a + (b ?? 0)), "Spaltensummen");
            Check(t.RowLabels.SequenceEqual(t.RowLabels.OrderBy(l => int.Parse(l.Substring(3)))), "KW chronologisch: " + string.Join(", ", t.RowLabels));
            Check(t.Columns.Select(c => c.Keys[0]).SequenceEqual(t.Columns.Select(c => c.Keys[0]).OrderBy(x => x)), "Kunden alphabetisch");
            Check(t.Columns.Any(c => c.Keys[0] == "Kunde B" && c.Keys[1] == "BC020"), "Spalte Kunde B / BC020");

            ReportDefinition eingelagert = ReportDefinition.Get(ReportDefinition.EingelagertName);
            List<PlanRow> ein = Pivot.Filter(d.Rows, eingelagert, d.Report(eingelagert.Name), Pivot.DefaultPage(eingelagert));
            Check(ein.Count > 0 && ein.All(r => r.Eingelagert == "x" && r.Ausgeliefert == ""), "Eingelagert = x, Ausgeliefert leer");
            List<OutlineLine> lines = Pivot.Outline(ein, eingelagert.RowFields, eingelagert.Subtotals);
            Check(lines.Last().IsGrandTotal && lines.Last().Value == ein.Count, "Gesamtergebnis Eingelagert");
            Check(lines.Where(l => l.Level < 2 && !l.IsGrandTotal).All(l => l.Value == null), "ohne Teilergebnisse wie in Excel");
            Check(lines.Where(l => l.Level == 2).All(l => l.Value == 1), "Auftrag mit Menge");

            ReportDefinition kap = ReportDefinition.Get(ReportDefinition.KapazitaetName);
            ReportConfig cfg = new ReportConfig { Name = kap.Name, HiddenKunden = { "Kunde C" }, HiddenProdukte = { "(Leer)" } };
            List<PlanRow> k = Pivot.Filter(d.Rows, kap, cfg, Pivot.DefaultPage(kap));
            List<OutlineLine> kl = Pivot.Outline(k, kap.RowFields, true);
            OutlineLine kundeA = kl.First(l => l.Label == "Kunde A");
            Equal(k.Where(r => r.Kunde == "Kunde A").Sum(r => r.Menge), kundeA.Value, "Teilergebnis Kunde");
            Check(!kl.Any(l => l.Label == "Kunde C"), "Datenschnitt blendet Kunde C aus");
            List<PlanRow> skip = Pivot.Filter(d.Rows, kap, cfg, Pivot.DefaultPage(kap), skipItemField: PivotFields.Kunde);
            Check(Pivot.Items(skip, PivotFields.Kunde).Contains("Kunde C"), "Datenschnitt zeigt alle Kunden zur Auswahl");

            ReportDefinition versand = ReportDefinition.Get(ReportDefinition.VersandlisteName);
            List<PlanRow> v = Pivot.Filter(d.Rows, versand, d.Report(versand.Name), Pivot.DefaultPage(versand));
            Check(v.All(r => r.IsDelivered), "Versandliste: nur ausgeliefert");
            CrossTab vt = Pivot.Cross(v, PivotFields.LieferterminKW, versand.ColumnFields);
            Check(vt.RowLabels.All(l => int.TryParse(l, out _)), "Liefertermin-KW als Zahlen");
            Equal("(Alle)", Pivot.SelectionText(null), "(Alle)");
            Equal("(Mehrere Elemente)", Pivot.SelectionText(new HashSet<string> { "a", "b" }), "(Mehrere Elemente)");
            Equal("(Leer)", PivotFields.Value(new PlanRow(), PivotFields.Kunde), "leer = (Leer)");
            Equal("GH050 637 (Los 95)", PivotFields.Value(new PlanRow { Seriennummer = "GH050 637\n(Los 95)" }, PivotFields.Seriennummer), "Zeilenumbruch in Beschriftung");
        }

        private static string TempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "pp_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void Store_()
        {
            string dir = TempDir();
            try
            {
                var store = new DataStore(Path.Combine(dir, "produktionsplan.xml")) { UserName = "test", MachineName = "PC1" };
                PlanData data = SampleImport().Data;
                PlanRow sample = data.Rows.First(r => r.Kommentare.Count > 0);
                store.Overwrite(data);
                string xml = File.ReadAllText(store.FilePath);
                Check(!xml.Contains("Kunde=\"\""), "leere Felder werden nicht gespeichert");
                Check(xml.Contains("&#xA;"), "Zeilenumbrüche in Attributen bleiben erhalten");
                PlanData back = store.Load();
                Equal(data.Rows.Count, back.Rows.Count, "Zeilen nach dem Lesen");
                PlanRow b = back.Find(sample.Id);
                Check(b != null && b.Kommentare.Count == sample.Kommentare.Count && b.Kommentare[0].Text == sample.Kommentare[0].Text, "Kommentar gespeichert");
                Check(back.Rows.Any(r => r.Seriennummer.Contains("\n(Los")), "mehrzeiliger Text gespeichert");
                Check(back.Rows.Any(r => r.Rot.Length > 0), "rote Schrift gespeichert");
                Equal(data.Rohbau[0].Verfuegbar, back.Rohbau[0].Verfuegbar, "Rohbau-Rechnung gespeichert");
                Equal(data.Report(ReportDefinition.VorschauName).HiddenProdukte.Count, back.Report(ReportDefinition.VorschauName).HiddenProdukte.Count, "Auswertungsfilter gespeichert");

                PlanRow target = back.Sorted().First(r => r.IsOrder);
                var change = new List<CellChange> { new CellChange(target.Id, "Blech", "in bearbeitung") };
                List<CellChange> applied = null;
                store.Modify((dd, log) => applied = PlanEdits.Apply(dd, change, log, store.UserName));
                Equal(1, applied.Count, "eine Änderung");
                Equal("in Bearbeitung", store.Load().Find(target.Id).Blech, "Status gespeichert und vereinheitlicht");
                Equal("test", store.Load().Find(target.Id).GeaendertVon, "Geändert von");
                Check(File.Exists(store.LogPath) && File.ReadAllText(store.LogPath).Contains("Blech"), "Verlauf geschrieben");
                Check(File.ReadAllLines(store.LogPath)[0].Contains("Zeitpunkt;Benutzer;Rechner;Reiter;Zeile;Spalte;Alt;Neu"), "Kopfzeile Verlauf");
                Check(Directory.GetFiles(store.BackupFolder, "produktionsplan_????-??-??.xml").Length == 1, "Tagessicherung");
                Check(Directory.GetFiles(store.BackupFolder, "produktionsplan_vor_Uebernahme_*.xml").Length == 0, "noch keine Übernahme-Sicherung");
                store.Overwrite(SampleImport().Data);
                Check(Directory.GetFiles(store.BackupFolder, "produktionsplan_vor_Uebernahme_*.xml").Length == 1, "Sicherung vor Excel-Übernahme");

                // Rückgängig
                store.Modify((dd, log) => PlanEdits.Apply(dd, applied.Select(a => a.Inverse()).ToList(), log, "test"));
                Check(true, "Rückgängig ohne Fehler");

                // Fehlende Datei: nie mit leerem Stand weitermachen
                var missing = new DataStore(Path.Combine(dir, "fehlt", "produktionsplan.xml"));
                Check(Throws(() => missing.Modify((dd, log) => { })), "fehlende Datei wird nicht neu angelegt");
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        private static void Concurrency_()
        {
            string dir = TempDir();
            try
            {
                string path = Path.Combine(dir, "produktionsplan.xml");
                var office = new DataStore(path) { UserName = "buero" };
                var shop = new DataStore(path) { UserName = "werkstatt" };
                PlanData data = SampleImport().Data;
                office.Overwrite(data);
                List<PlanRow> orders = office.Load().Sorted().Where(r => r.IsOrder).Take(20).ToList();

                // Beide Rechner haben einen alten Stand im Speicher und ändern verschiedene Zellen
                office.Modify((d, log) => PlanEdits.Apply(d, new List<CellChange> { new CellChange(orders[0].Id, "Lasern", "verschachtelt") }, log, "buero"));
                shop.Modify((d, log) => PlanEdits.Apply(d, new List<CellChange> { new CellChange(orders[1].Id, "Endmontage", "x") }, log, "werkstatt"));
                PlanData now = office.Load();
                Equal("verschachtelt", now.Find(orders[0].Id).Lasern, "Änderung Büro bleibt");
                Equal("x", now.Find(orders[1].Id).Endmontage, "Änderung Werkstatt bleibt");

                // Viele gleichzeitige Änderungen von zwei Rechnern
                Parallel.For(0, 20, i =>
                {
                    DataStore s = i % 2 == 0 ? office : shop;
                    s.Modify((d, log) => PlanEdits.Apply(d, new List<CellChange> { new CellChange(orders[i].Id, "Bemerkungen2", "Test " + i) }, log, s.UserName));
                });
                now = office.Load();
                Check(Enumerable.Range(0, 20).All(i => now.Find(orders[i].Id).Bemerkungen2 == "Test " + i), "alle 20 parallelen Änderungen gespeichert");
                Check(!File.Exists(path + ".lock"), "Sperrdatei wieder weg");
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        private static void Rows_()
        {
            PlanData d = SampleImport().Data;
            List<PlanRow> sorted = d.Sorted();
            PlanRow a = sorted.First(r => r.IsOrder);
            int before = d.Rows.Count;
            PlanRow inserted = d.InsertRow(null, a);
            d.Normalize();
            sorted = d.Sorted();
            Equal(sorted.IndexOf(d.Find(a.Id)) + 1, sorted.IndexOf(d.Find(inserted.Id)), "neue Zeile direkt darunter");
            Equal(a.Datum, inserted.Datum, "gleiches Datum");
            Equal(before + 1, d.Rows.Count, "eine Zeile mehr");

            PlanRow src = sorted.First(r => r.IsOrder && r.Lasern == "x" && PlanEdits.HasSerialNumber(r.Seriennummer));
            List<PlanRow> copies = PlanEdits.Duplicate(d, src.Id, 3, true, false, new ChangeLog(), "test");
            d.Normalize();
            Equal(3, copies.Count, "drei Kopien");
            Equal(PlanEdits.NextSerial(src.Seriennummer), copies[0].Seriennummer, "Seriennummer +1");
            Equal(PlanEdits.NextSerial(PlanEdits.NextSerial(src.Seriennummer)), copies[1].Seriennummer, "Seriennummer +2");
            Check(copies.All(c => c.Lasern == "" && c.Kunde == src.Kunde && c.Datum == src.Datum), "Status nicht kopiert, Rest schon");
            sorted = d.Sorted();
            int si = sorted.FindIndex(r => r.Id == src.Id);
            Check(sorted[si + 1].Id == copies[0].Id && sorted[si + 3].Id == copies[2].Id, "Kopien in Reihenfolge darunter");

            int added = d.FillCalendar(new DateTime(2026, 10, 26), new DateTime(2027, 1, 10));
            Check(added > 0, "Kalendertage ergänzt: " + added);
            Equal(0, d.FillCalendar(new DateTime(2026, 10, 26), new DateTime(2027, 1, 10)), "zweites Mal nichts mehr");

            var changes = new List<CellChange> { new CellChange(a.Id, "Kunde", "Neuer Kunde"), new CellChange(a.Id, "Menge", "3") };
            List<CellChange> applied = PlanEdits.Apply(d, changes, new ChangeLog(), "test");
            Equal(2, applied.Count, "zwei Änderungen");
            Equal("Neuer Kunde", d.Find(a.Id).Kunde, "Kunde geändert");
            PlanEdits.Apply(d, applied.Select(c => c.Inverse()).ToList(), new ChangeLog(), "test");
            Equal(a.Kunde, d.Find(a.Id).Kunde, "Rückgängig: Kunde");
            Equal(1m, d.Find(a.Id).Menge, "Rückgängig: Menge");
            Check(Throws(() => PlanEdits.Validate(new List<CellChange> { new CellChange(a.Id, "Datum", "morgen") })), "ungültiges Datum wird abgelehnt");
            Equal(0, PlanEdits.Apply(d, new List<CellChange> { new CellChange(Guid.NewGuid(), "Kunde", "X") }, null, "t").Count, "gelöschte Zeile wird übersprungen");
        }

        private static bool Throws(Action a)
        {
            try { a(); return false; }
            catch (Exception) { return true; }
        }

        private static void CollectionEqual(IEnumerable<string> expected, IEnumerable<string> actual, string what)
        {
            Check(expected.SequenceEqual(actual), what + " – erwartet [" + string.Join(", ", expected) + "], erhalten [" + string.Join(", ", actual) + "]");
        }
    }
}
