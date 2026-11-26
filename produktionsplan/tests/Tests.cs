using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Produktionsplan.Model;

namespace Produktionsplan.Tests
{
    internal static partial class Program
    {
        private static int failures;
        private static int checks;

        private static void Check(bool condition, string what)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("  FEHLER: " + what);
        }

        private static void Equal<T>(T expected, T actual, string what)
        {
            Check(EqualityComparer<T>.Default.Equals(expected, actual), what + " – erwartet „" + expected + "“, erhalten „" + actual + "“");
        }

        private static int Main(string[] args)
        {
            // dotnet run -- --pruefe <Produktionsplan.xlsm>: echte Excel-Datei übernehmen und die Auswertungen ausgeben
            if (args.Length >= 2 && args[0] == "--pruefe") return CheckRealFile(args[1]);

            Dates.Today = () => new DateTime(2026, 11, 26);
            Run("Datum, Kalenderwoche, Zahlen", Basics_);
            Run("Spalten: Eingaben prüfen und vereinheitlichen", Columns_);
            Run("Rechnungen im Reiter Rohbau", Formula_);
            Run("Seriennummern hochzählen", Serial_);
            Run("Excel-Übernahme (Beispieldatei)", Import_);
            Run("Auswertungen wie die Pivot-Tabellen", Pivot_);
            Run("Speichern, Sicherung, Verlauf", Store_);
            Run("Zwei Rechner gleichzeitig", Concurrency_);
            Run("Zeilen einfügen, kopieren, Kalender", Rows_);

            if (args.Length >= 2 && args[0] == "--beispiel")
            {
                File.WriteAllBytes(args[1], SampleWorkbook.Create(DateTime.Today.AddDays(-21)));
                Console.WriteLine("Beispieldatei geschrieben: " + Path.GetFullPath(args[1]));
            }
            Console.WriteLine();
            Console.WriteLine(failures == 0 ? $"Alle {checks} Prüfungen bestanden." : $"{failures} von {checks} Prüfungen fehlgeschlagen.");
            return failures == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            Console.WriteLine("• " + name);
            try { test(); }
            catch (Exception ex) { failures++; Console.WriteLine("  AUSNAHME: " + ex); }
        }

        /// <summary>Entwicklerhilfe: echte Datei übernehmen und mit den Werten der Excel-Pivot-Tabellen vergleichen.</summary>
        private static int CheckRealFile(string path)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            ImportResult res = ExcelImport.Read(path);
            Console.WriteLine("Übernahme in " + sw.ElapsedMilliseconds + " ms");
            Console.WriteLine(res.Summary);
            Console.WriteLine("Abteilung: " + res.Department);
            foreach (string n in res.Notes) Console.WriteLine("Hinweis: " + n);
            PlanData d = res.Data;
            Console.WriteLine("Rote Zellen: " + d.Rows.Sum(r => r.Rot.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Length) +
                              " · Hinterlegt: " + string.Join(", ", d.Rows.Where(r => r.Hinterlegung.Length > 0).GroupBy(r => r.Hinterlegung).Select(g => g.Key + " " + g.Count())));
            foreach (PlanRow r in d.Rows.Where(x => x.Kommentare.Count > 0))
                foreach (CellComment c in r.Kommentare)
                    Console.WriteLine("Kommentar " + r.DisplayName + " [" + c.Spalte + "] " + c.Display.Replace("\n", " ⏎ "));
            Dates.Today = () => new DateTime(2026, 11, 2);
            foreach (ReportDefinition def in ReportDefinition.All)
            {
                List<PlanRow> rows = Pivot.Filter(d.Rows, def, d.Report(def.Name), Pivot.DefaultPage(def));
                Console.WriteLine();
                Console.WriteLine("== " + def.Name + ": " + rows.Count + " Zeilen, Summe " + Numbers.Format(Pivot.Sum(rows)) +
                                  " · ausgeblendet Kunden: " + string.Join(", ", d.Report(def.Name).HiddenKunden) +
                                  " · Produkte: " + string.Join(", ", d.Report(def.Name).HiddenProdukte));
                if (def.Layout == ReportLayout.Outline)
                {
                    foreach (OutlineLine l in Pivot.Outline(rows, def.RowFields, def.Subtotals).Take(14))
                        Console.WriteLine(new string(' ', l.Level * 2) + l.Label + "  " + Numbers.Format(l.Value));
                }
                else
                {
                    CrossTab t = Pivot.Cross(rows, def.RowFields[0], def.ColumnFields);
                    Console.WriteLine("Spalten: " + string.Join(" | ", t.Columns.Select(c => string.Join("/", c.Keys))));
                    for (int i = 0; i < t.RowLabels.Count; i++)
                        Console.Write(t.RowLabels[i] + "=" + Numbers.Format(t.RowTotals[i]) + "  ");
                    Console.WriteLine();
                    Console.WriteLine("Gesamt " + Numbers.Format(t.GrandTotal));
                }
            }
            // Speichern und wieder lesen
            string tmp = Path.Combine(Path.GetTempPath(), "pp_check_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            var store = new DataStore(Path.Combine(tmp, "produktionsplan.xml"));
            sw.Restart();
            store.Overwrite(d);
            long write = sw.ElapsedMilliseconds;
            sw.Restart();
            PlanData back = store.Load();
            Console.WriteLine();
            Console.WriteLine("Datei: " + new FileInfo(store.FilePath).Length / 1024 + " KB, schreiben " + write + " ms, lesen " + sw.ElapsedMilliseconds + " ms, Zeilen " + back.Rows.Count);
            Directory.Delete(tmp, true);
            return 0;
        }
    }
}
