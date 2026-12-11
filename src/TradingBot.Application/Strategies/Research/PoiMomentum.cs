using System.Globalization;
using TradingBot.Application.MarketState;
using TradingBot.Application.MarketState.Parity;
using TradingBot.Application.Sessions;
using TradingBot.Domain.Models;

namespace TradingBot.Application.Strategies.Research;

// „Momentum am Preislevel“ (docs/POI_MOMENTUM_RULES.md): POI-Katalog aus zum Handelszeitpunkt bekannten Werten und Reaktionen A/B am 1m-Schluss.
// Liefert nur Reaktionen (Signale mit Stop) und ihre Entscheidungsspur – keine Orders, keine Ausführung.

/// <summary>Ein Preislevel: Linie (Toleranz 1 Tick) oder Zone (Zeilen). Lower/Upper = verwendete Unter-/Oberkante (U⁻/U⁺).</summary>
public sealed record PoiLevel(string Id, string Type, string Label, decimal Price, decimal Lower, decimal Upper, bool IsZone, string Profile, string Origin, DateTimeOffset KnownAt);

/// <summary>Abgeschlossene Session als Quelle für Session-Levels (Hoch/Tief) und das Session-Profil (Volumen je Rohpreis; null = kein Footprint).</summary>
public sealed record PoiSessionData(string Key, DateOnly Day, DateTimeOffset StartUtc, DateTimeOffset EndUtc, decimal High, decimal Low, IReadOnlyDictionary<decimal, decimal>? VolumeByPrice);

public sealed record PoiTypeInfo(string Key, string Label, string Group, string? BlockedReason = null);

public static class PoiCatalog
{
    public const decimal LvnMaxPct = 0.25m, LvnPeakPct = 0.50m;
    public const int LvnMinRows = 2;

    public static IReadOnlyList<PoiTypeInfo> Types { get; } = new PoiTypeInfo[]
    {
        new("vortag-hoch", "Vortageshoch", "Vortag", "Keine Quelle für den vollständigen Globex-Tag (18:00–17:00 ET) – die Aufnahmen decken nur London 08–11 UK und NY 09:30–12 ET ab."),
        new("vortag-tief", "Vortagestief", "Vortag", "Keine Quelle für den vollständigen Globex-Tag (18:00–17:00 ET) – die Aufnahmen decken nur London 08–11 UK und NY 09:30–12 ET ab."),
        new("vortag-vah", "Vortagsprofil VAH", "Vortag", "Kein vollständiges Vortagsprofil – ein Session-Profil wird nicht als Tagesprofil geführt."),
        new("vortag-poc", "Vortagsprofil POC", "Vortag", "Kein vollständiges Vortagsprofil – ein Session-Profil wird nicht als Tagesprofil geführt."),
        new("vortag-val", "Vortagsprofil VAL", "Vortag", "Kein vollständiges Vortagsprofil – ein Session-Profil wird nicht als Tagesprofil geführt."),
        new("london-hoch", "vorheriges London-Hoch", "Session-Hoch/-Tief"), new("london-tief", "vorheriges London-Tief", "Session-Hoch/-Tief"),
        new("ny-hoch", "vorheriges NY-Hoch", "Session-Hoch/-Tief"), new("ny-tief", "vorheriges NY-Tief", "Session-Hoch/-Tief"),
        new("london-vah", "London-Profil VAH", "Session-Profil"), new("london-poc", "London-Profil POC", "Session-Profil"), new("london-val", "London-Profil VAL", "Session-Profil"),
        new("ny-vah", "NY-Profil VAH", "Session-Profil"), new("ny-poc", "NY-Profil POC", "Session-Profil"), new("ny-val", "NY-Profil VAL", "Session-Profil"),
        new("london-lvn", "LVN London-Profil", "LVN"), new("ny-lvn", "LVN NY-Profil", "LVN"),
        new("hvn", "HVN (Nachbau, m30)", "HVN"), new("vwap", "Session-VWAP", "VWAP"),
    };

    public static string Label(string type) => Types.FirstOrDefault(t => t.Key == type)?.Label ?? type;

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string N(decimal d) => d.ToString("0.##", De);

    /// <summary>Linie mit 1 Tick Berührungstoleranz.</summary>
    public static PoiLevel Line(string id, string type, decimal price, decimal tick, string profile, string origin, DateTimeOffset knownAt)
        => new(id, type, $"{Label(type)} {N(price)}", price, price - tick, price + tick, false, profile, origin, knownAt);

    /// <summary>Zone aus Zeilen (Raster grid): U⁻ = unterste Zeile, U⁺ = oberste Zeile + Raster − 1 Tick.</summary>
    public static PoiLevel Zone(string id, string type, decimal lowRow, decimal highRow, decimal grid, decimal tick, string profile, string origin, DateTimeOffset knownAt)
        => new(id, type, $"{Label(type)} {N(lowRow)}–{N(highRow + grid - tick)}", (lowRow + highRow + grid - tick) / 2m, lowRow, highRow + grid - tick, true, profile, origin, knownAt);

