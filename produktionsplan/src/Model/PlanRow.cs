using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Xml.Serialization;

namespace Produktionsplan.Model
{
    /// <summary>
    /// Eine Zeile der Feinplanung, so wie in der Tabelle „Tabelle1“ der Excel-Liste.
    /// Auch Zeilen ohne Auftrag (Wochenenden, freie Tage, „Inventur“, „Betriebsruhe“) sind Zeilen – wie der Kalender in Excel.
    /// Alle Textfelder werden als Attribute gespeichert; leere Felder fallen weg, damit die Datei klein bleibt.
    /// </summary>
    public class PlanRow
    {
        [XmlAttribute] public Guid Id { get; set; } = Guid.NewGuid();

        /// <summary>Reihenfolge innerhalb desselben Datums (wie die Zeilenfolge in Excel).</summary>
        [XmlAttribute] public double Sort { get; set; }

        /// <summary>Fertigstellung Endmontagedatum (ohne Trocknung) – daraus folgen KW, Jahr und Tag.</summary>
        [XmlIgnore] public DateTime? Datum { get; set; }

        [XmlAttribute("Datum"), DefaultValue("")]
        public string DatumXml
        {
            get => Dates.FormatIso(Datum);
            set => Datum = Dates.ParseIso(value);
        }

        [XmlAttribute, DefaultValue("")] public string Auftragseingang { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Rahmenvertrag { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Auftrag { get; set; } = "";

        [XmlIgnore] public decimal? Menge { get; set; }

        [XmlAttribute("Menge"), DefaultValue("")]
        public string MengeXml
        {
            get => Menge.HasValue ? Menge.Value.ToString(CultureInfo.InvariantCulture) : "";
            set => Menge = decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal d) ? d : (decimal?)null;
        }

        [XmlAttribute, DefaultValue("")] public string Kunde { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string ArtikelNr { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Produkt { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Zeichnungsnummer { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Seriennummer { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Farbe { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Ausstattung { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string DispoNr { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string MaterialRohbau { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string MaterialEndmontage { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string TerminBestaetigt { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Verschiebung1 { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Verschiebung2 { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Laufmappe { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Bemerkungen { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Bemerkungen2 { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Lasern { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Blech { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string ManuelleFertigung { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Rohbau { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Schleifen { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Beschichtung { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Endmontage { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Versand { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string LieferterminAbgehend { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Eingelagert { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Ausgeliefert { get; set; } = "";

        /// <summary>Spalten (Schlüssel, durch Komma getrennt), deren Text rot hervorgehoben ist – wie rote Schrift in Excel.</summary>
        [XmlAttribute, DefaultValue("")] public string Rot { get; set; } = "";

        /// <summary>Farbige Hinterlegung der ganzen Zeile (z. B. gelb für „Inventur“), siehe <see cref="RowColors"/>.</summary>
        [XmlAttribute, DefaultValue("")] public string Hinterlegung { get; set; } = "";

        [XmlAttribute, DefaultValue("")] public string GeaendertAm { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string GeaendertVon { get; set; } = "";

        /// <summary>Kommentare an einzelnen Zellen (wie Excel-Kommentare).</summary>
        [XmlElement("Kommentar")] public List<CellComment> Kommentare { get; set; } = new List<CellComment>();

        // ------------------------------------------------------------------
        // Berechnete Spalten (in Excel Formeln)
        // ------------------------------------------------------------------

        /// <summary>„KW 45“ – wie ="KW "&amp;ISOKALENDERWOCHE(D4).</summary>
        public string KwText => Datum.HasValue ? "KW " + Dates.IsoWeek(Datum.Value) : "";

        /// <summary>Jahr des Endmontagedatums – wie =TEXT(D4;"JJJJ").</summary>
        public string JahrText => Datum.HasValue ? Datum.Value.Year.ToString(CultureInfo.InvariantCulture) : "";

        /// <summary>„Montag“ … – wie =TEXT(D4;"TTTT").</summary>
        public string TagText => Datum.HasValue ? Dates.WeekdayName(Datum.Value) : "";

        /// <summary>
        /// Kalenderwoche des Liefertermins (abgehend). Gezählt wie die Spalte KW nach ISO/DIN; ohne Liefertermin leer.
        /// (In Excel stand hier =KALENDERWOCHE() mit amerikanischer Zählung, ohne Datum ergab das „0“.)
        /// </summary>
        public string LieferterminKwText
        {
            get
            {
                DateTime? d = Dates.ParseOrNull(LieferterminAbgehend);
                return d.HasValue ? Dates.IsoWeek(d.Value).ToString(CultureInfo.InvariantCulture) : "";
            }
        }

        public bool IsWeekend => Datum.HasValue && Dates.IsWeekend(Datum.Value);

        /// <summary>
        /// Wie die bedingte Formatierung der Spalte „Fertigstellung“ in Excel:
        /// 2 = Material für die Endmontage kommt am Endmontagetag oder später (rot),
        /// 1 = es kommt weniger als 14 Tage vorher (orange), 0 = rechtzeitig oder kein Datum.
        /// </summary>
        public int MaterialWarning
        {
            get
            {
                if (!Datum.HasValue) return 0;
                DateTime? m = Dates.ParseOrNull(MaterialEndmontage);
                if (!m.HasValue) return 0;
                if (Datum.Value <= m.Value) return 2;
                if (Datum.Value.AddDays(-13) <= m.Value) return 1;
                return 0;
            }
        }

        /// <summary>Eine Zeile mit Kunde, Produkt oder Auftrag – also keine reine Kalender- oder Hinweiszeile.</summary>
        public bool IsOrder => Kunde.Trim().Length > 0 || Auftrag.Trim().Length > 0 || (Produkt.Trim().Length > 0 && Menge.HasValue);

        public bool IsDelivered => Status.IsDone(Ausgeliefert);

        /// <summary>Hat die Zeile außer dem Datum irgendeinen Inhalt?</summary>
        public bool IsEmpty => PlanColumns.Editable.Where(c => c.Key != PlanColumns.KeyDatum).All(c => c.Get(this).Length == 0);

        /// <summary>Kurzbezeichnung für Verlauf und Rückfragen, z. B. „02.11.2026 · Tracto TR220 · TR220 068“.</summary>
        public string DisplayName
        {
            get
            {
                var parts = new List<string> { Datum.HasValue ? Dates.Format(Datum) : "ohne Datum" };
                string what = (Kunde.Trim() + " " + Produkt.Trim()).Trim();
                if (what.Length > 0) parts.Add(what);
                string sn = Seriennummer.Replace("\r", " ").Replace("\n", " ").Trim();
                if (sn.Length > 0) parts.Add(sn.Length > 40 ? sn.Substring(0, 40) + "…" : sn);
                else if (Auftrag.Trim().Length > 0) parts.Add("Auftrag " + Auftrag.Trim());
                return string.Join(" · ", parts);
            }
        }

        // ------------------------------------------------------------------
        // Rote Schrift und Kommentare
        // ------------------------------------------------------------------

        public bool IsRed(string key) => Rot.Length > 0 && Rot.Split(',').Contains(key);

        public void SetRed(string key, bool red)
        {
            var keys = new List<string>(Rot.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            keys.Remove(key);
            if (red) keys.Add(key);
            Rot = string.Join(",", PlanColumns.All.Where(c => keys.Contains(c.Key)).Select(c => c.Key));
        }

        public CellComment CommentFor(string key) => Kommentare.FirstOrDefault(c => c.Spalte == key);

        public PlanRow Clone()
        {
            var r = (PlanRow)MemberwiseClone();
            r.Kommentare = Kommentare.Select(c => c.Clone()).ToList();
            return r;
        }

        public void Normalize()
        {
            foreach (var p in typeof(PlanRow).GetProperties())
            {
                if (p.PropertyType == typeof(string) && p.CanWrite && p.GetValue(this) == null) p.SetValue(this, "");
            }
            if (Kommentare == null) Kommentare = new List<CellComment>();
            Kommentare.RemoveAll(c => c == null || string.IsNullOrWhiteSpace(c.Text));
            foreach (CellComment c in Kommentare) c.Normalize();
            if (Id == Guid.Empty) Id = Guid.NewGuid();
        }
    }

    /// <summary>Kommentar an einer Zelle der Feinplanung.</summary>
    public class CellComment
    {
        /// <summary>Spaltenschlüssel, siehe <see cref="PlanColumns"/>.</summary>
        [XmlAttribute] public string Spalte { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Autor { get; set; } = "";
        [XmlAttribute, DefaultValue("")] public string Am { get; set; } = "";
        [XmlText] public string Text { get; set; } = "";

        public CellComment Clone() => (CellComment)MemberwiseClone();

        public void Normalize()
        {
            Spalte = Spalte ?? "";
            Autor = Autor ?? "";
            Am = Am ?? "";
            Text = (Text ?? "").Replace("\r\n", "\n");
        }

        /// <summary>„Simone Kamm, 12.08.2026:\nTerminverschiebung Wunsch GH“</summary>
        public string Display
        {
            get
            {
                string head = (Autor + (Am.Length > 0 ? (Autor.Length > 0 ? ", " : "") + Am : "")).Trim();
                return head.Length > 0 ? head + ":\n" + Text : Text;
            }
        }
    }

    /// <summary>Farben für die Hinterlegung ganzer Zeilen.</summary>
    public static class RowColors
    {
        public const string None = "";
        public const string Yellow = "Gelb";
        public const string Grey = "Grau";
        public const string Green = "Grün";
        public const string Blue = "Blau";
        public const string Orange = "Orange";
        public const string Red = "Rot";

        public static readonly string[] All = { Yellow, Grey, Green, Blue, Orange, Red };

        public static string Normalize(string name)
        {
            string t = (name ?? "").Trim();
            return All.FirstOrDefault(c => string.Equals(c, t, StringComparison.OrdinalIgnoreCase)) ?? "";
        }
    }
}
