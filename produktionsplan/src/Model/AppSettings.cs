using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Serialization;

namespace Produktionsplan.Model
{
    /// <summary>Einstellungen pro Windows-Benutzer, gespeichert unter %APPDATA%\Produktionsplan\einstellungen.xml.</summary>
    [XmlRoot("Einstellungen")]
    public class AppSettings
    {
        public const string DataFileName = "produktionsplan.xml";

        /// <summary>Gewählte Datendatei. Leer = automatisch (neben der .exe, sonst Dokumente\Produktionsplan).</summary>
        public string DataFile { get; set; } = "";

        /// <summary>Schriftgröße der Tabellen in Punkt.</summary>
        public float FontSize { get; set; } = 9f;

        public int WindowWidth { get; set; }

        public int WindowHeight { get; set; }

        public bool WindowMaximized { get; set; }

        /// <summary>Abteilung im Kopf der Feinplanung (in Excel Zelle G1 mit Auswahlliste „Dropdown“).</summary>
        public string Abteilung { get; set; } = "Endmontage";

        /// <summary>Ausgeblendete Spalten der Feinplanung (Spaltenschlüssel).</summary>
        [XmlArray("AusgeblendeteSpalten"), XmlArrayItem("Spalte")]
        public List<string> HiddenColumns { get; set; } = new List<string> { PlanColumns.KeyGeaendert };

        /// <summary>Eigene Spaltenbreiten der Feinplanung („Schlüssel=Breite“ in Pixeln bei 100 %).</summary>
        [XmlArray("Spaltenbreiten"), XmlArrayItem("Spalte")]
        public List<string> ColumnWidths { get; set; } = new List<string>();

        public int? ColumnWidth(string key)
        {
            string e = ColumnWidths.FirstOrDefault(x => x.StartsWith(key + "=", StringComparison.Ordinal));
            return e != null && int.TryParse(e.Substring(key.Length + 1), out int w) ? w : (int?)null;
        }

        public void SetColumnWidth(string key, int width)
        {
            ColumnWidths.RemoveAll(x => x.StartsWith(key + "=", StringComparison.Ordinal));
            ColumnWidths.Add(key + "=" + width);
        }

        [XmlIgnore]
        public static string SettingsFolder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Produktionsplan");

        [XmlIgnore]
        public static string SettingsPath => Path.Combine(SettingsFolder, "einstellungen.xml");

        /// <summary>Dokumente\Produktionsplan\produktionsplan.xml</summary>
        [XmlIgnore]
        public static string DefaultDataFile =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Produktionsplan", DataFileName);

        /// <summary>produktionsplan.xml im Ordner der Produktionsplan.exe (z. B. auf dem Netzlaufwerk).</summary>
        [XmlIgnore]
        public static string PortableDataFile =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, DataFileName);

        /// <summary>
        /// Welche Datei benutzt wird: die in den Einstellungen gewählte; sonst eine produktionsplan.xml neben der .exe
        /// (dann teilen sich alle Rechner, die das Programm von dort starten, die Daten); sonst Dokumente\Produktionsplan.
        /// </summary>
        public string ResolveDataFile()
        {
            if (!string.IsNullOrWhiteSpace(DataFile)) return DataFile;
            if (File.Exists(PortableDataFile)) return PortableDataFile;
            return DefaultDataFile;
        }

        /// <summary>Wird beim Starttest auf einen eigenen Ordner umgelenkt, damit echte Einstellungen unberührt bleiben.</summary>
        [XmlIgnore]
        public static string OverridePath { get; set; }

        private static string EffectivePath => OverridePath ?? SettingsPath;

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(EffectivePath))
                {
                    using (var fs = File.OpenRead(EffectivePath))
                    {
                        var s = (AppSettings)new XmlSerializer(typeof(AppSettings)).Deserialize(fs);
                        if (s.FontSize < 7 || s.FontSize > 20) s.FontSize = 9f;
                        if (s.HiddenColumns == null) s.HiddenColumns = new List<string>();
                        if (s.ColumnWidths == null) s.ColumnWidths = new List<string>();
                        s.Abteilung = s.Abteilung ?? "";
                        return s;
                    }
                }
            }
            catch (Exception)
            {
                // Beschädigte Einstellungen: mit Standardwerten weitermachen.
            }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(EffectivePath));
                var ws = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) };
                using (var fs = File.Create(EffectivePath))
                using (XmlWriter xw = XmlWriter.Create(fs, ws))
                {
                    new XmlSerializer(typeof(AppSettings)).Serialize(xw, this);
                }
            }
            catch (Exception)
            {
                // Einstellungen sind nicht kritisch.
            }
        }
    }
}
