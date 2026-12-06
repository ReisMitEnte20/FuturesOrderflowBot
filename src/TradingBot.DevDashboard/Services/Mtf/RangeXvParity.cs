using System.Globalization;
using System.Text.Json;
using TradingBot.Application.MarketState;
using TradingBot.DevDashboard.Services.Live;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.DevDashboard.Services.Mtf;

/// <summary>„Das zeigte ATAS | das sah der Bot | erste Abweichung“ für eine Bar oder einen Zwischenstand.</summary>
public sealed record RangeTriple(string Label, string Atas, string Bot, string Deviation);

/// <summary>Ergebnis je ATAS-Range-XV-Chart (eine Scale) eines Mitschnitts.</summary>
public sealed record RangeScaleCheck(
    int Source, int Scale, decimal Grid, long Trades, string Stream,
    int NativeBars, int ComparedBars, int EqualBars, string? FirstDeviation, int MaxMinDeltaDeviations,
    int OpenChecks, int OpenEqual, string? OpenFirstDeviation,
    string ColdStart, int ColdCompared, int ColdEqual, string? ColdFirstDeviation,
    string Verdict, IReadOnlyList<RangeTriple> Examples);

public sealed record RangeXvReport(string CaptureId, string Window, int RawSource, string Rule, IReadOnlyList<RangeScaleCheck> Scales, IReadOnlyList<string> Notes);

/// <summary>
/// Prüft den Range-XV-Barbau des Bots (derselbe <see cref="RangeXvBarBuilder"/> wie in Replay und Strategie) gegen native
/// ATAS-Range-XV-Bars aus einem Bridge-Mitschnitt – je Scale. Rohstrom = Quelle mit dem feinsten Raster. Nur Lesen, keine Orders.
/// </summary>
public static class RangeXvParity
{
    private sealed record Trade(long Seq, DateTimeOffset T, decimal P, decimal V, AggressorSide Side);
    private sealed record Src(int Id, decimal Grid, List<Trade> Trades, SortedDictionary<int, CaptureBar> Bars, List<CaptureOpenBar> Open, Dictionary<int, CaptureBar> Hist);

    public static RangeXvReport Run(string root, string captureId, IReadOnlyList<int> sources, decimal instrumentTick, int period = 4)
    {
        var dir = Path.Combine(root, captureId);
        if (!Directory.Exists(dir)) throw new ArgumentException("Mitschnitt nicht gefunden: " + captureId);
        var srcs = sources.Select(s => Load(Path.Combine(dir, $"source-{s}.ndjson"), s)).Where(s => s.Grid > 0 && s.Trades.Count > 0).ToList();
        if (srcs.Count == 0) throw new InvalidOperationException("Keine Range-XV-Quelle mit Trades.");
        var raw = srcs.OrderBy(s => s.Grid).First();
        var notes = new List<string>
        {
            $"Rohstrom = Quelle {raw.Id} (Raster {raw.Grid.ToString(CultureInfo.InvariantCulture)}); Reihenfolge = Bridge-Reihenfolge (OnNewTrade), gleiche Zeitstempel in dieser Folge.",
            "Max/Min-Delta werden getrennt gezählt (nicht Teil des Barbaus).",
        };
        var res = new List<RangeScaleCheck>();
        foreach (var s in srcs.OrderBy(x => x.Grid))
        {
            int scale = (int)Math.Round(s.Grid / instrumentTick);
            res.Add(Check(s, raw, scale, instrumentTick, period));
        }
        string window = $"{Iso(raw.Trades[0].T)} – {Iso(raw.Trades[^1].T)}";
        return new RangeXvReport(captureId, window, raw.Id, RangeXvBarBuilder.SemanticsNote, res, notes);
    }

