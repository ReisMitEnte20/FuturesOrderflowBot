using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Automation;

namespace AtasReplayProbe;

// ATAS 8.0.16: Dialog 'Market Replay-Einstellungen' (AutomationId 'ReplaySettingsDialog'), geoeffnet ueber den Player-Button
// 'SettingsButton'. Der Dialog ist ein RawView-Kind des Replay-Fensters (am 15.12.2026 per UIA belegt), KEIN Desktop-Kind.
// Inhalt: RadioButtons 'Kerzen' | 'Ticks' | 'Ticks und Orderbuch (Level 2)', CheckBox 'Auto-Wiederholung', Buttons 'Abbrechen' | 'Übernehmen'.
// Lesen/Setzen nur per UIA-Pattern (SelectionItem/Toggle/Invoke); jede Aenderung wird durch erneutes Oeffnen zurueckgelesen.
internal static partial class Program
{
    internal static readonly (string Key, string Label, string AtasType)[] ReplayModes =
    {
        ("candles", "Kerzen", "CandlesAndGeneratedBestPrices"),
        ("ticks", "Ticks", "TradesAndGeneratedBestPrices"),
        ("ticksl2", "Ticks und Orderbuch (Level 2)", "TradesAndDepths"),
    };

    internal static string? ReplayModeKey(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim().ToLowerInvariant().Replace(" ", "").Replace("+", "").Replace("_", "");
        return t switch
        {
            "candles" or "kerzen" => "candles",
            "ticks" or "tick" => "ticks",
            "ticksl2" or "ticksdom" or "ticksandl2" or "ticksundorderbuch" or "l2" => "ticksl2",
            _ => null
        };
    }

    internal static string? WantReplayMode; internal static bool? WantAutoRepeat;

    internal sealed record ReplaySettingsState(string? ModeKey, bool? AutoRepeat, string Note);

    private static AutomationElement? FindRawById(AutomationElement root, string id, int maxDepth = 6)
    {
        var walker = TreeWalker.RawViewWalker;
        var q = new Queue<(AutomationElement el, int d)>(); q.Enqueue((root, 0));
        int seen = 0;
        while (q.Count > 0 && seen < 5000)
        {
            var (el, d) = q.Dequeue(); seen++;
            try { if (el.Current.AutomationId == id) return el; } catch { continue; }
            if (d >= maxDepth) continue;
            AutomationElement? c = null;
            try { c = walker.GetFirstChild(el); } catch { }
            while (c != null) { q.Enqueue((c, d + 1)); try { c = walker.GetNextSibling(c); } catch { c = null; } }
        }
        return null;
    }

    private static AutomationElement? FindReplaySettingsDialog()
    {
        var rw = ReplayWindow();
        if (rw != null && FindRawById(rw, "ReplaySettingsDialog", 3) is { } d) return d;
        foreach (var r in AtasRoots())
            if (FindRawById(r, "ReplaySettingsDialog", 3) is { } d2) return d2;
        return null;
    }

