using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Produktionsplan.Model;

namespace Produktionsplan.UI
{
    /// <summary>Was die Reiter vom Hauptfenster brauchen.</summary>
    internal interface IAppHost
    {
        PlanData Data { get; }
        AppSettings Settings { get; }
        DataStore Store { get; }
        string UserName { get; }

        /// <summary>Abteilung aus der Auswahl im Kopf (Liste „Dropdown“).</summary>
        string Department { get; }

        /// <summary>Änderung speichern (sperrt die Datei, liest neu, ändert, schreibt). Zeigt Fehler selbst an.</summary>
        bool Modify(Action<PlanData, ChangeLog> change);

        /// <summary>Daten haben sich geändert (eigene Änderung oder von einem anderen Rechner).</summary>
        event EventHandler DataChanged;

        event EventHandler DepartmentChanged;

        /// <summary>Zeigt bestimmte Zeilen in der Feinplanung (Doppelklick auf einen Wert einer Auswertung).</summary>
        void ShowInPlan(IEnumerable<Guid> rowIds, string caption);
    }

    internal sealed class MainForm : Form, IAppHost
    {
        public static readonly string[] TabNames =
        {
            "Feinplanung", ReportDefinition.EingelagertName, ReportDefinition.VorschauName, ReportDefinition.VersandlisteName,
            ReportDefinition.KapazitaetName, "Dropdown", "Rohbau",
        };

        private readonly AppSettings settings;
        private DataStore store;
        private PlanData data = new PlanData();
        private DateTime lastWriteUtc = DateTime.MinValue;

        private readonly TabControl tabs;
        private readonly PlanTab planTab;
        private readonly List<ReportTab> reportTabs = new List<ReportTab>();
        private readonly RohbauTab rohbauTab;
        private readonly DropdownTab dropdownTab;
        private readonly ComboBox departmentBox;
        private readonly Label standLabel;
        private readonly ToolStripStatusLabel statusFile;
        private readonly ToolStripStatusLabel statusSaved;
        private readonly Timer refreshTimer;
        private bool fillingDepartments;
        private string welcomePath;

        public event EventHandler DataChanged;
        public event EventHandler DepartmentChanged;

        public MainForm(AppSettings settings)
        {
            this.settings = settings;
            using (Graphics g = CreateGraphics()) Theme.Scale = g.DpiX / 96f;

            Text = "Produktionsplan";
            Icon = Assets.AppIcon;
            Font = Theme.UiFont(9.5f);
            BackColor = Theme.Window;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(Theme.S(1000), Theme.S(640));
            Size = settings.WindowWidth > 0 && settings.WindowHeight > 0
                ? new Size(Math.Max(settings.WindowWidth, MinimumSize.Width), Math.Max(settings.WindowHeight, MinimumSize.Height))
                : new Size(Theme.S(1500), Theme.S(900));
            if (settings.WindowMaximized) WindowState = FormWindowState.Maximized;
            KeyPreview = true;

            Control header = BuildHeader(out departmentBox, out standLabel);

            tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Font = Theme.UiFont(10f),
                Padding = new Point(Theme.S(14), Theme.S(5)),
            };
            planTab = new PlanTab(this) { Dock = DockStyle.Fill };
            AddTab(TabNames[0], planTab);
            foreach (ReportDefinition def in ReportDefinition.All)
            {
                var t = new ReportTab(this, def) { Dock = DockStyle.Fill };
                reportTabs.Add(t);
                AddTab(def.Name, t);
            }
            dropdownTab = new DropdownTab(this) { Dock = DockStyle.Fill };
            AddTab("Dropdown", dropdownTab);
            rohbauTab = new RohbauTab(this) { Dock = DockStyle.Fill };
            AddTab("Rohbau", rohbauTab);
            tabs.SelectedIndexChanged += (s, e) => TryReload(false);

            var status = new StatusStrip { SizingGrip = true, BackColor = Color.White, Font = Theme.UiFont(9f) };
            statusFile = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
            statusSaved = new ToolStripStatusLabel { TextAlign = ContentAlignment.MiddleRight };
            status.Items.Add(statusFile);
            status.Items.Add(statusSaved);