    private static RangeScaleCheck Check(Src s, Src raw, int scale, decimal tick, int period)
    {
        // 1) Strom: gleiche Trades (Zeit/Volumen/Seite) wie der Rohstrom, Preis = Rohpreis abgerundet.
        string stream;
        var probe = new RangeXvBarBuilder("probe", period, tick, scale);
        // Gemeinsamer Abschnitt: die später gestartete Quelle beginnt an derselben Stelle im Strom der anderen.
        int ra = 0, sa = 0;
        bool Match(Trade x, Trade y) => x.T == y.T && x.V == y.V && x.Side == y.Side && probe.Group(x.P) == probe.Group(y.P);
        if (s.Trades[0].T >= raw.Trades[0].T) ra = Math.Max(0, raw.Trades.FindIndex(x => Match(x, s.Trades[0])));
        else sa = Math.Max(0, s.Trades.FindIndex(x => Match(raw.Trades[0], x)));
        int n = Math.Min(s.Trades.Count - sa, raw.Trades.Count - ra), same = 0, grp = 0;
        for (int i = 0; i < n; i++)
        {
            var a = raw.Trades[ra + i]; var b = s.Trades[sa + i];
            if (a.T == b.T && a.V == b.V && a.Side == b.Side) same++;
            if (probe.Group(a.P) == b.P) grp++;
        }
        stream = ReferenceEquals(s, raw) ? $"Rohstrom ({s.Trades.Count} Trades)"
            : $"{same}/{n} Trades gleich (Zeit, Volumen, Seite); Preis = Rohpreis abgerundet auf {s.Grid.ToString(CultureInfo.InvariantCulture)}: {grp}/{n}"
              + (s.Trades.Count != raw.Trades.Count ? $"; Anzahl {s.Trades.Count} vs {raw.Trades.Count}" : "");

        // 2) Native Bars den Trades zuordnen (kumuliertes Volumen ab der ersten vollständig mitgeschnittenen Bar).
        var bars = s.Bars.Values.Where(b => b.Start > s.Trades[0].T).ToList();
        var ranges = new List<(CaptureBar Bar, int A, int B)>();
        CaptureBar? prev = null;
        for (int k0 = 0; k0 < Math.Min(30, bars.Count) && ranges.Count == 0; k0++)
        {
            var nb = bars[k0];
            for (int i = 0; i < s.Trades.Count && ranges.Count == 0; i++)
            {
                if (s.Trades[i].T != nb.Start || s.Trades[i].P != nb.Open) continue;
                var tryR = AlignFrom(s.Trades, bars, k0, i);
                if (tryR.Count >= Math.Min(5, bars.Count - k0)) { ranges = tryR; if (!s.Bars.TryGetValue(nb.AtasBar - 1, out prev)) s.Hist.TryGetValue(nb.AtasBar - 1, out prev); }
            }
        }
        if (ranges.Count == 0 || prev is null)
            return new RangeScaleCheck(s.Id, scale, s.Grid, s.Trades.Count, stream, s.Bars.Count, 0, 0, "nicht prüfbar – Trades lassen sich den nativen Bars nicht zuordnen (fehlende Trades im Mitschnitt?)", 0,
                0, 0, null, "nicht prüfbar", 0, 0, null, "nicht prüfbar – Zuordnung fehlt", Array.Empty<RangeTriple>());

        // 3) Regel ab bekanntem ATAS-Zustand + Zwischenstände.
        int i0 = ranges[0].A;
        var openAt = new Dictionary<int, CaptureOpenBar>();
        foreach (var ob in s.Open)
        {
            var r = ranges.FirstOrDefault(x => x.Bar.AtasBar == ob.AtasBar);
            if (r.Bar is null) continue;
            decimal cum = 0;
            for (int i = r.A; i < r.B; i++) { cum += s.Trades[i].V; if (cum == ob.Volume) { openAt.TryAdd(i, ob); break; } if (cum > ob.Volume) break; }
        }
        var bot = new RangeXvBarBuilder($"rangeXV {period} · Scale {scale}", period, tick, scale);
        bot.ResumeAfter(prev.Open, Math.Sign(prev.Close - prev.Open));
        var openSeen = new List<(CaptureOpenBar Atas, BarSnapshot Bot, int Ev)>();
        for (int i = i0; i < s.Trades.Count; i++)
        {
            bot.OnEvent(i, Tick(s.Trades[i]));
            if (openAt.TryGetValue(i, out var ob) && bot.Current is { } cur) openSeen.Add((ob, cur.Snapshot(), i));
        }
        var closed = bot.All.Where(b => b.Status == BarStatus.Geschlossen).ToList();
        int compared = Math.Min(closed.Count, ranges.Count), equal = 0, mm = 0; string? first = null;
        var examples = new List<RangeTriple>();
        for (int j = 0; j < compared; j++)
        {
            var (nb, a, b) = ranges[j]; var bb = closed[j];
            var dev = Diff(nb, a, b, bb, s.Trades);
            if (nb.MaxDelta != bb.MaxDelta || nb.MinDelta != bb.MinDelta) mm++;
            if (dev is null) equal++; else first ??= $"ATAS-Bar #{nb.AtasBar} ({Iso(nb.Start)}): {dev}";
            if (j < 2 || (dev is not null && examples.Count < 6))
                examples.Add(new RangeTriple($"Scale {scale} · geschlossene Bar #{nb.AtasBar}", Fmt(nb, a, b), Fmt(bb), dev ?? "keine"));
        }
        int openEq = 0; string? openFirst = null;
        foreach (var (o, b, ev) in openSeen)
        {
            string? d = o.Open != b.Open ? "Open" : o.High != b.High ? "High" : o.Low != b.Low ? "Low" : o.Close != b.Close ? "Close"
                : o.Volume != b.Volume ? "Volumen" : o.Delta != b.Delta ? "Delta" : null;
            if (d is null) openEq++; else openFirst ??= $"ATAS-Bar #{o.AtasBar} bei Trade {ev}: {d} (ATAS {FmtO(o)} | Bot {FmtB(b)})";
        }
        if (openSeen.Count > 0)
        {
            var (o, b, ev) = openSeen[openSeen.Count / 2];
            examples.Add(new RangeTriple($"Scale {scale} · offene Bar #{o.AtasBar} nach Trade {ev} ({Iso(s.Trades[ev].T)})", FmtO(o), FmtB(b),
                o.Open == b.Open && o.High == b.High && o.Low == b.Low && o.Close == b.Close && o.Volume == b.Volume && o.Delta == b.Delta ? "keine" : "abweichend"));
        }

        // 4) Kaltstart wie im Backtest: Kette ab dem ersten Trade, eingeschwungen erst nach Zusammenfallen aller Startzustände.
        var cold = new RangeXvBarBuilder("cold", period, tick, scale);
        for (int i = 0; i < s.Trades.Count; i++) cold.OnEvent(i, Tick(s.Trades[i]));
        string coldText; int cCmp = 0, cEq = 0; string? cFirst = null;
        if (!cold.Settled) coldText = $"nicht eingeschwungen bis Mitschnittende ({cold.OpenCandidates} Startzustände offen)";
        else
        {
            long se = cold.SettledAtEvent!.Value;
            coldText = $"eingeschwungen bei Trade {se} ({Iso(cold.SettledAt!.Value)}, {(cold.SettledAt!.Value - s.Trades[0].T).TotalMinutes:0.0} min nach Start)";
            var byStart = ranges.ToDictionary(r => r.A);
            foreach (var cb in cold.All.Where(b => b.Status == BarStatus.Geschlossen && b.FirstEvent >= se))
            {
                if (!byStart.TryGetValue((int)cb.FirstEvent, out var r)) { if (cb.FirstEvent >= i0) { cCmp++; cFirst ??= $"Bot-Bar ab Trade {cb.FirstEvent} hat keine ATAS-Bar mit gleichem Start"; } continue; }
                cCmp++;
                var d = Diff(r.Bar, r.A, r.B, cb, s.Trades);
                if (d is null) cEq++; else cFirst ??= $"ATAS-Bar #{r.Bar.AtasBar}: {d}";
            }
        }
        string verdict = compared >= 200 && equal == compared && openEq == openSeen.Count ? "für diesen Prüfumfang bestätigt"
            : equal == compared && compared > 0 ? $"übereinstimmend, aber nur {compared} Bars" : "abweichend";
        return new RangeScaleCheck(s.Id, scale, s.Grid, s.Trades.Count, stream, s.Bars.Count, compared, equal, first, mm,
            openSeen.Count, openEq, openFirst, coldText, cCmp, cEq, cFirst, verdict, examples);
    }

