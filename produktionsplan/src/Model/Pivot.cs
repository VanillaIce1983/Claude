using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Produktionsplan.Model
{
    /// <summary>Die Felder, nach denen die Auswertungen (früher Pivot-Tabellen) gruppieren und filtern.</summary>
    public static class PivotFields
    {
        public const string Jahr = "Jahr";
        public const string KW = "KW";
        public const string LieferterminKW = "LieferterminKW";
        public const string Kunde = "Kunde";
        public const string Produkt = "Produkt";
        public const string Seriennummer = "Seriennummer";
        public const string Auftrag = "Auftrag";
        public const string Eingelagert = "Eingelagert";
        public const string Ausgeliefert = "Ausgeliefert";

        /// <summary>Wie Excel ein leeres Feld in Pivot-Tabellen nennt.</summary>
        public const string Empty = "(Leer)";

        public static string Caption(string field)
        {
            switch (field)
            {
                case LieferterminKW: return "Liefertermin KW";
                default: return field;
            }
        }

        /// <summary>Wert einer Zeile für die Auswertung: ohne Zeilenumbrüche und Leerzeichen am Rand, leer = „(Leer)“.</summary>
        public static string Value(PlanRow r, string field)
        {
            string raw;
            switch (field)
            {
                case Jahr: raw = r.JahrText; break;
                case KW: raw = r.KwText; break;
                case LieferterminKW: raw = r.LieferterminKwText; break;
                case Kunde: raw = r.Kunde; break;
                case Produkt: raw = r.Produkt; break;
                case Seriennummer: raw = r.Seriennummer; break;
                case Auftrag: raw = r.Auftrag; break;
                case Eingelagert: raw = Status.Normalize(r.Eingelagert); break;
                case Ausgeliefert: raw = Status.Normalize(r.Ausgeliefert); break;
                default: throw new ArgumentException("Unbekanntes Feld: " + field);
            }
            string label = Clean(raw);
            return label.Length == 0 ? Empty : label;
        }

        public static string Clean(string raw) =>
            string.Join(" ", (raw ?? "").Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries));

        public static readonly StringComparer Comparer = StringComparer.CurrentCultureIgnoreCase;

        /// <summary>Reihenfolge der Einträge: Kalenderwochen nach Datum, Zahlen als Zahlen, sonst alphabetisch; „(Leer)“ ans Ende.</summary>
        public static List<string> Order(string field, IEnumerable<PlanRow> rows, IEnumerable<string> labels)
        {
            List<string> list = labels.Distinct(Comparer).ToList();
            if (field == KW)
            {
                // Kalenderwochen chronologisch (über den Jahreswechsel hinweg nach dem ersten Datum)
                var first = new Dictionary<string, DateTime>(Comparer);
                foreach (PlanRow r in rows)
                {
                    if (!r.Datum.HasValue) continue;
                    string k = Value(r, field);
                    if (!first.TryGetValue(k, out DateTime d) || r.Datum.Value < d) first[k] = r.Datum.Value;
                }
                return list.OrderBy(l => l == Empty ? 1 : 0)
                           .ThenBy(l => first.TryGetValue(l, out DateTime d) ? d : DateTime.MaxValue)
                           .ThenBy(l => l, NaturalComparer.Instance).ToList();
            }
            return list.OrderBy(l => l == Empty ? 1 : 0).ThenBy(l => l, NaturalComparer.Instance).ToList();
        }
    }

    public enum ReportLayout
    {
        /// <summary>Zeilenbeschriftungen untereinander eingerückt (Eingelagert, Kapazitätsplanung).</summary>
        Outline,
        /// <summary>Kreuztabelle: KW in den Zeilen, Kunde/Produkt in den Spalten (Versandlisten).</summary>
        CrossTab,
    }

    /// <summary>Seitenfeld (Berichtsfilter) über der Pivot-Tabelle, z. B. „Jahr (Alle)“.</summary>
    public sealed class PageField
    {
        public PageField(string field, Func<string[]> defaultSelection = null)
        {
            Field = field;
            DefaultSelection = defaultSelection ?? (() => null);
        }

        public string Field { get; }

        /// <summary>Voreinstellung; null = (Alle).</summary>
        public Func<string[]> DefaultSelection { get; }
    }

    /// <summary>Aufbau einer Auswertung – entspricht einer Pivot-Tabelle der Excel-Liste.</summary>
    public sealed class ReportDefinition
    {
        public string Name { get; set; }
        public ReportLayout Layout { get; set; }
        public string[] RowFields { get; set; } = new string[0];
        public string[] ColumnFields { get; set; } = new string[0];
        public PageField[] PageFields { get; set; } = new PageField[0];

        /// <summary>Felder, deren Einträge sich ausblenden lassen (gespeichert in <see cref="ReportConfig"/>).</summary>
        public string[] ItemFilterFields { get; set; } = new string[0];

        /// <summary>Teilergebnisse auf den oberen Ebenen anzeigen.</summary>
        public bool Subtotals { get; set; }

        /// <summary>Datenschnitte (Kunde, Produkt) statt Auswahl-Knöpfen.</summary>
        public bool Slicers { get; set; }

        /// <summary>Diagramme unter der Tabelle (Versandliste).</summary>
        public bool Charts { get; set; }

        public string Hint { get; set; } = "";

        public const string EingelagertName = "Eingelagert";
        public const string VorschauName = "Versandliste Vorschau";
        public const string VersandlisteName = "Versandliste";
        public const string KapazitaetName = "Kapazitätsplanung";

        private static string[] CurrentYear() => new[] { Dates.Today().Year.ToString(CultureInfo.InvariantCulture) };

        /// <summary>Die vier Pivot-Tabellen der Excel-Liste.</summary>
        public static readonly ReportDefinition[] All =
        {
            new ReportDefinition
            {
                Name = EingelagertName,
                Layout = ReportLayout.Outline,
                RowFields = new[] { PivotFields.Produkt, PivotFields.Seriennummer, PivotFields.Auftrag },
                PageFields = new[]
                {
                    new PageField(PivotFields.Eingelagert, () => new[] { Status.Done }),
                    new PageField(PivotFields.Ausgeliefert, () => new[] { PivotFields.Empty }),
                },
                Hint = "Fertige Kabinen im Lager, noch nicht ausgeliefert (Eingelagert = x, Ausgeliefert leer).",
            },
            new ReportDefinition
            {
                Name = VorschauName,
                Layout = ReportLayout.CrossTab,
                RowFields = new[] { PivotFields.KW },
                ColumnFields = new[] { PivotFields.Kunde, PivotFields.Produkt },
                PageFields = new[] { new PageField(PivotFields.Jahr, CurrentYear) },
                ItemFilterFields = new[] { PivotFields.Kunde, PivotFields.Produkt },
                Hint = "Menge je KW der Endmontage (Spalte KW der Feinplanung), nach Kunde und Produkt.",
            },
            new ReportDefinition
            {
                Name = VersandlisteName,
                Layout = ReportLayout.CrossTab,
                RowFields = new[] { PivotFields.LieferterminKW },
                ColumnFields = new[] { PivotFields.Kunde, PivotFields.Produkt },
                PageFields = new[]
                {
                    new PageField(PivotFields.Jahr, CurrentYear),
                    new PageField(PivotFields.Ausgeliefert, () => new[] { Status.Done }),
                    new PageField(PivotFields.Seriennummer),
                },
                ItemFilterFields = new[] { PivotFields.Kunde, PivotFields.Produkt },
                Charts = true,
                Hint = "Ausgelieferte Menge je Liefertermin-KW, nach Kunde und Produkt.",
            },
            new ReportDefinition
            {
                Name = KapazitaetName,
                Layout = ReportLayout.Outline,
                RowFields = new[] { PivotFields.Kunde, PivotFields.Produkt },
                PageFields = new[] { new PageField(PivotFields.Jahr), new PageField(PivotFields.Ausgeliefert) },
                ItemFilterFields = new[] { PivotFields.Kunde, PivotFields.Produkt },
                Subtotals = true,
                Slicers = true,
                Hint = "Menge je Kunde und Produkt. Mit den Datenschnitten Kunden und Produkte auswählen.",
            },
        };

        public static ReportDefinition Get(string name) => All.FirstOrDefault(r => r.Name == name);
    }

    /// <summary>Eine Zeile einer Auswertung in Gliederungsform.</summary>
    public sealed class OutlineLine
    {
        public string Label { get; set; }
        public int Level { get; set; }
        public decimal? Value { get; set; }
        public bool IsGrandTotal { get; set; }
        public bool HasChildren { get; set; }
    }

    public sealed class CrossColumn
    {
        public CrossColumn(string[] keys) { Keys = keys; }
        public string[] Keys { get; }
    }

    /// <summary>Kreuztabelle mit Gesamtergebnissen.</summary>
    public sealed class CrossTab
    {
        public string RowCaption { get; set; }
        public List<string> RowLabels { get; } = new List<string>();
        public List<CrossColumn> Columns { get; } = new List<CrossColumn>();
        public decimal?[,] Values { get; set; }
        public decimal?[] RowTotals { get; set; }
        public decimal?[] ColumnTotals { get; set; }
        public decimal? GrandTotal { get; set; }
    }

    /// <summary>Rechnet die Auswertungen aus – wie „Summe von Menge“ in den Pivot-Tabellen.</summary>
    public static class Pivot
    {
        /// <summary>Gewählte Einträge je Seitenfeld; fehlt ein Feld oder ist es null, gilt (Alle).</summary>
        public static Dictionary<string, HashSet<string>> DefaultPage(ReportDefinition def)
        {
            var page = new Dictionary<string, HashSet<string>>();
            foreach (PageField p in def.PageFields)
            {
                string[] sel = p.DefaultSelection();
                page[p.Field] = sel == null ? null : new HashSet<string>(sel, PivotFields.Comparer);
            }
            return page;
        }

        /// <summary>Zeilen, die durch die Seitenfelder und die ausgeblendeten Kunden/Produkte kommen.</summary>
        public static List<PlanRow> Filter(IEnumerable<PlanRow> rows, ReportDefinition def, ReportConfig config,
            IDictionary<string, HashSet<string>> page, string skipItemField = null)
        {
            var hidden = new Dictionary<string, HashSet<string>>();
            foreach (string f in def.ItemFilterFields)
            {
                if (f == skipItemField) continue;
                List<string> h = config?.Hidden(f) ?? new List<string>();
                if (h.Count > 0) hidden[f] = new HashSet<string>(h, PivotFields.Comparer);
            }
            var result = new List<PlanRow>();
            foreach (PlanRow r in rows)
            {
                bool ok = true;
                if (page != null)
                {
                    foreach (KeyValuePair<string, HashSet<string>> p in page)
                    {
                        if (p.Value == null) continue;
                        if (!p.Value.Contains(PivotFields.Value(r, p.Key))) { ok = false; break; }
                    }
                }
                if (!ok) continue;
                foreach (KeyValuePair<string, HashSet<string>> h in hidden)
                {
                    if (h.Value.Contains(PivotFields.Value(r, h.Key))) { ok = false; break; }
                }
                if (ok) result.Add(r);
            }
            return result;
        }

        /// <summary>Alle Einträge eines Feldes (für Seitenfelder und Datenschnitte).</summary>
        public static List<string> Items(IEnumerable<PlanRow> rows, string field)
        {
            List<PlanRow> list = rows as List<PlanRow> ?? rows.ToList();
            return PivotFields.Order(field, list, list.Select(r => PivotFields.Value(r, field)));
        }

        private static decimal? Add(decimal? a, decimal? b) => !a.HasValue ? b : !b.HasValue ? a : a.Value + b.Value;

        public static decimal? Sum(IEnumerable<PlanRow> rows)
        {
            decimal? s = null;
            foreach (PlanRow r in rows) s = Add(s, r.Menge);
            return s;
        }

        /// <summary>Gliederung: Produkt → Seriennummer → Auftrag usw., mit Gesamtergebnis am Ende.</summary>
        public static List<OutlineLine> Outline(List<PlanRow> rows, string[] fields, bool subtotals)
        {
            var lines = new List<OutlineLine>();
            AddLevel(lines, rows, fields, 0, subtotals);
            lines.Add(new OutlineLine { Label = "Gesamtergebnis", Level = 0, Value = Sum(rows), IsGrandTotal = true });
            return lines;
        }

        private static void AddLevel(List<OutlineLine> lines, List<PlanRow> rows, string[] fields, int level, bool subtotals)
        {
            string field = fields[level];
            bool leaf = level == fields.Length - 1;
            var groups = rows.GroupBy(r => PivotFields.Value(r, field), PivotFields.Comparer).ToDictionary(g => g.Key, g => g.ToList(), PivotFields.Comparer);
            foreach (string label in PivotFields.Order(field, rows, groups.Keys))
            {
                List<PlanRow> g = groups[label];
                lines.Add(new OutlineLine
                {
                    Label = label,
                    Level = level,
                    Value = leaf || subtotals ? Sum(g) : null,
                    HasChildren = !leaf,
                });
                if (!leaf) AddLevel(lines, g, fields, level + 1, subtotals);
            }
        }

        /// <summary>Kreuztabelle: Zeilen nach <paramref name="rowField"/>, Spalten nach Kunde und Produkt.</summary>
        public static CrossTab Cross(List<PlanRow> rows, string rowField, string[] columnFields)
        {
            var tab = new CrossTab { RowCaption = PivotFields.Caption(rowField) };
            tab.RowLabels.AddRange(PivotFields.Order(rowField, rows, rows.Select(r => PivotFields.Value(r, rowField))));

            // Spalten hierarchisch sortiert: erst Kunde, darin Produkt
            var colKeys = new List<string[]>();
            void Collect(List<PlanRow> subset, int level, string[] prefix)
            {
                string f = columnFields[level];
                var groups = subset.GroupBy(r => PivotFields.Value(r, f), PivotFields.Comparer).ToDictionary(g => g.Key, g => g.ToList(), PivotFields.Comparer);
                foreach (string label in PivotFields.Order(f, subset, groups.Keys))
                {
                    string[] keys = prefix.Concat(new[] { label }).ToArray();
                    if (level == columnFields.Length - 1) colKeys.Add(keys);
                    else Collect(groups[label], level + 1, keys);
                }
            }
            if (columnFields.Length > 0 && rows.Count > 0) Collect(rows, 0, new string[0]);
            foreach (string[] k in colKeys) tab.Columns.Add(new CrossColumn(k));

            var rowIndex = new Dictionary<string, int>(PivotFields.Comparer);
            for (int i = 0; i < tab.RowLabels.Count; i++) rowIndex[tab.RowLabels[i]] = i;
            var colIndex = new Dictionary<string, int>(PivotFields.Comparer);
            for (int j = 0; j < colKeys.Count; j++) colIndex[string.Join("\u0001", colKeys[j])] = j;

            tab.Values = new decimal?[tab.RowLabels.Count, colKeys.Count];
            tab.RowTotals = new decimal?[tab.RowLabels.Count];
            tab.ColumnTotals = new decimal?[colKeys.Count];
            foreach (PlanRow r in rows)
            {
                int i = rowIndex[PivotFields.Value(r, rowField)];
                int j = colIndex[string.Join("\u0001", columnFields.Select(f => PivotFields.Value(r, f)))];
                tab.Values[i, j] = Add(tab.Values[i, j], r.Menge);
                tab.RowTotals[i] = Add(tab.RowTotals[i], r.Menge);
                tab.ColumnTotals[j] = Add(tab.ColumnTotals[j], r.Menge);
                tab.GrandTotal = Add(tab.GrandTotal, r.Menge);
            }
            return tab;
        }

        /// <summary>Text für ein Seitenfeld wie in Excel: „(Alle)“, „x“, „(Mehrere Elemente)“.</summary>
        public static string SelectionText(HashSet<string> selection)
        {
            if (selection == null) return "(Alle)";
            if (selection.Count == 1) return selection.First();
            if (selection.Count == 0) return "(keine)";
            return "(Mehrere Elemente)";
        }
    }
}
