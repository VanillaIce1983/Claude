using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Produktionsplan.Model
{
    /// <summary>Eine Zelle aus einer Excel-Datei.</summary>
    public sealed class XlsxCell
    {
        public int Row { get; set; }
        public int Col { get; set; }

        /// <summary>Text oder Zahl (Zahlen im Format der Datei, z. B. „46328.5“).</summary>
        public string Value { get; set; } = "";

        public bool IsNumber { get; set; }

        /// <summary>Formel ohne „=“, falls vorhanden.</summary>
        public string Formula { get; set; } = "";

        public int Style { get; set; }

        public double? Number => IsNumber && double.TryParse(Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : (double?)null;
    }

    /// <summary>Schrift- und Füllfarbe eines Zellformats.</summary>
    public sealed class XlsxStyle
    {
        public string FontRgb { get; set; } = "";
        public bool Bold { get; set; }
        public string FillRgb { get; set; } = "";
        public int? FillTheme { get; set; }
        public double FillTint { get; set; }
        public bool HasFill => FillRgb.Length > 0 || FillTheme.HasValue;
    }

    public sealed class XlsxSheet
    {
        private readonly Dictionary<long, XlsxCell> cells = new Dictionary<long, XlsxCell>();

        public XlsxSheet(string name) { Name = name; }

        public string Name { get; }
        public int MaxRow { get; private set; }
        public int MaxCol { get; private set; }

        internal void Add(XlsxCell c)
        {
            cells[Key(c.Row, c.Col)] = c;
            if (c.Row > MaxRow) MaxRow = c.Row;
            if (c.Col > MaxCol) MaxCol = c.Col;
        }

        private static long Key(int row, int col) => ((long)row << 16) | (uint)col;

        /// <summary>Zelle (Zeile ab 1, Spalte ab 0) oder null.</summary>
        public XlsxCell Get(int row, int col) => cells.TryGetValue(Key(row, col), out XlsxCell c) ? c : null;

        public string Text(int row, int col) => Get(row, col)?.Value ?? "";

        public IEnumerable<XlsxCell> Cells => cells.Values;
    }

    public sealed class XlsxTable
    {
        public string Name { get; set; } = "";
        public int FirstRow { get; set; }
        public int FirstCol { get; set; }
        public int LastRow { get; set; }
        public int LastCol { get; set; }
        public int TotalsRows { get; set; }
        public List<string> Columns { get; } = new List<string>();
    }

    public sealed class XlsxComment
    {
        public int Row { get; set; }
        public int Col { get; set; }
        public string Author { get; set; } = "";
        public string Text { get; set; } = "";
        public DateTime? Date { get; set; }
    }

    public sealed class XlsxPivotField
    {
        public string Name { get; set; } = "";
        public List<string> HiddenItems { get; } = new List<string>();
        public List<string> VisibleItems { get; } = new List<string>();
    }

    public sealed class XlsxPivot
    {
        public string Name { get; set; } = "";
        public List<XlsxPivotField> Fields { get; } = new List<XlsxPivotField>();
    }

    /// <summary>
    /// Liest die für die Übernahme nötigen Teile einer .xlsx/.xlsm-Datei (ohne Excel, ohne Zusatzbibliotheken):
    /// Zellen mit Werten, Formeln und Formaten, Tabellen, Kommentare und die Filter der Pivot-Tabellen.
    /// </summary>
    public sealed class XlsxWorkbook
    {
        private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace M = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace R = RelNs;
        private static readonly XNamespace PR = "http://schemas.openxmlformats.org/package/2006/relationships";
        private static readonly XNamespace TC = "http://schemas.microsoft.com/office/spreadsheetml/2018/threadedcomments";
        private static readonly Regex Escaped = new Regex("_x([0-9A-Fa-f]{4})_", RegexOptions.CultureInvariant);

        private readonly Dictionary<string, byte[]> parts = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> sheetParts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, XlsxSheet> sheets = new Dictionary<string, XlsxSheet>(StringComparer.OrdinalIgnoreCase);
        private List<string> sharedStrings;
        private List<XlsxStyle> styles;

        public List<string> SheetNames { get; } = new List<string>();

        /// <summary>Öffnet die Datei auch dann, wenn sie gerade in Excel geöffnet ist (es wird der gespeicherte Stand gelesen).</summary>
        public static XlsxWorkbook Open(string path)
        {
            byte[] bytes;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var ms = new MemoryStream())
            {
                fs.CopyTo(ms);
                bytes = ms.ToArray();
            }
            return Open(bytes);
        }

        public static XlsxWorkbook Open(byte[] bytes)
        {
            var wb = new XlsxWorkbook();
            try
            {
                using (var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        if (e.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
                        using (Stream s = e.Open())
                        using (var ms = new MemoryStream())
                        {
                            s.CopyTo(ms);
                            wb.parts[e.FullName.TrimStart('/')] = ms.ToArray();
                        }
                    }
                }
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidDataException("Die Datei ist keine Excel-Datei im Format .xlsx/.xlsm (oder sie ist beschädigt).", ex);
            }
            wb.ReadWorkbook();
            return wb;
        }

        private XDocument Xml(string part)
        {
            if (part == null || !parts.TryGetValue(part, out byte[] b)) return null;
            using (var ms = new MemoryStream(b)) return XDocument.Load(ms);
        }

        /// <summary>Beziehungen eines Teils: Id → (Typ, Zielpfad im Paket).</summary>
        private Dictionary<string, Tuple<string, string>> Rels(string part)
        {
            var result = new Dictionary<string, Tuple<string, string>>();
            string dir = part.Contains("/") ? part.Substring(0, part.LastIndexOf('/')) : "";
            string relsPart = (dir.Length > 0 ? dir + "/" : "") + "_rels/" + part.Substring(part.LastIndexOf('/') + 1) + ".rels";
            XDocument doc = Xml(relsPart);
            if (doc == null) return result;
            foreach (XElement rel in doc.Root.Elements(PR + "Relationship"))
            {
                string target = (string)rel.Attribute("Target") ?? "";
                if ((string)rel.Attribute("TargetMode") == "External") continue;
                result[(string)rel.Attribute("Id") ?? ""] = Tuple.Create((string)rel.Attribute("Type") ?? "", Resolve(dir, target));
            }
            return result;
        }

        private static string Resolve(string dir, string target)
        {
            if (target.StartsWith("/", StringComparison.Ordinal)) return target.TrimStart('/');
            var stack = new List<string>(dir.Length > 0 ? dir.Split('/') : new string[0]);
            foreach (string seg in target.Split('/'))
            {
                if (seg == "..") { if (stack.Count > 0) stack.RemoveAt(stack.Count - 1); }
                else if (seg != "." && seg.Length > 0) stack.Add(seg);
            }
            return string.Join("/", stack);
        }

        private void ReadWorkbook()
        {
            const string workbookPart = "xl/workbook.xml";
            XDocument wb = Xml(workbookPart) ?? throw new InvalidDataException("In der Datei fehlt xl/workbook.xml – keine Excel-Arbeitsmappe.");
            Dictionary<string, Tuple<string, string>> rels = Rels(workbookPart);
            foreach (XElement s in wb.Root.Element(M + "sheets")?.Elements(M + "sheet") ?? Enumerable.Empty<XElement>())
            {
                string name = (string)s.Attribute("name") ?? "";
                string rid = (string)s.Attribute(R + "id") ?? "";
                if (rels.TryGetValue(rid, out Tuple<string, string> t))
                {
                    SheetNames.Add(name);
                    sheetParts[name] = t.Item2;
                }
            }
            string sharedPart = rels.Values.FirstOrDefault(t => t.Item1.EndsWith("/sharedStrings", StringComparison.Ordinal))?.Item2 ?? "xl/sharedStrings.xml";
            string stylesPart = rels.Values.FirstOrDefault(t => t.Item1.EndsWith("/styles", StringComparison.Ordinal))?.Item2 ?? "xl/styles.xml";
            ReadSharedStrings(sharedPart);
            ReadStyles(stylesPart);
        }

        /// <summary>„_x000a_“ (so speichert Excel manche Sonderzeichen) in das Zeichen zurückverwandeln.</summary>
        public static string Unescape(string s) =>
            string.IsNullOrEmpty(s) ? s ?? "" : Escaped.Replace(s, m => ((char)int.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString());

        private static string RichText(XElement e)
        {
            if (e == null) return "";
            // Lauftexte <r><t> und einfache <t>, aber keine Lautschrift <rPh>
            var sb = new StringBuilder();
            foreach (XElement t in e.Descendants(M + "t"))
            {
                if (t.Parent != null && t.Parent.Name == M + "rPh") continue;
                sb.Append((string)t);
            }
            return Unescape(sb.ToString()).Replace("\r\n", "\n");
        }

        private void ReadSharedStrings(string part)
        {
            sharedStrings = new List<string>();
            XDocument doc = Xml(part);
            if (doc == null) return;
            foreach (XElement si in doc.Root.Elements(M + "si")) sharedStrings.Add(RichText(si));
        }

        private void ReadStyles(string part)
        {
            styles = new List<XlsxStyle>();
            XDocument doc = Xml(part);
            if (doc == null) return;
            var fonts = doc.Root.Element(M + "fonts")?.Elements(M + "font").ToList() ?? new List<XElement>();
            var fills = doc.Root.Element(M + "fills")?.Elements(M + "fill").ToList() ?? new List<XElement>();
            foreach (XElement xf in doc.Root.Element(M + "cellXfs")?.Elements(M + "xf") ?? Enumerable.Empty<XElement>())
            {
                var st = new XlsxStyle();
                int fontId = (int?)xf.Attribute("fontId") ?? 0;
                int fillId = (int?)xf.Attribute("fillId") ?? 0;
                if (fontId >= 0 && fontId < fonts.Count)
                {
                    XElement f = fonts[fontId];
                    st.FontRgb = ((string)f.Element(M + "color")?.Attribute("rgb") ?? "").ToUpperInvariant();
                    if ((string)f.Element(M + "color")?.Attribute("indexed") == "10") st.FontRgb = "FFFF0000";
                    XElement b = f.Element(M + "b");
                    st.Bold = b != null && (string)b.Attribute("val") != "0";
                }
                if (fillId >= 0 && fillId < fills.Count)
                {
                    XElement pf = fills[fillId].Element(M + "patternFill");
                    string type = (string)pf?.Attribute("patternType") ?? "";
                    XElement fg = pf?.Element(M + "fgColor");
                    if (fg != null && type.Length > 0 && type != "none")
                    {
                        st.FillRgb = ((string)fg.Attribute("rgb") ?? "").ToUpperInvariant();
                        st.FillTheme = (int?)fg.Attribute("theme");
                        st.FillTint = double.TryParse((string)fg.Attribute("tint"), NumberStyles.Float, CultureInfo.InvariantCulture, out double t) ? t : 0;
                    }
                }
                styles.Add(st);
            }
        }

        public XlsxStyle Style(int index) => index >= 0 && index < styles.Count ? styles[index] : new XlsxStyle();

        /// <summary>„AJ1234“ → Zeile 1234, Spalte 35 (ab 0).</summary>
        public static bool ParseRef(string reference, out int row, out int col)
        {
            row = 0; col = -1;
            if (string.IsNullOrEmpty(reference)) return false;
            int i = 0, c = 0;
            string r = reference.Replace("$", "");
            while (i < r.Length && char.IsLetter(r[i])) { c = c * 26 + (char.ToUpperInvariant(r[i]) - 'A' + 1); i++; }
            if (i == 0 || i == r.Length) return false;
            if (!int.TryParse(r.Substring(i), NumberStyles.None, CultureInfo.InvariantCulture, out row)) return false;
            col = c - 1;
            return true;
        }

        public XlsxSheet Sheet(string name)
        {
            string match = SheetNames.FirstOrDefault(n => string.Equals(n.Trim(), name, StringComparison.OrdinalIgnoreCase));
            if (match == null) return null;
            if (sheets.TryGetValue(match, out XlsxSheet cached)) return cached;
            var sheet = new XlsxSheet(match);
            XDocument doc = Xml(sheetParts[match]);
            XElement data = doc?.Root.Element(M + "sheetData");
            if (data != null)
            {
                foreach (XElement row in data.Elements(M + "row"))
                {
                    int rowNo = (int?)row.Attribute("r") ?? 0;
                    int nextCol = 0;
                    foreach (XElement c in row.Elements(M + "c"))
                    {
                        int r = rowNo, col = nextCol;
                        string reference = (string)c.Attribute("r");
                        if (reference != null) ParseRef(reference, out r, out col);
                        nextCol = col + 1;
                        string t = (string)c.Attribute("t") ?? "n";
                        string v = (string)c.Element(M + "v");
                        var cell = new XlsxCell
                        {
                            Row = r,
                            Col = col,
                            Style = (int?)c.Attribute("s") ?? 0,
                            Formula = Unescape((string)c.Element(M + "f") ?? ""),
                        };
                        switch (t)
                        {
                            case "s":
                                int idx = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) ? i : -1;
                                cell.Value = idx >= 0 && idx < sharedStrings.Count ? sharedStrings[idx] : "";
                                break;
                            case "inlineStr":
                                cell.Value = RichText(c.Element(M + "is"));
                                break;
                            case "str":
                            case "e":
                                cell.Value = Unescape(v ?? "").Replace("\r\n", "\n");
                                break;
                            case "b":
                                cell.Value = v == "1" ? "WAHR" : "FALSCH";
                                break;
                            default:
                                cell.Value = v ?? "";
                                cell.IsNumber = !string.IsNullOrEmpty(v);
                                break;
                        }
                        sheet.Add(cell);
                    }
                }
            }
            sheets[match] = sheet;
            return sheet;
        }

        private string SheetPart(string name)
        {
            string match = SheetNames.FirstOrDefault(n => string.Equals(n.Trim(), name, StringComparison.OrdinalIgnoreCase));
            return match != null ? sheetParts[match] : null;
        }

        public List<XlsxTable> Tables(string sheetName)
        {
            var list = new List<XlsxTable>();
            string part = SheetPart(sheetName);
            if (part == null) return list;
            foreach (Tuple<string, string> rel in Rels(part).Values.Where(t => t.Item1.EndsWith("/table", StringComparison.Ordinal)))
            {
                XDocument doc = Xml(rel.Item2);
                if (doc == null) continue;
                string[] range = ((string)doc.Root.Attribute("ref") ?? "").Split(':');
                if (range.Length != 2 || !ParseRef(range[0], out int r1, out int c1) || !ParseRef(range[1], out int r2, out int c2)) continue;
                var t = new XlsxTable
                {
                    Name = (string)doc.Root.Attribute("displayName") ?? (string)doc.Root.Attribute("name") ?? "",
                    FirstRow = r1, FirstCol = c1, LastRow = r2, LastCol = c2,
                    TotalsRows = (int?)doc.Root.Attribute("totalsRowCount") ?? 0,
                };
                foreach (XElement col in doc.Root.Element(M + "tableColumns")?.Elements(M + "tableColumn") ?? Enumerable.Empty<XElement>())
                    t.Columns.Add(Unescape((string)col.Attribute("name") ?? ""));
                list.Add(t);
            }
            return list;
        }

        public List<XlsxComment> Comments(string sheetName)
        {
            var list = new List<XlsxComment>();
            string part = SheetPart(sheetName);
            if (part == null) return list;
            Dictionary<string, Tuple<string, string>> rels = Rels(part);

            // Kommentarthreads (neues Excel): Text, Person und Datum
            var threaded = new Dictionary<string, XlsxComment>(StringComparer.OrdinalIgnoreCase);
            var persons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string personPart = Rels("xl/workbook.xml").Values.FirstOrDefault(t => t.Item1.EndsWith("/person", StringComparison.Ordinal))?.Item2;
            XDocument personDoc = Xml(personPart);
            if (personDoc != null)
                foreach (XElement p in personDoc.Root.Elements(TC + "person"))
                    persons[(string)p.Attribute("id") ?? ""] = (string)p.Attribute("displayName") ?? "";
            foreach (Tuple<string, string> rel in rels.Values.Where(t => t.Item1.EndsWith("/threadedComment", StringComparison.Ordinal)))
            {
                XDocument doc = Xml(rel.Item2);
                if (doc == null) continue;
                foreach (XElement tc in doc.Root.Elements(TC + "threadedComment"))
                {
                    string id = (string)tc.Attribute("id") ?? "";
                    string pid = (string)tc.Attribute("personId") ?? "";
                    var c = new XlsxComment
                    {
                        Author = persons.TryGetValue(pid, out string n) ? n : "",
                        Text = ((string)tc.Element(TC + "text") ?? "").Replace("\r\n", "\n").Trim(),
                        Date = DateTime.TryParse((string)tc.Attribute("dT"), CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d) ? d : (DateTime?)null,
                    };
                    ParseRef((string)tc.Attribute("ref"), out int r, out int col);
                    c.Row = r; c.Col = col;
                    string parent = (string)tc.Attribute("parentId");
                    if (parent != null && threaded.TryGetValue(parent, out XlsxComment root))
                        root.Text += "\n" + (c.Author.Length > 0 ? c.Author + ": " : "") + c.Text;
                    else
                        threaded[id] = c;
                }
            }

            foreach (Tuple<string, string> rel in rels.Values.Where(t => t.Item1.EndsWith("/comments", StringComparison.Ordinal)))
            {
                XDocument doc = Xml(rel.Item2);
                if (doc == null) continue;
                List<string> authors = doc.Root.Element(M + "authors")?.Elements(M + "author").Select(a => (string)a).ToList() ?? new List<string>();
                foreach (XElement c in doc.Root.Element(M + "commentList")?.Elements(M + "comment") ?? Enumerable.Empty<XElement>())
                {
                    ParseRef((string)c.Attribute("ref"), out int r, out int col);
                    int aid = (int?)c.Attribute("authorId") ?? -1;
                    string author = aid >= 0 && aid < authors.Count ? authors[aid] : "";
                    if (author.StartsWith("tc=", StringComparison.Ordinal) && threaded.TryGetValue(author.Substring(3), out XlsxComment tc))
                    {
                        list.Add(new XlsxComment { Row = r, Col = col, Author = tc.Author, Text = tc.Text, Date = tc.Date });
                        continue;
                    }
                    string text = RichText(c.Element(M + "text")).Trim();
                    // Alte Kommentare beginnen oft mit „Name:“ in der ersten Zeile
                    if (author.Length > 0 && text.StartsWith(author + ":", StringComparison.Ordinal))
                        text = text.Substring(author.Length + 1).Trim();
                    list.Add(new XlsxComment { Row = r, Col = col, Author = author.StartsWith("tc=", StringComparison.Ordinal) ? "" : author, Text = text });
                }
            }
            return list;
        }

        /// <summary>Pivot-Tabellen eines Blatts mit den ausgeblendeten Einträgen ihrer Felder.</summary>
        public List<XlsxPivot> Pivots(string sheetName)
        {
            var list = new List<XlsxPivot>();
            string part = SheetPart(sheetName);
            if (part == null) return list;
            foreach (Tuple<string, string> rel in Rels(part).Values.Where(t => t.Item1.EndsWith("/pivotTable", StringComparison.Ordinal)))
            {
                XDocument pt = Xml(rel.Item2);
                if (pt == null) continue;
                string cachePart = Rels(rel.Item2).Values.FirstOrDefault(t => t.Item1.EndsWith("/pivotCacheDefinition", StringComparison.Ordinal))?.Item2;
                XDocument cache = Xml(cachePart);
                if (cache == null) continue;
                List<XElement> cacheFields = cache.Root.Element(M + "cacheFields")?.Elements(M + "cacheField").ToList() ?? new List<XElement>();
                List<XElement> pivotFields = pt.Root.Element(M + "pivotFields")?.Elements(M + "pivotField").ToList() ?? new List<XElement>();
                var pivot = new XlsxPivot { Name = (string)pt.Root.Attribute("name") ?? "" };
                for (int i = 0; i < pivotFields.Count && i < cacheFields.Count; i++)
                {
                    var field = new XlsxPivotField { Name = Unescape((string)cacheFields[i].Attribute("name") ?? "") };
                    List<string> shared = cacheFields[i].Element(M + "sharedItems")?.Elements()
                        .Select(e => e.Name.LocalName == "m" ? "" : Unescape((string)e.Attribute("v") ?? "")).ToList() ?? new List<string>();
                    foreach (XElement item in pivotFields[i].Element(M + "items")?.Elements(M + "item") ?? Enumerable.Empty<XElement>())
                    {
                        if (item.Attribute("t") != null) continue; // Teilergebnis-Einträge
                        int x = (int?)item.Attribute("x") ?? -1;
                        if (x < 0 || x >= shared.Count) continue;
                        if ((string)item.Attribute("h") == "1") field.HiddenItems.Add(shared[x]);
                        else field.VisibleItems.Add(shared[x]);
                    }
                    pivot.Fields.Add(field);
                }
                list.Add(pivot);
            }
            return list;
        }
    }
}