    private static List<(CaptureBar, int, int)> AlignFrom(List<Trade> tr, List<CaptureBar> bars, int k0, int i)
    {
        var res = new List<(CaptureBar, int, int)>();
        int ti = i;
        for (int k = k0; k < bars.Count; k++)
        {
            var b = bars[k];
            if (k > k0 && bars[k - 1].AtasBar + 1 != b.AtasBar) break;
            if (ti >= tr.Count || tr[ti].P != b.Open) break;
            int st = ti; decimal got = 0;
            while (got < b.Volume && ti < tr.Count) { got += tr[ti].V; ti++; }
            if (got != b.Volume) break;
            res.Add((b, st, ti));
        }
        return res;
    }

    private static string? Diff(CaptureBar nb, int a, int b, FlowBar bb, List<Trade> tr)
    {
        var d = new List<string>();
        if (bb.FirstEvent != a) d.Add($"erster Trade {a} vs {bb.FirstEvent}");
        if (bb.LastEvent != b - 1) d.Add($"letzter Trade {b - 1} vs {bb.LastEvent}");
        if (nb.Open != bb.Open) d.Add($"Open {nb.Open} vs {bb.Open}");
        if (nb.High != bb.High) d.Add($"High {nb.High} vs {bb.High}");
        if (nb.Low != bb.Low) d.Add($"Low {nb.Low} vs {bb.Low}");
        if (nb.Close != bb.Close) d.Add($"Close {nb.Close} vs {bb.Close}");
        if (nb.Volume != bb.Volume) d.Add($"Volumen {nb.Volume} vs {bb.Volume}");
        if (nb.Delta != bb.Delta) d.Add($"Delta {nb.Delta} vs {bb.Delta}");
        if (nb.Footprint.Count > 0)
        {
            var na = nb.Footprint.Where(x => x.Value.Bid != 0 || x.Value.Ask != 0).ToDictionary(x => x.Key, x => x.Value);
            var bf = bb.Footprint.Where(x => x.Value.Bid != 0 || x.Value.Ask != 0).ToDictionary(x => x.Key, x => x.Value);
            var bad = na.Keys.Union(bf.Keys).Where(p => !na.TryGetValue(p, out var x) || !bf.TryGetValue(p, out var y) || x != y).OrderBy(p => p).ToList();
            if (bad.Count > 0) d.Add($"Footprint an {bad.Count} Preisstufe(n), erste {bad[0]}");
        }
        return d.Count == 0 ? null : string.Join("; ", d);
    }

