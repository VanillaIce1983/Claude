using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Serialization;

namespace Produktionsplan.Model
{
    /// <summary>Die Datendatei ist gerade von einem anderen Rechner zum Speichern gesperrt.</summary>
    public class StoreBusyException : IOException
    {
        public StoreBusyException(string message) : base(message) { }
    }

    /// <summary>Sammelt Einträge für das Änderungsprotokoll (…_verlauf.csv).</summary>
    public class ChangeLog
    {
        internal readonly List<string[]> Entries = new List<string[]>();

        public int Count => Entries.Count;

        /// <summary>Protokolliert eine Änderung: Reiter, Zeile, Spalte, alter Wert, neuer Wert.</summary>
        public void Add(string sheet, string item, string field, string oldValue, string newValue)
        {
            Entries.Add(new[] { sheet ?? "", item ?? "", field ?? "", Flat(oldValue), Flat(newValue) });
        }

        private static string Flat(string s) => (s ?? "").Replace("\r\n", " / ").Replace("\n", " / ");
    }

    /// <summary>
    /// Speichert den Produktionsplan als XML-Datei. Mehrere Rechner dürfen dieselbe Datei (z. B. auf S:\) benutzen:
    /// Jede Änderung sperrt die Datei kurz, liest den aktuellen Stand neu ein, wendet nur diese eine Änderung an
    /// und schreibt zurück. So überschreibt niemand die Eingaben eines anderen.
    /// </summary>
    public sealed class DataStore
    {
        private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(PlanData));
        private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(10);

        public DataStore(string filePath)
        {
            FilePath = Path.GetFullPath(filePath);
        }

        public string FilePath { get; }

        public string Folder => Path.GetDirectoryName(FilePath);

        public string BackupFolder => Path.Combine(Folder, "Sicherungen");

        public string LogPath => Path.Combine(Folder, Path.GetFileNameWithoutExtension(FilePath) + "_verlauf.csv");

        public bool Exists => File.Exists(FilePath);

        /// <summary>Wie viele Tagessicherungen aufbewahrt werden.</summary>
        public int BackupsToKeep { get; set; } = 60;

        /// <summary>Wer ändert (erscheint in „Geändert“ und im Verlauf).</summary>
        public string UserName { get; set; } = Environment.UserName;

        public string MachineName { get; set; } = Environment.MachineName;

        public DateTime LastWriteUtc => File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue;

        /// <summary>Liest den aktuellen Stand. Wiederholt kurz, falls die Datei gerade ersetzt wird.</summary>
        public PlanData Load()
        {
            Exception last = null;
            for (int attempt = 0; attempt < 15; attempt++)
            {
                try
                {
                    using (var fs = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        var data = (PlanData)Serializer.Deserialize(fs);
                        data.Normalize();
                        return data;
                    }
                }
                catch (FileNotFoundException) { throw; }
                catch (DirectoryNotFoundException) { throw; }
                catch (IOException ex) { last = ex; }
                catch (InvalidOperationException ex)
                {
                    // Halb geschriebene Datei (Ersetzen auf einem anderen Rechner läuft gerade) – kurz warten.
                    last = ex;
                }
                Thread.Sleep(150);
            }
            throw new IOException("Die Datendatei konnte nicht gelesen werden:\n" + FilePath + "\n\n" + last?.Message, last);
        }

        /// <summary>Legt die Datei an, falls es sie noch nicht gibt.</summary>
        public void CreateIfMissing(Func<PlanData> seed)
        {
            if (File.Exists(FilePath)) return;
            Directory.CreateDirectory(Folder);
            using (AcquireLock())
            {
                if (File.Exists(FilePath)) return;
                PlanData data = seed();
                data.Normalize();
                WriteXml(FilePath, data);
            }
        }

        /// <summary>Schreibt einen kompletten Stand (Excel-Übernahme, Umzug an einen neuen Speicherort).</summary>
        public void Overwrite(PlanData data, ChangeLog log = null)
        {
            Directory.CreateDirectory(Folder);
            using (AcquireLock())
            {
                data.Normalize();
                Backup(FilePath, true);
                WriteXml(FilePath, data);
                if (log != null) AppendLog(log);
            }
        }

