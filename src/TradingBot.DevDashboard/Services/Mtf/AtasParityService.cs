using System.Globalization;
using System.Text.Json;
using TradingBot.Application.MarketState.Parity;
using TradingBot.DevDashboard.Services.Live;

namespace TradingBot.DevDashboard.Services.Mtf;

// =====================================================================================================================
// ATAS-Paritätsabnahme: Weg A (Referenzmitschnitt der Bridge im ATAS-Replay) gegen Weg B (Strategieeingang im normalen
// MTF-Backtest, Diagnose-Beobachter ohne Orders). Der Bot erhält aus dem Mitschnitt NUR den Marktstrom (eine Quelle, jeder
// Trade einmal); Referenzwerte werden ausschließlich zum Vergleich gelesen.
// =====================================================================================================================

public sealed record ParityRow(string Chart, string Output, string Instance, string Visibility, string ReferenceSource, string AtasExample, string BotValue,
    string Checked, string FirstDeviation, string Verdict);
public sealed record ParityField(string Name, string Atas, string Bot, string Diff, bool Equal);
public sealed record ParityBarComparison(string Chart, int AtasBar, string Start, string End, bool Equal, IReadOnlyList<ParityField> Fields);
public sealed record ParityCheckpointView(string Time, string Chart, string AtasKnown, IReadOnlyList<ParityField> Fields);
public sealed record ParityBarBuild(string Chart, int NativeBars, int ConsecutiveEqualFromStart, int EqualTotal, string? FirstDeviation, string Verdict);
public sealed record ParityReport(string Id, string CaptureId, string CreatedUtc, CaptureStreamCheck? Stream, IReadOnlyList<string> Sources, string Determinism,
    string Prefix, string SessionRule, string SessionBoundaryCheck, IReadOnlyList<ParityBarBuild> BarBuild, IReadOnlyList<ParityRow> Rows,
    IReadOnlyList<ParityBarComparison> Bars, IReadOnlyList<ParityCheckpointView> Checkpoints, IReadOnlyList<string> Notes);

public sealed class AtasParityService
{
    private readonly MtfRunService _mtf;
    private readonly string _captureRoot, _reportDir;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    public AtasParityService(MtfRunService mtf, string captureRoot, string reportDir) { _mtf = mtf; _captureRoot = captureRoot; _reportDir = reportDir; }

    public IReadOnlyList<string> Captures() => AtasCaptureReader.List(_captureRoot);

    public IReadOnlyList<object> Reports() => !Directory.Exists(_reportDir) ? Array.Empty<object>()
        : Directory.EnumerateFiles(_reportDir, "*.json").OrderByDescending(f => f, StringComparer.Ordinal).Select(f => (object)Path.GetFileNameWithoutExtension(f)).ToList();

    public ParityReport? Get(string id)
    {
        var f = Path.Combine(_reportDir, Path.GetFileName(id) + ".json");
        return File.Exists(f) ? JsonSerializer.Deserialize<ParityReport>(File.ReadAllText(f), Json) : null;
    }

    // ------------------------------------------------------------------------------------------------ Prüfliste
    private sealed record Item(string Chart, string View, string Output, string Instance, string Visibility, string Ref, string Kind);

