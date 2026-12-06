using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace AtasReplayProbe;

// add-bridge <PanelAutomationId|Chartname> [--go] [out.txt]
// Hängt „OF Live Bridge (read-only)“ GENAU EINMAL an den angegebenen Chart: Indikator-Dialog dieses Charts öffnen (Toolbar-
// Button im Panel, bei schmaler Toolbar über das Überlauf-Menü), prüfen ob die Bridge bereits unter „Hinzugefügt“ steht,
// sonst exakten Katalogtreffer doppelklicken, Erscheinen bestätigen, „Übernehmen“. Kein Speichern des Workspace, keine
// Orders, keine Klicks im Trading-Panel. Ohne --go nur Inspektion.
internal static partial class Program
{
    private const string BRIDGE_CATALOG_NAME = "OF Live Bridge (read-only)";

    private static AutomationElement? FindPanel(string key)
    {
        if (key.StartsWith("hwnd:", StringComparison.OrdinalIgnoreCase))
            try { return AutomationElement.FromHandle(new IntPtr(Convert.ToInt64(key[5..], 16))); } catch { return null; }
        foreach (var top in AtasRoots())
        {
            try
            {
                var byId = top.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, key));
                if (byId != null) return byId;
                var byName = top.FindFirst(TreeScope.Descendants, new AndCondition(new PropertyCondition(AutomationElement.NameProperty, key),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Group)));
                if (byName != null) return byName;
            }
            catch { }
        }
        return null;
    }

    private static int AddBridge(string key, bool go, string? outFile)
    {
        var sb = new StringBuilder();
        void W(string s) { Console.WriteLine(s); sb.AppendLine(s); }
        try
        {
            var expect = Environment.GetEnvironmentVariable("BRIDGE_EXPECT")?.Split('|', StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>();
            AutomationElement? dlg = null;
            if (key == "dialog" || key.StartsWith("dlghwnd:", StringComparison.OrdinalIgnoreCase))
            {
                if (key == "dialog") dlg = IndicatorDialog();
                else
                    try
                    {
                        var w = AutomationElement.FromHandle(new IntPtr(Convert.ToInt64(key[8..], 16)));
                        dlg = Safe(() => w.Current.AutomationId) == "IndicatorsSettingsView" ? w
                            : w.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "IndicatorsSettingsView"));
                    }
                    catch { dlg = null; }
                if (dlg == null) { W("[bridge] BLOCKER: kein offener Indikator-Dialog."); return 2; }
                W("[bridge] verwende bereits offenen Indikator-Dialog.");
                if (!go) { W($"[bridge] Inspektion: Hinzugefügt {string.Join(" | ", BridgeAddedList(dlg).Names)}"); return 0; }
                return AddInDialog(dlg, expect, W);
            }
            var panel = FindPanel(key);
            if (panel == null) { W($"[bridge] BLOCKER: Chart-Panel '{key}' nicht gefunden."); return 2; }
            W($"[bridge] Chart '{Safe(() => panel.Current.Name)}' aid={Safe(() => panel.Current.AutomationId)} rect={Rect(panel)}");
            try
            {
                var tf = panel.FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>()
                    .Select(e => Safe(() => e.Current.Name)).Where(n => Regex.IsMatch(n, @"^(M1|M5|4RXV|#MNQ\w+|\d+\s*Lots|Chart:.*|MNQ .* Chart)$")).Distinct().Take(12);
                W($"[bridge] Kennzeichen im Fenster: {string.Join(" | ", tf)}");
            }
            catch { }
            if (IndicatorDialog() is { } open0) { W("[bridge] Ein Indikator-Dialog ist bereits offen -> abbrechen und schließen."); CancelDialog(open0, W); Thread.Sleep(500); }
            var btn = FindIndicatorsButtonIn(panel, W);
            if (btn == null) { W("[bridge] BLOCKER: 'Indikatoren' im Chart (auch im Überlauf) nicht gefunden."); return 3; }
            if (!IsEnabledSafe(btn)) { W("[bridge] BLOCKER: 'Indikatoren' deaktiviert (Chart in Replay-Ansicht?)."); return 4; }
            if (!go) { W($"[bridge] Inspektion: Button gefunden rect={Rect(btn)}; --go fehlt, nichts geändert."); return 0; }
            if (!Invoke(btn)) ClickElement(btn);
            for (var sw = Stopwatch.StartNew(); sw.ElapsedMilliseconds < 5000 && (dlg = IndicatorDialog()) == null; Thread.Sleep(150)) { }
            if (dlg == null) { W("[bridge] BLOCKER: Indikator-Dialog nicht geöffnet."); return 5; }
            return AddInDialog(dlg, expect, W);
        }
        finally { if (outFile != null) File.WriteAllText(outFile, sb.ToString()); }
    }

    private static int AddInDialog(AutomationElement dlg, string[] expect, Action<string> W)
    {
        {
            var (count0, names0) = BridgeAddedList(dlg);
            var missing = expect.Where(x => !names0.Any(n => n.Contains(x, StringComparison.OrdinalIgnoreCase))).ToList();
            if (missing.Count > 0) { W($"[bridge] BLOCKER: Dialog gehört nicht zum erwarteten Chart (fehlt: {string.Join(", ", missing)}). Hinzugefügt: {string.Join(" | ", names0)} -> abbrechen."); CancelDialog(dlg, W); return 9; }
            W($"[bridge] Hinzugefügt vorher ({count0}): {string.Join(" | ", names0)}");
            if (names0.Any(n => n.Contains("Live Bridge", StringComparison.OrdinalIgnoreCase)))
            { W("[bridge] Bridge bereits angehängt -> nichts hinzufügen (genau einmal)."); CancelDialog(dlg, W); return 0; }
            SelectCategoryAll(dlg, W);
            SetSearchText(dlg, "Live Bridge", W);
            AutomationElement? hit = null;
            for (int i = 0; i < 15 && hit == null; i++) { Thread.Sleep(400); hit = FindExactCatalogHit(dlg, BRIDGE_CATALOG_NAME); }
            if (hit == null) { W($"[bridge] BLOCKER: exakter Treffer '{BRIDGE_CATALOG_NAME}' nicht gefunden. Treffer: {string.Join(", ", GridValues(dlg))}"); CancelDialog(dlg, W); return 6; }
            try { if (hit.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var sp)) ((SelectionItemPattern)sp).Select(); } catch { }
            Thread.Sleep(100);
            var hr = hit.Current.BoundingRectangle;
            DoubleClickFast((int)(hr.X + hr.Width / 2), (int)(hr.Y + hr.Height / 2));
            int count1 = count0; List<string> names1 = names0; bool ok = false;
            for (var sw = Stopwatch.StartNew(); sw.ElapsedMilliseconds < 5000 && !ok; Thread.Sleep(150))
            {
                (count1, names1) = BridgeAddedList(IndicatorDialog() ?? dlg);
                bool readable = names1.Any(n => !n.StartsWith("OFT.Platform", StringComparison.Ordinal));
                ok = count1 == count0 + 1 && (!readable || names1.Count(n => n.Contains("Live Bridge", StringComparison.OrdinalIgnoreCase)) == 1);
            }
            if (!ok) { W($"[bridge] BLOCKER: Bridge nicht genau einmal erschienen ({count0}->{count1}): {string.Join(" | ", names1)} -> Abbrechen (nichts übernommen)."); CancelDialog(IndicatorDialog() ?? dlg, W); return 7; }
            W($"[bridge] Hinzugefügt nachher ({count1}): {string.Join(" | ", names1)}");
            var apply = FindBtnIn(IndicatorDialog() ?? dlg, "Übernehmen");
            if (apply == null) { W("[bridge] BLOCKER: 'Übernehmen' nicht gefunden."); return 8; }
            Invoke(apply);
            for (var sw = Stopwatch.StartNew(); sw.ElapsedMilliseconds < 5000 && IndicatorDialog() != null; Thread.Sleep(100)) { }
            W(IndicatorDialog() == null ? "[bridge] 'Übernehmen' ausgelöst, Dialog geschlossen." : "[bridge] WARN: Dialog noch offen.");
            return 0;
        }
    }

    /// <summary>„Indikatoren“ im Panel; fehlt er (schmale Toolbar), Überlauf-Button der Chart-Toolbar öffnen und dort suchen.</summary>
    private static AutomationElement? FindIndicatorsButtonIn(AutomationElement panel, Action<string> W)
    {
        AutomationElement? Find(AutomationElement root)
        {
            try
            {
                foreach (AutomationElement b in root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)))
                    if (Safe(() => b.Current.Name) == "Indikatoren" || Safe(() => b.Current.AutomationId).Contains("IndicatorsButton", StringComparison.OrdinalIgnoreCase)) return b;
                foreach (AutomationElement b in root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem)))
                    if (Safe(() => b.Current.Name).Contains("Indikatoren", StringComparison.OrdinalIgnoreCase)) return b;
            }
            catch { }
            return null;
        }
        var direct = Find(panel);
        if (direct != null) return direct;
        // Überlauf: der erste PART_Button in der Chart-Toolbar (oberhalb des Charts)
        var pr = panel.Current.BoundingRectangle;
        AutomationElement? overflow = null;
        try
        {
            foreach (AutomationElement b in panel.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "PART_Button")))
            { var r = b.Current.BoundingRectangle; if (!r.IsEmpty && r.Y < pr.Y + 60) { overflow = b; break; } }
        }
        catch { }
        if (overflow == null) { W("[bridge] kein Überlauf-Button gefunden."); return null; }
        W($"[bridge] 'Indikatoren' nicht sichtbar -> Überlauf öffnen rect={Rect(overflow)}");
        if (!Invoke(overflow)) ClickElement(overflow);
        Thread.Sleep(700);
        foreach (var top in AtasRoots()) { var hit = Find(top); if (hit != null && !Safe(() => hit.Current.BoundingRectangle.ToString()).Contains("-1048")) { var r = hit.Current.BoundingRectangle; if (r.X >= pr.X - 5 && r.X <= pr.Right + 300 && r.Y >= pr.Y - 5 && r.Y <= pr.Y + 400) return hit; } }
        return null;
    }

    private static (int Count, List<string> Names) BridgeAddedList(AutomationElement dlg)
    {
        int count = -1; var names = new List<string>();
        var grp = FindByAutomationId(dlg, "SelectedIndicatorsLayout");
        if (grp != null) { var m = Regex.Match(Safe(() => grp.Current.Name), @"\((\d+)\)"); if (m.Success) int.TryParse(m.Groups[1].Value, out count); }
        var list = FindByAutomationId(dlg, "IndicatorsList");
        if (list != null)
            try
            {
                foreach (AutomationElement it in list.FindAll(TreeScope.Descendants, Condition.TrueCondition))
                {
                    var n = (Safe(() => it.Current.Name) + " " + ValueOf(it)).Trim();
                    if (n.Length > 3 && !n.StartsWith("System.", StringComparison.Ordinal) && !names.Contains(n)) names.Add(n);
                }
            }
            catch { }
        return (count, names);
    }
}

