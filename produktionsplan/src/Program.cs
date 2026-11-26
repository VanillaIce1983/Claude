using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Produktionsplan.Model;
using Produktionsplan.UI;

namespace Produktionsplan
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            int st = Array.IndexOf(args, "--selbsttest");
            if (st >= 0 && st + 1 < args.Length) return SelfTest.Run(args[st + 1], Arg(args, "--import"));

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => ShowError(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => ShowError(e.ExceptionObject as Exception);
            Application.Run(new MainForm(AppSettings.Load()));
            return 0;
        }

        private static string Arg(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        private static int showing;

        private static void ShowError(Exception ex)
        {
            if (Interlocked.Exchange(ref showing, 1) == 1) return;
            try
            {
                MessageBox.Show("Es ist ein unerwarteter Fehler aufgetreten:\n\n" + (ex?.Message ?? "unbekannt") +
                                "\n\nDie zuletzt gespeicherten Daten bleiben erhalten.\n\n" + ex?.GetType().Name + "\n" + ex?.StackTrace,
                    "Produktionsplan", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Interlocked.Exchange(ref showing, 0);
            }
        }
    }

    /// <summary>
    /// Starttest für den Windows-Build: Produktionsplan.exe --selbsttest &lt;Ordner&gt; [--import &lt;datei.xlsm&gt;]
    /// Legt die Daten in &lt;Ordner&gt; an (echte Einstellungen bleiben unberührt), übernimmt optional eine Excel-Datei,
    /// zeigt jeden Reiter, speichert ein Bild davon, prüft Speichern und Rückgängig und beendet sich wieder.
    /// </summary>
    internal static class SelfTest
    {
        public static bool Active { get; private set; }

        private static readonly StringBuilder Log = new StringBuilder();
        private static int exitCode;

        public static int Run(string folder, string importFile)
        {
            Active = true;
            Directory.CreateDirectory(folder);
            string logPath = Path.Combine(folder, "selbsttest.txt");
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Fail("Ausnahme: " + e.Exception);
            try
            {
                AppSettings.OverridePath = Path.Combine(folder, "einstellungen.xml");
                var settings = new AppSettings { DataFile = Path.Combine(folder, AppSettings.DataFileName) };
                if (File.Exists(settings.DataFile)) File.Delete(settings.DataFile);
                if (importFile != null)
                {
                    ImportResult res = ExcelImport.Read(importFile);
                    new DataStore(settings.DataFile).Overwrite(res.Data);
                    settings.Abteilung = res.Department;
                    Write("Excel übernommen: " + res.Summary.Replace("\n", " | "));
                }
                Rectangle screen = Screen.PrimaryScreen.WorkingArea;
                using (var form = new MainForm(settings) { StartPosition = FormStartPosition.Manual, Location = screen.Location, Size = new Size(Math.Min(1600, screen.Width), Math.Min(940, screen.Height)) })
                {
                    var steps = new List<Action>();
                    for (int i = 0; i < MainForm.TabNames.Length; i++)
                    {
                        int tab = i;
                        steps.Add(() => form.Tabs.SelectedIndex = tab);
                        steps.Add(() => Shot(form, folder, (tab + 1).ToString("00") + "_" + MainForm.TabNames[tab]));
                    }
                    steps.Add(() =>
                    {
                        form.Tabs.SelectedIndex = 0;
                        string edit = form.PlanTab.SelfTestEdit();
                        Write("Speichern und Rückgängig in der Feinplanung: " + edit);
                        if (edit != "ok" && form.Data.Rows.Any(r => r.IsOrder)) Fail("Speichern/Rückgängig: " + edit);
                    });
                    steps.Add(() =>
                    {
                        List<Guid> ids = form.Data.Rows.Where(r => Status.IsDone(r.Eingelagert) && !r.IsDelivered).Select(r => r.Id).ToList();
                        if (ids.Count == 0) ids = form.Data.Rows.Where(r => r.IsOrder).Take(5).Select(r => r.Id).ToList();
                        form.ShowInPlan(ids, "Details aus „Eingelagert“: Gesamtergebnis");
                    });
                    steps.Add(() => Shot(form, folder, "08_Details_aus_Auswertung"));
                    steps.Add(() =>
                    {
                        Write("Zeilen: " + form.Data.Rows.Count + ", Rohbau: " + form.Data.Rohbau.Count + ", Abteilungen: " + string.Join(", ", form.Data.Abteilungen));
                        form.Close();
                    });

                    int step = 0;
                    var timer = new System.Windows.Forms.Timer { Interval = 900 };
                    timer.Tick += (s, e) =>
                    {
                        if (step >= steps.Count) { timer.Stop(); return; }
                        try { steps[step++](); }
                        catch (Exception ex) { Fail("Schritt " + step + ": " + ex); }
                    };
                    form.Shown += (s, e) => timer.Start();
                    Application.Run(form);
                    timer.Dispose();
                }
            }
            catch (Exception ex)
            {
                Fail("Ausnahme: " + ex);
            }
            Write(exitCode == 0 ? "Starttest bestanden." : "Starttest FEHLGESCHLAGEN.");
            File.WriteAllText(logPath, Log.ToString(), new UTF8Encoding(true));
            return exitCode;
        }

        private static void Write(string line)
        {
            Log.AppendLine(DateTime.Now.ToString("HH:mm:ss") + "  " + line);
            Console.WriteLine(line);
        }

        private static void Fail(string message)
        {
            exitCode = 1;
            Write("FEHLER: " + message);
        }

        private static void Shot(Form form, string folder, string name)
        {
            form.Activate();
            form.Refresh();
            Application.DoEvents();
            using (var bmp = new Bitmap(form.Width, form.Height))
            {
                // Bildschirmfoto des Fensters; geht das nicht (kein Desktop), zeichnet das Fenster sich selbst
                try
                {
                    using (Graphics g = Graphics.FromImage(bmp)) g.CopyFromScreen(form.Location, Point.Empty, form.Size);
                }
                catch (Exception)
                {
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                }
                string file = Path.Combine(folder, name.Replace(' ', '_').Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue") + ".png");
                bmp.Save(file, ImageFormat.Png);
                Write("Bild: " + Path.GetFileName(file));
            }
        }
    }
}
