using System;
using System.Collections.Generic;
using System.Linq;

namespace Produktionsplan.Model
{
    public enum ColumnKind
    {
        /// <summary>Berechnet (KW, Jahr, Tag, Liefertermin KW, Geändert) – nicht bearbeitbar.</summary>
        Computed,
        /// <summary>Das Endmontagedatum: muss ein Datum sein.</summary>
        MainDate,
        /// <summary>Datum; wie in Excel darf auch Text drinstehen (z. B. „-“).</summary>
        Date,
        Number,
        Text,
        /// <summary>Text, der oft mehrere Zeilen hat (Ausstattung, Bemerkungen).</summary>
        LongText,
        /// <summary>Fertigungsstatus: x / in Bearbeitung / verschachtelt / FG.</summary>
        Status,
    }

    /// <summary>Eine Spalte der Feinplanung.</summary>
    public sealed class PlanColumn
    {
        internal PlanColumn(int index, string key, string header, ColumnKind kind, float excelWidth,
            Func<PlanRow, string> get, Action<PlanRow, string> set)
        {
            Index = index;
            Key = key;
            Header = header;
            Kind = kind;
            ExcelWidth = excelWidth;
            Get = get;
            SetRaw = set;
        }

        public int Index { get; }
        public string Key { get; }

        /// <summary>Überschrift wie in Excel (mit Zeilenumbrüchen).</summary>
        public string Header { get; }

        /// <summary>Überschrift für Tabelle und Ausdruck: wie <see cref="Header"/>, lange Wörter an Bindestrichen umbrochen (wie Excel).</summary>
        public string DisplayHeader { get; internal set; }

        /// <summary>Überschrift in einer Zeile (für Verlauf, Dialoge, Export).</summary>
        public string Title => string.Join(" ", Header.Split(new[] { '\n', ' ' }, StringSplitOptions.RemoveEmptyEntries));

        public ColumnKind Kind { get; }

        /// <summary>Spaltenbreite der Excel-Liste in Zeichen.</summary>
        public float ExcelWidth { get; }

        public bool Editable => Kind != ColumnKind.Computed;

        public bool IsDate => Kind == ColumnKind.Date || Kind == ColumnKind.MainDate;

        /// <summary>Anzeigetext der Zelle.</summary>
        public Func<PlanRow, string> Get { get; }

        private Action<PlanRow, string> SetRaw { get; }

        /// <summary>
        /// Bringt eine Eingabe in die gespeicherte Form: Datum → „02.11.2026“, „X“ → „x“, Zahl → „8“.
        /// Wirft <see cref="FormatException"/> mit einer verständlichen Meldung, wenn die Eingabe nicht passt.
        /// </summary>
        public string Normalize(string input)
        {
            string text = (input ?? "").Replace("\r\n", "\n").Trim();
            switch (Kind)
            {
                case ColumnKind.Computed:
                    throw new FormatException("Die Spalte „" + Title + "“ wird berechnet und kann nicht geändert werden.");
                case ColumnKind.MainDate:
                    if (text.Length == 0) return "";
                    if (Dates.TryParse(text, out DateTime d)) return Dates.Format(d);
                    throw new FormatException("Bitte ein Datum eingeben, z. B. 15.11.2026 oder 15.11.");
                case ColumnKind.Date:
                    return Dates.TryParse(text, out DateTime d2) ? Dates.Format(d2) : text;
                case ColumnKind.Number:
                    if (Numbers.TryParse(text, out decimal? n)) return Numbers.Format(n);
                    throw new FormatException("Bitte eine Zahl eingeben, z. B. 1 oder 8 (leer = keine).");
                case ColumnKind.Status:
                {
                    string s = Status.Normalize(text);
                    if (Status.Classify(s) == StatusKind.None && Dates.TryParse(s, out DateTime d3)) return Dates.Format(d3);
                    return s;
                }
                default:
                    return text;
            }
        }

        /// <summary>Setzt den Wert (vorher mit <see cref="Normalize"/> geprüft).</summary>
        public void Set(PlanRow row, string input) => SetRaw(row, Normalize(input));

        public override string ToString() => Title;
    }

    /// <summary>Die 36 Spalten der Feinplanung in der Reihenfolge der Excel-Liste, dazu „Geändert“.</summary>
    public static class PlanColumns
    {
        public const string KeyKw = "KW";
        public const string KeyJahr = "Jahr";
        public const string KeyTag = "Tag";
        public const string KeyDatum = "Datum";
        public const string KeyMenge = "Menge";
        public const string KeyKunde = "Kunde";
        public const string KeyProdukt = "Produkt";
        public const string KeySeriennummer = "Seriennummer";
        public const string KeyMaterialEndmontage = "MaterialEndmontage";
        public const string KeyLieferterminAbgehend = "LieferterminAbgehend";
        public const string KeyLieferterminKw = "LieferterminKW";
        public const string KeyEingelagert = "Eingelagert";
        public const string KeyAusgeliefert = "Ausgeliefert";
        public const string KeyGeaendert = "Geaendert";

        public static readonly IReadOnlyList<PlanColumn> All;