internal static partial class Program
{
    // transport state | play | pause | speed <x>  – nur Replay-Transport (kein Trading-Panel).
    private static int Transport(string[] args)
    {
        string op = args.Length > 1 ? args[1] : "state";
        string Title() => Safe(() => ReplayWindow()?.Current.Name ?? "(kein Replay-Fenster)");
        var pb = FindIdAny("PlayButton");
        Console.WriteLine($"[transport] vorher: '{Title()}' play.enabled={IsEnabledSafe(pb)} help='{Safe(() => pb?.Current.HelpText)}' speed='{Safe(() => FindSpeedAny()?.Current.Name)}'");
        switch (op)
        {
            case "play":
            case "pause":
                if (pb == null || !IsEnabledSafe(pb)) { Console.WriteLine("[transport] PlayButton nicht bereit."); return 3; }
                bool playing = Title().Contains("Historienwiedergabe", StringComparison.OrdinalIgnoreCase) && !Title().Contains("angehalten", StringComparison.OrdinalIgnoreCase) && !Title().Contains("gestoppt", StringComparison.OrdinalIgnoreCase);
                if ((op == "play") != playing) { Invoke(pb); Thread.Sleep(1500); }
                break;
            case "speed":
                Console.WriteLine("[transport] Tempo -> " + SetReplaySpeed(args.Length > 2 ? args[2] : "1x", s => Console.WriteLine(s)));
                break;
        }
        pb = FindIdAny("PlayButton");
        Console.WriteLine($"[transport] nachher: '{Title()}' play.enabled={IsEnabledSafe(pb)} help='{Safe(() => pb?.Current.HelpText)}' speed='{Safe(() => FindSpeedAny()?.Current.Name)}'");
        return 0;
    }
}
