using System.Globalization;
using System.Text.Json;
using TradingBot.Application.MarketState;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.DevDashboard.Services.Mtf;

public sealed record LevelBA(decimal P, decimal B, decimal A);
/// <summary>Zustand einer 4RxV-Kerze (ATAS oder Bot) an einem Tick.</summary>
public sealed record StartCBar(string Source, int? AtasBar, DateTimeOffset Start, long? StartTrade, decimal Open, decimal High, decimal Low, decimal Close,
    decimal Volume, decimal Delta, int? Trades, IReadOnlyList<LevelBA> Footprint);
public sealed record StartCTick(long Trade, DateTimeOffset MarketTime, DateTimeOffset? ReceivedUtc, decimal RawPrice, decimal Price, decimal Volume, string Side,
    bool UsableByStrategy, StartCBar Bot, StartCBar? BotClosed, StartCBar? Atas, string? AtasKind, IReadOnlyList<string> Differences);
public sealed record StartCHandover(
    bool Resolved, string Resolution, int SnapshotBar, long SnapshotSeq, DateTimeOffset AtasBarStart, DateTimeOffset AtasMarketTime, DateTimeOffset? SnapshotReceivedUtc,
    int PrevBar, decimal PrevOpen, decimal PrevClose, int PrevDirection, DateTimeOffset? PrevReceivedUtc,
    long? BarStartTrade, long? CutAfterTrade, long? FirstBotTrade, long? GroupCompleteAtTrade, long? UsableFromTrade, DateTimeOffset? UsableFromReceivedUtc,
    long BufferedTrades, int CutsMatching, int TradesAtCutTimestamp, int IncludedOfCutTimestamp, StartCBar? Seed);
public sealed record StartCReport(string CaptureId, int RawSource, int RefSource, int Scale, decimal Grid, IReadOnlyList<string> Checks, bool Blocked,
    StartCHandover? Handover, IReadOnlyList<string> Skipped, IReadOnlyList<StartCTick> Ticks, long? MomentHandover, long? MomentMiddle, long? MomentNextOpen,
    int AtasCompared, int AtasEqual, string? FirstDeviation, string? PrefixCheck, IReadOnlyList<string> Notes)
{
    /// <summary>Datenherkunft des Rohstroms (getrennt von 4RxV-Synchronität und Indikator-Bestätigung).</summary>
    public string Origin { get; init; } = TradingBot.DevDashboard.Services.Live.DataOrigin.Unknown;
    public string OriginEvidence { get; init; } = "";
}
public sealed record StartCSummaryRow(int Bar, long SnapshotSeq, string Kind, bool Resolved, string Resolution, long? CutAfterTrade, long? UsableFromTrade,
    int Compared, int Equal, string? FirstDeviation);