    /// <summary>Verbindliche Prüfliste aus Trading321 (gespeichert 27.11.2026 06:13; 4RXV gegengeprüft mit dem Dialog „Hinzugefügt (10)“).</summary>
    private static readonly Item[] Checklist =
    {
        new("MNQ 4RXV", "rangeXV", "Barbeginn/-ende, OHLC (native 4RxV-Bar)", "Chart rangeXV 4", "sichtbar", "ATAS-Kerze (Original, Bridge)", "bar"),
        new("MNQ 4RXV", "rangeXV", "Delta / Max.Delta / Min.Delta / Volumen", "Cluster Statistic (Delta, Max/Min, Volumen) + Delta-Panel", "sichtbar", "ATAS-Kerze (Original, Bridge)", "delta"),
        new("MNQ 4RXV", "rangeXV", "Footprint Bid×Ask je Preisstufe", "Chart-Cluster (Delta-Histogramm)", "sichtbar", "ATAS-Kerze (Original, Bridge)", "fp"),
        new("MNQ 4RXV", "rangeXV", "gelbe Zelle (Max-Level nach Trades)", "Cluster-Einstellung MaxVol = trades", "sichtbar", "MaxTickPriceInfo (Original, Bridge)", "maxtrades"),
        new("MNQ 4RXV", "rangeXV", "Current price", "Current price", "sichtbar", "ATAS-Kerze Close", "close"),
        new("MNQ 4RXV", "rangeXV", "Volume on the chart", "Volume on the chart", "sichtbar", "ATAS-Kerze Volumen", "volume"),
        new("MNQ 4RXV", "rangeXV", "VWAP-Linie", "VWAP/TWAP (Close, Daily, total)", "sichtbar", "zweite Instanz VWAP#2 (nicht Original)", "vwap"),
        new("MNQ 4RXV", "rangeXV", "Delta-Absorptionspunkte", "Delta (Bars, Filter 300, ab 250)", "sichtbar", "zweite Instanz Delta#2", "deltadots"),
        new("MNQ 4RXV", "rangeXV", "Imbalance-Bereiche", "Imbalance Ratio (1, 0, 0)", "ausgeblendet", "zweite Instanz ImbalanceRatio#2", "imbalance"),
        new("MNQ 4RXV", "rangeXV", "Vortageslinien", "Daily Lines (previousDay)", "sichtbar", "nur visuell", "daily"),
        new("MNQ 4RXV", "rangeXV", "Profil m15: VAH / VAL (Value Area)", "Volume Profile & TPO (Volumenprofil m15)", "sichtbar (im Speicherstand 26.11. fehlend)", "nur visuell", "profil"),
        new("MNQ 4RXV", "rangeXV", "Heavy-Absorption-Marker", "Heavy Absorption (Lookback 100, Stdev 2,0, nur Docht)", "sichtbar", "nur visuell", "ha"),
        new("MNQ 4RXV", "rangeXV", "HVN-Zonen", "HVN Profile (m15, 70 %, 80 %)", "sichtbar", "nur visuell", "hvn"),
        new("MNQ 5m", "5m", "Barbeginn/-ende, OHLC", "Chart m5", "sichtbar", "ATAS-Kerze (Original, Bridge)", "bar"),
        new("MNQ 5m", "5m", "Delta / Max.Delta / Min.Delta / Volumen", "Kerze (kein Cluster Statistic in 5m)", "sichtbar", "ATAS-Kerze (Original, Bridge)", "delta"),
        new("MNQ 5m", "5m", "Footprint Bid×Ask je Preisstufe", "Chart-Cluster (Bid×Ask)", "sichtbar", "ATAS-Kerze (Original, Bridge)", "fp"),
        new("MNQ 5m", "5m", "gelbe Zelle (Max-Level nach Volumen)", "Cluster-Einstellung MaxVol = volume", "sichtbar", "MaxVolumePriceInfo (Original, Bridge)", "maxvol"),
        new("MNQ 5m", "5m", "VWAP-Linie", "VWAP/TWAP (Close, Daily, total)", "sichtbar", "zweite Instanz VWAP#2 (nicht Original)", "vwap"),
        new("MNQ 5m", "5m", "CVD-Kerzen", "CVD (candles, defaultSession)", "sichtbar", "zweite Instanz CVD#2 (nicht Original)", "cvd"),
        new("MNQ 5m", "5m", "Super-Trend-Linie", "Super Trend (14, 1,7)", "sichtbar", "zweite Instanz SuperTrend#2", "supertrend"),
        new("MNQ 5m", "5m", "Vortageslinien", "Daily Lines (previousDay)", "sichtbar", "nur visuell", "daily"),
        new("MNQ 5m", "5m", "Wochenprofil: vPOC / VAH / VAL", "Volume Profile & TPO (Volumenprofil weekly)", "sichtbar", "nur visuell", "profil"),
        new("MNQ 5m", "5m", "Heavy-Absorption-Marker", "Heavy Absorption (wie 4RXV)", "sichtbar", "nur visuell", "ha"),
        new("MNQ 5m", "5m", "HVN-Zonen", "HVN Profile (h1)", "sichtbar", "nur visuell", "hvn"),
        new("MNQ 5m", "5m", "Current price / Volume on the chart", "Current price, Volume on the chart", "ausgeblendet", "ATAS-Kerze", "close"),
        new("MNQ 5m", "5m", "Imbalance-Bereiche", "Imbalance Ratio (1, 0, 0)", "ausgeblendet", "zweite Instanz ImbalanceRatio#2", "imbalance"),
        new("MNQ 1m", "1m", "Barbeginn/-ende, OHLC", "Chart m1", "sichtbar", "ATAS-Kerze (Original, Bridge)", "bar"),
        new("MNQ 1m", "1m", "Delta / Max.Delta / Min.Delta / Volumen", "Cluster Statistic (Delta, Max/Min, Volumen)", "sichtbar", "ATAS-Kerze (Original, Bridge)", "delta"),
        new("MNQ 1m", "1m", "Footprint Bid×Ask je Preisstufe", "Chart-Cluster (Bid×Ask-Histogramm)", "sichtbar", "ATAS-Kerze (Original, Bridge)", "fp"),
        new("MNQ 1m", "1m", "gelbe Zelle (Max-Level nach Volumen)", "Cluster-Einstellung MaxVol = volume", "sichtbar", "MaxVolumePriceInfo (Original, Bridge)", "maxvol"),
        new("MNQ 1m", "1m", "Current price", "Current price", "sichtbar", "ATAS-Kerze Close", "close"),
        new("MNQ 1m", "1m", "Volume on the chart", "Volume on the chart", "sichtbar", "ATAS-Kerze Volumen", "volume"),
        new("MNQ 1m", "1m", "VWAP-Linie", "VWAP/TWAP (Close, Daily, total)", "sichtbar", "zweite Instanz VWAP#2 (nicht Original)", "vwap"),
        new("MNQ 1m", "1m", "Vortageslinien (2 gleiche Instanzen)", "Daily Lines ×2 (previousDay)", "sichtbar", "nur visuell", "daily"),
        new("MNQ 1m", "1m", "Profil m15", "Volume Profile & TPO (m15)", "ausgeblendet", "nur visuell", "profil"),
        new("MNQ 1m", "1m", "Heavy-Absorption-Marker", "Heavy Absorption (wie 4RXV)", "sichtbar", "nur visuell", "ha"),
        new("MNQ 1m", "1m", "HVN-Zonen", "HVN Profile (m30)", "sichtbar", "nur visuell", "hvn"),
        new("MNQ 1m", "1m", "OFK NQ Context Score", "OFK (JSON full_levels_NQ.json, 5 min)", "sichtbar", "zweite Instanz OFKContext#2", "ofk"),
        new("MNQ 1m", "1m", "Imbalance-Bereiche", "Imbalance Ratio (1, 0, 0)", "ausgeblendet", "zweite Instanz ImbalanceRatio#2", "imbalance"),
        new("MNQ Market Pressure", "-", "Druckanzeige", "Fenster (Volumen-Modus, Schwelle 78)", "offen", "nur visuell", "pressure"),
        new("ES Smart Tape", "-", "gefilterte ES-Prints", "Fenster (Filter 150) – ES, nicht MNQ", "offen", "nur visuell", "smarttape"),
    };

