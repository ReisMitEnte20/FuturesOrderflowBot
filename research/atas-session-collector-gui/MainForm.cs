using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AtasSessionCollector;

public sealed class MainForm : Form
{
    private readonly ToolPaths _tools = new();

    private readonly DateTimePicker _from = new() { Format = DateTimePickerFormat.Short, Width = 120 };
    private readonly DateTimePicker _to = new() { Format = DateTimePickerFormat.Short, Width = 120 };
    private readonly ComboBox _session = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly ComboBox _speed = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 };
    private readonly TextBox _instrument = new() { Text = "MNQ", ReadOnly = true, Width = 90 };
    private readonly TextBox _output = new() { Text = "", Width = 360, ReadOnly = true };   // Datenordner (portabel, per Durchsuchen gewaehlt)
    private readonly Button _browse = new() { Text = "\u2026", Width = 32 };
    // Benutzerdefinierter Zeitraum (nur aktiv bei Session "Benutzerdefiniert")
    private readonly TextBox _cStart = new() { Text = "14:30:00", Width = 80 };
    private readonly TextBox _cEnd = new() { Text = "14:32:00", Width = 80 };
    private readonly ComboBox _cZone = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };

    private readonly Label _summary = new() { AutoSize = false, Height = 54, Dock = DockStyle.Top, Padding = new Padding(4) };
    private readonly ListView _grid = new() { View = View.Details, FullRowSelect = true, GridLines = true, Dock = DockStyle.Fill };

    private readonly Button _start = new() { Text = "Start", Width = 110, Height = 34 };
    private readonly Button _resume = new() { Text = "Fortsetzen", Width = 110, Height = 34 };
    private readonly Button _stop = new() { Text = "Kontrolliert stoppen", Width = 150, Height = 34, Enabled = false };
    private readonly Button _openDir = new() { Text = "Ausgabeordner oeffnen", Width = 170, Height = 34 };
    private readonly Button _copyRec = new() { Text = "Recorder-Ordner kopieren", Width = 190, Height = 34 };
    private readonly Button _hardstop = new() { Text = "ALLES BEENDEN (Not-Aus)", Width = 190, Height = 34, ForeColor = Color.White, BackColor = Color.Firebrick, FlatStyle = FlatStyle.Flat };

    private readonly Label _stepLabel = new() { AutoSize = false, Dock = DockStyle.Top, Height = 24, Font = new Font(SystemFonts.DefaultFont, FontStyle.Bold) };
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Top, Height = 18, Style = ProgressBarStyle.Continuous };
    private readonly TextBox _details = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = new Font(FontFamily.GenericMonospace, 8f), WordWrap = false };

    // Speicher / Archivierung (laeuft nie parallel zu einem Sammellauf)
    private readonly Button _arAnalyze = new() { Text = "Speicher analysieren", Width = 150, Height = 30 };
    private readonly Button _arCompress = new() { Text = "Vorhandene Aufnahmen komprimieren", Width = 230, Height = 30 };
    private readonly Button _arRestore = new() { Text = "Aufnahme wiederherstellen …", Width = 190, Height = 30 };
    private readonly Button _arStop = new() { Text = "Archivierung abbrechen", Width = 160, Height = 30, Enabled = false };
    private readonly CheckBox _arAuto = new() { Text = "Neue Aufnahmen automatisch nach dem Sammellauf komprimieren", AutoSize = true, Margin = new Padding(12, 8, 3, 3) };
    private readonly CollectorOptions _options = CollectorOptions.Load();

    // Tick-Datenbank (ganze Globex-Tage -> Parquet). Eigener Prozess (dlm.py); nie parallel zu Sammellauf/Archivierung.
    private readonly Button _dbStart = new() { Text = "Download starten", Width = 140, Height = 30 };
    private readonly Button _dbResume = new() { Text = "Pause aufheben + fortsetzen", Width = 190, Height = 30 };
    private readonly Button _dbStop = new() { Text = "Download stoppen", Width = 140, Height = 30, Enabled = false };
    private readonly Button _dbPlan = new() { Text = "Plan / Status", Width = 110, Height = 30 };
    private readonly Button _dbConfig = new() { Text = "Konfiguration …", Width = 120, Height = 30 };
    private readonly Button _dbCenter = new() { Text = "Data Center öffnen", Width = 140, Height = 30 };
    private readonly Label _dbStatus = new() { AutoSize = false, Width = 1000, Height = 20, Margin = new Padding(3, 4, 3, 3) };
    private readonly System.Windows.Forms.Timer _dbTimer = new() { Interval = 5000 };
    private DatabaseRunner? _db;
    private ArchiveRunner? _archive;
    private bool _archiveBusy;

    private readonly Dictionary<DateOnly, ListViewItem> _rows = new();
    private CollectorRunner? _runner;
    private CancellationTokenSource? _cts;
    private RunPlan? _plan;

    public MainForm()
    {
        Text = $"ATAS-Session-Collector v{Program.AppVersion}";
        Width = 1080; Height = 890; StartPosition = FormStartPosition.CenterScreen; MinimumSize = new Size(900, 700);

        foreach (var s in SessionCalendar.Sessions) _session.Items.Add(s.DisplayName);
        _session.Items.Add("Benutzerdefiniert (Uhrzeit + Zeitzone)");
        foreach (var z in SessionCalendar.CustomZones) _cZone.Items.Add(z.Display);
        _cZone.SelectedIndex = 0;
        _session.SelectedIndex = 0;
        _speed.Items.AddRange(new object[] { "0.1x", "0.3x", "0.5x", "1x", "5x", "10x", "100x", "1000x" });
        _speed.SelectedItem = "100x";
        _from.Value = new DateTime(2026, 10, 26);
        _to.Value = new DateTime(2026, 10, 28);
        var savedData = AppPaths.LoadDataDir();           // dauerhaft gespeicherter Datenordner (falls vorhanden)
        // Portabel/universell: ohne gespeicherte Wahl den Standard NEBEN der EXE vorbelegen (kein festes F:).
        _output.Text = !string.IsNullOrWhiteSpace(savedData) ? savedData! : AppPaths.DefaultDataDir;
        ApplyPrefill();   // optionale Startwerte per Kommandozeile (Komfort/Deep-Link)

        BuildLayout();

        _from.ValueChanged += (_, _) => RefreshPreview();
        _to.ValueChanged += (_, _) => RefreshPreview();
        _session.SelectedIndexChanged += (_, _) => RefreshPreview();
        _speed.SelectedIndexChanged += (_, _) => RefreshPreview();
        _cStart.TextChanged += (_, _) => RefreshPreview();
        _cEnd.TextChanged += (_, _) => RefreshPreview();
        _cZone.SelectedIndexChanged += (_, _) => RefreshPreview();
        _output.TextChanged += (_, _) => RefreshPreview();
        _browse.Click += (_, _) => BrowseOutput();
        _start.Click += async (_, _) => await StartRun(resume: false);
        _resume.Click += async (_, _) => await StartRun(resume: true);
        _stop.Click += (_, _) => StopRun();
        _openDir.Click += (_, _) => OpenDir();
        _copyRec.Click += (_, _) => CopyRecorderPath();
        _hardstop.Click += (_, _) => HardStop();
        _arAuto.Checked = _options.autoArchiveAfterRun;
        _arAuto.CheckedChanged += (_, _) => { _options.autoArchiveAfterRun = _arAuto.Checked; try { _options.Save(); } catch (Exception ex) { AppendDetail("Option nicht gespeichert: " + ex.Message); } };
        _arAnalyze.Click += async (_, _) => await ArchiveAnalyze();
        _arCompress.Click += async (_, _) => await ArchiveCompress(null, ask: true);
        _arRestore.Click += async (_, _) => await ArchiveRestore();
        _db = new DatabaseRunner(_tools);
        _dbStart.Click += (_, _) => DbStart(resume: false);
        _dbResume.Click += (_, _) => DbStart(resume: true);
        _dbStop.Click += (_, _) => { _db?.RequestStop(); _dbStop.Enabled = false; _dbStatus.Text = "Stopp angefordert – der laufende Tag wird kontrolliert beendet."; };
        _dbPlan.Click += (_, _) => DbPlan();
        _dbConfig.Click += (_, _) => DbConfig();
        _dbCenter.Click += (_, _) => OpenUrl("http://127.0.0.1:5899/datacenter");
        _dbTimer.Tick += (_, _) => DbRefresh();
        _dbTimer.Start();
        _arStop.Click += (_, _) => { _archive?.RequestStop(); _arStop.Enabled = false; _stepLabel.Text = "Archivierung: Abbruch angefordert - aktuelle Datei wird verworfen, Original bleibt."; };

        RefreshPreview();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        EnsureDataDir();
    }

    // Beim ersten Start (oder ungueltigem gespeicherten Pfad) den Datenordner waehlen lassen und dauerhaft speichern.
    // Kein stiller Fallback: wird keiner gewaehlt, bleibt die App ohne Datenordner (Start zeigt dann einen klaren Fehler).
    private void EnsureDataDir()
    {
        // Universell: ist der (ggf. portabel vorbelegte) Datenordner nutzbar, wird er still angelegt + dauerhaft
        // gespeichert (kein Zwang auf ein bestimmtes Laufwerk). Nur wenn er NICHT beschreibbar ist (z. B. Paket in
        // schreibgeschuetztem Pfad), zur Auswahl auffordern.
        if (!string.IsNullOrWhiteSpace(_output.Text) && AppPaths.Validate(_output.Text, out _))
        {
            AppPaths.EnsureSubdirs(_output.Text);
            AppPaths.SaveDataDir(_output.Text);
            RefreshPreview();
            return;
        }
        MessageBox.Show(this,
            "Bitte den Datenordner waehlen. Darunter werden Collections, Recordings und Logs abgelegt.\n" +
            "Der Ordner wird dauerhaft gespeichert und von Collector und Recorder verwendet.",
            "Datenordner waehlen", MessageBoxButtons.OK, MessageBoxIcon.Information);
        ChooseDataDir();
    }

    private void ChooseDataDir()
    {
        using var dlg = new FolderBrowserDialog { Description = "Datenordner fuer ATAS-Session-Collector waehlen", UseDescriptionForTitle = true };
        if (Directory.Exists(_output.Text)) dlg.SelectedPath = _output.Text;
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (!AppPaths.Validate(dlg.SelectedPath, out var why))
        {
            MessageBox.Show(this, "Datenordner nicht verwendbar: " + why + "\nKein Ausweich-Speicherort – bitte anderen Ordner waehlen.",
                "Datenordner ungueltig", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        AppPaths.EnsureSubdirs(dlg.SelectedPath);
        AppPaths.SaveDataDir(dlg.SelectedPath);
        _output.Text = dlg.SelectedPath;
        RefreshPreview();
    }

    private void ApplyPrefill()
    {
        var a = Environment.GetCommandLineArgs();
        string Get(string k) { int i = Array.FindIndex(a, x => x.Equals(k, StringComparison.OrdinalIgnoreCase)); return i >= 0 && i + 1 < a.Length ? a[i + 1] : ""; }
        if (DateOnly.TryParse(Get("--from"), System.Globalization.CultureInfo.InvariantCulture, out var f)) _from.Value = f.ToDateTime(TimeOnly.MinValue);
        if (DateOnly.TryParse(Get("--to"), System.Globalization.CultureInfo.InvariantCulture, out var t)) _to.Value = t.ToDateTime(TimeOnly.MinValue);
        var sess = Get("--session");
        int si = Array.FindIndex(SessionCalendar.Sessions.ToArray(), x => x.Name.Equals(sess, StringComparison.OrdinalIgnoreCase));
        if (si >= 0) _session.SelectedIndex = si;
        var sp = Get("--speed");
        if (sp != "" && _speed.Items.Contains(sp)) _speed.SelectedItem = sp;
        var outp = Get("--output");
        if (outp != "") _output.Text = outp;
    }

    private void BuildLayout()
    {
        var inputs = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, Padding = new Padding(8), Height = 150 };
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        void Row(string l1, Control c1, string? l2 = null, Control? c2 = null)
        {
            inputs.Controls.Add(new Label { Text = l1, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 3, 3) });
            inputs.Controls.Add(c1);
            inputs.Controls.Add(new Label { Text = l2 ?? "", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 3, 3) });
            inputs.Controls.Add(c2 ?? new Label());
        }

        Row("Von (Datum):", _from, "Bis (Datum):", _to);
        Row("Session:", _session, "Geschwindigkeit:", _speed);
        var custom = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0) };
        custom.Controls.Add(new Label { Text = "Start", AutoSize = true, Margin = new Padding(3, 8, 3, 3) }); custom.Controls.Add(_cStart);
        custom.Controls.Add(new Label { Text = "Ende", AutoSize = true, Margin = new Padding(3, 8, 3, 3) }); custom.Controls.Add(_cEnd);
        custom.Controls.Add(new Label { Text = "(HH:mm:ss, je Tag)", AutoSize = true, Margin = new Padding(3, 8, 3, 3) });
        Row("Benutzerdefiniert:", custom, "Zeitzone:", _cZone);
        var outPanel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0) };
        outPanel.Controls.Add(_output); outPanel.Controls.Add(_browse);
        Row("Instrument:", _instrument, "Datenordner:", outPanel);

        var runBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(8, 6, 8, 6) };
        runBar.Controls.AddRange(new Control[] { _start, _resume, _stop, _openDir, _copyRec, _hardstop });

        var archiveBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 66, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(8, 2, 8, 2), WrapContents = true };
        archiveBar.Controls.Add(new Label { Text = "Speicher / Archivierung:", AutoSize = true, Margin = new Padding(3, 9, 6, 3), Font = new Font(SystemFonts.DefaultFont, FontStyle.Bold) });
        archiveBar.Controls.AddRange(new Control[] { _arAnalyze, _arCompress, _arRestore, _arStop });
        archiveBar.SetFlowBreak(_arStop, true);                 // Option in eigener Zeile (Text vollstaendig sichtbar)
        _arAuto.Margin = new Padding(158, 2, 3, 3);
        archiveBar.Controls.Add(_arAuto);

        _grid.Columns.Add("Datum", 90);
        _grid.Columns.Add("Status", 150);
        _grid.Columns.Add("Lokal (Session)", 150);
        _grid.Columns.Add("Deutsch (Berlin)", 150);
        _grid.Columns.Add("UTC", 150);
        _grid.Columns.Add("Trades", 80, HorizontalAlignment.Right);
        _grid.Columns.Add("Volumen", 80, HorizontalAlignment.Right);
        _grid.Columns.Add("Hinweis", 140);

        var gridHost = new Panel { Dock = DockStyle.Fill };
        gridHost.Controls.Add(_grid);

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 420 };
        split.Panel1.Controls.Add(gridHost);
        split.Panel1.Controls.Add(_summary);
        var detailsHost = new Panel { Dock = DockStyle.Fill };
        detailsHost.Controls.Add(_details);
        detailsHost.Controls.Add(new Label { Text = "Verlauf / Details:", Dock = DockStyle.Top, Height = 18, Padding = new Padding(2) });
        split.Panel2.Controls.Add(detailsHost);
        split.Panel2.Controls.Add(_progress);
        split.Panel2.Controls.Add(_stepLabel);

        var dbBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 66, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(8, 2, 8, 2), WrapContents = true };
        dbBar.Controls.Add(new Label { Text = "Tick-Datenbank (ganze Tage):", AutoSize = true, Margin = new Padding(3, 9, 6, 3), Font = new Font(SystemFonts.DefaultFont, FontStyle.Bold) });
        dbBar.Controls.AddRange(new Control[] { _dbStart, _dbResume, _dbStop, _dbPlan, _dbConfig, _dbCenter });
        dbBar.SetFlowBreak(_dbCenter, true);
        _dbStatus.Margin = new Padding(178, 2, 3, 3);
        dbBar.Controls.Add(_dbStatus);

        Controls.Add(split);
        Controls.Add(dbBar);
        Controls.Add(archiveBar);
        Controls.Add(runBar);
        Controls.Add(inputs);
    }

    // ---------------- Vorschau ----------------
    private bool IsCustom => _session.SelectedIndex >= SessionCalendar.Sessions.Count;

    /// <summary>Aktuelle Session; bei "Benutzerdefiniert" aus Start/Ende/Zeitzone. Fehler -> null + Grund.</summary>
    private SessionDef? TryCurrentSession(out string? error)
    {
        error = null;
        _cStart.Enabled = _cEnd.Enabled = _cZone.Enabled = IsCustom;
        if (!IsCustom) return SessionCalendar.Sessions[_session.SelectedIndex];
        if (!SessionCalendar.TryParseClock(_cStart.Text, out var st)) { error = "Startzeit ungueltig (Format HH:mm:ss)."; return null; }
        if (!SessionCalendar.TryParseClock(_cEnd.Text, out var en)) { error = "Endzeit ungueltig (Format HH:mm:ss)."; return null; }
        error = SessionCalendar.ValidateCustom(st, en);
        if (error != null) return null;
        return SessionCalendar.Custom(st, en, SessionCalendar.CustomZones[Math.Max(0, _cZone.SelectedIndex)].TzId);
    }

    private SessionDef CurrentSession => TryCurrentSession(out _) ?? SessionCalendar.Sessions[0];

    private (DateOnly from, DateOnly to) Range()
    {
        var f = DateOnly.FromDateTime(_from.Value.Date);
        var t = DateOnly.FromDateTime(_to.Value.Date);
        return f <= t ? (f, t) : (t, f);
    }

    private void RefreshPreview()
    {
        var (from, to) = Range();
        var s0 = TryCurrentSession(out var sessErr);
        if (s0 == null)
        {
            _grid.Items.Clear(); _rows.Clear();
            _summary.Text = "Benutzerdefinierter Zeitraum ungueltig: " + sessErr;
            return;
        }
        var s = s0;
        var days = SessionCalendar.PlanRange(from, to, s);
        _rows.Clear();
        _grid.BeginUpdate();
        _grid.Items.Clear();
        foreach (var d in days)
        {
            var it = new ListViewItem(d.Date.ToString("yyyy-MM-dd"));
            it.SubItems.Add(d.WillRecord ? (d.Status == DayStatus.EarlyCloseTrading ? "geplant (verkuerzt)" : "geplant") : d.Status.ToString());
            string tf = IsCustom ? "HH:mm:ss" : "HH:mm";
            it.SubItems.Add($"{d.LocalStart.ToString(tf)}\u2013{d.LocalEnd.ToString(tf)}");
            it.SubItems.Add(d.Status == DayStatus.Invalid ? "-" : $"{d.BerlinStart.ToString(tf)}\u2013{d.BerlinEnd.ToString(tf)}");
            it.SubItems.Add(d.Status == DayStatus.Invalid ? "-" : $"{d.UtcStart.ToString(tf)}Z\u2013{d.UtcEnd.ToString(tf)}Z");
            it.SubItems.Add("");
            it.SubItems.Add("");
            it.SubItems.Add(d.Reason ?? "");
            if (!d.WillRecord) it.ForeColor = Color.Gray;
            _grid.Items.Add(it);
            _rows[d.Date] = it;
        }
        _grid.EndUpdate();

        int planned = days.Count(d => d.WillRecord), skipped = days.Count - planned;
        string collName = SessionCalendar.CollectionFolderName(_instrument.Text, s, from, to);
        string dd = _output.Text;
        string recPath = string.IsNullOrWhiteSpace(dd) ? "(Datenordner waehlen)" : AppPaths.Recordings(dd);
        _summary.Text =
            $"Session: {s.DisplayName}{(IsCustom ? $" {s.LocalStart:hh\\:mm\\:ss}\u2013{s.LocalEnd:hh\\:mm\\:ss}" : "")}  |  Zeitzone: {s.TzIana}  |  Geschwindigkeit: {_speed.SelectedItem}  |  Instrument: {_instrument.Text}\n" +
            $"Geplante Aufnahme-Tage: {planned}   (kalendarisch uebersprungen: {skipped})   |   Ausgabe-Collection: {collName}\n" +
            $"Recorder-Ordner (wird dem Recorder automatisch uebergeben, keine Eingabe in ATAS noetig): {recPath}";
    }

    private void BrowseOutput() => ChooseDataDir();

    private void OpenDir()
    {
        string dir = !string.IsNullOrWhiteSpace(_output.Text) ? AppPaths.Collections(_output.Text) : _output.Text;
        try
        {
            if (string.IsNullOrWhiteSpace(dir)) { MessageBox.Show(this, "Noch kein Datenordner gewaehlt."); return; }
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(this, "Ordner nicht zu oeffnen: " + ex.Message); }
    }

    private void CopyRecorderPath()
    {
        if (string.IsNullOrWhiteSpace(_output.Text)) { MessageBox.Show(this, "Noch kein Datenordner gewaehlt."); return; }
        var rec = AppPaths.Recordings(_output.Text);
        try { Clipboard.SetText(rec); MessageBox.Show(this, "Recorder-Ordner in die Zwischenablage kopiert:\n\n" + rec + "\n\nDer Recorder erhaelt diesen Ordner automatisch ueber die gemeinsame Konfiguration; in ATAS ist keine Eingabe noetig.", "Recorder-Ordner", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        catch (Exception ex) { MessageBox.Show(this, "Kopieren fehlgeschlagen: " + ex.Message); }
    }

    // ---------------- Lauf ----------------
    private async Task StartRun(bool resume)
    {
        if (_archiveBusy) { MessageBox.Show(this, "Die Archivierung laeuft noch. Bitte warten oder 'Archivierung abbrechen'.", "Archivierung aktiv", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        var runStartUtc = DateTime.UtcNow;
        var (from, to) = Range();
        var s = TryCurrentSession(out var sessErr);
        if (s == null) { MessageBox.Show(this, "Benutzerdefinierter Zeitraum ungueltig: " + sessErr, "Zeitraum", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        var days = SessionCalendar.PlanRange(from, to, s);
        var invalid = days.Where(d => d.Status == DayStatus.Invalid).ToList();
        if (invalid.Count > 0)
        { MessageBox.Show(this, "Nicht eindeutige Ortszeit:\n" + string.Join("\n", invalid.Select(d => $"{d.Date:yyyy-MM-dd}: {d.Reason}")), "Zeitumstellung", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        if (days.Count(d => d.WillRecord) == 0)
        {
            MessageBox.Show(this, "Im gewaehlten Bereich liegt kein Handelstag (nur Wochenende/Feiertage).", "Nichts zu tun", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string dataDir = _output.Text;
        if (!AppPaths.Validate(dataDir, out var dWhy))
        {
            MessageBox.Show(this, "Datenordner fehlt oder ist nicht beschreibbar: " + dWhy + "\nBitte Datenordner waehlen (kein Ausweich-Speicherort).",
                "Datenordner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            ChooseDataDir();
            return;
        }
        AppPaths.EnsureSubdirs(dataDir);

        var checks = Preconditions.CheckAll(_tools, dataDir);
        var failed = checks.Where(c => !c.Ok).ToList();
        if (failed.Count > 0)
        {
            MessageBox.Show(this,
                "Vor dem Start fehlen Voraussetzungen:\n\n" + string.Join("\n", failed.Select(c => $"\u2717 {c.Title}: {c.Detail}")),
                "Voraussetzungen nicht erfuellt", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            AppendDetail("Voraussetzungspruefung:");
            foreach (var c in checks) AppendDetail($"  [{(c.Ok ? "OK" : "FEHLT")}] {c.Title}: {c.Detail}");
            return;
        }

        _plan = new RunPlan
        {
            Instrument = _instrument.Text,
            Session = s,
            Speed = (string)_speed.SelectedItem!,
            OutputRoot = AppPaths.Collections(dataDir),
            From = from,
            To = to,
            AllDays = days,
            ProbeExe = _tools.ProbeExe,
            Python = _tools.Python,
            CollectorScript = _tools.CollectorScript,
            RecordingsDir = AppPaths.Recordings(dataDir),
        };

        SetRunning(true);
        _progress.Maximum = Math.Max(1, _plan.RecordDays.Count);
        _progress.Value = 0;
        AppendDetail($"\n=== {(resume ? "FORTSETZEN" : "START")}  {DateTime.Now:HH:mm:ss} === {_plan.RecordDays.Count} Tag(e), Speed {_plan.Speed}");

        _runner = new CollectorRunner();
        _runner.Log += line => BeginInvoke(() => AppendDetail(line));
        _runner.Step += step => BeginInvoke(() => _stepLabel.Text = step);
        _runner.DayStarted += (day, idx, total) => BeginInvoke(() =>
        {
            _stepLabel.Text = $"Tag {idx}/{total}: {day.Date:yyyy-MM-dd} wird aufgenommen \u2026";
            SetRowStatus(day.Date, "laeuft \u2026", Color.DarkBlue);
        });
        _runner.DayFinished += res => BeginInvoke(() =>
        {
            UpdateRowResult(res);
            if (res.Outcome is DayOutcome.Ok or DayOutcome.Reused or DayOutcome.NoData or DayOutcome.ReusedNoData)
                _progress.Value = Math.Min(_progress.Maximum, _progress.Value + 1);
        });

        _cts = new CancellationTokenSource();
        RunSummary? summary = null; string? error = null;
        try
        {
            summary = await Task.Run(() => _runner.RunAsync(_plan, _cts.Token));
        }
        catch (OperationCanceledException) { error = "Lauf abgebrochen."; }
        catch (Exception ex) { error = ex.Message; }

        SetRunning(false);
        if (error != null)
        {
            _stepLabel.Text = "Abgebrochen.";
            AppendDetail("Fehler: " + error);
            MessageBox.Show(this, error, "Abgebrochen", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (summary != null) ShowSummary(summary);
        // Erst NACH dem Sammellauf (Probe beendet, kein Replay mehr): in diesem Lauf importierte Tage archivieren.
        // Ein Archivierungsfehler aendert am Import nichts (die Collection wird nicht angefasst).
        if (summary != null && _arAuto.Checked) await AutoArchiveAfterRun(summary, runStartUtc);
    }

    // ---------------- Speicher / Archivierung ----------------
    private bool ArchiveReady(out string dataDir)
    {
        dataDir = _output.Text;
        if (_archiveBusy) return false;
        if (!_start.Enabled) { MessageBox.Show(this, "Waehrend eines Sammellaufs wird nicht archiviert (Replay-Leistung). Bitte nach dem Lauf erneut.", "Sammellauf aktiv"); return false; }
        if (!AppPaths.Validate(dataDir, out var why)) { MessageBox.Show(this, "Datenordner nicht verfuegbar: " + why); return false; }
        _archive = new ArchiveRunner(_tools, dataDir);
        if (!_archive.ScriptPresent) { MessageBox.Show(this, "bridge\\atas_archive.py fehlt in der Installation: " + _tools.ArchiveScript); return false; }
        return true;
    }

    // ---------------- Tick-Datenbank ----------------
    private bool DbReady(out string dataDir)
    {
        dataDir = _output.Text;
        if (_db is null || !_db.ScriptPresent) { MessageBox.Show(this, "bridge\\dataengine\\dlm.py fehlt in der Installation.", "Tick-Datenbank"); return false; }
        if (!AppPaths.Validate(dataDir, out var why)) { MessageBox.Show(this, "Datenordner nicht verfuegbar: " + why); return false; }
        return true;
    }

    private void DbStart(bool resume)
    {
        if (!DbReady(out var dataDir)) return;
        if (!_start.Enabled || _archiveBusy) { MessageBox.Show(this, "Erst den Sammellauf bzw. die Archivierung beenden – ATAS-Replay kann nur einen Lauf gleichzeitig bedienen.", "Belegt"); return; }
        if (_db!.RunningPid() is { } pid) { MessageBox.Show(this, $"Der Download laeuft bereits (PID {pid}).", "Tick-Datenbank"); return; }
        var c = _db.EnsureConfig(dataDir);
        if (!resume)
        {
            c["from"] = DateOnly.FromDateTime(_from.Value).ToString("yyyy-MM-dd");
            c["to"] = DateOnly.FromDateTime(_to.Value).ToString("yyyy-MM-dd");
            _db.SaveConfig(c);
        }
        var (code, plan) = _db.RunShort("plan");
        AppendDetail("\n=== TICK-DATENBANK PLAN " + DateTime.Now.ToString("HH:mm:ss") + " ===\n" + plan.Trim());
        if (code != 0) { MessageBox.Show(this, "Plan fehlgeschlagen:\n" + plan, "Tick-Datenbank", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        var ok = MessageBox.Show(this,
            $"Ganze CME-Globex-Tage {DatabaseRunner.Str(c, "from")} bis {DatabaseRunner.Str(c, "to")} ({DatabaseRunner.Str(c, "instrument")}, Monatskontrakt laut Rollkalender) " +
            $"per ATAS-Replay laden und als geprüfte Parquet-Dateien speichern.\n\nZiel: {DatabaseRunner.Str(c, "tickdbRoot")}\n\n" +
            "ATAS muss laufen (Chart mit dem passenden Kontrakt, Replay verfügbar). Bei einem systematischen Fehler pausiert der Lauf sofort. " +
            "Live-Zeitfenster aus der Konfiguration werden nicht berührt.\n\n" + (resume ? "Pause aufheben und fortsetzen?" : "Jetzt starten?"),
            "Tick-Datenbank", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (ok != DialogResult.Yes) return;
        var reg = DatabaseRunner.RegisterForDashboard(DatabaseRunner.Str(c, "tickdbRoot")!, DatabaseRunner.Str(c, "stateDir")!);
        if (reg != null) AppendDetail("Dashboard-Zuordnung: " + reg);
        try { AppendDetail("Download gestartet, Log: " + _db.Start(resume)); }
        catch (Exception ex) { MessageBox.Show(this, "Start fehlgeschlagen: " + ex.Message, "Tick-Datenbank"); }
        DbRefresh();
    }

    private void DbPlan()
    {
        if (!DbReady(out var dataDir)) return;
        _db!.EnsureConfig(dataDir);
        var (_, txt) = _db.RunShort("status");
        AppendDetail("\n=== TICK-DATENBANK STATUS " + DateTime.Now.ToString("HH:mm:ss") + " ===\n" + txt.Trim());
    }

    private void DbConfig()
    {
        if (!DbReady(out var dataDir)) return;
        _db!.EnsureConfig(dataDir);
        try { Process.Start(new ProcessStartInfo("notepad.exe", "\"" + _db.ConfigPath + "\"") { UseShellExecute = false }); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }

    private void DbRefresh()
    {
        if (_db is null) return;
        var pid = _db.RunningPid();
        var line = _db.Describe(out var paused);
        _dbStart.Enabled = pid is null;
        _dbResume.Enabled = pid is null && paused != null;
        _dbStop.Enabled = pid is not null;
        _dbStatus.ForeColor = paused != null ? Color.Firebrick : pid is not null ? Color.DarkGreen : SystemColors.ControlText;
        _dbStatus.Text = (pid is not null ? "LÄUFT – " : paused != null ? "PAUSIERT: " + paused + " – " : "") + (line ?? "noch kein Download");
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private void SetArchiveBusy(bool busy)
    {
        _archiveBusy = busy;
        _start.Enabled = _resume.Enabled = !busy;          // kein Sammellauf waehrend der Archivierung
        _arAnalyze.Enabled = _arCompress.Enabled = _arRestore.Enabled = !busy;
        _arStop.Enabled = busy;
        _arAuto.Enabled = true;
    }

    private void WireArchiveEvents(ArchiveRunner ar, int totalRecordings)
    {
        int recIdx = 0;
        ar.Log += line => BeginInvoke(() => AppendDetail("  [archiv] " + line));
        ar.Event += ev => BeginInvoke(() =>
        {
            string kind = ev.TryGetProperty("event", out var k) ? k.GetString() ?? "" : "";
            if (kind == "recording")
            {
                recIdx++;
                _progress.Maximum = Math.Max(1, totalRecordings);
                _progress.Value = Math.Min(_progress.Maximum, Math.Max(0, recIdx - 1));
                _stepLabel.Text = $"Archivierung {recIdx}/{Math.Max(totalRecordings, recIdx)}: {ev.GetProperty("recording").GetString()} ({(ev.TryGetProperty("date", out var d) ? d.GetString() : "")})";
            }
            else if (kind == "file")
            {
                string res = ev.GetProperty("result").GetString() ?? "";
                long o = ev.TryGetProperty("origSize", out var os) && os.ValueKind == JsonValueKind.Number ? os.GetInt64() : 0;
                long z = ev.TryGetProperty("zstSize", out var zs) && zs.ValueKind == JsonValueKind.Number ? zs.GetInt64() : 0;
                AppendDetail($"  {ev.GetProperty("recording").GetString()}  {ev.GetProperty("file").GetString(),-18} {res,-16} {ArchiveRunner.Gb(o)} -> {ArchiveRunner.Gb(z)}" +
                             (ev.TryGetProperty("reason", out var why) ? "  " + why.GetString() : ""));
            }
            else if (kind == "block")
            {
                long done = ev.GetProperty("done").GetInt64(), total = Math.Max(1, ev.GetProperty("total").GetInt64());
                _stepLabel.Text = $"Archivierung {recIdx}/{Math.Max(totalRecordings, recIdx)}: {ev.GetProperty("file").GetString()} {100 * done / total} %";
            }
        });
    }

    private async Task<JsonElement?> RunAnalyze(string dataDir)
    {
        _stepLabel.Text = "Speicher wird analysiert … (nur lesend)";
        var (code, res) = await _archive!.AnalyzeAsync(dataDir);
        if (res == null || code != 0) { AppendDetail($"Analyse fehlgeschlagen (rc={code})."); return null; }
        return res;
    }

    private async Task ArchiveAnalyze()
    {
        if (!ArchiveReady(out var dataDir)) return;
        SetArchiveBusy(true);
        try
        {
            var res = await RunAnalyze(dataDir);
            if (res == null) return;
            var text = ArchiveRunner.DescribeAnalysis(res.Value);
            AppendDetail("\n=== SPEICHER-ANALYSE " + DateTime.Now.ToString("HH:mm:ss") + " ===\n" + text);
            _stepLabel.Text = "Speicher analysiert (Details unten).";
            MessageBox.Show(this, ArchiveRunner.DescribeAnalysis(res.Value, withSkippedList: false), "Speicher analysieren", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        finally { SetArchiveBusy(false); }
    }

    private async Task ArchiveCompress(IReadOnlyCollection<string>? only, bool ask)
    {
        if (!ArchiveReady(out var dataDir)) return;
        SetArchiveBusy(true);
        try
        {
            int total;
            if (ask)
            {
                var pre = await RunAnalyze(dataDir);
                if (pre == null) return;
                total = pre.Value.GetProperty("eligible").GetArrayLength();
                AppendDetail("\n=== VORSCHAU ARCHIVIERUNG ===\n" + ArchiveRunner.DescribeAnalysis(pre.Value));
                if (total == 0) { MessageBox.Show(this, "Keine weiteren Aufnahmen zum Komprimieren.\n\n" + ArchiveRunner.DescribeAnalysis(pre.Value, false), "Nichts zu tun"); return; }
                var ok = MessageBox.Show(this,
                    ArchiveRunner.DescribeAnalysis(pre.Value, false) +
                    "\nJede Datei wird verlustfrei komprimiert (zstd), vollstaendig zurueckgelesen und per SHA-256 verglichen; erst dann wird das " +
                    "Rohoriginal entfernt. Collections bleiben unveraendert. Abbruch jederzeit moeglich, Fortsetzen mit demselben Knopf.\n\nJetzt komprimieren?",
                    "Vorhandene Aufnahmen komprimieren", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (ok != DialogResult.Yes) return;
            }
            else total = only?.Count ?? 0;
            WireArchiveEvents(_archive!, total);
            AppendDetail($"\n=== ARCHIVIERUNG START {DateTime.Now:HH:mm:ss} ===");
            var (code, res) = await _archive!.CompressAsync(dataDir, only);
            string text = res != null ? ArchiveRunner.DescribeCompress(res.Value) : $"Archivierung ohne Ergebnis beendet (rc={code}).";
            AppendDetail(text);
            _progress.Value = _progress.Maximum;
            _stepLabel.Text = text.Split('\n')[0];
            if (ask) MessageBox.Show(this, text, "Archivierung", MessageBoxButtons.OK, code == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        finally { SetArchiveBusy(false); }
    }

    private async Task AutoArchiveAfterRun(RunSummary s, DateTime runStartUtc)
    {
        try
        {
            var mp = Path.Combine(s.CollectionDir, "collection_manifest.json");
            if (!File.Exists(mp)) return;
            var ids = ArchiveRunner.RecordingsCommittedSince(File.ReadAllText(mp), runStartUtc);
            AppendDetail($"\n[Archivierung] {ids.Count} in diesem Lauf importierte Aufnahme(n) vorgemerkt.");
            if (ids.Count == 0) return;
            await ArchiveCompress(ids, ask: false);
        }
        catch (Exception ex) { AppendDetail("[Archivierung] nicht ausgefuehrt: " + ex.Message + " (Importierte Tage bleiben unveraendert.)"); }
    }

    private async Task ArchiveRestore()
    {
        if (!ArchiveReady(out var dataDir)) return;
        using var dlg = new FolderBrowserDialog { Description = "Archivierte Aufnahme (Ordner unter Recordings) waehlen", UseDescriptionForTitle = true, SelectedPath = AppPaths.Recordings(dataDir) };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var dir = dlg.SelectedPath;
        if (!Directory.EnumerateFiles(dir, "*.zst").Any()) { MessageBox.Show(this, "In diesem Ordner liegen keine .zst-Archive.", "Nichts wiederherzustellen"); return; }
        if (MessageBox.Show(this, $"Aufnahme {Path.GetFileName(dir)} bytegenau wiederherstellen?\n\nJede Datei wird entpackt und per SHA-256 gegen den archivierten Pruefwert verglichen; erst dann wird das Archiv entfernt. " +
                              "Die Aufnahme wird danach nicht mehr automatisch komprimiert.", "Aufnahme wiederherstellen", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        SetArchiveBusy(true);
        try
        {
            WireArchiveEvents(_archive!, 1);
            var (code, res) = await _archive!.RestoreAsync(dir);
            string text = res == null ? $"Wiederherstellung ohne Ergebnis (rc={code})."
                : (res.Value.TryGetProperty("ok", out var ok) && ok.GetBoolean() ? "Wiederherstellung erfolgreich: alle Dateien bytegenau (SHA-256) zurueckgewandelt."
                   : "Wiederherstellung NICHT vollstaendig - Archive bleiben erhalten:\n" + res.Value.ToString());
            AppendDetail(text);
            MessageBox.Show(this, text, "Aufnahme wiederherstellen");
        }
        finally { SetArchiveBusy(false); }
    }

    private void StopRun()
    {
        _runner?.RequestStop();
        _stop.Enabled = false;
        _stop.Text = "Stoppe \u2026";
        _stepLabel.Text = "Kontrollierter Stopp angefordert \u2013 Wiedergabe wird beendet, Recorder entfernt, Writer abgeschlossen; kein weiterer Tag.";
        AppendDetail("[Bedienung] Kontrolliert stoppen angefordert (kein Prozess-Kill).");
    }

    // Not-Aus: Dieses Programm und ALLE zugehoerigen Hintergrundprozesse (Aufnahme-Steuerung + deren
    // Python-Prozesse) sofort hart beenden. ATAS (OFT.Platform) wird NICHT angefasst.
    private void HardStop()
    {
        var r = MessageBox.Show(this,
            "NOT-AUS: Dieses Programm wird komplett beendet und alle zugehoerigen Hintergrundprozesse\n" +
            "(Aufnahme-Steuerung 'AtasReplayProbe' und deren Python-Prozesse) werden SOFORT hart abgebrochen.\n\n" +
            "ATAS selbst wird NICHT beendet. Ein gerade laufender Tag wird NICHT sauber finalisiert\n" +
            "(fuer sauberes Beenden stattdessen 'Kontrolliert stoppen' verwenden).\n\n" +
            "Wirklich alles sofort beenden?",
            "Alles beenden (Not-Aus)", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (r != DialogResult.Yes) return;

        // 1) Laufende Aufnahme-Steuerung samt Kindprozessen (Python) toeten.
        try { _runner?.KillCurrentTree(); } catch { }
        try { _cts?.Cancel(); } catch { }

        // 2) Etwaige verwaiste Probe-Prozesse (eindeutiger Name) samt Kindern toeten – NIE ATAS/OFT.Platform.
        KillProbeProcesses();

        // 3) Dieses Programm hart beenden – nichts bleibt im Hintergrund.
        Environment.Exit(0);
    }

    // Toetet nur Prozesse mit dem eindeutigen Namen unserer Aufnahme-Steuerung (samt deren Kindprozessen,
    // z. B. Python). ATAS (OFT.Platform) oder beliebige andere python.exe werden NICHT angefasst.
    private static void KillProbeProcesses()
    {
        Process[] procs;
        try { procs = Process.GetProcessesByName("AtasReplayProbe"); } catch { return; }
        foreach (var p in procs)
        {
            try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch { }
            try { p.Dispose(); } catch { }
        }
    }

    private void SetRunning(bool running)
    {
        _start.Enabled = _resume.Enabled = !running;
        _from.Enabled = _to.Enabled = _session.Enabled = _speed.Enabled = _output.Enabled = _browse.Enabled = !running;
        _stop.Enabled = running;
        if (!running) _stop.Text = "Kontrolliert stoppen";
        _openDir.Enabled = true;
        _arAnalyze.Enabled = _arCompress.Enabled = _arRestore.Enabled = !running && !_archiveBusy;   // nie parallel zum Replay
    }

    private void SetRowStatus(DateOnly d, string status, Color color)
    {
        if (_rows.TryGetValue(d, out var it)) { it.SubItems[1].Text = status; it.ForeColor = color; }
    }

    private void UpdateRowResult(DayResult r)
    {
        if (!_rows.TryGetValue(r.Date, out var it)) return;
        it.SubItems[1].Text = r.OutcomeText;
        it.SubItems[5].Text = r.Trades > 0 ? r.Trades.ToString("#,0") : "";
        it.SubItems[6].Text = r.Volume > 0 ? r.Volume.ToString("#,0") : "";
        it.SubItems[7].Text = r.Detail;
        if (r.RuntimeSec > 0) it.SubItems[7].Text += $"  ({CollectorRunner.FormatDur(r.RuntimeSec)})";
        it.ForeColor = r.Outcome switch
        {
            DayOutcome.Ok => Color.DarkGreen,
            DayOutcome.Reused => Color.SeaGreen,
            DayOutcome.NoData or DayOutcome.ReusedNoData => Color.DarkGoldenrod,
            DayOutcome.Failed => Color.Firebrick,
            DayOutcome.Stopped => Color.DimGray,
            _ => Color.Gray,
        };
    }

    private void ShowSummary(RunSummary s)
    {
        _stepLabel.Text = s.Complete ? "Fertig \u2013 alle geplanten Tage in gemeinsamer trades.csv." : "Beendet \u2013 unvollstaendig (siehe Hinweise).";
        AppendDetail($"\n=== ERGEBNIS: {(s.Complete ? "VOLLSTAENDIG" : "UNVOLLSTAENDIG")}  Trades={s.TotalTrades:#,0}  Volumen={s.TotalVolume:#,0}  CSV={s.CsvBytes / (1024.0 * 1024):0.0} MiB ===");
        if (s.StopReason != "") AppendDetail("Grund: " + s.StopReason);
        AppendDetail("Ausgabeordner: " + s.CollectionDir);
        string msg = (s.Complete ? "Sammellauf vollstaendig." : "Sammellauf beendet (unvollstaendig).") +
            $"\n\nTrades gesamt: {s.TotalTrades:#,0}\nVolumen gesamt: {s.TotalVolume:#,0}\ntrades.csv: {s.CsvBytes / (1024.0 * 1024):0.0} MiB" +
            (s.StopReason == "" ? "" : "\n\nHinweis: " + s.StopReason) +
            "\n\nAusgabeordner:\n" + s.CollectionDir;
        MessageBox.Show(this, msg, s.Complete ? "Fertig" : "Beendet",
            MessageBoxButtons.OK, s.Complete ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    private void AppendDetail(string line)
    {
        if (_details.TextLength > 200_000) _details.Text = _details.Text[^100_000..];
        _details.AppendText(line + Environment.NewLine);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_start.Enabled && _runner != null) // laeuft gerade
        {
            var r = MessageBox.Show(this,
                "Ein Aufnahmelauf laeuft. Jetzt beenden? Der laufende Tag wird NICHT sauber finalisiert, wenn das Programm hart geschlossen wird.\n\nEmpfehlung: 'Kontrolliert stoppen' verwenden und warten.",
                "Lauf aktiv", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (r != DialogResult.Yes) { e.Cancel = true; return; }
            _runner?.RequestStop();
        }
        if (_archiveBusy)
        {
            var r = MessageBox.Show(this,
                "Die Archivierung laeuft. Beim Schliessen wird sie abgebrochen: die gerade bearbeitete Datei bleibt als Original erhalten, " +
                "ein halbes Archiv wird beim naechsten Lauf verworfen. Fortsetzen spaeter mit 'Vorhandene Aufnahmen komprimieren'.\n\nJetzt schliessen?",
                "Archivierung aktiv", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (r != DialogResult.Yes) { e.Cancel = true; return; }
            _archive?.RequestStop();
            _archive?.KillCurrentTree();
        }
        base.OnFormClosing(e);
    }
}