        public static readonly IReadOnlyList<PlanColumn> Editable;

        private static readonly Dictionary<string, PlanColumn> ByKey;

        static PlanColumns()
        {
            var list = new List<PlanColumn>();
            void Add(string key, string header, ColumnKind kind, float width, Func<PlanRow, string> get, Action<PlanRow, string> set = null) =>
                list.Add(new PlanColumn(list.Count, key, header, kind, width, get, set ?? ((r, v) => { })));

            Add(KeyKw, "KW", ColumnKind.Computed, 8.4f, r => r.KwText);
            Add(KeyJahr, "Jahr", ColumnKind.Computed, 7f, r => r.JahrText);
            Add(KeyTag, "Tag", ColumnKind.Computed, 11.1f, r => r.TagText);
            Add(KeyDatum, "Fertigstellung Endmontagedatum (ohne Trocknung)", ColumnKind.MainDate, 17f,
                r => Dates.Format(r.Datum), (r, v) => r.Datum = Dates.ParseOrNull(v));
            Add("Auftragseingang", "Auftragseingang Kunde", ColumnKind.Date, 14.5f, r => r.Auftragseingang, (r, v) => r.Auftragseingang = v);
            Add("Rahmenvertrag", "Rahmenvertrag", ColumnKind.Text, 14.5f, r => r.Rahmenvertrag, (r, v) => r.Rahmenvertrag = v);
            Add("Auftrag", "Auftrag", ColumnKind.Text, 11f, r => r.Auftrag, (r, v) => r.Auftrag = v);
            Add(KeyMenge, "Menge", ColumnKind.Number, 8.6f, r => Numbers.Format(r.Menge), (r, v) => r.Menge = Numbers.ParseOrNull(v));
            Add(KeyKunde, "Kunde", ColumnKind.Text, 10.6f, r => r.Kunde, (r, v) => r.Kunde = v);
            Add("ArtikelNr", "Artikel-Nr. Kamm", ColumnKind.Text, 10f, r => r.ArtikelNr, (r, v) => r.ArtikelNr = v);
            Add(KeyProdukt, "Produkt", ColumnKind.Text, 17.4f, r => r.Produkt, (r, v) => r.Produkt = v);
            Add("Zeichnungsnummer", "Zeichnungsnummer", ColumnKind.Text, 18f, r => r.Zeichnungsnummer, (r, v) => r.Zeichnungsnummer = v);
            Add(KeySeriennummer, "Seriennummer", ColumnKind.Text, 24f, r => r.Seriennummer, (r, v) => r.Seriennummer = v);
            Add("Farbe", "Farbe", ColumnKind.Text, 26f, r => r.Farbe, (r, v) => r.Farbe = v);
            Add("Ausstattung", "Ausstattung", ColumnKind.LongText, 40f, r => r.Ausstattung, (r, v) => r.Ausstattung = v);
            Add("DispoNr", "DISPO-Nr.\nKAMM", ColumnKind.Text, 9f, r => r.DispoNr, (r, v) => r.DispoNr = v);
            Add("MaterialRohbau", "Material-Wareneingang KAMM ROHBAU", ColumnKind.Date, 16.5f, r => r.MaterialRohbau, (r, v) => r.MaterialRohbau = v);
            Add(KeyMaterialEndmontage, "Material-Wareneingang KAMM ENDMONTAGE", ColumnKind.Date, 17.6f, r => r.MaterialEndmontage, (r, v) => r.MaterialEndmontage = v);
            Add("TerminBestaetigt", "Bestätigter Termin\nKUNDE\n(AB offen)", ColumnKind.Date, 14.9f, r => r.TerminBestaetigt, (r, v) => r.TerminBestaetigt = v);
            Add("Verschiebung1", "1. Verschiebung\nBestätigter Termin\nKUNDE", ColumnKind.Date, 14.9f, r => r.Verschiebung1, (r, v) => r.Verschiebung1 = v);
            Add("Verschiebung2", "2. Verschiebung\nBestätigter Termin\nKUNDE", ColumnKind.Date, 14.9f, r => r.Verschiebung2, (r, v) => r.Verschiebung2 = v);
            Add("Laufmappe", "Laufmappe (FG=Freigabe,\n x= LM raus)", ColumnKind.Status, 16f, r => r.Laufmappe, (r, v) => r.Laufmappe = v);
            Add("Bemerkungen", "Bemerkungen", ColumnKind.LongText, 30f, r => r.Bemerkungen, (r, v) => r.Bemerkungen = v);
            Add("Bemerkungen2", "Bemerkungen 2", ColumnKind.LongText, 30f, r => r.Bemerkungen2, (r, v) => r.Bemerkungen2 = v);
            Add("Lasern", "Lasern", ColumnKind.Status, 12f, r => r.Lasern, (r, v) => r.Lasern = v);
            Add("Blech", "Blech", ColumnKind.Status, 12f, r => r.Blech, (r, v) => r.Blech = v);
            Add("ManuelleFertigung", "Manuelle Fertigung", ColumnKind.Status, 13f, r => r.ManuelleFertigung, (r, v) => r.ManuelleFertigung = v);
            Add("Rohbau", "Rohbau", ColumnKind.Status, 12f, r => r.Rohbau, (r, v) => r.Rohbau = v);
            Add("Schleifen", "Schleifen", ColumnKind.Status, 12f, r => r.Schleifen, (r, v) => r.Schleifen = v);
            Add("Beschichtung", "Beschichtung", ColumnKind.Status, 13f, r => r.Beschichtung, (r, v) => r.Beschichtung = v);
            Add("Endmontage", "Endmontage", ColumnKind.Status, 12f, r => r.Endmontage, (r, v) => r.Endmontage = v);
            Add("Versand", "Versand", ColumnKind.Status, 11f, r => r.Versand, (r, v) => r.Versand = v);
            Add(KeyLieferterminAbgehend, "Liefertermin abgehend", ColumnKind.Date, 13f, r => r.LieferterminAbgehend, (r, v) => r.LieferterminAbgehend = v);
            Add(KeyLieferterminKw, "Liefertermin KW", ColumnKind.Computed, 9f, r => r.LieferterminKwText);
            Add(KeyEingelagert, "Eingelagert", ColumnKind.Status, 11.5f, r => r.Eingelagert, (r, v) => r.Eingelagert = v);
            Add(KeyAusgeliefert, "Ausgeliefert", ColumnKind.Status, 11.5f, r => r.Ausgeliefert, (r, v) => r.Ausgeliefert = v);
            Add(KeyGeaendert, "Geändert", ColumnKind.Computed, 16f, r => ChangedText(r));

            var display = new Dictionary<string, string>
            {
                { KeyDatum, "Fertigstellung\nEndmontage-\ndatum (ohne\nTrocknung)" },
                { "Auftragseingang", "Auftrags-\neingang\nKunde" },
                { "Rahmenvertrag", "Rahmen-\nvertrag" },
                { "ArtikelNr", "Artikel-Nr.\nKamm" },
                { "Zeichnungsnummer", "Zeichnungs-\nnummer" },
                { "MaterialRohbau", "Material-\nWareneingang\nKAMM\nROHBAU" },
                { KeyMaterialEndmontage, "Material-\nWareneingang\nKAMM\nENDMONTAGE" },
                { KeyLieferterminAbgehend, "Liefertermin\nabgehend" },
                { KeyLieferterminKw, "Liefertermin\nKW" },
                { "ManuelleFertigung", "Manuelle\nFertigung" },
            };
            foreach (PlanColumn c in list) c.DisplayHeader = display.TryGetValue(c.Key, out string h) ? h : c.Header;

            All = list;
            Editable = list.Where(c => c.Editable).ToList();
            ByKey = list.ToDictionary(c => c.Key, StringComparer.Ordinal);
        }