    /// <summary>Prüfliste ohne Mitschnitt: jede Zeile mit ehrlichem „nicht prüfbar“-Grund.</summary>
    public IReadOnlyList<ParityRow> ChecklistOnly() => Checklist.Select(i => new ParityRow(i.Chart, i.Output, i.Instance, i.Visibility, i.Ref, "–", "–", "0",
        "–", StaticVerdict(i.Kind) ?? "nicht prüfbar – kein Referenzmitschnitt (Bridge nicht in diesem Chart)")).ToList();

    private static string? StaticVerdict(string kind) => kind switch
    {
        "pressure" => "nicht prüfbar – Berechnung und Eingaben von Market Pressure unbekannt; nur visuell",
        "smarttape" => "nicht prüfbar – ES-Strom wird nicht aufgezeichnet; MNQ-Daten sind kein Ersatz",
        "ofk" => "nicht prüfbar – historischer Stand der OFK-Quelldatei fehlt (nur aktueller Stand lesbar)",
        "supertrend" => "nicht prüfbar – Nachbau fehlt (ATR-Variante noch nicht ermittelt)",
        "deltadots" => "nicht prüfbar – Nachbau fehlt (Regel des Delta-Indikators nur teilweise ermittelt)",
        "imbalance" => "nicht prüfbar – Nachbau fehlt; im Chart ausgeblendet",
        _ => null
    };

