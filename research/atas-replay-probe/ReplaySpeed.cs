using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace AtasReplayProbe;

// ATAS 8.0.16 (Latest 8.0.16.385): Replay-Player ueberarbeitet. Am 15.12.2026 per UIA-Baum belegt:
//  - Speed-Selektor: Button mit LEEREM Namen, AutomationId 'ReplaySpeedButton'; der Wert ('100x') steht nur im Kind-TextBlock.
//  - ExpandCollapse.Expand() und Invoke() oeffnen das Menue NICHT (Zustand bleibt Collapsed); erst ein echter Klick (Zustand Expanded).
//  - Optionen: DevExpress-Buttons (Klasse BarButtonItemLinkControl, AutomationId 'BarButtonItemLink*') in einem 'Popup'-Fenster,
//    das dem Replay-Fenster gehoert (RawView-Kind des Hosts, KEIN Desktop-Kind). Nicht angebotene Stufen (z. B. 1000x im Tick-Modus)
//    existieren im Baum, haben aber ein leeres Rechteck.
//  - Invoke auf einer geoeffneten Option setzt das Tempo; der Kind-TextBlock liest danach den neuen Wert zurueck.
// Fruehere Versionen (Button.Name = '100x', Optionen als Buttons) bleiben als Rueckfall unterstuetzt.
internal static partial class Program
{
    internal sealed record SpeedOption(string Label, double Factor, bool Available, AutomationElement? Element);

    /// <summary>Zuletzt gelesene Optionen (fuer Protokoll/Bericht).</summary>
    internal static List<SpeedOption> LastSpeedOptions { get; private set; } = new();

    private static readonly Regex RxSpeedLabel = new(@"^\s*(?<n>\d+(?:[.,]\d+)?)\s*(?<x>[xX×])?\s*$", RegexOptions.Compiled);

    /// <summary>'100x', '100X', '100×', '100 x', '100', '0,5x', '0.5x' -> kanonisch '100x' / '0.5x'. Unlesbar -> null.</summary>
    internal static string? NormalizeSpeedLabel(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var m = RxSpeedLabel.Match(s.Replace(' ', ' '));
        if (!m.Success) return null;
        if (!double.TryParse(m.Groups["n"].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) || d <= 0) return null;
        return d.ToString("0.###", CultureInfo.InvariantCulture) + "x";
    }

    internal static double? SpeedFactorOf(string? s)
    {
        var n = NormalizeSpeedLabel(s);
        return n == null ? null : double.Parse(n.TrimEnd('x'), CultureInfo.InvariantCulture);
    }

    /// <summary>Waehlt aus den ANGEBOTENEN Stufen: exakt die angeforderte; bei 'max' die hoechste. Nie stillschweigend eine andere.</summary>
    internal static SpeedOption? ChooseSpeed(IReadOnlyList<SpeedOption> options, string requested)
    {
        var avail = options.Where(o => o.Available).ToList();
        if (avail.Count == 0) return null;
        if (IsMaxRequest(requested)) return avail.OrderByDescending(o => o.Factor).First();
        var want = NormalizeSpeedLabel(requested);
        return want == null ? null : avail.FirstOrDefault(o => o.Label == want);
    }

    internal static bool IsMaxRequest(string? requested) =>
        requested != null && Regex.IsMatch(requested.Trim(), @"^(max|maximal|auto|maximum)$", RegexOptions.IgnoreCase);