        /// <summary>
        /// Sperrt die Datei, liest den neuesten Stand, wendet die Änderung an, speichert und gibt den neuen Stand zurück.
        /// </summary>
        public PlanData Modify(Action<PlanData, ChangeLog> change)
        {
            // Nie mit einem leeren Plan weitermachen, wenn die Datei (z. B. bei einem Netzwerkaussetzer) fehlt.
            if (!File.Exists(FilePath))
                throw new FileNotFoundException("Die Datendatei ist nicht erreichbar:\n" + FilePath +
                    "\n\nIst das Netzlaufwerk verbunden? Die Änderung wurde nicht gespeichert.", FilePath);
            using (AcquireLock())
            {
                PlanData data = Load();
                var log = new ChangeLog();
                change(data, log);
                data.Normalize();
                Backup(FilePath, false);
                WriteXml(FilePath, data);
                AppendLog(log);
                return data;
            }
        }

        /// <summary>Schreibt erst in eine Zwischendatei und ersetzt dann, damit nie eine halbe Datei entsteht.</summary>
        private static void WriteXml(string path, PlanData data)
        {
            string tmp = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            var settings = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.Entitize };
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (XmlWriter xw = XmlWriter.Create(fs, settings))
            {
                Serializer.Serialize(xw, data);
            }
            try
            {
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(tmp, path, null);
                    }
                    catch (Exception ex) when (ex is IOException || ex is PlatformNotSupportedException || ex is UnauthorizedAccessException)
                    {
                        // Manche Netzlaufwerke können nicht atomar ersetzen.
                        File.Copy(tmp, path, true);
                    }
                }
                else
                {
                    File.Move(tmp, path);
                }
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>
        /// Eine Sicherung pro Tag vor der ersten Änderung, ältere werden aufgeräumt.
        /// Vor dem Überschreiben (Excel-Übernahme) zusätzlich eine Sicherung mit Uhrzeit.
        /// </summary>
        private void Backup(string path, bool beforeOverwrite)
        {
            try
            {
                if (!File.Exists(path)) return;
                Directory.CreateDirectory(BackupFolder);
                string stem = Path.GetFileNameWithoutExtension(path);
                string ext = Path.GetExtension(path);
                string target = Path.Combine(BackupFolder, stem + "_" + DateTime.Now.ToString("yyyy-MM-dd") + ext);
                if (!File.Exists(target)) File.Copy(path, target);
                if (beforeOverwrite)
                {
                    string stamped = Path.Combine(BackupFolder, stem + "_vor_Uebernahme_" + DateTime.Now.ToString("yyyy-MM-dd_HHmmss") + ext);
                    if (!File.Exists(stamped)) File.Copy(path, stamped);
                }

                string pattern = stem + "_????-??-??" + ext;
                foreach (string old in Directory.GetFiles(BackupFolder, pattern).OrderByDescending(f => f, StringComparer.Ordinal).Skip(BackupsToKeep))
                    File.Delete(old);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void AppendLog(ChangeLog log)
        {
            if (log.Entries.Count == 0) return;
            try
            {
                bool isNew = !File.Exists(LogPath);
                var sb = new StringBuilder();
                if (isNew) sb.Append('\uFEFF').AppendLine("Zeitpunkt;Benutzer;Rechner;Reiter;Zeile;Spalte;Alt;Neu");
                string now = DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss");
                foreach (string[] e in log.Entries)
                    sb.AppendLine(Csv.Line(new[] { now, UserName, MachineName, e[0], e[1], e[2], e[3], e[4] }));
                File.AppendAllText(LogPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>
        /// Sperre über eine Hilfsdatei „produktionsplan.xml.lock“. Sie wird beim Schließen automatisch gelöscht,
        /// auch wenn das Programm abstürzt. Funktioniert auf lokalen Laufwerken und Netzfreigaben.
        /// </summary>
        private IDisposable AcquireLock()
        {
            string lockPath = FilePath + ".lock";
            DateTime deadline = DateTime.UtcNow + LockTimeout;
            while (true)
            {
                try
                {
                    var fs = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
                    try
                    {
                        byte[] who = Encoding.UTF8.GetBytes(UserName + "@" + MachineName + " " + DateTime.Now.ToString("s"));
                        fs.Write(who, 0, who.Length);
                        fs.Flush();
                    }
                    catch (IOException) { }
                    return fs;
                }
                catch (IOException)
                {
                    if (DateTime.UtcNow > deadline)
                        throw new StoreBusyException("Die Datendatei wird gerade von einem anderen Rechner gespeichert. Bitte gleich noch einmal versuchen.");
                    Thread.Sleep(100);
                }
            }
        }
    }
}