    // ------------------------------------------------------------------------------------------------ Abnahme
    public async Task<ParityReport> RunAsync(string captureId, IReadOnlyList<string>? checkpoints, string? cutAt, CancellationToken ct = default)
    {
        var cap = AtasCaptureReader.Load(_captureRoot, captureId, "MNQ");
        if (cap.Ticks.Count == 0) throw new InvalidOperationException("Der Mitschnitt enthält keine Trades der Marktquelle.");
        var cps = (checkpoints ?? Array.Empty<string>()).ToList();
        var groups = cap.Stream.StreamGroups.Count > 0 ? cap.Stream.StreamGroups : new[] { (IReadOnlyList<int>)cap.Sources.Select(s => s.Source).ToList() };
        // Je Stromgruppe: der Bot erhält genau den Strom, den diese ATAS-Charts sahen (ein Strom je Lauf, jeder Trade einmal).
        var runs = new Dictionary<int, MtfRunResult>();
        var dets = new List<string>(); var pres = new List<string>();
        foreach (var g in groups)
        {
            int rep = g[0];
            string gl = string.Join("+", g.Select(x => Chart(cap.Sources.First(s => s.Source == x).View)));
            var req = new MtfRunRequest { Dataset = "atas-capture", CaptureId = captureId, Strategy = AtasParityObserver.Id, Checkpoints = cps, CaptureMarketSource = rep };
            var a1 = await _mtf.RunUnsavedAsync(req, ct);
            if (a1.Status == "Blocked") throw new InvalidOperationException(a1.Error);
            var b1 = await _mtf.RunUnsavedAsync(req, ct);
            string fa = AtasParityObserver.Fingerprint(a1.ParityObservations), fb = AtasParityObserver.Fingerprint(b1.ParityObservations);
            dets.Add(fa == fb ? $"{gl}: reproduzierbar (zwei Läufe, Fingerabdruck {fa[..16]}…, {a1.ParityObservations.Count} Beobachtungen)" : $"{gl}: NICHT reproduzierbar ({fa[..16]}… ≠ {fb[..16]}…)");
            var capG = AtasCaptureReader.Load(_captureRoot, captureId, "MNQ", rep);
            var tc = cutAt is { Length: > 0 } ? AtasLiveFeed.ParseTime(cutAt) : capG.Ticks[capG.Ticks.Count / 2].Timestamp;
            string tcs = tc.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
            var c1 = await _mtf.RunUnsavedAsync(req with { CutAtUtc = tcs, Checkpoints = cps.Append(tcs).ToList() }, ct);
            var longBar = a1.ParityObservations.Where(o => o.Trigger == "Barabschluss" && o.Time <= tc).ToList();
            var shortBar = c1.ParityObservations.Where(o => o.Trigger == "Barabschluss" && o.Time <= tc).ToList();
            pres.Add(AtasParityObserver.Fingerprint(longBar) == AtasParityObserver.Fingerprint(shortBar)
                ? $"{gl}: bestätigt – Lauf mit Daten bis {Iso(tc)} = längerer Lauf bis dahin ({shortBar.Count} Barabschlüsse)"
                : $"{gl}: ABWEICHEND – Lauf bis {Iso(tc)} liefert andere Barabschlüsse ({shortBar.Count} vs {longBar.Count})");
            foreach (var x in g) runs[x] = a1;
        }
        string det = string.Join(" | ", dets), pre = string.Join(" | ", pres);
        var a = runs.Values.First();

        var rows = new List<ParityRow>();
        var barCmp = new List<ParityBarComparison>();
        var build = new List<ParityBarBuild>();
        var cpViews = new List<ParityCheckpointView>();
        var notes = new List<string>(cap.Stream.Notes);
        string sessionCheck = SessionBoundaries(cap, a);

        foreach (var view in new[] { "rangeXV", "5m", "1m" })
        {
            var src = cap.Sources.FirstOrDefault(s => s.View == view && s.ClosedBars.Count > 0);
            var runV = src is not null && runs.TryGetValue(src.Source, out var rv) ? rv : a;
            var longCp = runV.ParityObservations.Where(o => o.Trigger.StartsWith("Zeitpunkt", StringComparison.Ordinal)).ToList();
            var ours = runV.ParityObservations.Where(o => o.Trigger == "Barabschluss" && o.View.StartsWith(view == "rangeXV" ? "rangeXV" : view, StringComparison.Ordinal)).ToList();
            var items = Checklist.Where(i => i.View == view).ToList();
            if (src is null)
            {
                rows.AddRange(items.Select(i => new ParityRow(i.Chart, i.Output, i.Instance, i.Visibility, i.Ref, "–", BotExample(ours, i.Kind), $"{ours.Count} Bot-Bars", "–",
                    StaticVerdict(i.Kind) ?? "nicht prüfbar – kein Referenzmitschnitt dieses Charts (Bridge nicht im Chart)")));
                continue;
            }
            var byStart = new Dictionary<DateTimeOffset, ParityObservation>();
            foreach (var o in ours) if (o.ClosedBar is { } cb) byStart.TryAdd(cb.Start, o);
            var stats = new Dictionary<string, (int N, int Bad, string? First, decimal MaxAbs, string Example)>();
            void Count(string k, bool eq, string? first, decimal absDiff, string example)
            {
                var s = stats.GetValueOrDefault(k);
                stats[k] = (s.N + 1, s.Bad + (eq ? 0 : 1), s.First ?? (eq ? null : first), Math.Max(s.MaxAbs, absDiff), s.Example ?? example);
            }
            int consecutive = 0, equalTotal = 0; bool broken = false; string? firstBuild = null;
            foreach (var nb in src.ClosedBars)
            {
                if (!byStart.TryGetValue(nb.Start, out var ob) || ob.ClosedBar is not { } pb)
                {
                    if (view == "rangeXV" && !broken && nb.Start >= cap.Ticks[0].Timestamp)
                    {
                        broken = true;
                        firstBuild = FirstTick(cap, nb, ours);
                    }
                    continue;
                }
                var f = Fields(nb, pb, ob, view);
                bool eq = f.All(x => x.Equal);
                barCmp.Add(new ParityBarComparison(Chart(view), nb.AtasBar, Iso(nb.Start), Iso(nb.LastTime), eq, f));
                bool barEq = f.Where(x => x.Name is "Open" or "High" or "Low" or "Close" or "Volumen" or "Ende").All(x => x.Equal);
                if (view == "rangeXV")
                {
                    if (barEq) { equalTotal++; if (!broken) consecutive++; }
                    else if (!broken) { broken = true; firstBuild = $"ATAS-Bar #{nb.AtasBar} ab {Iso(nb.Start)}: {string.Join("; ", f.Where(x => !x.Equal).Take(3).Select(x => $"{x.Name} ATAS {x.Atas} / Bot {x.Bot}"))}"; }
                }
                string when = $"ATAS-Bar #{nb.AtasBar} {Iso(nb.Start)}";
                foreach (var x in f) Count(x.Name, x.Equal, $"{when}: {x.Name} ATAS {x.Atas} / Bot {x.Bot}", decimal.TryParse(x.Diff, NumberStyles.Number, CultureInfo.InvariantCulture, out var dd) ? Math.Abs(dd) : 0, $"{when}: {x.Atas}");
            }
            if (view == "rangeXV")
                build.Add(new ParityBarBuild(Chart(view), src.ClosedBars.Count, consecutive, equalTotal, firstBuild,
                    firstBuild is null && consecutive >= 200 ? "für diesen Prüfumfang bestätigt" : firstBuild is null ? $"nur {consecutive} aufeinanderfolgende Bars geprüft (Ziel ≥ 200)" : "abweichend"));
            foreach (var i in items) rows.Add(RowFor(i, stats, ours, view, src));
            // Zeitpunkte: ATAS-Stand bis T (letzte geschlossene Bar mit tm ≤ T) gegen Strategieeingang bei T
            foreach (var cp in longCp.Where(o => o.View.StartsWith(view == "rangeXV" ? "rangeXV" : view, StringComparison.Ordinal)))
            {
                var tT = cp.At ?? cp.Time;
                var known = src.ClosedBars.LastOrDefault(x => x.KnownAt <= tT);
                var fields = known is not null && cp.ClosedBar is { } cpb && cpb.Start == known.Start ? Fields(known, cpb, cp, view)
                    : new List<ParityField> { new("letzte geschlossene Bar", known is null ? "keine" : $"#{known.AtasBar} {Iso(known.Start)}", cp.ClosedBar is { } q ? Iso(q.Start) : "keine", "Bar-Zuordnung", false) };
                foreach (var (k, v) in cp.Values) fields.Add(new ParityField($"Strategie: {k}", "–", v.Value ?? $"fehlt: {v.Missing}", v.Status, v.Status != ParityValue.Absent));
                cpViews.Add(new ParityCheckpointView(cp.Trigger, Chart(view), known is null ? "–" : $"#{known.AtasBar} bekannt ab {Iso(known.KnownAt)}", fields));
            }
        }
        rows.AddRange(Checklist.Where(i => i.View == "-").Select(i => new ParityRow(i.Chart, i.Output, i.Instance, i.Visibility, i.Ref, "–", "–", "0", "–", StaticVerdict(i.Kind)!)));
        var report = new ParityReport($"{captureId}-{DateTimeOffset.UtcNow:HHmmss}", captureId, DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture), cap.Stream,
            cap.Sources.Select(s => $"Quelle {s.Source}: {s.ChartKey} · {s.Bridge} · {s.ClosedBars.Count} geschlossene Bars · {s.Trades} Trades · Bridge-Drops {s.SeqMissing} · resets {s.Resets}").ToList(),
            det, pre, a.ParitySessionRule ?? "", sessionCheck, build, rows, barCmp.Take(4000).ToList(), cpViews, notes);
        Directory.CreateDirectory(_reportDir);
        await File.WriteAllTextAsync(Path.Combine(_reportDir, report.Id + ".json"), JsonSerializer.Serialize(report, Json), ct);
        return report;
    }

    private static string Chart(string view) => view switch { "rangeXV" => "MNQ 4RXV", "5m" => "MNQ 5m", _ => "MNQ 1m" };

    private static List<ParityField> Fields(CaptureBar n, ParityBar b, ParityObservation o, string view)
    {
        var f = new List<ParityField>
        {
            Num("Ende", n.LastTime.UtcTicks, b.LastTime.UtcTicks, x => Iso(new DateTimeOffset(x, TimeSpan.Zero))),
            Num("Open", n.Open, b.Open), Num("High", n.High, b.High), Num("Low", n.Low, b.Low), Num("Close", n.Close, b.Close),
            Num("Volumen", n.Volume, b.Volume), Num("Delta", n.Delta, b.Delta), Num("Max.Delta", n.MaxDelta, b.MaxDelta), Num("Min.Delta", n.MinDelta, b.MinDelta),
        };
        // Footprint je Preisstufe: alle Stufen beider Seiten
        var prices = n.Footprint.Keys.Union(b.Levels.Keys).OrderByDescending(p => p).ToList();
        var bad = new List<string>();
        foreach (var p in prices)
        {
            n.Footprint.TryGetValue(p, out var a);
            var l = b.Levels.GetValueOrDefault(p);
            decimal bb = l?.Bid ?? 0, ba = l?.Ask ?? 0;
            if (a.Bid != bb || a.Ask != ba) bad.Add($"{N(p)}: ATAS {N(a.Bid)}×{N(a.Ask)} / Bot {N(bb)}×{N(ba)}");
        }
        var sample = prices.Count > 0 ? prices[prices.Count / 2] : 0m;
        n.Footprint.TryGetValue(sample, out var sa);
        var sl = b.Levels.GetValueOrDefault(sample);
        f.Add(new ParityField("Footprint Bid×Ask", bad.Count == 0 ? $"{prices.Count} Stufen, z. B. {N(sample)}: {N(sa.Bid)}×{N(sa.Ask)}" : bad[0].Split(" / ")[0],
            bad.Count == 0 ? $"z. B. {N(sample)}: {N(sl?.Bid ?? 0)}×{N(sl?.Ask ?? 0)}" : bad[0].Split(" / ")[1], bad.Count == 0 ? "0" : $"{bad.Count} Stufen", bad.Count == 0));
        // gelbe Zelle
        string key = view == "rangeXV" ? "Kerze.maxTickPrice" : "Kerze.maxVolPrice";
        if (n.Values.TryGetValue(key, out var atasMax))
        {
            var mv = view == "rangeXV" ? MaxLevel.ByTrades(b) : MaxLevel.ByVolume(b);
            var am = Dec(atasMax);
            var nums = System.Text.RegularExpressions.Regex.Matches(mv.Value ?? "", @"\d+(\.\d+)?").Select(m => Dec(m.Value)).ToList();
            var botPrices = (mv.Value ?? "").StartsWith("Gleichstand", StringComparison.Ordinal) ? nums.Take(Math.Max(0, nums.Count - 1)).ToList() : nums.Take(1).ToList();
            bool eq = am is not null && botPrices.Contains(am);
            f.Add(new ParityField(view == "rangeXV" ? "gelbe Zelle (Trades)" : "gelbe Zelle (Volumen)", atasMax, mv.Value ?? mv.Missing ?? "", eq ? (mv.Status == ParityValue.Provisional ? "Gleichstand" : "0") : "abweichend", eq));
        }
        // zweite Instanzen (Referenz) gegen Strategieeingang (bis einschließlich dieser Bar)
        if (n.Values.TryGetValue("VWAP#2.VWAP|TWAP", out var vw) && Dec(vw) is { } atasVwap && atasVwap != 0)
            f.Add(Line("VWAP (zweite Instanz)", atasVwap, o.Values.GetValueOrDefault("vwap.bis_geschlossen"), 0.0001m));
        var cvdKey = n.Values.Keys.FirstOrDefault(k => k.StartsWith("CVD#2.", StringComparison.Ordinal));
        if (view == "5m" && cvdKey is not null && Last(n.Values[cvdKey]) is { } atasCvd)
            f.Add(Line("CVD (zweite Instanz)", atasCvd, o.Values.GetValueOrDefault("cvd.bis_geschlossen"), 0m));
        if (view == "rangeXV" && n.Values.TryGetValue("Delta#2.Delta", out var dl) && Dec(dl) is { } atasDelta)
            f.Add(Num("Delta-Panel (zweite Instanz)", atasDelta, b.Delta));
        return f;
    }

    private static ParityField Line(string name, decimal atas, ParityValue? bot, decimal tol)
    {
        if (bot is null || bot.Status == ParityValue.Absent || Dec(bot.Value) is not { } v) return new ParityField(name, N(atas), $"fehlt: {bot?.Missing ?? "kein Wert"}", "–", false);
        var d = v - atas;
        return new ParityField(name, N(atas), N(v), N(d), Math.Abs(d) <= tol);
    }

    private static ParityField Num(string name, decimal a, decimal b) => new(name, N(a), N(b), N(b - a), a == b);
    private static ParityField Num(string name, long a, long b, Func<long, string> fmt) => new(name, fmt(a), fmt(b), $"{(b - a) / (double)TimeSpan.TicksPerMillisecond:0.###} ms", a == b);

    private static ParityRow RowFor(Item i, Dictionary<string, (int N, int Bad, string? First, decimal MaxAbs, string Example)> st, List<ParityObservation> ours, string view, CaptureSource src)
    {
        string[] fields = i.Kind switch
        {
            "bar" => new[] { "Ende", "Open", "High", "Low", "Close" },
            "delta" => new[] { "Delta", "Max.Delta", "Min.Delta", "Volumen" },
            "fp" => new[] { "Footprint Bid×Ask" },
            "maxtrades" => new[] { "gelbe Zelle (Trades)" },
            "maxvol" => new[] { "gelbe Zelle (Volumen)" },
            "close" => new[] { "Close" },
            "volume" => new[] { "Volumen" },
            "vwap" => new[] { "VWAP (zweite Instanz)" },
            "cvd" => new[] { "CVD (zweite Instanz)" },
            _ => Array.Empty<string>()
        };
        string bot = BotExample(ours, i.Kind);
        if (fields.Length == 0)
        {
            string verdict = StaticVerdict(i.Kind) ?? (i.Kind is "ha" or "hvn" or "profil" or "daily"
                ? (ours.Count == 0 ? "nicht prüfbar – keine Bot-Bars" : "nicht prüfbar – Referenz nur visuell (Screenshot/Mitschnitt zur Marktzeit nötig)") : "nicht prüfbar");
            if (i.Kind == "ha" && ours.Count > 0 && ours.Last().Values.TryGetValue("ha.marker", out var hv) && hv.Value == "keine Marker in den letzten 30 Bars")
                verdict = "kein Ereignis zum Vergleich (Bot: keine Marker) – ATAS-Seite nur visuell";
            return new ParityRow(i.Chart, i.Output, i.Instance, i.Visibility, i.Ref, "–", bot, $"{ours.Count} Bot-Bars", "–", verdict);
        }
        var have = fields.Where(st.ContainsKey).Select(f => (f, s: st[f])).ToList();
        if (have.Count == 0) return new ParityRow(i.Chart, i.Output, i.Instance, i.Visibility, i.Ref, "–", bot, "0", "–",
            i.Kind is "vwap" ? "nicht prüfbar je Bar – zweite Instanz liefert nur 0 (Quellwert wird an die eingebettete Instanz nicht übergeben); Vergleich nur am sichtbaren Wert"
            : i.Kind is "cvd" ? "nicht prüfbar – zweite Instanz im Mitschnitt nicht vorhanden" : "nicht prüfbar – keine gemeinsamen Bars");
        int n = have.Max(x => x.s.N), badBars = have.Sum(x => x.s.Bad);
        var first = have.Select(x => x.s.First).FirstOrDefault(x => x is not null);
        var ex = have[0].s.Example;
        string v = badBars == 0 ? (i.Kind is "vwap" or "cvd" ? "für diesen Prüfumfang bestätigt (gegen zweite Instanz; Original nur visuell)" : "für diesen Prüfumfang bestätigt") : "abweichend";
        string maxAbs = have.Max(x => x.s.MaxAbs) is var m && m > 0 ? $"; größte Abweichung {N(m)}" : "";
        string counts = string.Join(", ", have.Where(x => x.s.Bad > 0).Select(x => $"{x.f} {x.s.Bad}/{x.s.N}"));
        return new ParityRow(i.Chart, i.Output, i.Instance, i.Visibility, i.Ref, ex, bot, $"{n} Bars", first is null ? "keine" : $"{first}{maxAbs}; abweichend: {counts}", v);
    }

    private static string BotExample(List<ParityObservation> ours, string kind)
    {
        var o = ours.LastOrDefault();
        if (o is null) return "–";
        string key = kind switch
        {
            "bar" => "bar.geschlossen", "delta" => "bar.geschlossen.delta", "maxtrades" or "maxvol" => "bar.geschlossen.maxlevel", "vwap" => "vwap", "cvd" => "cvd",
            "daily" => "daily.vortag", "profil" => "profil", "ha" => "ha.marker", "hvn" => "hvn.zonen", "supertrend" => "supertrend", "deltadots" => "delta.absorptionspunkte",
            "imbalance" => "imbalance", "close" => "bar.geschlossen", "volume" => "bar.geschlossen.delta", "fp" => "bar.geschlossen", _ => ""
        };
        if (kind == "ofk") return "fehlt: historischer Stand der Quelldatei nicht vorhanden";
        return o.Values.TryGetValue(key, out var v) ? (v.Value ?? $"fehlt: {v.Missing}") : "–";
    }

    /// <summary>Erster betroffener Tick beim Barbau: erster Trade ab Beginn der ersten abweichenden nativen Bar.</summary>
    private static string FirstTick(AtasCapture cap, CaptureBar nb, List<ParityObservation> ours)
    {
        int idx = cap.Ticks.ToList().FindIndex(t => t.Timestamp >= nb.Start);
        var near = ours.Select(o => o.ClosedBar).OfType<ParityBar>().Where(b => b.LastTime >= nb.Start).OrderBy(b => b.Start).FirstOrDefault();
        string tick = idx >= 0 ? $"Ereignis {idx + 1} ({Iso(cap.Ticks[idx].Timestamp)}, {N(cap.Ticks[idx].Price)}, {cap.Ticks[idx].Aggressor})" : "kein Tick";
        return $"ATAS-Bar #{nb.AtasBar} beginnt {Iso(nb.Start)} (O {N(nb.Open)} H {N(nb.High)} L {N(nb.Low)} C {N(nb.Close)}), Bot-Bar dort beginnt {(near is null ? "–" : Iso(near.Start))}; erster betroffener Tick: {tick}";
    }

    /// <summary>ATAS-Sessiongrenzen (ns je Bar) gegen die Annahme des Bots (17:00 Chicago).</summary>
    private static string SessionBoundaries(AtasCapture cap, MtfRunResult run)
    {
        var parts = new List<string>();
        foreach (var s in cap.Sources.Where(x => x.ClosedBars.Count > 1))
        {
            var atasNs = s.ClosedBars.Where(b => b.NewSession).Select(b => Iso(b.Start)).ToList();
            int disagree = 0;
            for (int i = 1; i < s.ClosedBars.Count; i++)
            {
                bool ours = CandleSessionModel.CmeSessionStart(s.ClosedBars[i].Start) != CandleSessionModel.CmeSessionStart(s.ClosedBars[i - 1].Start);
                if (ours != s.ClosedBars[i].NewSession) disagree++;
            }
            parts.Add($"{Chart(s.View)}: ATAS-Sessionbeginn bei {(atasNs.Count == 0 ? "keiner Bar im Mitschnitt" : string.Join(", ", atasNs.Take(3)))}; Abweichungen zur Bot-Annahme: {disagree}");
        }
        return parts.Count == 0 ? "nicht prüfbar – keine Bars im Mitschnitt" : string.Join(" | ", parts);
    }

    private static decimal? Dec(string? s) => decimal.TryParse(s, NumberStyles.Number | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out var d) ? d : null;
    private static decimal? Last(string raw)
    {
        var t = raw.Trim('[', ']').Split(',');
        return t.Length > 0 ? Dec(t[^1]) : null;
    }
    private static string N(decimal d) => d.ToString(CultureInfo.InvariantCulture);
    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}