    /// <summary>Speed-Selektor finden: zuerst AutomationId 'ReplaySpeedButton' (8.0.16), sonst Button mit Tempo-Namen (alt).</summary>
    private static AutomationElement? FindSpeedSelectorIn(AutomationElement root)
    {
        try
        {
            var byId = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "ReplaySpeedButton"));
            if (byId != null && ElVisibleOperable(byId)) return byId;
        }
        catch { }
        try
        {
            foreach (AutomationElement b in root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)))
                if (NormalizeSpeedLabel(Safe(() => b.Current.Name)) != null && Safe(() => b.Current.ClassName) != "BarButtonItemLinkControl") return b;
        }
        catch { }
        return null;
    }

    private static AutomationElement? FindSpeedSelectorAny()
    {
        foreach (var r in AtasRoots()) { var s = FindSpeedSelectorIn(r); if (s != null) return s; }
        return null;
    }

    /// <summary>Angezeigten Wert lesen: eigener Name (alt) oder Text-Kind (8.0.16). Kanonisch ('100x') oder '?'.</summary>
    internal static string ReadSpeedLabel(AutomationElement? sel)
    {
        if (sel == null) return "?";
        var own = NormalizeSpeedLabel(Safe(() => sel.Current.Name));
        if (own != null) return own;
        try
        {
            var w = TreeWalker.RawViewWalker; var ch = w.GetFirstChild(sel);
            while (ch != null) { var n = NormalizeSpeedLabel(Safe(() => ch.Current.Name)); if (n != null) return n; ch = w.GetNextSibling(ch); }
            foreach (AutomationElement t in sel.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            { var n = NormalizeSpeedLabel(Safe(() => t.Current.Name)); if (n != null) return n; }
        }
        catch { }
        return "?";
    }

    private static bool IsExpanded(AutomationElement sel)
    {
        try { if (sel.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var p)) return ((ExpandCollapsePattern)p).Current.ExpandCollapseState == ExpandCollapseState.Expanded; } catch { }
        return false;
    }

    /// <summary>Alle Popup-Fenster des ATAS-Prozesses: Desktop-Kinder UND RawView-Kinder der ATAS-Fenster (Owner-Popups).</summary>
    private static List<AutomationElement> AtasPopups()
    {
        var res = new List<AutomationElement>();
        foreach (var r in AtasRoots())
        {
            if (Safe(() => r.Current.ClassName) == "Popup") res.Add(r);
            try
            {
                var w = TreeWalker.RawViewWalker; var ch = w.GetFirstChild(r);
                while (ch != null) { if (Safe(() => ch.Current.ClassName) == "Popup") res.Add(ch); ch = w.GetNextSibling(ch); }
            }
            catch { }
        }
        return res;
    }

    /// <summary>Optionen des geoeffneten Menues lesen (nur Popups, deren Buttons ALLE Tempo-Beschriftungen tragen).</summary>
    private static List<SpeedOption> ReadOpenSpeedMenu()
    {
        foreach (var pop in AtasPopups())
        {
            List<AutomationElement> btns;
            try { btns = pop.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)).Cast<AutomationElement>().ToList(); }
            catch { continue; }
            if (btns.Count < 2) continue;
            var opts = new List<SpeedOption>();
            bool allSpeeds = true;
            foreach (var b in btns)
            {
                var lab = NormalizeSpeedLabel(Safe(() => b.Current.Name));
                if (lab == null) { allSpeeds = false; break; }
                var r = SafeRect(b);
                bool avail = !r.IsEmpty && r.Width > 0 && r.Height > 0 && !double.IsInfinity(r.X)
                             && !(Safe(() => b.Current.IsOffscreen.ToString()) == "True") && Safe(() => b.Current.IsEnabled.ToString()) == "True";
                opts.Add(new SpeedOption(lab, SpeedFactorOf(lab)!.Value, avail, b));
            }
            if (allSpeeds && opts.Count >= 2) return opts;
        }
        return new List<SpeedOption>();
    }

    /// <summary>Menue oeffnen: Expand -> (falls wirkungslos) echter Klick in die Mitte des AKTUELLEN UIA-Rechtecks. Keine gespeicherten Koordinaten.</summary>
    private static List<SpeedOption> OpenSpeedMenu(AutomationElement sel, Action<string> W)
    {
        try { if (sel.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var p)) ((ExpandCollapsePattern)p).Expand(); } catch { }
        Thread.Sleep(500);
        var opts = IsExpanded(sel) ? ReadOpenSpeedMenu() : new();
        for (int attempt = 0; opts.Count == 0 && attempt < 2; attempt++)
        {
            var rw = ReplayWindow(); if (rw != null) { try { ForceForeground(rw); } catch { } }
            Thread.Sleep(300);
            var r = SafeRect(sel);
            if (r.IsEmpty || r.Width <= 0) { W("  [speed] Selektor ohne gueltiges Rechteck."); break; }
            int cx = (int)(r.X + r.Width / 2), cy = (int)(r.Y + r.Height / 2);
            SetCursorPos(cx, cy); Thread.Sleep(150); ClickScreen(cx, cy); Thread.Sleep(800);
            opts = ReadOpenSpeedMenu();
            W($"  [speed] Menue per Klick ({cx},{cy}) -> Zustand {(IsExpanded(sel) ? "Expanded" : "Collapsed")}, Optionen {opts.Count}");
        }
        return opts;
    }

    private static void CloseSpeedMenu(AutomationElement sel)
    {
        try { if (sel.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var p)) ((ExpandCollapsePattern)p).Collapse(); } catch { }
        Thread.Sleep(150);
        if (IsExpanded(sel) || ReadOpenSpeedMenu().Count > 0) { PressKey(0x1B); Thread.Sleep(250); }
    }

    private static void PressKey(byte vk) { keybd_event(vk, 0, 0, UIntPtr.Zero); keybd_event(vk, 0, 2, UIntPtr.Zero); }

    /// <summary>
    /// Setzt das Tempo und liefert den ZURUECKGELESENEN Wert. 'requested' = konkrete Stufe ('100x') oder 'max'.
    /// Fehlt die Stufe im aktiven Modus, bleibt das Tempo unveraendert (Ruecklesung != Anforderung -> Aufrufer bricht ab).
    /// </summary>
    private static string SetReplaySpeed(string requested, Action<string> W)
    {
        var sel = FindSpeedSelectorAny();
        if (sel == null) { W("  [speed] Selektor nicht gefunden (weder AutomationId 'ReplaySpeedButton' noch Tempo-Button)."); return "?"; }
        string before = ReadSpeedLabel(sel);
        for (int attempt = 0; attempt < 2; attempt++)
        {
            var opts = OpenSpeedMenu(sel, W);
            if (opts.Count == 0) { W("  [speed] Menue nicht lesbar (keine Optionen)."); CloseSpeedMenu(sel); continue; }
            LastSpeedOptions = opts;
            W("  [speed] angeboten: " + string.Join(" ", opts.Where(o => o.Available).Select(o => o.Label))
              + (opts.Any(o => !o.Available) ? "  | verborgen: " + string.Join(" ", opts.Where(o => !o.Available).Select(o => o.Label)) : ""));
            var pick = ChooseSpeed(opts, requested);
            if (pick == null)
            {
                W($"  [speed] Angefordert '{requested}' wird im aktiven Modus NICHT angeboten -> keine Aenderung.");
                CloseSpeedMenu(sel); return ReadSpeedLabel(FindSpeedSelectorAny() ?? sel);
            }
            if (pick.Element != null && Invoke(pick.Element)) Thread.Sleep(700);
            else { var r = SafeRect(pick.Element!); ClickScreen((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2)); Thread.Sleep(700); }
            CloseSpeedMenu(sel);
            sel = FindSpeedSelectorAny() ?? sel;
            var now = ReadSpeedLabel(sel);
            W($"  [speed] vorher '{before}', gewaehlt '{pick.Label}', zurueckgelesen '{now}'");
            if (now == pick.Label) { _lastSpeedChosen = pick.Label; return now; }
        }
        return ReadSpeedLabel(FindSpeedSelectorAny() ?? sel);
    }

    /// <summary>Tatsaechlich gewaehlte Stufe (bei 'max' die hoechste angebotene); null = nicht gesetzt.</summary>
    internal static string? _lastSpeedChosen;

    /// <summary>Ruecklesung pruefen. Bei 'max' zaehlt die tatsaechlich gewaehlte hoechste angebotene Stufe.</summary>
    internal static bool SpeedReadbackOk(string requested, string? readback)
    {
        var rb = NormalizeSpeedLabel(readback);
        if (rb == null || string.IsNullOrWhiteSpace(requested)) return false;
        if (IsMaxRequest(requested))
        {
            var avail = LastSpeedOptions.Where(o => o.Available).ToList();
            return avail.Count > 0 && rb == avail.OrderByDescending(o => o.Factor).First().Label;
        }
        return NormalizeSpeedLabel(requested) == rb;
    }

    // ===================== Kontrakt und Datentyp aus dem ATAS-Log (fail-closed) =====================

    private static readonly Regex RxSecurity = new(@"(?:Search securities:|to online state for)\s+(?<s>[#\w]+@\w+)", RegexOptions.Compiled);
    private static readonly Regex RxDataType = new(@"(?:Loading from|Playing from|Initializing to) .*? type (?<t>\w+)\.", RegexOptions.Compiled);

    /// <summary>Erwartung an den Replay (Konfig 'expectContract' / 'expectDataType'): Kontrakt = 'MNQZ6' | 'month' (jeder konkrete
    /// Monatskontrakt, Endlos verboten) | 'continuous' | '' (keine Pruefung). Datentyp = ATAS-Name | 'ticks' (Trades*) | '' .</summary>
    internal static string ExpectContract = "month", ExpectDataType = "ticks";
    internal static string? _lastReplaySecurity, _lastReplayDataType;
    internal static int LoadTimeoutOverride;
    internal static bool AppendCollection = true;

    /// <summary>Letzte Replay-Wertpapier- und Datentyp-Angabe aus ATAS-Logzeilen (nur Quellen 'Replay'/'Replay DS').</summary>
    internal static (string? Security, string? DataType) ParseReplayIdentity(IEnumerable<string> rawLines)
    {
        string? sec = null, type = null;
        foreach (var raw in rawLines)
        {
            var l = AtasLogLine.Parse(raw);
            if (l == null || !l.Source.StartsWith("Replay", StringComparison.Ordinal)) continue;
            var ms = RxSecurity.Match(l.Message); if (ms.Success) sec = ms.Groups["s"].Value;
            var mt = RxDataType.Match(l.Message); if (mt.Success) type = mt.Groups["t"].Value;
        }
        return (sec, type);
    }

    /// <summary>Wertpapier des Replays aus mehreren Quellen: Log dieses Auftrags, Recorder-meta.json (Instrument der zugeordneten
    /// Instanz), Log-Ende vor dem Auftrag. Widersprechen sich zwei belegte Quellen -> Konflikt (fail-closed).</summary>
    internal static (string? Security, string Source, string? Conflict) ResolveReplaySecurity(string? jobLogSec, string? metaInstrument, string? tailLogSec)
    {
        string? Key(string? s) => s == null ? null : (s.TrimStart().StartsWith('#') ? "CONT:" + s.Trim() : NormalizeContract(s) ?? "RAW:" + s.Trim());
        var srcs = new List<(string name, string val)>();
        if (!string.IsNullOrWhiteSpace(jobLogSec)) srcs.Add(("ATAS-Log (Auftrag)", jobLogSec!));
        if (!string.IsNullOrWhiteSpace(metaInstrument)) srcs.Add(("Recorder meta.json", metaInstrument!));
        if (!string.IsNullOrWhiteSpace(tailLogSec)) srcs.Add(("ATAS-Log (vor Auftrag)", tailLogSec!));
        if (srcs.Count == 0) return (null, "keine Quelle", null);
        // Log-Ende vor dem Auftrag ist nur Hilfsquelle: es kann von einem frueheren Chartwechsel stammen.
        var strong = srcs.Where(x => x.name != "ATAS-Log (vor Auftrag)").ToList();
        var basis = strong.Count > 0 ? strong : srcs;
        var keys = basis.Select(x => Key(x.val)).Distinct().ToList();
        if (keys.Count > 1) return (null, string.Join(" + ", basis.Select(x => x.name)), "Quellen widersprechen sich: " + string.Join(" / ", basis.Select(x => $"{x.name}='{x.val}'")));
        return (basis[0].val, string.Join(" + ", basis.Select(x => x.name)), null);
    }

    /// <summary>'MNQH6@CME' -> 'MNQH6'; 'MNQH26' -> 'MNQH6'; Endloskontrakt ('#MNQH7@CME') -> null.</summary>
    internal static string? NormalizeContract(string? security)
    {
        if (string.IsNullOrWhiteSpace(security)) return null;
        var s = security.Trim();
        if (s.StartsWith('#')) return null;
        var at = s.IndexOf('@'); if (at > 0) s = s[..at];
        var m = Regex.Match(s.ToUpperInvariant(), @"^(?<r>[A-Z]+?)(?<m>[FGHJKMNQUVXZ])(?<y>\d{1,2})$");
        return m.Success ? m.Groups["r"].Value + m.Groups["m"].Value + m.Groups["y"].Value[^1] : null;
    }

    /// <summary>Pruefung Kontrakt: nur ein konkreter Monatskontrakt passt; Endloskontrakt nur bei ausdruecklichem 'continuous'.</summary>
    internal static (bool Ok, string Why) ContractGate(string? security, string? expect)
    {
        if (string.IsNullOrWhiteSpace(expect)) return (true, $"keine Kontrakt-Erwartung gesetzt (gelesen '{security ?? "?"}')");
        if (security == null) return (false, "Replay-Wertpapier im ATAS-Log nicht belegt");
        bool cont = security.TrimStart().StartsWith('#');
        if (expect.Equals("continuous", StringComparison.OrdinalIgnoreCase))
            return cont ? (true, $"Endloskontrakt '{security}' ausdruecklich erlaubt (gekennzeichnet)") : (false, $"Endloskontrakt erwartet, gelesen '{security}'");
        if (cont) return (false, $"ATAS spielt den ENDLOSKONTRAKT '{security}' ab, erwartet Monatskontrakt '{expect}' -> Chart auf den Monatskontrakt stellen");
        if (expect.Equals("month", StringComparison.OrdinalIgnoreCase))
            return NormalizeContract(security) is { } mc ? (true, $"Monatskontrakt '{security}' ({mc})") : (false, $"'{security}' ist kein erkennbarer Monatskontrakt");
        var got = NormalizeContract(security); var want = NormalizeContract(expect);
        return got != null && got == want ? (true, $"Monatskontrakt '{security}' = erwartet '{expect}'") : (false, $"Monatskontrakt '{security}' != erwartet '{expect}'");
    }

    /// <summary>Datentyp-Pruefung. Erlaubte Namen laut ATAS-Log: CandlesAndGeneratedBestPrices, TradesAndGeneratedBestPrices, TradesAndDepths.</summary>
    internal static (bool Ok, string Why) DataTypeGate(string? dataType, string? expect)
    {
        if (string.IsNullOrWhiteSpace(expect)) return (true, $"keine Datentyp-Erwartung gesetzt (gelesen '{dataType ?? "?"}')");
        if (dataType == null) return (false, "Replay-Datentyp im ATAS-Log nicht belegt");
        if (expect.Equals("ticks", StringComparison.OrdinalIgnoreCase))
            return dataType.StartsWith("Trades", StringComparison.Ordinal) ? (true, $"Datentyp '{dataType}' liefert echte Einzeltrades")
                : (false, $"Datentyp '{dataType}' liefert keine Einzeltrades" + (dataType.StartsWith("Candles") ? " (ATAS hat auf Kerzen umgeschaltet: KEINE echten Ticks)" : ""));
        return string.Equals(dataType, expect, StringComparison.Ordinal) ? (true, $"Datentyp '{dataType}' = erwartet")
            : (false, $"Datentyp '{dataType}' != erwartet '{expect}'" + (dataType.StartsWith("Candles") ? " (ATAS hat auf Kerzen umgeschaltet: KEINE echten Ticks)" : ""));
    }

    /// <summary>Offline-Regressionen fuer ATAS 8.0.16 (Teil von 'regress').</summary>
    internal static void RegressSpeed816(Action<string, bool> Check)
    {
        Console.WriteLine("# ATAS 8.0.16: Tempo-Beschriftungen, Auswahl, Kontrakt-/Datentyp-Pruefung");
        foreach (var (inp, want) in new[] { ("100x", "100x"), ("100X", "100x"), ("100×", "100x"), ("100 x", "100x"), ("100", "100x"), ("0,5x", "0.5x"), ("0.5x", "0.5x"), ("0.1x", "0.1x"), ("1000x", "1000x") })
            Check($"Label '{inp}' -> '{want}'", NormalizeSpeedLabel(inp) == want);
        Check("Label 'Datum auswählen' -> null", NormalizeSpeedLabel("Datum auswählen") == null);
        Check("Label '' -> null", NormalizeSpeedLabel("") == null);
        var tickMenu = new List<SpeedOption> { new("0.1x", 0.1, true, null), new("1x", 1, true, null), new("10x", 10, true, null), new("100x", 100, true, null), new("1000x", 1000, false, null) };
        Check("Wahl '100x' im Tick-Menue -> 100x", ChooseSpeed(tickMenu, "100x")?.Label == "100x");
        Check("Wahl '1000x' verborgen -> null (kein stiller Wechsel)", ChooseSpeed(tickMenu, "1000x") == null);
        Check("Wahl 'max' -> hoechste ANGEBOTENE (100x, nicht verborgenes 1000x)", ChooseSpeed(tickMenu, "max")?.Label == "100x");
        Check("Wahl '100 X' (Schreibweise) -> 100x", ChooseSpeed(tickMenu, "100 X")?.Label == "100x");
        Check("Kontrakt: Endlos '#MNQH7@CME' vs MNQH6 -> Abbruch", !ContractGate("#MNQH7@CME", "MNQH6").Ok);
        Check("Kontrakt: Endlos vs 'month' -> Abbruch", !ContractGate("#MNQH7@CME", "month").Ok);
        Check("Quelle: nur meta 'MNQZ6' -> MNQZ6", ResolveReplaySecurity(null, "MNQZ6", null).Security == "MNQZ6");
        Check("Quelle: Log 'MNQZ6@CME' + meta 'MNQZ6' -> kein Konflikt", ResolveReplaySecurity("MNQZ6@CME", "MNQZ6", null).Conflict == null);
        Check("Quelle: Log '#MNQH7@CME' + meta 'MNQ' -> Konflikt", ResolveReplaySecurity("#MNQH7@CME", "MNQ", null).Conflict != null);
        Check("Quelle: meta 'MNQ' (Endlos ohne Monat) vs 'month' -> Abbruch", !ContractGate(ResolveReplaySecurity(null, "MNQ", null).Security, "month").Ok);
        Check("Quelle: alter Log-Rest widerspricht meta nicht (nur Hilfsquelle)", ResolveReplaySecurity(null, "MNQZ6", "#MNQH7@CME").Security == "MNQZ6");
        Check("Quelle: nur Log-Rest -> verwendet", ResolveReplaySecurity(null, null, "MNQZ6@CME").Security == "MNQZ6@CME");
        Check("Kontrakt: MNQZ6@CME vs 'month' -> ok", ContractGate("MNQZ6@CME", "month").Ok);
        Check("Kontrakt: nicht belegt vs 'month' -> Abbruch", !ContractGate(null, "month").Ok);
        Check("Datentyp: TradesAndDepths vs 'ticks' -> ok", DataTypeGate("TradesAndDepths", "ticks").Ok);
        Check("Datentyp: TradesAndGeneratedBestPrices vs 'ticks' -> ok", DataTypeGate("TradesAndGeneratedBestPrices", "ticks").Ok);
        Check("Datentyp: CandlesAndGeneratedBestPrices vs 'ticks' -> Abbruch", !DataTypeGate("CandlesAndGeneratedBestPrices", "ticks").Ok);
        Check("Kontrakt: 'MNQH6@CME' vs MNQH6 -> ok", ContractGate("MNQH6@CME", "MNQH6").Ok);
        Check("Kontrakt: 'MNQH6@CME' vs MNQH26 -> ok (Jahr 1/2-stellig)", ContractGate("MNQH6@CME", "MNQH26").Ok);
        Check("Kontrakt: 'MNQM6@CME' vs MNQH6 -> Abbruch", !ContractGate("MNQM6@CME", "MNQH6").Ok);
        Check("Kontrakt: nicht belegt -> Abbruch", !ContractGate(null, "MNQH6").Ok);
        Check("Kontrakt: Endlos nur bei 'continuous' -> ok", ContractGate("#MNQH7@CME", "continuous").Ok);
        Check("Datentyp Ticks = Ticks -> ok", DataTypeGate("TradesAndGeneratedBestPrices", "TradesAndGeneratedBestPrices").Ok);
        Check("Datentyp Kerzen statt Ticks -> Abbruch", !DataTypeGate("CandlesAndGeneratedBestPrices", "TradesAndGeneratedBestPrices").Ok);
        Check("Datentyp nicht belegt -> Abbruch", !DataTypeGate(null, "TradesAndDepths").Ok);
        var idLines = new[] {
            "2026-12-15 04:19:11,514 [75        ] INFO  Replay         : Search securities: #MNQH7@CME",
            "2026-12-15 04:19:44,639 [2         ] INFO  Replay DS      : Loading from 01.01.2026 23:00:00 to 02.01.2026 22:59:00 type TradesAndGeneratedBestPrices.",
            "2026-12-15 04:19:46,317 [90        ] INFO  Replay DS      : Initializing to 01.01.2026 23:00:00 type TradesAndGeneratedBestPrices." };
        var idr = ParseReplayIdentity(idLines);
        Check("Log 15.12.: Wertpapier '#MNQH7@CME'", idr.Security == "#MNQH7@CME");
        Check("Log 15.12.: Datentyp 'TradesAndGeneratedBestPrices'", idr.DataType == "TradesAndGeneratedBestPrices");
        Check("Log 15.12.: Kontrakt-Gate gegen MNQH6 schlaegt an (zweite Ursache des Ausfalls)", !ContractGate(idr.Security, "MNQH6").Ok);
    }
}