            Controls.Add(tabs);
            Controls.Add(header);
            Controls.Add(status);
            tabs.BringToFront();

            // Änderungen anderer Rechner regelmäßig übernehmen
            refreshTimer = new Timer { Interval = 15000 };
            refreshTimer.Tick += (s, e) => { UpdateStand(); TryReload(false); };
        }

        private void AddTab(string name, Control content)
        {
            var page = new TabPage(name) { BackColor = Theme.Window, Padding = new Padding(0) };
            page.Controls.Add(content);
            tabs.TabPages.Add(page);
        }

        public PlanData Data => data;
        public AppSettings Settings => settings;
        public DataStore Store => store;
        public string UserName => store?.UserName ?? Environment.UserName;
        public string Department => settings.Abteilung ?? "";

        /// <summary>Für den Starttest: die Reiter.</summary>
        internal TabControl Tabs => tabs;
        internal PlanTab PlanTab => planTab;

        private Control BuildHeader(out ComboBox department, out Label stand)
        {
            var header = new Panel { Dock = DockStyle.Top, Height = Theme.S(60), BackColor = Theme.Accent };
            var logo = new PictureBox
            {
                Image = Assets.Logo,
                SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(Theme.S(44), Theme.S(44)),
                Location = new Point(Theme.S(12), Theme.S(8)),
                BackColor = Color.Transparent,
            };
            var title = new Label
            {
                Text = "Produktionsplan",
                Font = Theme.UiFont(17f, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(Theme.S(64), Theme.S(4)),
                BackColor = Color.Transparent,
            };
            var subtitle = new Label
            {
                Text = "Feinplanung · Versandlisten · Kapazitätsplanung",
                Font = Theme.UiFont(9f),
                ForeColor = Color.FromArgb(0xD0, 0xD8, 0xF4),
                AutoSize = true,
                Location = new Point(Theme.S(67), Theme.S(37)),
                BackColor = Color.Transparent,
            };

            var right = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Color.Transparent, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            var depLabel = new Label { Text = "Abteilung", AutoSize = true, ForeColor = Color.White, Font = Theme.UiFont(9.5f), Margin = new Padding(Theme.S(4), Theme.S(9), Theme.S(4), 0) };
            department = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(170), Font = Theme.UiFont(10f, FontStyle.Bold), Margin = new Padding(0, Theme.S(5), Theme.S(14), 0) };
            var tip = new ToolTip();
            tip.SetToolTip(department, "Wie Zelle G1 der Excel-Liste: Titel für den Ausdruck. Die Spalten der Abteilung werden in der Feinplanung hervorgehoben.\nDie Liste steht im Reiter „Dropdown“.");
            ComboBox depBox = department;
            department.SelectedIndexChanged += (s, e) =>
            {
                if (fillingDepartments) return;
                settings.Abteilung = depBox.SelectedItem as string ?? "";
                DepartmentChanged?.Invoke(this, EventArgs.Empty);
            };
            stand = new Label { AutoSize = true, ForeColor = Color.White, Font = Theme.UiFont(10f, FontStyle.Bold), Margin = new Padding(Theme.S(4), Theme.S(8), Theme.S(16), 0) };
            var import = HeaderButton("Excel übernehmen …");
            import.Click += (s, e) => ImportExcel(null);
            tip.SetToolTip(import, "Alle Daten aus der Excel-Datei (z. B. Produktionsplan_V5.xlsm) übernehmen – ersetzt den Stand im Programm.");
            var settingsButton = HeaderButton("Einstellungen");
            settingsButton.Click += (s, e) => ShowSettings();
            right.Controls.Add(depLabel);
            right.Controls.Add(department);
            right.Controls.Add(stand);
            right.Controls.Add(import);
            right.Controls.Add(settingsButton);

            header.Controls.Add(logo);
            header.Controls.Add(title);
            header.Controls.Add(subtitle);
            header.Controls.Add(right);
            void Place() => right.Location = new Point(Math.Max(Theme.S(380), header.ClientSize.Width - right.Width - Theme.S(10)), Math.Max(0, (header.Height - right.Height) / 2));
            header.Resize += (s, e) => Place();
            right.SizeChanged += (s, e) => Place();
            Place();
            return header;
        }