    /// <summary>Statische Levels einer Session aus den vorherigen Sessions; fehlende Typen mit Grund.</summary>
    public static (List<PoiLevel> Levels, Dictionary<string, string> Unavailable) StaticLevels(PoiSessionData? prevLondon, PoiSessionData? prevNy, decimal tick, decimal zoneGrid)
    {
        var res = new List<PoiLevel>();
        var missing = new Dictionary<string, string>();
        foreach (var t in Types.Where(t => t.BlockedReason is not null)) missing[t.Key] = t.BlockedReason!;
        foreach (var (k, s) in new[] { ("london", prevLondon), ("ny", prevNy) })
        {
            string sess = k == "london" ? "London" : "New York";
            if (s is null)
            {
                foreach (var t in new[] { "hoch", "tief", "vah", "poc", "val", "lvn" }) missing[$"{k}-{t}"] = $"Vorherige {sess}-Session nicht im Bestand.";
                continue;
            }
            string prof = $"{sess} {s.Day:dd.MM.yyyy} {Hm(s.StartUtc)}–{Hm(s.EndUtc)} UTC";
            string src = "1m-Kerzen der Session (Collections, Rohpreise)";
            res.Add(Line($"{k}-hoch", $"{k}-hoch", s.High, tick, prof, src, s.EndUtc));
            res.Add(Line($"{k}-tief", $"{k}-tief", s.Low, tick, prof, src, s.EndUtc));
            if (s.VolumeByPrice is null || s.VolumeByPrice.Count == 0)
            {
                foreach (var t in new[] { "vah", "poc", "val", "lvn" }) missing[$"{k}-{t}"] = $"Kein Footprint (Volumen je Preis) für {sess} {s.Day:dd.MM.}.";
                continue;
            }
            var p = SessionContext.Profile(s.VolumeByPrice);
            string psrc = "Original-1m-Footprint (Bid+Ask je Rohpreis), Value Area 70 %";
            if (p.Vah is { } vah) res.Add(Line($"{k}-vah", $"{k}-vah", vah, tick, prof, psrc, s.EndUtc));
            if (p.Poc is { } poc) res.Add(Line($"{k}-poc", $"{k}-poc", poc, tick, prof, psrc, s.EndUtc));
            if (p.Val is { } val) res.Add(Line($"{k}-val", $"{k}-val", val, tick, prof, psrc, s.EndUtc));
            int n = 0;
            foreach (var (lo, hi) in Lvn(s.VolumeByPrice, zoneGrid))
                res.Add(Zone($"{k}-lvn-{++n}", $"{k}-lvn", lo, hi, zoneGrid, tick, prof,
                    $"LVN-Regel (Raster {N(zoneGrid)}: ≤ 25 % des Spitzenvolumens, ≥ {LvnMinRows} Zeilen, ≥ 50 % ober- und unterhalb)", s.EndUtc));
        }
        return (res, missing);
    }

    /// <summary>LVN-Zonen (Zeilenpreise unterste/oberste Zeile) eines abgeschlossenen Profils, Raster grid.</summary>
    public static List<(decimal Low, decimal High)> Lvn(IReadOnlyDictionary<decimal, decimal> volByRawPrice, decimal grid)
    {
        var rows = new SortedDictionary<decimal, decimal>();
        foreach (var (p, v) in volByRawPrice) { var r = Math.Floor(p / grid) * grid; rows[r] = rows.GetValueOrDefault(r) + v; }
        var res = new List<(decimal, decimal)>();
        if (rows.Count < 3) return res;
        decimal lo0 = rows.Keys.First(), hi0 = rows.Keys.Last();
        var all = new List<(decimal P, decimal V)>();
        for (decimal r = lo0; r <= hi0; r += grid) all.Add((r, rows.GetValueOrDefault(r)));
        decimal peak = all.Max(x => x.V);
        if (peak <= 0) return res;
        int i = 0;
        while (i < all.Count)
        {
            if (all[i].V > LvnMaxPct * peak) { i++; continue; }
            int j = i;
            while (j + 1 < all.Count && all[j + 1].V <= LvnMaxPct * peak) j++;
            bool below = all.Take(i).Any(x => x.V >= LvnPeakPct * peak), above = all.Skip(j + 1).Any(x => x.V >= LvnPeakPct * peak);
            if (j - i + 1 >= LvnMinRows && below && above) res.Add((all[i].P, all[j].P));
            i = j + 1;
        }
        return res;
    }

    internal static string Hm(DateTimeOffset t) => t.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture);
}

/// <summary>Treffer eines POI innerhalb einer Reaktion.</summary>
public sealed record PoiHit(string PoiId, string Type, string Label, decimal Price, decimal Lower, decimal Upper, bool IsZone, string Profile, string Origin,
    DateTimeOffset KnownAt, string Setup, DateTimeOffset FirstEventUtc, decimal Stop);

