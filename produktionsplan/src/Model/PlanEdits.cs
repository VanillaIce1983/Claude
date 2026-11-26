using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Produktionsplan.Model
{
    /// <summary>Eine Zelländerung in der Feinplanung (auch für „Rückgängig“).</summary>
    public sealed class CellChange
    {
        public CellChange(Guid rowId, string key, string newValue)
        {
            RowId = rowId;
            Key = key;
            NewValue = newValue ?? "";
        }

        public Guid RowId { get; }
        public string Key { get; }
        public string NewValue { get; }

        /// <summary>Wert vor der Änderung (nach dem Speichern gesetzt).</summary>
        public string OldValue { get; internal set; } = "";

        public CellChange Inverse() => new CellChange(RowId, Key, OldValue) { OldValue = NewValue };
    }

    /// <summary>Änderungen an der Feinplanung, alle über dieselben Regeln (prüfen, vereinheitlichen, protokollieren).</summary>
    public static class PlanEdits
    {
        public const string Sheet = "Feinplanung";

        /// <summary>
        /// Prüft alle Eingaben vorab (wirft <see cref="FormatException"/> mit Spaltenname), damit nichts halb gespeichert wird.
        /// </summary>
        public static void Validate(IEnumerable<CellChange> changes)
        {
            foreach (CellChange c in changes)
            {
                PlanColumn col = PlanColumns.Get(c.Key) ?? throw new FormatException("Unbekannte Spalte: " + c.Key);
                try { col.Normalize(c.NewValue); }
                catch (FormatException ex) { throw new FormatException("„" + col.Title + "“: " + ex.Message, ex); }
            }
        }

        /// <summary>
        /// Wendet die Änderungen auf den (frisch geladenen) Stand an und liefert die tatsächlich geänderten Zellen
        /// mit ihrem alten Wert. Zeilen, die inzwischen gelöscht wurden, werden übersprungen.
        /// </summary>
        public static List<CellChange> Apply(PlanData data, IEnumerable<CellChange> changes, ChangeLog log, string user)
        {
            var applied = new List<CellChange>();
            string now = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
            foreach (CellChange c in changes)
            {
                PlanRow row = data.Find(c.RowId);
                PlanColumn col = PlanColumns.Get(c.Key);
                if (row == null || col == null || !col.Editable) continue;
                string before = col.Get(row);
                string name = row.DisplayName;
                col.Set(row, c.NewValue);
                string after = col.Get(row);
                if (before == after) continue;
                row.GeaendertAm = now;
                row.GeaendertVon = user ?? "";
                log?.Add(Sheet, name, col.Title, before, after);
                applied.Add(new CellChange(c.RowId, c.Key, after) { OldValue = before });
            }
            return applied;
        }

        /// <summary>Kopien einer Zeile direkt darunter. Seriennummern wie „TR220 068“ werden auf Wunsch hochgezählt.</summary>
        public static List<PlanRow> Duplicate(PlanData data, Guid rowId, int count, bool countUpSerial, bool copyStatus, ChangeLog log, string user)
        {
            var created = new List<PlanRow>();
            PlanRow source = data.Find(rowId);
            if (source == null || count < 1) return created;
            PlanRow after = source;
            string serial = source.Seriennummer;
            string now = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
            for (int i = 0; i < count; i++)
            {
                PlanRow copy = source.Clone();
                copy.Id = Guid.NewGuid();
                copy.Kommentare.Clear();
                if (countUpSerial) serial = NextSerial(serial);
                copy.Seriennummer = countUpSerial ? serial : source.Seriennummer;
                if (!copyStatus)
                {
                    foreach (PlanColumn col in PlanColumns.All.Where(c => c.Kind == ColumnKind.Status)) col.Set(copy, "");
                    copy.LieferterminAbgehend = "";
                }
                PlanRow slot = data.InsertRow(after.Datum, after);
                data.Rows.Remove(slot);
                copy.Sort = slot.Sort;
                copy.GeaendertAm = now;
                copy.GeaendertVon = user ?? "";
                data.Rows.Add(copy);
                log?.Add(Sheet, copy.DisplayName, "Neue Zeile", "", "Kopie von " + source.DisplayName);
                created.Add(copy);
                after = copy;
            }
            return created;
        }

        /// <summary>„TR220 068“ → „TR220 069“, „GH050 637\n(Los 95)“ → „GH050 638\n(Los 95)“. Ohne Zahl bleibt der Text.</summary>
        public static string NextSerial(string serial)
        {
            if (string.IsNullOrEmpty(serial)) return serial ?? "";
            // Erste Zeile, letzte Zahl darin (Los-Angaben in der zweiten Zeile bleiben stehen)
            int lineEnd = serial.IndexOf('\n');
            string first = lineEnd >= 0 ? serial.Substring(0, lineEnd) : serial;
            string rest = lineEnd >= 0 ? serial.Substring(lineEnd) : "";
            int end = first.Length - 1;
            while (end >= 0 && !char.IsDigit(first[end])) end--;
            if (end < 0) return serial;
            int start = end;
            while (start > 0 && char.IsDigit(first[start - 1])) start--;
            string digits = first.Substring(start, end - start + 1);
            if (!long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out long n)) return serial;
            string next = (n + 1).ToString(CultureInfo.InvariantCulture).PadLeft(digits.Length, '0');
            return first.Substring(0, start) + next + first.Substring(end + 1) + rest;
        }

        public static bool HasSerialNumber(string serial)
        {
            string first = (serial ?? "").Split('\n')[0];
            return first.Any(char.IsDigit);
        }
    }
}