    private static string Fmt(CaptureBar b, int a, int e) =>
        $"Trades {a}–{e - 1} · {Iso(b.Start)}→{Iso(b.LastTime)} · O {b.Open} H {b.High} L {b.Low} C {b.Close} · V {b.Volume} Δ {b.Delta} · Stufen {b.Footprint.Count(x => x.Value.Bid != 0 || x.Value.Ask != 0)}";
    private static string Fmt(FlowBar b) =>
        $"Trades {b.FirstEvent}–{b.LastEvent} · {Iso(b.Start)}→{Iso(b.LastTime)} · O {b.Open} H {b.High} L {b.Low} C {b.Close} · V {b.Volume} Δ {b.Delta} · Stufen {b.Footprint.Count(x => x.Value.Bid != 0 || x.Value.Ask != 0)}";
    private static string FmtO(CaptureOpenBar o) => $"O {o.Open} H {o.High} L {o.Low} C {o.Close} · V {o.Volume} Δ {o.Delta}";
    private static string FmtB(BarSnapshot b) => $"O {b.Open} H {b.High} L {b.Low} C {b.Close} · V {b.Volume} Δ {b.Delta}";
    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
    private static MarketTick Tick(Trade t) => new() { Symbol = "MNQ", Timestamp = t.T, Price = t.P, Volume = t.V, Aggressor = t.Side };