    private static ReplaySettingsState ReadReplaySettings(AutomationElement dlg)
    {
        string? mode = null; bool? auto = null; var notes = new List<string>();
        foreach (AutomationElement e in dlg.FindAll(TreeScope.Descendants, Condition.TrueCondition))
        {
            string name; ControlType ct;
            try { name = e.Current.Name ?? ""; ct = e.Current.ControlType; } catch { continue; }
            if (ct == ControlType.RadioButton)
            {
                var m = ReplayModes.FirstOrDefault(x => x.Label == name);
                bool sel = false;
                try { sel = ((SelectionItemPattern)e.GetCurrentPattern(SelectionItemPattern.Pattern)).Current.IsSelected; } catch { notes.Add($"Radio '{name}' ohne SelectionItem"); }
                if (m.Key == null) { notes.Add($"unbekannte Option '{name}'"); continue; }
                if (sel) mode = mode == null ? m.Key : "MEHRDEUTIG";
            }
            else if (ct == ControlType.CheckBox && name == "Auto-Wiederholung")
            {
                try { auto = ((TogglePattern)e.GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState == ToggleState.On; } catch { notes.Add("Auto-Wiederholung ohne Toggle"); }
            }
        }
        return new ReplaySettingsState(mode == "MEHRDEUTIG" ? null : mode, auto, string.Join("; ", notes));
    }

    private static AutomationElement? DialogButton(AutomationElement dlg, string name)
        => dlg.FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new PropertyCondition(AutomationElement.NameProperty, name)));

    private static AutomationElement? OpenReplaySettings(Action<string> W)
    {
        if (FindReplaySettingsDialog() is { } open) { W("  Dialog war bereits offen."); return open; }
        var rw = ReplayWindow();
        var btn = rw != null ? FindRawById(rw, "SettingsButton", 12) : null;
        btn ??= FindIdAny("SettingsButton");
        if (btn == null) { W("  'SettingsButton' (Market Replay-Einstellungen) nicht gefunden."); return null; }
        if (!Invoke(btn)) { W("  'SettingsButton' nicht ausloesbar."); return null; }
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 6000)
        {
            Thread.Sleep(250);
            if (FindReplaySettingsDialog() is { } d) return d;
        }
        W("  Dialog 'Market Replay-Einstellungen' erschien nicht innerhalb von 6 s.");
        return null;
    }

    private static bool CloseReplaySettings(AutomationElement dlg, bool apply, Action<string> W)
    {
        var b = DialogButton(dlg, apply ? "Übernehmen" : "Abbrechen");
        if (b == null || !Invoke(b)) { W($"  Button '{(apply ? "Übernehmen" : "Abbrechen")}' nicht ausloesbar."); return false; }
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 5000) { Thread.Sleep(200); if (FindReplaySettingsDialog() == null) return true; }
        W("  Dialog blieb offen.");
        return false;
    }

    /// <summary>Liest (und setzt optional) Datenart + Auto-Wiederholung. Rueckgabe: verifizierter Zustand oder null bei Fehler.</summary>
    internal static ReplaySettingsState? EnsureReplaySettings(string? wantMode, bool? wantAuto, Action<string> W)
    {
        var dlg = OpenReplaySettings(W);
        if (dlg == null) return null;
        var before = ReadReplaySettings(dlg);
        W($"  gelesen: Datenart={before.ModeKey ?? "?"} Auto-Wiederholung={(before.AutoRepeat is bool a ? (a ? "an" : "aus") : "?")}{(before.Note == "" ? "" : " | " + before.Note)}");
        bool needMode = wantMode != null && before.ModeKey != wantMode;
        bool needAuto = wantAuto != null && before.AutoRepeat != wantAuto;
        if (!needMode && !needAuto) { CloseReplaySettings(dlg, apply: false, W); return before; }
        try
        {
            if (needMode)
            {
                var label = ReplayModes.First(x => x.Key == wantMode).Label;
                var rb = dlg.FindFirst(TreeScope.Descendants, new AndCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.RadioButton),
                    new PropertyCondition(AutomationElement.NameProperty, label)));
                if (rb == null) { W($"  Option '{label}' nicht gefunden -> keine Aenderung."); CloseReplaySettings(dlg, false, W); return null; }
                ((SelectionItemPattern)rb.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
                W($"  Datenart -> '{label}' gewaehlt.");
            }
            if (needAuto)
            {
                var cb = dlg.FindFirst(TreeScope.Descendants, new AndCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox),
                    new PropertyCondition(AutomationElement.NameProperty, "Auto-Wiederholung")));
                if (cb == null) { W("  'Auto-Wiederholung' nicht gefunden -> keine Aenderung."); CloseReplaySettings(dlg, false, W); return null; }
                var tp = (TogglePattern)cb.GetCurrentPattern(TogglePattern.Pattern);
                for (int i = 0; i < 3 && (tp.Current.ToggleState == ToggleState.On) != wantAuto; i++) tp.Toggle();
                W($"  Auto-Wiederholung -> {(wantAuto == true ? "an" : "aus")}.");
            }
        }
        catch (Exception ex) { W("  Setzen fehlgeschlagen: " + ex.Message + " -> Abbrechen."); CloseReplaySettings(dlg, false, W); return null; }
        if (!CloseReplaySettings(dlg, apply: true, W)) return null;
        Thread.Sleep(500);
        // Ruecklesen in frisch geoeffnetem Dialog
        var dlg2 = OpenReplaySettings(W);
        if (dlg2 == null) return null;
        var after = ReadReplaySettings(dlg2);
        CloseReplaySettings(dlg2, apply: false, W);
        W($"  zurueckgelesen: Datenart={after.ModeKey ?? "?"} Auto-Wiederholung={(after.AutoRepeat is bool b ? (b ? "an" : "aus") : "?")}");
        bool ok = (wantMode == null || after.ModeKey == wantMode) && (wantAuto == null || after.AutoRepeat == wantAuto);
        return ok ? after : null;
    }

    // replaysettings [--mode ticks|ticksl2|candles] [--autorepeat on|off] [out.txt]
    private static int ReplaySettingsCmd(string[] args)
    {
        var sb = new StringBuilder(); string? outFile = args.FirstOrDefault(a => a.EndsWith(".txt"));
        void W(string s) { sb.AppendLine(s); Console.WriteLine(s); if (outFile != null) try { File.WriteAllText(outFile, sb.ToString()); } catch { } }
        string? Arg(string k) { int i = Array.IndexOf(args, k); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        var m = Arg("--mode"); var mk = ReplayModeKey(m);
        if (m != null && mk == null) { W($"BLOCKER: unbekannte Datenart '{m}' (ticks | ticksl2 | candles)"); return 3; }
        bool? auto = Arg("--autorepeat") switch { "on" => true, "off" => false, null => null, var x => throw new ArgumentException("--autorepeat on|off, nicht " + x) };
        W($"# Replay-Einstellungen {DateTime.Now:yyyy-MM-dd HH:mm:ss}  Soll: Datenart={mk ?? "(lesen)"} Auto-Wiederholung={(auto is bool a ? (a ? "an" : "aus") : "(lesen)")}");
        if (ReplayWindow() == null) { W("BLOCKER: kein Replay-Fenster offen."); return 4; }
        var st = EnsureReplaySettings(mk, auto, W);
        if (st == null) { W("ERGEBNIS: NICHT verifiziert."); return 5; }
        W($"ERGEBNIS: Datenart={st.ModeKey} ({ReplayModes.FirstOrDefault(x => x.Key == st.ModeKey).AtasType}) Auto-Wiederholung={(st.AutoRepeat == true ? "an" : st.AutoRepeat == false ? "aus" : "?")} verifiziert");
        return 0;
    }
}