        /// <summary>Anzahl der Spalten aus der Excel-Liste (ohne „Geändert“).</summary>
        public const int ExcelColumnCount = 36;

        public static PlanColumn Get(string key) => key != null && ByKey.TryGetValue(key, out PlanColumn c) ? c : null;

        public static PlanColumn Index(int index) => index >= 0 && index < All.Count ? All[index] : null;

        /// <summary>Die Fertigungsschritte von Lasern bis Endmontage.</summary>
        public static readonly string[] ProductionSteps = { "Lasern", "Blech", "ManuelleFertigung", "Rohbau", "Schleifen", "Beschichtung", "Endmontage" };

        private static string ChangedText(PlanRow r)
        {
            if (r.GeaendertAm.Length == 0) return "";
            string when = DateTime.TryParse(r.GeaendertAm, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out DateTime t) ? t.ToString("dd.MM.yy HH:mm") : r.GeaendertAm;
            return r.GeaendertVon.Length > 0 ? when + " · " + r.GeaendertVon : when;
        }

        /// <summary>
        /// Welche Spalten zu einer Abteilung aus der Liste „Dropdown“ gehören (für das Hervorheben im Kopf der Feinplanung).
        /// </summary>
        public static IReadOnlyList<string> ColumnsForDepartment(string department)
        {
            string d = (department ?? "").Trim().ToLowerInvariant();
            if (d.Length == 0) return new string[0];
            if (d.StartsWith("oberfl", StringComparison.Ordinal) || d.Contains("lack") || d.Contains("beschicht")) return new[] { "Schleifen", "Beschichtung" };
            if (d.Contains("manuell")) return new[] { "ManuelleFertigung" };
            if (d.Contains("laser") || d.StartsWith("lasern", StringComparison.Ordinal)) return new[] { "Lasern" };
            var match = All.Where(c => c.Kind == ColumnKind.Status && string.Equals(c.Title, department.Trim(), StringComparison.OrdinalIgnoreCase))
                           .Select(c => c.Key).ToList();
            return match;
        }

        /// <summary>Überschrift ohne Zeilenumbrüche und doppelte Leerzeichen, zum Vergleichen mit den Excel-Überschriften.</summary>
        public static string NormalizeHeader(string header) =>
            string.Join(" ", (header ?? "").Replace("_x000a_", " ").Split(new[] { '\n', '\r', ' ', '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
    }
}
