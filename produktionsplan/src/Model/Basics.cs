using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Produktionsplan.Model
{
    /// <summary>Datum lesen und schreiben wie in der Excel-Liste („02.11.2026“), Kalenderwoche nach DIN/ISO.</summary>
    public static class Dates
    {
        private static readonly string[] Weekdays = { "Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag" };

        private static readonly Regex GermanDate = new Regex(@"^(\d{1,2})\.(\d{1,2})\.?(\d{2}|\d{4})?$", RegexOptions.CultureInvariant);
        private static readonly Regex IsoDate = new Regex(@"^(\d{4})-(\d{1,2})-(\d{1,2})(?:[T ].*)?$", RegexOptions.CultureInvariant);

        /// <summary>Für Tests: „heute“ austauschbar.</summary>
        public static Func<DateTime> Today { get; set; } = () => DateTime.Today;

        /// <summary>„Montag“ … „Sonntag“ (wie =TEXT(D4;"TTTT") in Excel).</summary>
        public static string WeekdayName(DateTime d) => Weekdays[(int)d.DayOfWeek];

        public static bool IsWeekend(DateTime d) => d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday;

        /// <summary>Kalenderwoche nach ISO 8601 / DIN 1355 (wie =ISOKALENDERWOCHE() in Excel).</summary>
        public static int IsoWeek(DateTime d)
        {
            DateTime thursday = Thursday(d);
            return (thursday.DayOfYear - 1) / 7 + 1;
        }

        /// <summary>Jahr, zu dem die ISO-Kalenderwoche gehört (der 31.12.2026 liegt z. B. in KW 53/2026, der 01.01.2027 auch).</summary>
        public static int IsoWeekYear(DateTime d) => Thursday(d).Year;

        private static DateTime Thursday(DateTime d)
        {
            int dow = ((int)d.DayOfWeek + 6) % 7; // Montag = 0
            return d.Date.AddDays(3 - dow);
        }

        /// <summary>Montag der Woche.</summary>
        public static DateTime Monday(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));

        public static string Format(DateTime? d) => d.HasValue ? d.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) : "";

        public static string FormatIso(DateTime? d) => d.HasValue ? d.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";

        /// <summary>
        /// Liest „2.11.2026“, „02.11.26“, „2.11.“ (dieses Jahr), „2026-11-02“. Leer oder kein Datum: false.
        /// </summary>
        public static bool TryParse(string text, out DateTime date)
        {
            date = DateTime.MinValue;
            string s = (text ?? "").Trim();
            if (s.Length == 0) return false;
            int day, month, year;
            Match m = GermanDate.Match(s);
            if (m.Success)
            {
                day = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                month = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                if (m.Groups[3].Success)
                {
                    year = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                    if (m.Groups[3].Value.Length == 2) year += 2000;
                }
                else
                {
                    // „2.11“ ohne Punkt am Ende ist eher eine Zahl als ein Datum
                    if (!s.EndsWith(".", StringComparison.Ordinal)) return false;
                    year = Today().Year;
                }
            }
            else
            {
                m = IsoDate.Match(s);
                if (!m.Success) return false;
                year = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                month = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                day = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            }
            if (year < 1900 || year > 2200 || month < 1 || month > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)) return false;
            date = new DateTime(year, month, day);
            return true;
        }

        public static DateTime? ParseOrNull(string text) => TryParse(text, out DateTime d) ? d : (DateTime?)null;

        public static DateTime? ParseIso(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            return DateTime.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d) ? d : (DateTime?)null;
        }

        /// <summary>Ein Datum aus Excel (fortlaufende Zahl seit 1900).</summary>
        public static DateTime? FromExcel(double serial)
        {
            if (serial < 1 || serial > 120000) return null;
            try { return DateTime.FromOADate(serial).Date; } catch (ArgumentException) { return null; }
        }
    }

    /// <summary>Zahlen im deutschen Format („1,5“ wie „1.5“).</summary>
    public static class Numbers
    {
        public static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

        /// <summary>Liest eine Zahl; leer = null. Komma und Punkt gelten beide als Dezimaltrenner.</summary>
        public static bool TryParse(string text, out decimal? value)
        {
            value = null;
            string s = (text ?? "").Trim().Replace(" ", "").Replace(" ", "");
            if (s.Length == 0) return true;
            if (s.IndexOf(',') < 0 && s.Split('.').Length == 2) s = s.Replace('.', ',');
            else if (s.IndexOf(',') >= 0) s = s.Replace(".", "");
            if (!decimal.TryParse(s, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, German, out decimal d)) return false;
            value = d;
            return true;
        }

        public static decimal? ParseOrNull(string text) => TryParse(text, out decimal? v) ? v : null;

        /// <summary>„1,5“, „20“, „-14“; leer für null.</summary>
        public static string Format(decimal? value) => value.HasValue ? value.Value.ToString("0.###", German) : "";

        /// <summary>Zahl aus Excel („22401025“, „1.5“) als Text ohne überflüssige Nachkommastellen.</summary>
        public static string FromExcel(string raw)
        {
            if (decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal d))
                return d.ToString("0.##########", CultureInfo.InvariantCulture).Replace('.', ',');
            return raw ?? "";
        }
    }

    public enum StatusKind
    {
        None,
        /// <summary>„x“ – erledigt (grün)</summary>
        Done,
        /// <summary>„in Bearbeitung“ (gelb)</summary>
        InProgress,
        /// <summary>„FG“ – Freigabe (blau)</summary>
        Released,
        /// <summary>„verschachtelt“ (orange)</summary>
        Nested,
    }

    /// <summary>Die Einträge der Fertigungsspalten, wie sie die bedingte Formatierung der Excel-Liste einfärbt.</summary>
    public static class Status
    {
        public const string Done = "x";
        public const string InProgress = "in Bearbeitung";
        public const string Released = "FG";
        public const string Nested = "verschachtelt";

        public static readonly string[] All = { Done, InProgress, Nested, Released };

        /// <summary>Einheitliche Schreibweise: „X“ → „x“, „In bearbeitung“ → „in Bearbeitung“ usw.</summary>
        public static string Normalize(string text)
        {
            string t = (text ?? "").Trim();
            foreach (string s in All)
                if (string.Equals(t, s, StringComparison.OrdinalIgnoreCase)) return s;
            return t;
        }

        /// <summary>Wie die bedingte Formatierung in Excel: Groß-/Kleinschreibung egal.</summary>
        public static StatusKind Classify(string text)
        {
            switch (Normalize(text))
            {
                case Done: return StatusKind.Done;
                case InProgress: return StatusKind.InProgress;
                case Released: return StatusKind.Released;
                case Nested: return StatusKind.Nested;
                default: return StatusKind.None;
            }
        }

        public static bool IsDone(string text) => Classify(text) == StatusKind.Done;
    }

    /// <summary>Sortiert „GH050 9“ vor „GH050 10“ (Zahlen im Text als Zahlen).</summary>
    public sealed class NaturalComparer : IComparer<string>
    {
        public static readonly NaturalComparer Instance = new NaturalComparer();

        private static readonly CompareInfo Compare_ = Numbers.German.CompareInfo;

        public int Compare(string a, string b)
        {
            a = a ?? ""; b = b ?? "";
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                {
                    int si = i, sj = j;
                    while (i < a.Length && char.IsDigit(a[i])) i++;
                    while (j < b.Length && char.IsDigit(b[j])) j++;
                    string na = a.Substring(si, i - si).TrimStart('0');
                    string nb = b.Substring(sj, j - sj).TrimStart('0');
                    if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                    int c = string.CompareOrdinal(na, nb);
                    if (c != 0) return c;
                }
                else
                {
                    int si = i, sj = j;
                    while (i < a.Length && !char.IsDigit(a[i])) i++;
                    while (j < b.Length && !char.IsDigit(b[j])) j++;
                    int c = Compare_.Compare(a.Substring(si, i - si), b.Substring(sj, j - sj), CompareOptions.IgnoreCase);
                    if (c != 0) return c;
                }
            }
            return (a.Length - i).CompareTo(b.Length - j);
        }
    }

    public static class Csv
    {
        public static string Escape(string value)
        {
            value = value ?? "";
            if (value.IndexOfAny(new[] { ';', '"', '\n', '\r' }) >= 0) return "\"" + value.Replace("\"", "\"\"") + "\"";
            return value;
        }

        public static string Line(IEnumerable<string> values)
        {
            var sb = new StringBuilder();
            bool first = true;
            foreach (string v in values)
            {
                if (!first) sb.Append(';');
                sb.Append(Escape(v));
                first = false;
            }
            return sb.ToString();
        }
    }

    /// <summary>Einfache Rechenausdrücke wie in der Excel-Zelle „=3*38“ oder „96/2“.</summary>
    public static class Formula
    {
        private static readonly Regex Allowed = new Regex(@"^[0-9.,+\-*/() \t]+$", RegexOptions.CultureInvariant);

        /// <summary>Enthält der Text eine Rechnung (und nicht nur eine Zahl)?</summary>
        public static bool IsExpression(string text)
        {
            string s = Strip(text);
            if (s.Length == 0 || !Allowed.IsMatch(s)) return false;
            for (int i = 1; i < s.Length; i++)
                if ("+-*/".IndexOf(s[i]) >= 0) return true;
            return false;
        }

        private static string Strip(string text)
        {
            string s = (text ?? "").Trim();
            if (s.StartsWith("=", StringComparison.Ordinal)) s = s.Substring(1).Trim();
            return s;
        }

        /// <summary>Rechnet „3*38“ aus; eine einfache Zahl wird gelesen. Leer = null. Ungültig: false.</summary>
        public static bool TryEvaluate(string text, out decimal? value)
        {
            value = null;
            string s = Strip(text);
            if (s.Length == 0) return true;
            if (!IsExpression(s)) return Numbers.TryParse(s, out value);
            try
            {
                int pos = 0;
                decimal v = Expr(s.Replace(" ", "").Replace("\t", ""), ref pos);
                if (pos != s.Replace(" ", "").Replace("\t", "").Length) return false;
                value = Math.Round(v, 6);
                return true;
            }
            catch (Exception ex) when (ex is FormatException || ex is DivideByZeroException || ex is OverflowException)
            {
                return false;
            }
        }

        private static decimal Expr(string s, ref int pos)
        {
            decimal v = Term(s, ref pos);
            while (pos < s.Length && (s[pos] == '+' || s[pos] == '-'))
            {
                char op = s[pos++];
                decimal r = Term(s, ref pos);
                v = op == '+' ? v + r : v - r;
            }
            return v;
        }

        private static decimal Term(string s, ref int pos)
        {
            decimal v = Factor(s, ref pos);
            while (pos < s.Length && (s[pos] == '*' || s[pos] == '/'))
            {
                char op = s[pos++];
                decimal r = Factor(s, ref pos);
                v = op == '*' ? v * r : v / r;
            }
            return v;
        }

        private static decimal Factor(string s, ref int pos)
        {
            if (pos >= s.Length) throw new FormatException();
            if (s[pos] == '-') { pos++; return -Factor(s, ref pos); }
            if (s[pos] == '+') { pos++; return Factor(s, ref pos); }
            if (s[pos] == '(')
            {
                pos++;
                decimal v = Expr(s, ref pos);
                if (pos >= s.Length || s[pos] != ')') throw new FormatException();
                pos++;
                return v;
            }
            int start = pos;
            while (pos < s.Length && (char.IsDigit(s[pos]) || s[pos] == ',' || s[pos] == '.')) pos++;
            if (start == pos) throw new FormatException();
            if (!Numbers.TryParse(s.Substring(start, pos - start), out decimal? n) || !n.HasValue) throw new FormatException();
            return n.Value;
        }
    }
}