/// <summary>Bestätigte (oder verworfene) Reaktion am 1m-Schluss mit Merkmalen und Entscheidungsspur.</summary>
public sealed class PoiReaction
{
    public int Id { get; set; }
    public string SessionId { get; init; } = "";
    public string Session { get; init; } = "";
    public string Day { get; init; } = "";
    public string Direction { get; init; } = "";
    public string Setup { get; init; } = "";
    public List<PoiHit> Hits { get; init; } = new();
    public decimal Stop { get; init; }
    public DateTimeOffset SignalBarOpen { get; init; }
    public DateTimeOffset DecidedAt { get; init; }
    public decimal BarOpen { get; init; }
    public decimal BarHigh { get; init; }
    public decimal BarLow { get; init; }
    public decimal BarClose { get; init; }
    /// <summary>Triggerlinie: Hoch (Long) bzw. Tief (Short) der Rückeroberungskerze (A) oder der letzten Rücktestkerze (B), über/unter der die Triggerkerze schloss.</summary>
    public decimal? TriggerLine { get; init; }
    /// <summary>bestätigt | widersprüchlich | close-out</summary>
    public string Status { get; set; } = "bestätigt";
    public string StatusText { get; set; } = "";
    public bool BodyOk { get; init; }
    public decimal? Delta { get; init; }
    public decimal Volume { get; init; }
    public decimal? VolumeMean10 { get; init; }
    public decimal? Vwap { get; init; }
    public string HaResult { get; init; } = SetupVerdictText.NotEvaluable;
    public decimal? HaPrice { get; init; }
    public string Supertrend { get; init; } = "nicht verfügbar";
    /// <summary>Variante → "ja" | "nein" | "daten-fehlen".</summary>
    public Dictionary<string, string> Variants { get; init; } = new();
    public List<CandleDecisionStep> Steps { get; init; } = new();
}

