using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Xml.Serialization;

namespace Produktionsplan.Model
{
    /// <summary>Alles, was in der Datendatei steht: die Reiter der Excel-Liste mit ihren Daten.</summary>
    [XmlRoot("Produktionsplan")]
    public class PlanData
    {
        public static readonly string[] DefaultDepartments = { "Blech", "Manuelle Fertigung", "Rohbau", "Oberfläche", "Endmontage" };

        [XmlAttribute] public int FormatVersion { get; set; } = 1;

        /// <summary>Reiter „Dropdown“: Auswahlliste der Abteilungen.</summary>
        [XmlArray("Abteilungen"), XmlArrayItem("Abteilung")]
        public List<string> Abteilungen { get; set; } = new List<string>(DefaultDepartments);

        /// <summary>Reiter „Feinplanung“.</summary>
        [XmlArray("Feinplanung"), XmlArrayItem("Zeile")]
        public List<PlanRow> Rows { get; set; } = new List<PlanRow>();

        /// <summary>Reiter „Rohbau“ (Kapazitätsplanung Rohbau).</summary>
        [XmlArray("Rohbau"), XmlArrayItem("Zeile")]
        public List<RohbauRow> Rohbau { get; set; } = new List<RohbauRow>();

        /// <summary>Welche Kunden und Produkte in den Auswertungen ausgeblendet sind (wie die Filter der Pivot-Tabellen).</summary>
        [XmlArray("Auswertungen"), XmlArrayItem("Auswertung")]
        public List<ReportConfig> Reports { get; set; } = new List<ReportConfig>();

        /// <summary>Aus welcher Excel-Datei zuletzt übernommen wurde.</summary>
        [XmlElement("Import")] public ImportInfo Import { get; set; }

        public PlanRow Find(Guid id) => Rows.FirstOrDefault(r => r.Id == id);

        public RohbauRow FindRohbau(Guid id) => Rohbau.FirstOrDefault(r => r.Id == id);

        /// <summary>Zeilen in der Reihenfolge der Excel-Liste: nach Datum, am selben Tag in der eingegebenen Reihenfolge.</summary>
        public List<PlanRow> Sorted() =>
            Rows.OrderBy(r => r.Datum.HasValue ? 0 : 1)
                .ThenBy(r => r.Datum ?? DateTime.MaxValue)
                .ThenBy(r => r.Sort)
                .ToList();