        private static Button HeaderButton(string text)
        {
            var b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.White,
                BackColor = Theme.AccentHover,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(Theme.S(8), Theme.S(2), Theme.S(8), Theme.S(2)),
                Margin = new Padding(Theme.S(4), Theme.S(4), Theme.S(4), 0),
                Cursor = Cursors.Hand,
                Font = Theme.UiFont(9.5f),
                UseVisualStyleBackColor = false,
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(0x6F, 0x7E, 0xC8);
            b.FlatAppearance.MouseOverBackColor = Theme.AccentDark;
            return b;
        }

        private void UpdateStand() => standLabel.Text = "Stand: " + Dates.Format(DateTime.Today);

        private void FillDepartments()
        {
            fillingDepartments = true;
            try
            {
                departmentBox.BeginUpdate();
                departmentBox.Items.Clear();
                foreach (string d in data.Abteilungen) departmentBox.Items.Add(d);
                string current = settings.Abteilung ?? "";
                if (current.Length > 0 && !data.Abteilungen.Contains(current, StringComparer.CurrentCultureIgnoreCase)) departmentBox.Items.Add(current);
                string match = departmentBox.Items.Cast<string>().FirstOrDefault(x => string.Equals(x, current, StringComparison.CurrentCultureIgnoreCase));
                departmentBox.SelectedItem = match;
                departmentBox.EndUpdate();
            }
            finally
            {
                fillingDepartments = false;
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            UpdateStand();
            OpenStore(settings.ResolveDataFile(), true);
            refreshTimer.Start();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            BeginInvoke(new Action(planTab.ScrollToToday));
            if (welcomePath == null || SelfTest.Active) return;
            string path = welcomePath;
            welcomePath = null;
            BeginInvoke(new Action(() =>
            {
                if (MessageBox.Show(this,
                        "Willkommen beim Produktionsplan!\n\nDie Datendatei wurde neu angelegt:\n" + path +
                        "\n\nJetzt die bisherige Excel-Datei (z. B. Produktionsplan_V5.xlsm) übernehmen? Dabei kommen alle Reiter mit: " +
                        "Feinplanung mit Kommentaren und Farben, Rohbau, Dropdown und die Filter der Auswertungen." +
                        "\n\nSollen mehrere Rechner dieselben Daten benutzen, vorher unter „Einstellungen“ einen gemeinsamen Speicherort auf dem Netzlaufwerk wählen.",
                        "Produktionsplan", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    ImportExcel(null);
            }));
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (store != null) TryReload(false);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            planTab.EndEditing();
            rohbauTab.EndEditing();
            planTab.StoreColumnLayout();
            settings.WindowMaximized = WindowState == FormWindowState.Maximized;
            Rectangle b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            settings.WindowWidth = b.Width;
            settings.WindowHeight = b.Height;
            settings.Save();
            base.OnFormClosing(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.F5:
                    TryReload(true);
                    return true;
                case Keys.Control | Keys.F:
                    if (tabs.SelectedIndex == 0) { planTab.FocusSearch(); return true; }
                    break;
                case Keys.Control | Keys.PageDown:
                    tabs.SelectedIndex = (tabs.SelectedIndex + 1) % tabs.TabCount;
                    return true;
                case Keys.Control | Keys.PageUp:
                    tabs.SelectedIndex = (tabs.SelectedIndex + tabs.TabCount - 1) % tabs.TabCount;
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>Öffnet (oder legt beim ersten Start an) die Datendatei.</summary>
        internal bool OpenStore(string path, bool firstStart)
        {
            var candidate = new DataStore(path);
            PlanData loaded;
            try
            {
                if (!candidate.Exists)
                {
                    candidate.CreateIfMissing(() => new PlanData());
                    if (firstStart) welcomePath = candidate.FilePath;
                }
                loaded = candidate.Load();
            }
            catch (Exception ex)
            {
                if (!SelfTest.Active)
                    MessageBox.Show(this,
                        "Die Datendatei kann nicht geöffnet werden:\n" + path + "\n\n" + ex.Message +
                        "\n\nBitte unter „Einstellungen“ einen anderen Speicherort wählen.",
                        "Produktionsplan", MessageBoxButtons.OK, MessageBoxIcon.Error);
                if (store == null)
                {
                    store = candidate;
                    UpdateStatus("Datei nicht verfügbar");
                    RaiseDataChanged();
                }
                return false;
            }
            store = candidate;
            data = loaded;
            lastWriteUtc = store.LastWriteUtc;
            UpdateStatus(null);
            RaiseDataChanged();
            return true;
        }

        private void RaiseDataChanged()
        {
            FillDepartments();
            DataChanged?.Invoke(this, EventArgs.Empty);
        }

        public bool Modify(Action<PlanData, ChangeLog> change)
        {
            if (store == null) return false;
            Cursor previous = Cursor.Current;
            Cursor.Current = Cursors.WaitCursor;
            try
            {
                data = store.Modify(change);
                lastWriteUtc = store.LastWriteUtc;
                UpdateStatus(null);
                RaiseDataChanged();
                return true;
            }
            catch (StoreBusyException ex)
            {
                MessageBox.Show(this, ex.Message, "Produktionsplan", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (FormatException ex)
            {
                MessageBox.Show(this, ex.Message, "Eingabe prüfen", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (UnauthorizedAccessException)
            {
                MessageBox.Show(this, "Keine Schreibrechte für die Datendatei:\n" + store.FilePath +
                    "\n\nDie Änderung wurde nicht gespeichert.", "Produktionsplan", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Die Änderung konnte nicht gespeichert werden.\n\n" + ex.Message,
                    "Produktionsplan", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor.Current = previous;
            }
            // Bei Fehlern den Stand der Datei anzeigen, damit nichts Ungespeichertes stehen bleibt.
            TryReload(true);
            return false;
        }

        /// <summary>Übernimmt Änderungen von anderen Rechnern. Während einer Eingabe wird gewartet.</summary>
        internal void TryReload(bool force)
        {
            if (store == null) return;
            if (planTab.IsEditing || rohbauTab.IsEditing) return;
            try
            {
                if (!store.Exists) { UpdateStatus("Datei nicht gefunden"); return; }
                DateTime w = store.LastWriteUtc;
                if (!force && w == lastWriteUtc) return;
                data = store.Load();
                lastWriteUtc = w;
                UpdateStatus(null);
                RaiseDataChanged();
            }
            catch (Exception ex)
            {
                UpdateStatus("Lesefehler: " + ex.Message.Split('\n')[0]);
            }
        }

        private void UpdateStatus(string problem)
        {
            statusFile.Text = store == null ? "" : "Datei: " + store.FilePath;
            if (problem != null)
            {
                statusSaved.Text = problem;
                statusSaved.ForeColor = Theme.BadFore;
                return;
            }
            statusSaved.ForeColor = Color.Black;
            string stamp = lastWriteUtc > DateTime.MinValue ? lastWriteUtc.ToLocalTime().ToString("dd.MM.yyyy HH:mm") : "–";
            string import = data.Import != null && DateTime.TryParse(data.Import.Am, out DateTime im) ? " · aus Excel übernommen am " + im.ToString("dd.MM.yyyy") : "";
            statusSaved.Text = data.Rows.Count + " Zeilen · zuletzt gespeichert " + stamp + import;
        }

        public void ShowInPlan(IEnumerable<Guid> rowIds, string caption)
        {
            tabs.SelectedIndex = 0;
            planTab.ShowOnly(rowIds, caption);
        }

        // ------------------------------------------------------------------
        // Excel übernehmen
        // ------------------------------------------------------------------

        internal void ImportExcel(string path)
        {
            planTab.EndEditing();
            rohbauTab.EndEditing();
            if (path == null)
            {
                using (var dlg = new OpenFileDialog
                {
                    Title = "Excel-Datei übernehmen",
                    Filter = "Excel-Arbeitsmappe (*.xlsm;*.xlsx)|*.xlsm;*.xlsx|Alle Dateien (*.*)|*.*",
                    InitialDirectory = Directory.Exists(@"S:\Arbeitsvorbereitung\Produktionsplanung") ? @"S:\Arbeitsvorbereitung\Produktionsplanung" : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                })
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    path = dlg.FileName;
                }
            }
            ImportResult result;
            Cursor previous = Cursor.Current;
            Cursor.Current = Cursors.WaitCursor;
            try
            {
                result = ExcelImport.Read(path);
            }
            catch (Exception ex)
            {
                Cursor.Current = previous;
                MessageBox.Show(this, "Die Excel-Datei konnte nicht gelesen werden:\n" + path + "\n\n" + ex.Message,
                    "Excel übernehmen", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            Cursor.Current = previous;

            string details = result.Summary + (result.Notes.Count > 0 ? "\n\nHinweise:\n• " + string.Join("\n• ", result.Notes) : "");
            string intro = "Gelesen aus „" + Path.GetFileName(path) + "“ (gespeicherter Stand der Datei – ungespeicherte Änderungen in Excel fehlen).\n\n" +
                           (data.Rows.Count > 0
                               ? "Achtung: Die " + data.Rows.Count + " Zeilen im Programm werden durch den Stand der Excel-Datei ersetzt. Vorher wird eine Sicherung angelegt (Ordner „Sicherungen“)."
                               : "Die Daten werden in die Datendatei des Programms übernommen.");
            if (!SelfTest.Active && !Prompt.Confirm(this, "Excel übernehmen", intro, details, "Übernehmen")) return;
            try
            {
                var log = new ChangeLog();
                log.Add("Alle", Path.GetFileName(path), "Excel übernommen", data.Rows.Count + " Zeilen", result.Data.Rows.Count + " Zeilen");
                store.Overwrite(result.Data, log);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Die Übernahme konnte nicht gespeichert werden:\n" + ex.Message, "Excel übernehmen", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (result.Department.Length > 0) settings.Abteilung = result.Department;
            settings.Save();
            TryReload(true);
            planTab.ClearFilters();
            planTab.ScrollToToday();
            DepartmentChanged?.Invoke(this, EventArgs.Empty);
        }

        // ------------------------------------------------------------------
        // Einstellungen
        // ------------------------------------------------------------------

        private void ShowSettings()
        {
            planTab.EndEditing();
            using (var dlg = new SettingsDialog(settings, store?.FilePath ?? settings.ResolveDataFile()))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                settings.FontSize = dlg.GridFontSize;
                planTab.ApplyFontSize(settings.FontSize);
                foreach (ReportTab t in reportTabs) t.ApplyFontSize(settings.FontSize);
                rohbauTab.ApplyFontSize(settings.FontSize);

                string newSetting = dlg.DataFileSetting;
                string newPath = string.IsNullOrWhiteSpace(newSetting) ? new AppSettings { DataFile = "" }.ResolveDataFile() : newSetting;
                bool pathChanged = store == null || !string.Equals(Path.GetFullPath(newPath), store.FilePath, StringComparison.OrdinalIgnoreCase);
                if (pathChanged)
                {
                    if (!File.Exists(newPath))
                    {
                        DialogResult answer = MessageBox.Show(this,
                            "Am neuen Speicherort gibt es noch keine Datendatei:\n" + newPath +
                            "\n\nDen aktuellen Stand dorthin kopieren und ab jetzt diese Datei benutzen?",
                            "Speicherort ändern", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
                        if (answer != DialogResult.OK) { settings.Save(); return; }
                        try
                        {
                            new DataStore(newPath).Overwrite(data);
                        }
                        catch (Exception ex)
                        {
                            MessageBox.Show(this, "Die Datei konnte dort nicht angelegt werden:\n" + ex.Message,
                                "Speicherort ändern", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            settings.Save();
                            return;
                        }
                    }
                    if (OpenStore(newPath, false)) settings.DataFile = newSetting;
                }
                else
                {
                    settings.DataFile = newSetting;
                }
                settings.Save();
            }
        }
    }
}