public sealed record StartCSummary(string CaptureId, int Snapshots, int Resolved, int ResolvedCutInsideGroup, int Unresolved, IReadOnlyList<string> UnresolvedReasons,
    IReadOnlyList<StartCSummaryRow> Starts36, int Starts36Equal, IReadOnlyList<string> Notes)
{
    /// <summary>Je ein Beispiel: im Zeitstempel geschnitten (aufgelöst) und mehrdeutig (gesperrt) – mit Marktzeit des letzten enthaltenen Trades.</summary>
    public IReadOnlyList<string> Examples { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Start C über den echten <see cref="RangeXvBarBuilder"/>: ATAS-Zwischenstand der offenen 4RxV-Kerze genau einmal übernehmen, danach nur Rohtrades.
/// Übergabe ohne späteres Wissen: Der Bot puffert empfangene Rohtrades; ein Zwischenstand gilt erst als nutzbar, wenn (a) er selbst, (b) die Vorkerze
/// und (c) mindestens ein Rohtrade mit späterem Zeitstempel als sein letzter Trade EMPFANGEN sind. Der Schnitt (letzter enthaltener Rohtrade) wird aus
/// den gepufferten Trades über das kumulierte Volumen ab Kerzenbeginn bestimmt und muss in Volumen, Delta, OHLC, Footprint und Tradeanzahl eindeutig
/// passen. Spätere ATAS-Zwischenstände dienen nur als Kontrolle.
/// </summary>
public sealed record StartCPlan(StartCHandover? Handover, RangeBarSeed? Seed, DateTimeOffset? FirstBotTime, decimal? FirstBotPrice, DateTimeOffset? UsableTime, decimal? UsablePrice,
    IReadOnlyList<string> Checks, IReadOnlyList<string> Skipped, bool Blocked);

public static class RangeXvStartC
{
    private sealed record Raw(long Seq, DateTimeOffset T, decimal P, decimal V, AggressorSide Side, DateTimeOffset? R);
    private sealed record Snap(int Bar, long Seq, bool Closed, bool Hist, DateTimeOffset Start, DateTimeOffset TLast, decimal O, decimal H, decimal L, decimal C,
        decimal V, decimal Bid, decimal Ask, decimal Delta, int Ticks, decimal? MaxD, decimal? MinD, Dictionary<decimal, (decimal B, decimal A)> Fp, DateTimeOffset? Recv);
    private sealed record Src(JsonElement? Hello, List<Raw> Trades, List<Snap> Bars, List<(DateTimeOffset R, long Drops)> Heartbeats);

    private static readonly Dictionary<string, (Src Raw, Src Ref, DateTime Stamp)> Cache = new();

    public static StartCReport Run(string root, string captureId, int rawSource, int refSource, int scale, decimal tick, DateTimeOffset at, int afterNextBars = 1, DateTimeOffset? inputEnd = null, bool prefixCheck = true)
    {
        var (raw, refs) = Load(root, captureId, rawSource, refSource);
        var trades = inputEnd is { } ie ? raw.Trades.Where(t => t.T <= ie).ToList() : raw.Trades;
        decimal grid = tick * scale;
        var checks = Checks(raw, refs, tick, scale, out bool blocked);
        var (origin, originEv) = OriginOf(raw.Trades);
        var notes = new List<string>
        {
            "ATAS-Werte stammen nur aus empfangenen ATAS-Meldungen (Zwischenstände ~1/s, geschlossene Kerzen); an Ticks ohne ATAS-Meldung gibt es keinen ATAS-Vergleich.",
            "Empfangszeit eines Zwischenstands = Empfangszeit der nächsten Bridge-Zeile mit Zeitstempel (obere Schranke, nie rückdatiert).",
            "Max/Min-Delta: aus dem Zwischenstand übernommen, aber getrennt gekennzeichnet (bekannte ATAS-Abweichung bei Nulldurchgang).",
            "Trades je Preisstufe (gelbe Zelle nach Trades) sind für den übernommenen Teil unbekannt – erst ab der nächsten vollständig beobachteten Kerze belegt.",
        };
        var skipped = new List<string>();
        StartCHandover? h = null;
        var snaps = refs.Bars.Where(b => !b.Closed && !b.Hist && b.TLast >= at).OrderBy(b => b.Seq).ToList();
        foreach (var s in snaps)
        {
            var cand = Resolve(trades, refs, s, grid);
            if (cand.Resolved) { h = cand; break; }
            skipped.Add($"Zwischenstand #{s.Bar} (seq {s.Seq}, letzter Trade {Hms(s.TLast)}): {cand.Resolution}");
            if (skipped.Count > 50) break;
        }
        if (h is null || blocked)
            return new StartCReport(captureId, rawSource, refSource, scale, grid, checks, true, h, skipped, Array.Empty<StartCTick>(), null, null, null, 0, 0, null, null, notes)
                { Origin = origin, OriginEvidence = originEv };

        // Echter Builder: einmal Start C, danach nur Rohtrades.
        var b = new RangeXvBarBuilder($"rangeXV 4 · Scale {scale}", 4, tick, scale);
        var snap = refs.Bars.First(x => x.Seq == h.SnapshotSeq);
        b.ResumeInBar(h.PrevOpen, h.PrevDirection, SeedOf(snap), h.FirstBotTrade!.Value);
        var atasByTrade = AtasIndex(trades, refs, grid);   // Kontrolle: welche ATAS-Meldung beschreibt den Zustand nach welchem Rohtrade
        var ticks = new List<StartCTick>(); int cmp = 0, eq = 0; string? first = null; long? nextOpen = null; int barsAfter = 0;
        long barStart = h.BarStartTrade!.Value;
        {   // Übergabepunkt: ATAS-Zustand nach dem letzten enthaltenen Rohtrade und der Bot-Zustand direkt nach der einmaligen Übernahme.
            var ct = trades[(int)h.CutAfterTrade!.Value];
            var seedView = ViewSnap(snap, $"ATAS-Zwischenstand seq {snap.Seq} (Übergabe)", barStart);
            var botView = View("Bot", null, b.Current!, barStart);
            var d0 = Diff(seedView, botView); cmp++; if (d0.Count == 0) eq++; else first ??= $"Übergabe: {string.Join("; ", d0)}";
            ticks.Add(new StartCTick(h.CutAfterTrade.Value, ct.T, ct.R, ct.P, b.Group(ct.P), ct.V, ct.Side.ToString(), false, botView, null, seedView,
                "Übergabe: ATAS-Zwischenstand einmal übernommen (Bot verarbeitet ab dem nächsten Trade)", d0));
        }
        for (long j = h.FirstBotTrade!.Value; j < trades.Count; j++)
        {
            var t = trades[(int)j];
            var closed = b.OnEvent(j, Tick(t));
            if (closed is not null) { nextOpen ??= j; barsAfter++; }
            var cur = b.Current!;
            long curStart = cur.Seed is not null ? barStart : cur.FirstEvent;
            var botBar = View("Bot", null, cur, curStart);
            var botClosed = closed is null ? null : View("Bot", null, closed, closed.Seed is not null ? barStart : closed.FirstEvent);
            StartCBar? atas = null; string? kind = null; var diffs = new List<string>();
            if (atasByTrade.TryGetValue(j, out var a))
            {
                atas = a.Bar; kind = a.Kind;
                var mine = a.Closed ? botClosed : botBar;
                if (mine is null) diffs.Add("Bot hat an diesem Trade keine Kerze geschlossen, ATAS schon");
                else diffs.AddRange(Diff(atas, mine));
                cmp++; if (diffs.Count == 0) eq++; else first ??= $"Trade {j} ({Hms(t.T)}): {string.Join("; ", diffs)}";
            }
            ticks.Add(new StartCTick(j, t.T, t.R, t.P, b.Group(t.P), t.V, t.Side.ToString(), j >= h.UsableFromTrade!.Value, botBar, botClosed, atas, kind, diffs));
            if (barsAfter > afterNextBars) break;
        }
        long? middle = null;
        if (nextOpen is { } no)
        {
            // „Mitten in derselben Kerze“: der ATAS-Zwischenstand derselben Kerze, der der Mitte zwischen Übergabe und nächster Kerze am nächsten liegt.
            long mid = (h.FirstBotTrade!.Value + no) / 2;
            middle = ticks.Where(x => x.Trade < no && x.Atas is not null && x.AtasKind!.StartsWith("Zwischenstand") && x.Trade > h.FirstBotTrade).OrderBy(x => Math.Abs(x.Trade - mid)).Select(x => (long?)x.Trade).FirstOrDefault() ?? mid;
        }
        // Präfix: Lauf, dessen Eingabe genau am Prüfzeitpunkt (Mitte) endet, muss denselben Zustand zeigen.
        string? prefix = null;
        if (middle is { } m && inputEnd is null && prefixCheck)
        {
            var cut = Run(root, captureId, rawSource, refSource, scale, tick, at, afterNextBars, trades[(int)m].T);
            var a1 = ticks.First(x => x.Trade == m).Bot; var a2 = cut.Ticks.LastOrDefault(x => x.Trade == m)?.Bot;
            prefix = a2 is null ? "nicht prüfbar" : Diff(a1, a2).Count == 0 && cut.Handover?.CutAfterTrade == h.CutAfterTrade
                ? $"bestätigt: Lauf mit Eingabe bis Trade {m} ({Hms(trades[(int)m].T)}) zeigt dort denselben Zustand und dieselbe Übergabe"
                : "ABWEICHEND: kürzerer Lauf zeigt einen anderen Zustand";
        }
        return new StartCReport(captureId, rawSource, refSource, scale, grid, checks, false, h, skipped, ticks, h.CutAfterTrade, middle, nextOpen, cmp, eq, first, prefix, notes)
            { Origin = origin, OriginEvidence = originEv };
    }

    /// <summary>Start C für einen echten Lauf planen: erster Zwischenstand ab <paramref name="at"/>, der zur Laufzeit eindeutig auflösbar ist
    /// (dieselbe <c>Resolve</c>-Regel wie die Diagnose, nur empfangene Daten). Liefert Seed, Vorkerze und die Rohtrade-Indizes
    /// (Übernahme vor <c>FirstBotTrade</c>, verwendbar ab <c>UsableFromTrade</c>) samt Zeit/Preis zur Zuordnung im Lauf.</summary>
    public static StartCPlan Plan(string root, string captureId, int rawSource, int refSource, int scale, decimal tick, DateTimeOffset at)
    {
        var (raw, refs) = Load(root, captureId, rawSource, refSource);
        decimal grid = tick * scale;
        var checks = Checks(raw, refs, tick, scale, out bool blocked);
        var skipped = new List<string>();
        if (blocked) return new StartCPlan(null, null, null, null, null, null, checks, skipped, true);
        foreach (var s in refs.Bars.Where(b => !b.Closed && !b.Hist && b.TLast >= at).OrderBy(b => b.Seq))
        {
            var h = Resolve(raw.Trades, refs, s, grid);
            if (h.Resolved)
            {
                var f = raw.Trades[(int)h.FirstBotTrade!.Value]; var u = raw.Trades[(int)h.UsableFromTrade!.Value];
                return new StartCPlan(h, SeedOf(s), f.T, f.P, u.T, u.P, checks, skipped, false);
            }
            skipped.Add($"Zwischenstand #{s.Bar} (seq {s.Seq}, letzter Trade {Hms(s.TLast)}): {h.Resolution}");
            if (skipped.Count > 200) break;
        }
        return new StartCPlan(null, null, null, null, null, null, checks, skipped, false);
    }

    /// <summary>Alle Zwischenstände als Startpunkt prüfen (Übergabe zur Laufzeit) + die 36 Starts aus dem Python-Bericht über den echten Builder.</summary>
    public static StartCSummary Summary(string root, string captureId, int rawSource, int refSource, int scale, decimal tick)
    {
        var (raw, refs) = Load(root, captureId, rawSource, refSource);
        decimal grid = tick * scale;
        var all = refs.Bars.Where(b => !b.Closed && !b.Hist).OrderBy(b => b.Seq).ToList();
        var res = all.Select(s => (s, h: Resolve(raw.Trades, refs, s, grid))).ToList();
        var reasons = res.Where(x => !x.h.Resolved).GroupBy(x => x.h.Resolution.Split(':')[0]).Select(g => $"{g.Key}: {g.Count()}").ToList();
        int insideGroup = res.Count(x => x.h.Resolved && x.h.TradesAtCutTimestamp > x.h.IncludedOfCutTimestamp);
        // 36 Starts wie im Python-Bericht: jeder 10. Zwischenstand, nur mit im Rohstrom einmaligem tLast und vorhandener Vorkerze.
        var tsCount = raw.Trades.GroupBy(t => t.T).ToDictionary(g => g.Key, g => g.Count());
        var rows = new List<StartCSummaryRow>();
        for (int i = 0; i < all.Count; i += 10)
        {
            var s = all[i];
            if (!tsCount.TryGetValue(s.TLast, out var n) || n != 1 || refs.Bars.All(x => !(x.Closed && x.Bar == s.Bar - 1))) continue;
            var rep = Run(root, captureId, rawSource, refSource, scale, tick, s.TLast, afterNextBars: 3, prefixCheck: false);
            var hh = rep.Handover;
            rows.Add(new StartCSummaryRow(s.Bar, s.Seq, "tLast einmalig", hh?.Resolved == true && hh.SnapshotSeq == s.Seq, hh?.Resolution ?? "–",
                hh?.CutAfterTrade, hh?.UsableFromTrade, rep.AtasCompared, rep.AtasEqual, rep.FirstDeviation));
        }
        var ex = new List<string>();
        if (res.FirstOrDefault(x => x.h.Resolved && x.h.TradesAtCutTimestamp > x.h.IncludedOfCutTimestamp) is { s: not null } g)
            ex.Add($"geschnitten, aufgelöst: #{g.s.Bar} seq {g.s.Seq}, letzter Trade {g.s.TLast:O}: {g.h.Resolution}; Schnitt nach Trade {g.h.CutAfterTrade}, nutzbar ab Trade {g.h.UsableFromTrade}");
        if (res.FirstOrDefault(x => !x.h.Resolved) is { s: not null } z)
            ex.Add($"mehrdeutig, gesperrt: #{z.s.Bar} seq {z.s.Seq}, letzter Trade {z.s.TLast:O}: {z.h.Resolution}");
        return new StartCSummary(captureId, all.Count, res.Count(x => x.h.Resolved), insideGroup, res.Count(x => !x.h.Resolved), reasons, rows,
            rows.Count(r => r.Resolved && r.Compared > 0 && r.Equal == r.Compared), new[]
            { "„Aufgelöst“ = zur Laufzeit eindeutig (nur empfangene Daten). Vergleich bis 3 Kerzen nach der Übergabe an allen ATAS-Meldungen." }) { Examples = ex };
    }

    // ------------------------------------------------------------------------------------------------ Übergabe

    private static StartCHandover Resolve(List<Raw> tr, Src refs, Snap s, decimal grid)
    {
        var prev = refs.Bars.Where(x => x.Closed && x.Bar == s.Bar - 1).OrderBy(x => x.Hist ? 1 : 0).FirstOrDefault();
        StartCHandover Fail(string why, long? e1 = null) => new(false, why, s.Bar, s.Seq, s.Start, s.TLast, s.Recv, s.Bar - 1, prev?.O ?? 0, prev?.C ?? 0,
            prev is null ? 0 : Math.Sign(prev.C - prev.O), prev?.Recv, null, null, null, e1, null, null, 0, 0, 0, 0, null);
        if (prev is null) return Fail("Vorkerze nicht gemeldet");
        if (s.Recv is null) return Fail("Empfangszeit des Zwischenstands unbekannt");
        // (c) erster empfangener Rohtrade mit späterem Zeitstempel als der letzte Trade des Zwischenstands
        int e1 = tr.FindIndex(t => t.T > s.TLast);
        if (e1 < 0) return Fail("noch kein Rohtrade nach dem Zwischenstand empfangen");
        var u = new[] { s.Recv.Value, tr[e1].R ?? DateTimeOffset.MaxValue, prev.Recv ?? DateTimeOffset.MaxValue }.Max();
        if (u == DateTimeOffset.MaxValue) return Fail("Empfangszeit fehlt", e1);
        int eU = tr.FindLastIndex(t => t.R is { } r && r <= u);
        if (eU < e1) return Fail("Reihenfolge unklar (Empfangszeiten nicht monoton)", e1);
        // Schnitt nur aus gepufferten, schon empfangenen Trades bestimmen: Start = Rohtrade mit Kerzenbeginn und Open, Ende = kumuliertes Volumen.
        var matches = new List<(int A, int J)>();
        for (int a = 0; a <= eU; a++)
        {
            if (tr[a].T != s.Start || Grp(tr[a].P, grid) != s.O) continue;
            decimal v = 0, buy = 0, sell = 0, hi = decimal.MinValue, lo = decimal.MaxValue; var fp = new Dictionary<decimal, (decimal B, decimal A)>();
            for (int j = a; j <= eU; j++)
            {
                var t = tr[j]; decimal p = Grp(t.P, grid);
                v += t.V; if (t.Side == AggressorSide.Buy) buy += t.V; else if (t.Side == AggressorSide.Sell) sell += t.V;
                hi = Math.Max(hi, p); lo = Math.Min(lo, p);
                fp.TryGetValue(p, out var ba); fp[p] = t.Side == AggressorSide.Sell ? (ba.B + t.V, ba.A) : t.Side == AggressorSide.Buy ? (ba.B, ba.A + t.V) : ba;
                if (v > s.V) break;
                if (v == s.V && t.T == s.TLast && p == s.C && hi == s.H && lo == s.L && buy - sell == s.Delta && SameFp(fp, s.Fp)) matches.Add((a, j));
            }
        }
        if (matches.Count == 0) return Fail("kein Schnitt passt zu Volumen/Delta/Footprint (Lücke oder fehlende Trades)", e1);
        if (matches.Count > 1) return Fail($"mehrdeutig: {matches.Count} Schnitte passen", e1);
        var (sa, sj) = matches[0];
        if (tr.Skip(sa).Take(eU - sa + 1).Zip(tr.Skip(sa + 1).Take(eU - sa), (x, y) => y.Seq > x.Seq && y.T >= x.T).Any(ok => !ok)) return Fail("Reihenfolge unklar (seq/Zeit nicht monoton)", e1);
        int atCut = tr.Count(t => t.T == s.TLast), incl = sj - tr.FindIndex(t => t.T == s.TLast) + 1;
        return new StartCHandover(true, atCut > 1 ? $"eindeutig über kumuliertes Volumen (Zeitstempel hat {atCut} Trades, {incl} davon enthalten)" : "eindeutig",
            s.Bar, s.Seq, s.Start, s.TLast, s.Recv, prev.Bar, prev.O, prev.C, Math.Sign(prev.C - prev.O), prev.Recv,
            sa, sj, sj + 1, e1, eU, u, eU - sj, 1, atCut, incl, ViewSnap(s, "ATAS-Zwischenstand (Seed)", sa));
    }

    private static Dictionary<long, (StartCBar Bar, string Kind, bool Closed)> AtasIndex(List<Raw> tr, Src refs, decimal grid)
    {
        var res = new Dictionary<long, (StartCBar, string, bool)>();
        var bySeq = refs.Bars.Where(b => !b.Hist).OrderBy(b => b.Seq).ToList();
        foreach (var s in bySeq)
        {
            // Kontrolle (nachträglich, mit allen Daten): Zwischenstand → letzter enthaltener Rohtrade; geschlossene Kerze → Bruchtrade der Folgekerze.
            var (a, j) = Locate(tr, s, grid);
            if (j is null) continue;
            if (s.Closed) res[j.Value + 1] = (ViewSnap(s, $"geschlossene ATAS-Kerze #{s.Bar}", a), $"geschlossene ATAS-Kerze #{s.Bar}", true);
            else res.TryAdd(j.Value, (ViewSnap(s, $"ATAS-Zwischenstand seq {s.Seq}", a), $"Zwischenstand seq {s.Seq} (#{s.Bar})", false));
        }
        return res;
    }

    private static (long? A, long? J) Locate(List<Raw> tr, Snap s, decimal grid)
    {
        int lo = BinFirst(tr, s.Start);
        for (int a = lo; a >= 0 && a < tr.Count && tr[a].T == s.Start; a++)
        {
            if (Grp(tr[a].P, grid) != s.O) continue;
            decimal v = 0;
            for (int j = a; j < tr.Count; j++) { v += tr[j].V; if (v == s.V && tr[j].T == s.TLast) return (a, j); if (v > s.V) break; }
        }
        return (null, null);
    }

    private static int BinFirst(List<Raw> tr, DateTimeOffset t)
    {
        int l = 0, r = tr.Count;
        while (l < r) { int m = (l + r) / 2; if (tr[m].T < t) l = m + 1; else r = m; }
        return l;
    }

    // ------------------------------------------------------------------------------------------------ Hilfen

    private static (string, string) OriginOf(List<Raw> tr)
    {
        if (tr.Count == 0 || tr[0].R is null || tr[^1].R is null) return (TradingBot.DevDashboard.Services.Live.DataOrigin.Unknown, "keine Empfangszeiten");
        double a = (tr[0].R!.Value - tr[0].T).TotalSeconds, b = (tr[^1].R!.Value - tr[^1].T).TotalSeconds;
        return Math.Abs(a) <= 5 && Math.Abs(b) <= 5
            ? (TradingBot.DevDashboard.Services.Live.DataOrigin.Real, $"Live-Mitschnitt: Empfang − Marktzeit {a:0.00} s / {b:0.00} s")
            : (TradingBot.DevDashboard.Services.Live.DataOrigin.Unknown, $"kein Live-Beleg (Empfang − Marktzeit {a:0} s)");
    }

    private static List<string> Checks(Src raw, Src refs, decimal tick, int scale, out bool blocked)
    {
        var c = new List<string>(); bool bad = false;
        string? S(JsonElement? e, string k) => e is { } x && x.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        decimal? D(JsonElement? e, string k) => e is { } x && x.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : null;
        void Need(bool ok, string text) { c.Add((ok ? "ok: " : "GESPERRT: ") + text); if (!ok) bad = true; }
        // „MNQ“ (fortlaufend) oder „MNQ“ + Monatscode (z. B. MNQZ6) – derselbe Kontrakt; die Gleichheit des Stroms wird je Lauf über Trades belegt.
        static bool Mnq(string? x) => x is not null && System.Text.RegularExpressions.Regex.IsMatch(x, "^MNQ([FGHJKMNQUVXZ][0-9]{1,2})?$");
        Need(Mnq(S(raw.Hello, "instrument")) && Mnq(S(refs.Hello, "instrument")), $"Kontrakt MNQ in Rohstrom und Referenz ({S(raw.Hello, "instrument")}/{S(refs.Hello, "instrument")})");
        Need(D(raw.Hello, "tickSize") == tick, $"Rohstrom ungruppiert (tickSize {D(raw.Hello, "tickSize")} = {tick})");
        Need(S(refs.Hello, "chartType") == "RangeXV" && S(refs.Hello, "timeFrame") == "4" && D(refs.Hello, "tickSize") == tick * scale,
            $"Referenz ist Range XV 4 mit Scale {scale} (tickSize {D(refs.Hello, "tickSize")} = {tick * scale})");
        long d0 = raw.Heartbeats.FirstOrDefault().Drops, d1 = raw.Heartbeats.LastOrDefault().Drops;
        Need(d1 == d0, $"keine Datenlücke im Rohstrom nach Verbindungsaufbau (Drops {d0} → {d1})");
        blocked = bad;
        return c;
    }

    private static RangeBarSeed SeedOf(Snap s) => new(s.Start, s.O, s.H, s.L, s.C, s.Ask, s.Bid, s.Ticks,
        s.Fp.ToDictionary(x => x.Key, x => (x.Value.B, x.Value.A)), s.MaxD, s.MinD, s.TLast, $"ATAS-Zwischenstand seq {s.Seq} (#{s.Bar})");

    private static StartCBar ViewSnap(Snap s, string src, long? startTrade) => new(src, s.Bar, s.Start, startTrade, s.O, s.H, s.L, s.C, s.V, s.Delta, s.Ticks,
        s.Fp.Where(x => x.Value.B != 0 || x.Value.A != 0).OrderBy(x => x.Key).Select(x => new LevelBA(x.Key, x.Value.B, x.Value.A)).ToList());

    private static StartCBar View(string src, int? atasBar, FlowBar b, long startTrade) => new(src, atasBar, b.Start, startTrade, b.Open, b.High, b.Low, b.Close,
        b.Volume, b.Delta, b.Trades, b.Footprint.Where(x => x.Value.Bid != 0 || x.Value.Ask != 0).OrderBy(x => x.Key).Select(x => new LevelBA(x.Key, x.Value.Bid, x.Value.Ask)).ToList());

    private static List<string> Diff(StartCBar a, StartCBar b)
    {
        var d = new List<string>();
        if (a.Start != b.Start || (a.StartTrade is { } x && b.StartTrade is { } y && x != y)) d.Add($"Kerzenbeginn {Hms(a.Start)}/{a.StartTrade} vs {Hms(b.Start)}/{b.StartTrade}");
        if (a.Open != b.Open) d.Add($"Open {a.Open} vs {b.Open}");
        if (a.High != b.High) d.Add($"High {a.High} vs {b.High}");
        if (a.Low != b.Low) d.Add($"Low {a.Low} vs {b.Low}");
        if (a.Close != b.Close) d.Add($"Close {a.Close} vs {b.Close}");
        if (a.Volume != b.Volume) d.Add($"Volumen {a.Volume} vs {b.Volume}");
        if (a.Delta != b.Delta) d.Add($"Delta {a.Delta} vs {b.Delta}");
        var fa = a.Footprint.ToDictionary(l => l.P, l => (l.B, l.A)); var fb = b.Footprint.ToDictionary(l => l.P, l => (l.B, l.A));
        var bad = fa.Keys.Union(fb.Keys).Where(p => !fa.TryGetValue(p, out var u) || !fb.TryGetValue(p, out var w) || u != w).OrderBy(p => p).ToList();
        if (bad.Count > 0) d.Add($"Bid×Ask an {bad.Count} Stufe(n), erste {bad[0]}");
        return d;
    }

    private static bool SameFp(Dictionary<decimal, (decimal B, decimal A)> mine, Dictionary<decimal, (decimal B, decimal A)> atas)
    {
        var a = atas.Where(x => x.Value.B != 0 || x.Value.A != 0).ToDictionary(x => x.Key, x => x.Value);
        var m = mine.Where(x => x.Value.B != 0 || x.Value.A != 0).ToDictionary(x => x.Key, x => x.Value);
        return a.Count == m.Count && a.All(x => m.TryGetValue(x.Key, out var v) && v == x.Value);
    }

    private static decimal Grp(decimal p, decimal g) => Math.Floor(p / g) * g;
    private static MarketTick Tick(Raw t) => new() { Symbol = "MNQ", Timestamp = t.T, Price = t.P, Volume = t.V, Aggressor = t.Side };
    private static string Hms(DateTimeOffset t) => t.UtcDateTime.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);

    private static (Src Raw, Src Ref) Load(string root, string captureId, int rawSource, int refSource)
    {
        string fr = Path.Combine(root, captureId, $"source-{rawSource}.ndjson"), ff = Path.Combine(root, captureId, $"source-{refSource}.ndjson");
        if (!File.Exists(fr) || !File.Exists(ff)) throw new ArgumentException("Quelle im Mitschnitt nicht gefunden.");
        var stamp = File.GetLastWriteTimeUtc(fr) > File.GetLastWriteTimeUtc(ff) ? File.GetLastWriteTimeUtc(fr) : File.GetLastWriteTimeUtc(ff);
        string key = $"{root}|{captureId}|{rawSource}|{refSource}";
        lock (Cache) if (Cache.TryGetValue(key, out var c) && c.Stamp == stamp) return (c.Raw, c.Ref);
        var res = (ReadSrc(fr), ReadSrc(ff));
        lock (Cache) Cache[key] = (res.Item1, res.Item2, stamp);
        return res;
    }

    private static Src ReadSrc(string path)
    {
        JsonElement? hello = null; var trades = new List<Raw>(); var bars = new List<Snap>(); var hb = new List<(DateTimeOffset, long)>();
        var pendingRecv = new List<int>();   // Zwischenstände ohne eigene Empfangszeit → Empfangszeit der nächsten Zeile mit "r"
        using var sr = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        while (sr.ReadLine() is { } line)
        {
            bool isT = line.StartsWith("{\"type\":\"trade\"", StringComparison.Ordinal), isB = line.StartsWith("{\"type\":\"bar\"", StringComparison.Ordinal),
                 isH = line.StartsWith("{\"type\":\"hb\"", StringComparison.Ordinal), isHello = line.StartsWith("{\"type\":\"hello\"", StringComparison.Ordinal);
            if (!isT && !isB && !isH && !isHello) continue;
            JsonElement e;
            try { using var d = JsonDocument.Parse(line); e = d.RootElement.Clone(); } catch (JsonException) { continue; }
            if (isHello) { hello ??= e; continue; }
            DateTimeOffset? r = e.TryGetProperty("r", out var rv) && rv.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(rv.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var rr) ? rr : null;
            if (r is not null && pendingRecv.Count > 0) { foreach (var i in pendingRecv) bars[i] = bars[i] with { Recv = r }; pendingRecv.Clear(); }
            if (isH)
            {
                long sum = 0;
                if (e.TryGetProperty("drops", out var dr) && dr.ValueKind == JsonValueKind.Object) foreach (var p in dr.EnumerateObject()) if (p.Value.TryGetInt64(out var n)) sum += n;
                if (r is { } hr) hb.Add((hr, sum));
                continue;
            }
            if (isT)
            {
                trades.Add(new Raw(e.GetProperty("seq").GetInt64(), Time(e, "t"), e.GetProperty("p").GetDecimal(), e.GetProperty("v").GetDecimal(),
                    e.GetProperty("d").GetString() switch { "Buy" => AggressorSide.Buy, "Sell" => AggressorSide.Sell, _ => AggressorSide.Unknown }, r));
                continue;
            }
            decimal N(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : 0;
            decimal? NN(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : null;
            var fp = new Dictionary<decimal, (decimal, decimal)>();
            if (e.TryGetProperty("fp", out var fa) && fa.ValueKind == JsonValueKind.Array)
                foreach (var l in fa.EnumerateArray()) fp[l.GetProperty("p").GetDecimal()] = (l.GetProperty("b").GetDecimal(), l.GetProperty("a").GetDecimal());
            bars.Add(new Snap(e.GetProperty("bar").GetInt32(), e.GetProperty("seq").GetInt64(), e.GetProperty("closed").ValueKind == JsonValueKind.True,
                e.TryGetProperty("hist", out var h) && h.ValueKind == JsonValueKind.True, Time(e, "t"), Time(e, "tLast"), N("o"), N("h"), N("l"), N("c"), N("v"),
                N("bid"), N("ask"), N("delta"), (int)N("ticks"), NN("maxDelta"), NN("minDelta"), fp, null));
            pendingRecv.Add(bars.Count - 1);
        }
        trades.Sort((a, b) => a.Seq.CompareTo(b.Seq));
        return new Src(hello, trades, bars, hb);
    }

    private static DateTimeOffset Time(JsonElement e, string k) => DateTimeOffset.Parse(e.GetProperty(k).GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
}