/// <summary>Reaktionserkennung A/B einer Session (docs/POI_MOMENTUM_RULES.md, Abschnitt 2–3).</summary>
public sealed class PoiReactionDetector
{
    public static readonly string[] VariantIds = { "preis", "momentum", "momentum-vol", "vwap", "momentum-vwap" };
    public static string VariantLabel(string v) => v switch
    {
        "preis" => "POI + Preisreaktion", "momentum" => "+ Momentum (Kerze + Delta)", "momentum-vol" => "+ Momentum + Volumen",
        "vwap" => "+ VWAP-Lage", "momentum-vwap" => "+ Momentum + VWAP-Lage", _ => v
    };

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string N(decimal d) => d.ToString("0.##", De);
    private static string T(DateTimeOffset t) => t.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture);

    private readonly decimal _tick, _grid;
    private readonly bool _dynamic;
    private readonly HeavyAbsorptionRule _ha = new();

    /// <param name="dynamicLevels">true (Standard, POI-Katalog): HVN-Zonen und Session-VWAP sind zusätzlich handelbare Levels.
    /// false (z. B. NY POC REACTION V1): nur die übergebenen statischen Levels lösen aus; VWAP, Delta, Volumen und Heavy Absorption bleiben Merkmale.</param>
    public PoiReactionDetector(decimal tick, decimal zoneGrid, bool dynamicLevels = true) { _tick = tick; _grid = zoneGrid; _dynamic = dynamicLevels; }

    /// <summary>Je Typ: Anzahl berührter Level (je Session und Level einmal) – „berührte Level“.</summary>
    public Dictionary<string, int> TouchedByType { get; } = new();
    public int AbConflicts { get; private set; }

    private sealed class Track
    {
        public required PoiLevel Level; public bool Long; public string Setup = "";
        public int Phase; public int TouchIdx = -1, ReclaimIdx = -1, BreakIdx = -1, Retest0 = -1, LastRetest = -1;
        public decimal Trigger;
    }

    /// <summary>Eine Session: 1m-Kerzen (nur Session, aufsteigend), Footprint je Minute (optional), statische Levels.</summary>
    public List<PoiReaction> Run(PlannedSessionWindow w, IReadOnlyList<Candle> bars, Func<DateTimeOffset, MinuteFootprint?> footprint, IReadOnlyList<PoiLevel> staticLevels)
    {
        var res = new List<PoiReaction>();
        int n = bars.Count;
        var fps = bars.Select(b => footprint(b.OpenTime)).ToList();
        // VWAP: vor[i] = bis Schluss der Vorkerze (bekannt beim Öffnen von i), nach[i] = inkl. i.
        var vwapBefore = new decimal?[n]; var vwapAfter = new decimal?[n];
        decimal pv = 0, vv = 0; bool vwapOk = true;
        for (int i = 0; i < n; i++)
        {
            vwapBefore[i] = vwapOk && vv > 0 ? pv / vv : null;
            if (fps[i] is { } fp) foreach (var (p, b, a, _) in fp.Levels) { pv += p * (a + b); vv += a + b; }
            else vwapOk = false;    // fehlende Minute → VWAP ab hier nicht belegbar
            vwapAfter[i] = vwapOk && vv > 0 ? pv / vv : null;
        }
        // 5m: vollständige Kerzen (5 × 1m, Raster :00/:05), bekannt ab ihrem Schluss.
        var five = bars.GroupBy(b => b.OpenTime.AddTicks(-(b.OpenTime.UtcTicks % TimeSpan.FromMinutes(5).Ticks)))
            .Where(g => g.Count() == 5).Select(g => (Close: g.Key.AddMinutes(5), C: g.OrderBy(x => x.OpenTime).Last().Close)).OrderBy(x => x.Close).ToList();
        decimal? Last5Close(DateTimeOffset t) { decimal? c = null; foreach (var f in five) { if (f.Close <= t) c = f.C; else break; } return c; }

        var hvn = new HvnProfileModel(_grid);
        var zoneSeen = new Dictionary<string, DateTimeOffset>();
        var parity = new List<ParityBar>();
        var tracks = new Dictionary<(string, bool), Track>();
        var touched = new HashSet<string>();
        var vwapLevel = new PoiLevel("vwap", "vwap", "Session-VWAP", 0, 0, 0, false, $"{w.Label} {w.Day:dd.MM.yyyy} ab {T(w.StartUtc)} UTC",
            "Original-1m-Footprint, Σ Preis·Volumen / Σ Volumen ab Sessionbeginn", w.StartUtc);

        (decimal Lo, decimal Hi)? Band(PoiLevel l, int k) => l.Type == "vwap"
            ? vwapBefore[k] is { } v ? (v - _tick, v + _tick) : null
            : (l.Lower, l.Upper);

        for (int i = 0; i < n; i++)
        {
            var c = bars[i];
            // ---- POIs, bekannt vor Kerze i ----
            var active = staticLevels.Where(l => l.KnownAt <= c.OpenTime).ToList();
            foreach (var z in _dynamic ? hvn.ZonesNow(null).Where(z => !z.ProfileOpen && !z.Touched) : Enumerable.Empty<HvnZone>())
            {
                string id = $"hvn-{z.ProfileStart:HHmm}-{z.Low.ToString(CultureInfo.InvariantCulture)}";
                if (!zoneSeen.TryGetValue(id, out var seen)) continue;   // erst ab dem Schluss, an dem die Zone erschien
                active.Add(PoiCatalog.Zone(id, "hvn", z.Low, z.High, _grid, _tick, $"30-min-Profil {T(z.ProfileStart)}–{T(z.ProfileStart.AddMinutes(30))} UTC",
                    "Nachbau ATAS-HVN (HvnProfileModel: m30, 70/80/5/3; gegen ATAS-Zonen nicht geprüft)", seen));
            }
            if (_dynamic && vwapBefore[i] is not null) active.Add(vwapLevel);

            // ---- berührte Level (je Session und Level einmal) ----
            foreach (var l in active)
                if (Band(l, i) is { } bd && c.High >= bd.Lo && c.Low <= bd.Hi && touched.Add(l.Id))
                    TouchedByType[l.Type] = TouchedByType.GetValueOrDefault(l.Type) + 1;

            // ---- Tracks fortschreiben / neu bilden ----
            var fired = new List<(Track Tr, decimal Stop)>();
            foreach (var l in active)
                foreach (var isLong in new[] { true, false })
                {
                    if (Band(l, i) is not { } band) continue;
                    var key = (l.Id, isLong);
                    if (!tracks.TryGetValue(key, out var tr))
                    {
                        tr = TryArm(l, isLong, i, band);
                        if (tr is null) continue;
                        tracks[key] = tr;
                    }
                    var r = Advance(tr, i, band);
                    if (r is { } stop) { fired.Add((tr, stop)); tracks.Remove(key); }
                    else if (tr.Phase < 0) tracks.Remove(key);
                }

            // ---- Auslösungen dieser Kerze zu Reaktionen bündeln ----
            if (fired.Count > 0) res.AddRange(Bundle(w, bars, fps, i, fired, vwapAfter, parity, Last5Close));

            // ---- Modelle erst NACH der Bewertung mit Kerze i fortschreiben ----
            if (fps[i] is { } f && ToParity(c, f, parity.Count) is { } pb)
            {
                hvn.OnBarClosed(pb);
                hvn.Touch(pb, c.CloseTime);
                parity.Add(pb);
                foreach (var z in hvn.ZonesNow(null).Where(z => !z.ProfileOpen))
                    zoneSeen.TryAdd($"hvn-{z.ProfileStart:HHmm}-{z.Low.ToString(CultureInfo.InvariantCulture)}", c.CloseTime);
            }
        }
        return res;

        // --- Annäherung + Berührung (A) bzw. Durchbruch (B) an Kerze i ---
        Track? TryArm(PoiLevel l, bool isLong, int i, (decimal Lo, decimal Hi) band)
        {
            if (i < 3) return null;
            var c = bars[i];
            bool Above(int k) => Band(l, k) is { } b && bars[k].Close > b.Hi;
            bool Below(int k) => Band(l, k) is { } b && bars[k].Close < b.Lo;
            bool NotAbove(int k) => Band(l, k) is { } b && bars[k].Close <= b.Hi;
            bool NotBelow(int k) => Band(l, k) is { } b && bars[k].Close >= b.Lo;
            var last5 = Last5Close(c.OpenTime);
            if (last5 is null) return null;
            if (isLong)
            {
                // A: von oben – 3 Schlüsse über U⁺, 30 Kerzen kein Schluss unter U⁻, 5m schloss über U⁺, Berührung Tief ≤ U⁺
                if (Above(i - 1) && Above(i - 2) && Above(i - 3) && Enumerable.Range(Math.Max(0, i - 30), Math.Min(30, i)).All(k => !Below(k))
                    && last5 > band.Hi && c.Low <= band.Hi)
                    return new Track { Level = l, Long = true, Setup = "A", Phase = 1, TouchIdx = i };
                // B: von unten – 3 Schlüsse nicht über U⁺, in 15 Kerzen ein Schluss unter U⁻, 5m nicht über U⁺, Ausbruch: Schluss über U⁺
                if (NotAbove(i - 1) && NotAbove(i - 2) && NotAbove(i - 3) && Enumerable.Range(Math.Max(0, i - 15), Math.Min(15, i)).Any(Below)
                    && last5 <= band.Hi && c.Close > band.Hi)
                    return new Track { Level = l, Long = true, Setup = "B", Phase = 3, BreakIdx = i };
            }
            else
            {
                if (Below(i - 1) && Below(i - 2) && Below(i - 3) && Enumerable.Range(Math.Max(0, i - 30), Math.Min(30, i)).All(k => !Above(k))
                    && last5 < band.Lo && c.High >= band.Lo)
                    return new Track { Level = l, Long = false, Setup = "A", Phase = 1, TouchIdx = i };
                if (NotBelow(i - 1) && NotBelow(i - 2) && NotBelow(i - 3) && Enumerable.Range(Math.Max(0, i - 15), Math.Min(15, i)).Any(Above)
                    && last5 >= band.Lo && c.Close < band.Lo)
                    return new Track { Level = l, Long = false, Setup = "B", Phase = 3, BreakIdx = i };
            }
            return null;
        }

        // --- Zustand fortschreiben; Rückgabe Stop bei Trigger. Phase: 1 berührt, 2 zurückerobert, 3 ausgebrochen, 4 Rücktest, −1 beendet ---
        decimal? Advance(Track t, int i, (decimal Lo, decimal Hi) band)
        {
            var c = bars[i];
            bool lost = t.Long ? c.Close < band.Lo : c.Close > band.Hi;
            switch (t.Phase)
            {
                case 1:
                    if (lost) { t.Phase = -1; return null; }
                    if (t.Long ? c.Close > band.Hi : c.Close < band.Lo) { t.Phase = 2; t.ReclaimIdx = i; return null; }
                    if (i >= t.TouchIdx + 2) t.Phase = -1;
                    return null;
                case 2:
                    if (i == t.ReclaimIdx) return null;
                    if (lost) { t.Phase = -1; return null; }
                    if (t.Long ? c.Close > bars[t.ReclaimIdx].High : c.Close < bars[t.ReclaimIdx].Low)
                    {
                        t.Trigger = t.Long ? bars[t.ReclaimIdx].High : bars[t.ReclaimIdx].Low;
                        return t.Long ? Range(t.TouchIdx, i).Min(k => bars[k].Low) - _tick : Range(t.TouchIdx, i).Max(k => bars[k].High) + _tick;
                    }
                    if (i >= t.ReclaimIdx + 5) t.Phase = -1;
                    return null;
                case 3:
                    if (i == t.BreakIdx) return null;
                    if (lost) { t.Phase = -1; return null; }
                    if (t.Long ? c.Low <= band.Hi : c.High >= band.Lo) { t.Phase = 4; t.Retest0 = t.LastRetest = i; return null; }
                    if (i >= t.BreakIdx + 10) t.Phase = -1;
                    return null;
                case 4:
                    if (i == t.Retest0) return null;
                    if (lost) { t.Phase = -1; return null; }
                    if (t.Long ? c.Close > bars[t.LastRetest].High : c.Close < bars[t.LastRetest].Low)
                    {
                        t.Trigger = t.Long ? bars[t.LastRetest].High : bars[t.LastRetest].Low;
                        return t.Long ? Range(t.Retest0, i).Min(k => bars[k].Low) - _tick : Range(t.Retest0, i).Max(k => bars[k].High) + _tick;
                    }
                    if (t.Long ? c.Low <= band.Hi : c.High >= band.Lo) t.LastRetest = i;
                    if (i >= t.Retest0 + 5) t.Phase = -1;
                    return null;
            }
            return null;
        }
    }

    private static IEnumerable<int> Range(int a, int b) => Enumerable.Range(a, b - a + 1);

    private ParityBar? ToParity(Candle c, MinuteFootprint fp, int index)
    {
        var lv = new SortedDictionary<decimal, ParityLevel>();
        foreach (var (p, bid, ask, n) in fp.Levels)
        {
            var g = Math.Floor(p / _grid) * _grid;
            var o = lv.GetValueOrDefault(g);
            lv[g] = o is null ? new ParityLevel(bid, ask, bid + ask, n) : new ParityLevel(o.Bid + bid, o.Ask + ask, o.Volume + bid + ask, o.Trades + n);
        }
        decimal G(decimal x) => Math.Floor(x / _grid) * _grid;
        return new ParityBar(index, c.OpenTime, c.CloseTime.AddTicks(-1), true, G(c.Open), G(c.High), G(c.Low), G(c.Close), fp.Ask + fp.Bid, fp.Delta, fp.Delta, fp.Delta, lv);
    }

    private IEnumerable<PoiReaction> Bundle(PlannedSessionWindow w, IReadOnlyList<Candle> bars, List<MinuteFootprint?> fps, int i,
        List<(Track Tr, decimal Stop)> fired, decimal?[] vwapAfter, List<ParityBar> parity, Func<DateTimeOffset, decimal?> last5)
    {
        var c = bars[i];
        bool conflictDir = fired.Any(f => f.Tr.Long) && fired.Any(f => !f.Tr.Long);
        foreach (var grp in fired.GroupBy(f => f.Tr.Long))
        {
            bool isLong = grp.Key;
            var setups = grp.Select(f => f.Tr.Setup).Distinct().ToList();
            // Gleiches Level als A und B an derselben Kerze ist nach Regel unmöglich – sonst Fehler im Lauf sichtbar machen.
            if (grp.GroupBy(f => f.Tr.Level.Id).Any(g => g.Select(x => x.Tr.Setup).Distinct().Count() > 1)) AbConflicts++;
            decimal stop = isLong ? grp.Min(f => f.Stop) : grp.Max(f => f.Stop);
            var hits = grp.Select(f => new PoiHit(f.Tr.Level.Id, f.Tr.Level.Type, f.Tr.Level.Type == "vwap" ? $"Session-VWAP {N(vwapAfter[i] ?? 0)}" : f.Tr.Level.Label,
                    f.Tr.Level.Type == "vwap" ? Math.Round(vwapAfter[i] ?? 0, 2) : f.Tr.Level.Price, f.Tr.Level.Lower, f.Tr.Level.Upper, f.Tr.Level.IsZone, f.Tr.Level.Profile,
                    f.Tr.Level.Origin, f.Tr.Level.KnownAt, f.Tr.Setup, bars[f.Tr.Setup == "A" ? f.Tr.TouchIdx : f.Tr.BreakIdx].OpenTime, f.Stop))
                .OrderBy(h => Array.FindIndex(PoiCatalog.Types.ToArray(), t => h.Type == t.Key)).ToList();
            var fp = fps[i];
            decimal range = c.High - c.Low;
            bool body = range > 0 && (isLong ? c.Close > c.Open && c.Close - c.Low >= 0.6m * range : c.Close < c.Open && c.High - c.Close >= 0.6m * range);
            decimal? delta = fp?.Delta;
            decimal vol = fp is { } f0 ? f0.Ask + f0.Bid : c.Volume;
            decimal? mean10 = i >= 10 && Enumerable.Range(i - 10, 10).All(k => fps[k] is not null) ? Enumerable.Range(i - 10, 10).Average(k => fps[k]!.Ask + fps[k]!.Bid) : null;
            decimal? vwap = vwapAfter[i];
            // Heavy Absorption als Merkmal: Marker im Docht der Handelsrichtung von der ersten Reaktionskerze bis zum Trigger, nahe dem POI.
            var prim = grp.OrderBy(f => Array.FindIndex(PoiCatalog.Types.ToArray(), t => f.Tr.Level.Type == t.Key)).First().Tr;
            int from = prim.Setup == "A" ? prim.TouchIdx : prim.Retest0;
            string ha = SetupVerdictText.NotEvaluable; decimal? haPrice = null;
            if (fp is not null)
            {
                var all = parity.Concat(new[] { ToParity(c, fp, parity.Count)! }).ToList();
                decimal lo = (prim.Level.Type == "vwap" ? (vwap ?? 0) - _tick : prim.Level.Lower) - 1m, hi = (prim.Level.Type == "vwap" ? (vwap ?? 0) + _tick : prim.Level.Upper) + 1m;
                bool any = false, evaluable = false;
                for (int k = Math.Max(0, all.Count - 1 - (i - from)); k < all.Count; k++)
                {
                    var (thr, markers, _) = _ha.Evaluate(all, k);
                    if (thr is null) continue;
                    evaluable = true;
                    var b = all[k];
                    var m = markers.FirstOrDefault(x => (isLong ? x.Price < Math.Min(b.Open, b.Close) : x.Price > Math.Max(b.Open, b.Close)) && x.Price >= lo && x.Price <= hi);
                    if (m is not null) { any = true; haPrice = m.Price; break; }
                }
                ha = any ? SetupVerdictText.Met : evaluable ? SetupVerdictText.NotMet : SetupVerdictText.NotEvaluable;
            }
            string? deltaOk = delta is null ? null : (isLong ? delta > 0 : delta < 0) ? "ja" : "nein";
            string? volOk = mean10 is null || fp is null ? null : vol >= mean10 ? "ja" : "nein";
            string? vwapSide = vwap is null ? null : (isLong ? c.Close > vwap : c.Close < vwap) ? "ja" : "nein";
            string mom = !body ? "nein" : deltaOk ?? "daten-fehlen";
            string And(params string?[] xs) => xs.Any(x => x == "nein") ? "nein" : xs.Any(x => x is null or "daten-fehlen") ? "daten-fehlen" : "ja";
            var variants = new Dictionary<string, string>
            {
                ["preis"] = "ja", ["momentum"] = mom, ["momentum-vol"] = And(mom, volOk), ["vwap"] = And(vwapSide), ["momentum-vwap"] = And(mom, vwapSide),
            };
            var rx = new PoiReaction
            {
                SessionId = w.Id, Session = w.Key, Day = w.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Direction = isLong ? "Long" : "Short",
                Setup = setups.Count == 1 ? setups[0] : "A+B", Hits = hits, Stop = stop, SignalBarOpen = c.OpenTime, DecidedAt = c.CloseTime,
                TriggerLine = isLong ? grp.Max(f => f.Tr.Trigger) : grp.Min(f => f.Tr.Trigger),
                BarOpen = c.Open, BarHigh = c.High, BarLow = c.Low, BarClose = c.Close, BodyOk = body, Delta = delta, Volume = vol, VolumeMean10 = mean10 is { } m10 ? Math.Round(m10, 1) : null,
                Vwap = vwap is { } vw ? Math.Round(vw, 2) : null, HaResult = ha, HaPrice = haPrice, Variants = variants,
            };
            if (conflictDir) { rx.Status = "widersprüchlich"; rx.StatusText = "Long und Short lösen an derselben 1m-Kerze aus – kein Trade."; }
            else if (setups.Count > 1) { rx.Status = "widersprüchlich"; rx.StatusText = "Setup A und Setup B lösen an derselben 1m-Kerze aus – kein Trade."; }
            else if (c.CloseTime >= w.CloseOutUtc) { rx.Status = "close-out"; rx.StatusText = $"Close-Out-Fenster ab {T(w.CloseOutUtc)} UTC – keine Einstiege."; }
            Steps(rx, prim, bars, i, body, deltaOk, volOk, vwapSide, last5);
            yield return rx;
        }
    }

    private void Steps(PoiReaction rx, Track t, IReadOnlyList<Candle> bars, int i, bool body, string? deltaOk, string? volOk, string? vwapSide, Func<DateTimeOffset, decimal?> last5)
    {
        bool L = t.Long;
        var s = rx.Steps;
        foreach (var h in rx.Hits)
            s.Add(new("Level", h.Type == "vwap" ? bars[0].OpenTime : h.KnownAt, "5m",
                h.Type == "vwap"
                    ? $"Session-VWAP (dynamisch, {h.Profile}); {h.Origin}. Am Trigger {N(h.Price)}; Berührungstoleranz 1 Tick."
                    : $"{h.Label} – Profil/Zeitraum {h.Profile}; Herkunft: {h.Origin}; bekannt ab {T(h.KnownAt)} UTC. "
                      + (h.IsZone ? $"Zone: Unterkante {N(h.Lower)}, Oberkante {N(h.Upper)}." : $"Linie {N(h.Price)} ± 1 Tick ({N(h.Lower)}–{N(h.Upper)})."),
                null, h.Price, rx.Hits.Count > 1 && h != rx.Hits[0] ? "überlappend" : null));
        string edge = L ? "Oberkante" : "Unterkante";
        decimal e = L ? t.Level.Upper : t.Level.Lower;
        if (t.Level.Type == "vwap") e = L ? (rx.Vwap ?? 0) + _tick : (rx.Vwap ?? 0) - _tick;
        if (t.Setup == "A")
        {
            var tb = bars[t.TouchIdx]; var rb = bars[t.ReclaimIdx];
            s.Add(new("Annäherung", tb.OpenTime, "5m", $"Kommt von {(L ? "oben" : "unten")}: drei 1m-Schlüsse {(L ? "über" : "unter")} der {edge}, 30 Kerzen kein Schluss jenseits der Zone, letzte 5m-Kerze schloss bei {N(last5(tb.OpenTime) ?? 0)} {(L ? "darüber" : "darunter")}.", null, last5(tb.OpenTime), SetupVerdictText.Met));
            s.Add(new("Berührung", tb.CloseTime, "1m", $"1m {T(tb.OpenTime)} {(L ? "Tief" : "Hoch")} {N(L ? tb.Low : tb.High)} erreicht die {edge} {N(e)}.", e, L ? tb.Low : tb.High, SetupVerdictText.Met));
            s.Add(new("Rückeroberung", rb.CloseTime, "1m", $"1m {T(rb.OpenTime)} schließt bei {N(rb.Close)} {(L ? "über" : "unter")} der {edge} {N(e)}.", e, rb.Close, SetupVerdictText.Met));
            s.Add(new("Trigger", bars[i].CloseTime, "1m", $"1m {T(bars[i].OpenTime)} schließt bei {N(bars[i].Close)} {(L ? "über dem Hoch" : "unter dem Tief")} der Rückeroberungskerze {N(L ? rb.High : rb.Low)}. Stop = {(L ? "tiefstes Tief" : "höchstes Hoch")} seit der Berührung ∓ 1 Tick = {N(rx.Stop)}.", L ? rb.High : rb.Low, bars[i].Close, SetupVerdictText.Met));
        }
        else
        {
            var bb = bars[t.BreakIdx]; var r0 = bars[t.Retest0]; var lr = bars[t.LastRetest];
            s.Add(new("Annäherung", bb.OpenTime, "5m", $"Kommt von {(L ? "unten" : "oben")}: drei 1m-Schlüsse nicht {(L ? "über" : "unter")} der {edge}, in den 15 Kerzen davor ein Schluss jenseits der Zone; letzte 5m-Kerze {N(last5(bb.OpenTime) ?? 0)}.", null, last5(bb.OpenTime), SetupVerdictText.Met));
            s.Add(new("Durchbruch", bb.CloseTime, "1m", $"1m {T(bb.OpenTime)} schließt bei {N(bb.Close)} {(L ? "über" : "unter")} der {edge} {N(e)}.", e, bb.Close, SetupVerdictText.Met));
            s.Add(new("Rücktest", r0.CloseTime, "1m", $"1m {T(r0.OpenTime)} testet die {edge} ({(L ? "Tief" : "Hoch")} {N(L ? r0.Low : r0.High)}) und die Zone hält: kein 1m-Schluss {(L ? "unter der Unterkante" : "über der Oberkante")} seit dem Durchbruch.", e, L ? r0.Low : r0.High, SetupVerdictText.Met));
            s.Add(new("Trigger", bars[i].CloseTime, "1m", $"1m {T(bars[i].OpenTime)} schließt bei {N(bars[i].Close)} {(L ? "über dem Hoch" : "unter dem Tief")} der letzten Rücktestkerze {T(lr.OpenTime)} ({N(L ? lr.High : lr.Low)}). Stop = {(L ? "tiefstes Tief" : "höchstes Hoch")} seit dem Rücktest ∓ 1 Tick = {N(rx.Stop)}.", L ? lr.High : lr.Low, bars[i].Close, SetupVerdictText.Met));
        }
        var ct = bars[i].CloseTime;
        string R(string? x) => x switch { "ja" => SetupVerdictText.Met, "nein" => SetupVerdictText.NotMet, _ => SetupVerdictText.NotEvaluable };
        s.Add(new("Kerze", ct, "1m", $"Triggerkerze O {N(rx.BarOpen)} H {N(rx.BarHigh)} T {N(rx.BarLow)} S {N(rx.BarClose)}: {(L ? "Schluss > Eröffnung und im oberen 40 %" : "Schluss < Eröffnung und im unteren 40 %")} – {(body ? "erfüllt" : "nicht erfüllt")}.", null, rx.BarClose, body ? SetupVerdictText.Met : SetupVerdictText.NotMet));
        s.Add(new("Delta", ct, "1m", rx.Delta is { } d ? $"Schlussdelta {N(d)} – nötig {(L ? "> 0" : "< 0")}." : "Footprint der Minute fehlt.", 0, rx.Delta, R(deltaOk)));
        s.Add(new("Volumen", ct, "1m", rx.VolumeMean10 is { } m ? $"Volumen {N(rx.Volume)} gegen Mittel der 10 Kerzen davor {N(m)}." : "Weniger als 10 abgeschlossene 1m-Kerzen mit Footprint in der Session.", rx.VolumeMean10, rx.Volume, R(volOk)));
        s.Add(new("VWAP", ct, "1m", rx.Vwap is { } v ? $"Schluss {N(rx.BarClose)} {(L ? "über" : "unter")} Session-VWAP {N(v)} nötig." : "VWAP nicht belegbar (Footprint-Lücke).", rx.Vwap, rx.BarClose, R(vwapSide)));
        s.Add(new("Supertrend", ct, "5m", "Nicht verfügbar: der Nachbau des ATAS-Supertrends (14 / 1,7) fehlt (ATR-Variante ungeprüft) – in keiner Variante verwendet.", null, null, SetupVerdictText.NotEvaluable));
        s.Add(new("Heavy Absorption", ct, "1m", rx.HaResult switch
        {
            SetupVerdictText.Met => $"Marker im {(L ? "unteren" : "oberen")} Docht bei {N(rx.HaPrice!.Value)} nahe dem POI (nur Merkmal, keine Bedingung).",
            SetupVerdictText.NotMet => "Kein Marker im Docht der Handelsrichtung nahe dem POI (nur Merkmal).",
            _ => "Nicht auswertbar: weniger als 100 1m-Kerzen der Session mit Footprint (nur Merkmal)."
        }, null, rx.HaPrice, rx.HaResult));
        if (rx.Status != "bestätigt") s.Add(new(rx.Status == "close-out" ? "Kein Einstieg" : "Widersprüchlich", ct, "1m", rx.StatusText));
        else s.Add(new("Signal", ct, "1m", $"{rx.Direction}-Signal Setup {rx.Setup} am 1m-Schluss {T(ct)} UTC; Einstieg zum Open der nächsten 1m-Kerze, Initialstop {N(rx.Stop)}.", null, null, SetupVerdictText.Met));
    }
}