        public ReportConfig Report(string name)
        {
            ReportConfig c = Reports.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));
            if (c == null)
            {
                c = new ReportConfig { Name = name };
                Reports.Add(c);
            }
            return c;
        }

        /// <summary>
        /// Neue leere Zeile direkt hinter <paramref name="after"/> (gleiches Datum), oder als letzte Zeile des Datums.
        /// </summary>
        public PlanRow InsertRow(DateTime? date, PlanRow after)
        {
            List<PlanRow> sorted = Sorted();
            double sort;
            if (after != null)
            {
                int i = sorted.FindIndex(r => r.Id == after.Id);
                PlanRow next = i >= 0 && i + 1 < sorted.Count ? sorted[i + 1] : null;
                date = after.Datum;
                sort = next != null && next.Datum == after.Datum ? (after.Sort + next.Sort) / 2 : after.Sort + 1;
            }
            else
            {
                List<PlanRow> sameDay = sorted.Where(r => r.Datum == date).ToList();
                sort = sameDay.Count > 0 ? sameDay.Max(r => r.Sort) + 1 : (sorted.Count > 0 ? sorted.Max(r => r.Sort) + 1 : 1);
            }
            var row = new PlanRow { Datum = date, Sort = sort };
            Rows.Add(row);
            return row;
        }

        /// <summary>
        /// Legt für jeden Kalendertag zwischen <paramref name="from"/> und <paramref name="to"/>, der noch keine Zeile hat,
        /// eine leere Zeile an – wie die Kalenderzeilen der Excel-Liste. Liefert die Anzahl neuer Zeilen.
        /// </summary>
        public int FillCalendar(DateTime from, DateTime to)
        {
            var existing = new HashSet<DateTime>(Rows.Where(r => r.Datum.HasValue).Select(r => r.Datum.Value.Date));
            double sort = Rows.Count > 0 ? Rows.Max(r => r.Sort) + 1 : 1;
            int added = 0;
            for (DateTime d = from.Date; d <= to.Date; d = d.AddDays(1))
            {
                if (existing.Contains(d)) continue;
                Rows.Add(new PlanRow { Datum = d, Sort = sort++ });
                added++;
            }
            return added;
        }

        /// <summary>Repariert Dateien von Hand oder aus älteren Versionen und nummeriert die Reihenfolge neu.</summary>
        public void Normalize()
        {
            if (Abteilungen == null) Abteilungen = new List<string>();
            Abteilungen = Abteilungen.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim())
                                     .Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
            if (Rows == null) Rows = new List<PlanRow>();
            if (Rohbau == null) Rohbau = new List<RohbauRow>();
            if (Reports == null) Reports = new List<ReportConfig>();
            Rows.RemoveAll(r => r == null);
            Rohbau.RemoveAll(r => r == null);
            Reports.RemoveAll(r => r == null || string.IsNullOrWhiteSpace(r.Name));

            var seen = new HashSet<Guid>();
            foreach (PlanRow r in Rows)
            {
                r.Normalize();
                if (!seen.Add(r.Id)) { r.Id = Guid.NewGuid(); seen.Add(r.Id); }
            }
            int n = 1;
            foreach (PlanRow r in Sorted()) r.Sort = n++;

            seen.Clear();
            n = 1;
            foreach (RohbauRow r in Rohbau.OrderBy(x => x.Sort).ToList())
            {
                r.Normalize();
                if (!seen.Add(r.Id)) { r.Id = Guid.NewGuid(); seen.Add(r.Id); }
                r.Sort = n++;
            }
            Rohbau = Rohbau.OrderBy(x => x.Sort).ToList();
            foreach (ReportConfig c in Reports) c.Normalize();
        }

        /// <summary>Alle vorkommenden Werte einer Spalte (für Vorschläge beim Tippen).</summary>
        public List<string> DistinctValues(PlanColumn column, int max = 400) =>
            Rows.Select(r => column.Get(r).Trim())
                .Where(v => v.Length > 0 && v.IndexOf('\n') < 0)
                .GroupBy(v => v, StringComparer.CurrentCultureIgnoreCase)
                .OrderByDescending(g => g.Count())
                .Take(max)
                .Select(g => g.Key)
                .OrderBy(v => v, NaturalComparer.Instance)
                .ToList();
    }

    /// <summary>Eine Zeile des Reiters „Rohbau“ (Tabelle „Kapazitätsplanung Rohbau“).</summary>
    public class RohbauRow
    {
        [XmlAttribute] public Guid Id { get; set; } = Guid.NewGuid();
        [XmlAttribute] public double Sort { get; set; }
        [XmlAttribute, DefaultValue("")] public string KW { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Produkt { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Anzahl { get; set; } = "";

        /// <summary>Benötigte Kapazität in Stunden. Wie in Excel ist auch eine Rechnung erlaubt („4*27,5“).</summary>
        [XmlAttribute, DefaultValue("")] public string Benoetigt { get; set; } = "";

        /// <summary>Verfügbare Stunden, z. B. „3*38“ (3 Mitarbeiter × 38 h).</summary>
        [XmlAttribute, DefaultValue("")] public string Verfuegbar { get; set; } = "";

        [XmlAttribute, DefaultValue("")] public string Urlaub { get; set; } = "";

        public decimal? BenoetigtWert => Value(Benoetigt);
        public decimal? VerfuegbarWert => Value(Verfuegbar);
        public decimal? UrlaubWert => Value(Urlaub);

        /// <summary>Differenz = Verfügbare Stunden − Benötigte Kapa. (leer zählt als 0, wie in Excel).</summary>
        public decimal Differenz => (VerfuegbarWert ?? 0) - (BenoetigtWert ?? 0);

        /// <summary>Stunden Differenz = Differenz − Urlaub Mitarbeiter.</summary>
        public decimal StundenDifferenz => Differenz - (UrlaubWert ?? 0);

        private static decimal? Value(string text) => Formula.TryEvaluate(text, out decimal? v) ? v : null;

        public RohbauRow Clone() => (RohbauRow)MemberwiseClone();

        public void Normalize()
        {
            KW = KW ?? ""; Produkt = Produkt ?? ""; Anzahl = Anzahl ?? "";
            Benoetigt = Benoetigt ?? ""; Verfuegbar = Verfuegbar ?? ""; Urlaub = Urlaub ?? "";
            if (Id == Guid.Empty) Id = Guid.NewGuid();
        }
    }

    /// <summary>Gespeicherte Einstellungen einer Auswertung (ausgeblendete Kunden und Produkte).</summary>
    public class ReportConfig
    {
        [XmlAttribute] public string Name { get; set; } = "";

        [XmlArray("AusgeblendeteKunden"), XmlArrayItem("Wert")]
        public List<string> HiddenKunden { get; set; } = new List<string>();

        [XmlArray("AusgeblendeteProdukte"), XmlArrayItem("Wert")]
        public List<string> HiddenProdukte { get; set; } = new List<string>();

        public List<string> Hidden(string field) => field == PivotFields.Kunde ? HiddenKunden : HiddenProdukte;

        public void Normalize()
        {
            HiddenKunden = Clean(HiddenKunden);
            HiddenProdukte = Clean(HiddenProdukte);
        }

        private static List<string> Clean(List<string> list) =>
            (list ?? new List<string>()).Where(v => v != null).Select(v => v.Trim()).Where(v => v.Length > 0)
                .Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(v => v, NaturalComparer.Instance).ToList();
    }

    public class ImportInfo
    {
        [XmlAttribute] public string Datei { get; set; } = "";
        [XmlAttribute] public string Am { get; set; } = "";
        [XmlAttribute] public string Von { get; set; } = "";
    }
}