    private static Src Load(string path, int id)
    {
        var trades = new List<Trade>(); var bars = new SortedDictionary<int, CaptureBar>(); var open = new List<CaptureOpenBar>(); decimal grid = 0;
        var hist = new Dictionary<int, CaptureBar>();
        if (!File.Exists(path)) return new Src(id, 0, trades, bars, open, hist);
        using var sr = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        while (sr.ReadLine() is { } line)
        {
            bool isTrade = line.StartsWith("{\"type\":\"trade\"", StringComparison.Ordinal), isBar = line.StartsWith("{\"type\":\"bar\"", StringComparison.Ordinal),
                 isHello = line.StartsWith("{\"type\":\"hello\"", StringComparison.Ordinal);
            if (!isTrade && !isBar && !isHello) continue;
            JsonElement e;
            try { using var d = JsonDocument.Parse(line); e = d.RootElement.Clone(); } catch (JsonException) { continue; }
            if (isHello) { if (grid == 0 && e.TryGetProperty("tickSize", out var ts) && ts.TryGetDecimal(out var g)) grid = g; continue; }
            if (isTrade)
            {
                trades.Add(new Trade(e.GetProperty("seq").GetInt64(), AtasLiveFeed.ParseTime(e.GetProperty("t").GetString() ?? ""), e.GetProperty("p").GetDecimal(),
                    e.GetProperty("v").GetDecimal(), e.GetProperty("d").GetString() switch { "Buy" => AggressorSide.Buy, "Sell" => AggressorSide.Sell, _ => AggressorSide.Unknown }));
                continue;
            }
            bool isHist = e.TryGetProperty("hist", out var h) && h.ValueKind == JsonValueKind.True;
            int bi = e.GetProperty("bar").GetInt32();
            decimal D(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : 0;
            var t0 = AtasLiveFeed.ParseTime(e.GetProperty("t").GetString() ?? ""); var tl = AtasLiveFeed.ParseTime(e.GetProperty("tLast").GetString() ?? "");
            if (isHist)
            {   // Historien-Bars (ohne Footprint) nur als Vorkerze für den Kettenzustand am Aufnahmebeginn.
                hist[bi] = new CaptureBar(bi, t0, tl, tl, false, D("o"), D("h"), D("l"), D("c"), D("v"), D("delta"), D("maxDelta"), D("minDelta"), D("bid"), D("ask"), D("ticks"),
                    new SortedDictionary<decimal, (decimal Bid, decimal Ask)>(), new Dictionary<string, string>());
                continue;
            }
            if (e.GetProperty("closed").ValueKind == JsonValueKind.True)
            {
                var fp = new SortedDictionary<decimal, (decimal Bid, decimal Ask)>();
                if (e.TryGetProperty("fp", out var fa) && fa.ValueKind == JsonValueKind.Array)
                    foreach (var l in fa.EnumerateArray()) fp[l.GetProperty("p").GetDecimal()] = (l.GetProperty("b").GetDecimal(), l.GetProperty("a").GetDecimal());
                bars[bi] = new CaptureBar(bi, t0, tl, tl, false, D("o"), D("h"), D("l"), D("c"), D("v"), D("delta"), D("maxDelta"), D("minDelta"), D("bid"), D("ask"), D("ticks"),
                    fp, new Dictionary<string, string>());
            }
            else open.Add(new CaptureOpenBar(bi, t0, tl, D("o"), D("h"), D("l"), D("c"), D("v"), D("delta")));
        }
        trades.Sort((a, b) => a.Seq.CompareTo(b.Seq));
        return new Src(id, grid, trades, bars, open, hist);
    }
}
