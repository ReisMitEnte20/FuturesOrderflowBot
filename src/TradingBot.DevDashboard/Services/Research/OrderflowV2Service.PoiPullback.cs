using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using TradingBot.Application.Strategies.Research;
using TradingBot.Application.Strategies.Research.PoiPullback;
using TradingBot.Backtesting;

namespace TradingBot.DevDashboard.Services.Research;

// POI-Pullback V1 – Minutenpfad über alle Sessions mit 1m-Kerzen + Footprint (docs/POI_PULLBACK_V1_RULES.md). Nur Simulation.

public sealed record PpmRow(int CaseId, string Day, string Session, string Direction, string Situation, string Zones, string ContactAt, string? BreakAt, decimal? TriggerLine,
    decimal? LastCounterHigh, int Counters, decimal? LastCounterDelta, decimal? DeltaAtBreak, decimal? DeltaRequired, string DeltaResult, string AbsorptionResult, bool FullEvaluable,
    bool FullSignal, bool? Divergence, string? EntryAt, decimal? Entry, decimal? Stop, decimal? StopTicks, decimal? Target, string? ExitKind, string? ExitAt, decimal? Exit,
    decimal? Net1, decimal? Net2, bool Ambiguous, string? Skip, string Status, string? EndReason, string Sentence);

public sealed record PpmFunnel(string Step, int Count, string Note);
public sealed record PpmCompare(string Model, int Trades, int Wins, int Losses, decimal Net1, decimal AvgPerTrade, decimal MaxDrawdown, decimal Net2);

public sealed record PpmRun(string RunId, string CreatedUtc, string Rule, string Version, decimal TickSize, decimal PointValue, decimal FeePerSide, string FeeSource, int Sessions,
    int SessionsWithFootprint, IReadOnlyList<string> Missing, IReadOnlyList<PpmFunnel> Funnel, IReadOnlyList<PpmCompare> Comparison, IReadOnlyList<PpmRow> Breaks,
    IReadOnlyList<PpmRow> NearMisses, IReadOnlyList<int> DroppedWinners, IReadOnlyList<int> DroppedLosers, string Model, string Assumption);

public sealed record PpmRunSummary(string RunId, string CreatedUtc, int Sessions, int Breaks, int FullSignals, decimal NetBaseline, decimal NetFull);

public sealed record PpmBar(string T, decimal Open, decimal High, decimal Low, decimal Close, decimal? Vwap, decimal? Delta);
public sealed record PpmSessionDoc(string Day, string Session, IReadOnlyList<PpmBar> Bars, IReadOnlyList<PpCase> Cases, IReadOnlyList<PpmRow> Rows, string Track)
{
    /// <summary>Beim Abruf ergänzt (nicht gespeichert): alle Heavy-Absorption-Marker, die der Lauf kannte (bekannt am 1m-Schluss).</summary>
    public IReadOnlyList<PpAbsorption>? Markers { get; init; }
    /// <summary>Beim Abruf ergänzt: Zonenstand nach dem Schluss von Kerze i (Index wie <see cref="Bars"/>; null = Lücke).</summary>
    public IReadOnlyList<IReadOnlyList<PpmZone>?>? Zones { get; init; }
    /// <summary>Wiederholung dieser Session = gespeicherte Kandidaten (Nummer, Status, Bruch, Signal, Linie, Stop)?</summary>
    public bool? Reproduced { get; init; }
    public string? ReproNote { get; init; }
}

public sealed record PpmZone(string Label, decimal Lower, decimal Upper);

public sealed partial class OrderflowV2Service
{
    private string PpDir => Path.Combine(Path.GetDirectoryName(_outDir)!, "poi-pullback-runs");
    private static bool ValidPpId(string id) => id.StartsWith("pp1-", StringComparison.Ordinal) && id.All(c => char.IsLetterOrDigit(c) || c == '-');
    private static string SessFile(string day, string session) => $"{day}_{session}.json";

    public async Task<PpmRun> RunPpAsync(CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein Lauf.");
        try { return await Task.Run(() => RunPpCore(ct), ct); }
        finally { _one.Release(); }
    }

    private async Task<PpmRun> RunPpCore(CancellationToken ct)
    {
        var (instrument, fee, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        decimal feeSide = fee.CommissionPerSide + fee.ExchangeFeePerSide + fee.ClearingFeePerSide + fee.RoutingFeePerSide + fee.NfaFeePerSide + fee.OtherFeePerSide;
        decimal tick = instrument.TickSize, pv = instrument.PointValue, grid = tick * 4;
        var all = Sessions("MNQ");
        var runId = "pp1-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", Inv);
        var dir = Path.Combine(PpDir, runId); Directory.CreateDirectory(Path.Combine(dir, "sessions"));
        var po = new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) };
        var vols = new IReadOnlyDictionary<decimal, decimal>?[all.Count];
        Parallel.For(0, all.Count, po, i => vols[i] = VolumeOf(Footprint(all[i])));
        var outs = new (PpMinuteResult R, List<PpmRow> Rows, int Fp)?[all.Count];
        Parallel.For(0, all.Count, po, i =>
        {
            var s = all[i];
            var (inp, fps) = PpInput(all, i, k => vols[k], tick, grid);
            var r = PoiPullbackMinute.Run(inp, i * 1000);
            var rows = Rows(r, s, tick, pv, feeSide);
            outs[i] = (r, rows, fps.Count(f => f is not null));
            // Sessionsdokument für das Replay (Kerzen, VWAP, Delta, alle Kandidaten der Session).
            decimal cpv = 0, cvv = 0;
            var bars = new List<PpmBar>();
            for (int j = 0; j < s.Bars.Count; j++)
            {
                var b = s.Bars[j]; var f = fps[j];
                if (f is not null) foreach (var (p, bd, ak, _) in f.Levels) { cpv += p * (bd + ak); cvv += bd + ak; }
                bars.Add(new PpmBar(Iso(b.OpenTime), b.Open, b.High, b.Low, b.Close, cvv > 0 ? Math.Round(cpv / cvv, 2) : null, f?.Delta));
            }
            var doc = new PpmSessionDoc(DayOf(s), s.W.Key, bars, r.Cases, rows, "Minutenpfad: 1m-OHLC + ATAS-Replay-Footprint (Reihenfolge in der Minute generiert); Signal am Kerzenschluss, Fill am nächsten Open");
            File.WriteAllText(Path.Combine(dir, "sessions", SessFile(DayOf(s), s.W.Key)), JsonSerializer.Serialize(doc, Json));
        });
        ct.ThrowIfCancellationRequested();
        var rowsAll = outs.SelectMany(o => o!.Value.Rows).ToList();
        var cases = outs.SelectMany(o => o!.Value.R.Cases).ToList();
        var breaks = rowsAll.Where(r => r.BreakAt is not null).OrderBy(r => r.BreakAt, StringComparer.Ordinal).ToList();
        var funnel = new List<PpmFunnel>
        {
            new("Sessions im Bestand", all.Count, $"{outs.Count(o => o!.Value.Fp > 0)} mit Footprint"),
            new("POI-Kontakte", cases.Count, "Kandidaten (überlappende Zonen = ein Kandidat)"),
            new("Rücksetzer begonnen", cases.Count(c => c.Counters.Count > 0), "mindestens eine Gegenkerze"),
            new("verfallen: Zone durchbrochen", cases.Count(c => c.EndReason?.StartsWith("Zone durchbrochen") == true), "Schluss jenseits der Zone vor dem Gegenimpuls"),
            new("verfallen: 4. Gegenkerze", cases.Count(c => c.EndReason?.StartsWith("vierte Gegenkerze") == true), "Rücksetzer länger als 3 Gegenkerzen"),
            new("verfallen: Strukturbruch", cases.Count(c => c.EndReason?.StartsWith("Strukturbruch") == true), "Rohtief/-hoch jenseits des Reaktionsextrems"),
            new("verfallen: Zeit/Daten/Session", cases.Count(c => c.Status == "verfallen" && c.EndReason is { } e && !e.StartsWith("Zone") && !e.StartsWith("vierte") && !e.StartsWith("Struktur")), "15 min, Datenlücke, Sessionende"),
            new("Preisbrüche (Baseline-Signale)", breaks.Count, "Rohhoch ≥ Linie + 1 Tick, Signal am Kerzenschluss"),
            new("Heavy-Absorption-Marker (1m)", outs.Sum(o => o!.Value.R.AbsorptionMarkers), "im Docht, abgeschlossene Kerzen, ab 100 Kerzen Vorgeschichte in der Session"),
            new("Brüche mit Absorption", breaks.Count(r => r.AbsorptionResult == "erfüllt"), "Marker der Gegenseite in der Bewegung"),
            new("Brüche mit starkem Deltaflip", breaks.Count(r => r.DeltaResult == "erfüllt"), "Δ der Bruchkerze ≥ 1,5 × Ø|Δ| (10 Kerzen)"),
            new("Brüche nicht auswertbar", breaks.Count(r => !r.FullEvaluable), "< 100 1m-Kerzen Sessionverlauf für Heavy Absorption bzw. < 10 Kerzen Deltareferenz"),
            new("Hauptmodell-Signale", breaks.Count(r => r.FullSignal), "Absorption + starker Deltaflip"),
            new("Trades Baseline (unabhängig)", breaks.Count(r => r.Net1 is not null), "Fill am nächsten Open möglich"),
            new("Trades Hauptmodell (unabhängig)", breaks.Count(r => r.FullSignal && r.Net1 is not null), ""),
        };
        PpmCompare Row(string name, IEnumerable<PpmRow> xs)
        {
            var done = xs.Where(x => x.Net1 is not null).OrderBy(x => x.ExitAt, StringComparer.Ordinal).ToList();
            decimal bal = 0, peak = 0, dd = 0;
            foreach (var x in done) { bal += x.Net1!.Value; peak = Math.Max(peak, bal); dd = Math.Max(dd, peak - bal); }
            decimal net = done.Sum(x => x.Net1!.Value);
            return new PpmCompare(name, done.Count, done.Count(x => x.Net1 > 0), done.Count(x => x.Net1 <= 0), net, done.Count > 0 ? Math.Round(net / done.Count, 2) : 0, dd, done.Sum(x => x.Net2 ?? 0));
        }
        List<PpmRow> Sequential(IEnumerable<PpmRow> xs)
        {
            var res = new List<PpmRow>(); string? busyUntil = null;
            foreach (var x in xs.Where(x => x.Net1 is not null).OrderBy(x => x.EntryAt, StringComparer.Ordinal))
                if (busyUntil is null || string.CompareOrdinal(x.EntryAt, busyUntil) >= 0) { res.Add(x); busyUntil = x.ExitAt; }
            return res;
        }
        var evaluable = breaks.Where(r => r.FullEvaluable).ToList();
        var cmp = new List<PpmCompare>
        {
            Row("Baseline – alle Preisbrüche (unabhängig)", breaks),
            Row("Baseline – nur auswertbare Kandidaten (unabhängig)", evaluable),
            Row("Hauptmodell – dieselben auswertbaren Kandidaten (unabhängig)", evaluable.Where(r => r.FullSignal)),
            Row("Baseline – ausführbares Konto (max. 1 Position)", Sequential(breaks)),
            Row("Hauptmodell – ausführbares Konto (max. 1 Position)", Sequential(breaks.Where(r => r.FullSignal))),
        };
        var dropped = evaluable.Where(r => !r.FullSignal && r.Net1 is not null).ToList();
        // Ähnliche Nicht-Trades: Kandidaten mit 1–3 Gegenkerzen, die ohne Bruch verfielen.
        var near = rowsAll.Where(r => r.BreakAt is null && r.Counters > 0).ToList();
        var missing = new List<string>
        {
            $"{all.Count - outs.Count(o => o!.Value.Fp > 0)} Session(s) ohne Footprint; {outs.Sum(o => o!.Value.R.GapBars)} Minuten mit Lücke/ohne Footprint (Kandidaten verfallen dort).",
            $"{breaks.Count(r => !r.FullEvaluable)} Preisbruch/-brüche nicht auswertbar (Heavy Absorption braucht 100 1m-Kerzen derselben Session; Deltareferenz 10 Kerzen).",
            "Heavy Absorption: Nachbau; Screenshot-Marker-Quelle ungeprüft → Näherung. Footprint-Reihenfolge innerhalb der Minute generiert (ATAS-Replay).",
            "07.12. und die Screenshot-Zeitpunkte: keine Tick-Aufnahme (Mitschnitt 20261207-212312 beginnt 21:23 UTC) – kein anderer Tag wird als derselbe Fall gezeigt.",
        };
        var run = new PpmRun(runId, DateTimeOffset.UtcNow.ToString("O", Inv), PoiPullbackEngine.RuleName, PoiPullbackEngine.RuleVersion, tick, pv, feeSide,
            "Gebührenprofil der Instrumentkonfiguration (wie Tick-Pfad)", all.Count, outs.Count(o => o!.Value.Fp > 0), missing, funnel, cmp, breaks, near.Take(400).ToList(),
            dropped.Where(r => r.Net1 > 0).Select(r => r.CaseId).ToList(), dropped.Where(r => r.Net1 <= 0).Select(r => r.CaseId).ToList(),
            "1 MNQ; Signal am Schluss der Bruchkerze; Fill am nächsten 1m-Open; Stop = Rücksetzerextrem ∓ 1 Tick; Ziel = Fill ± 50 Ticks; Stop/Ziel auf OHLC, beide in einer Minute = Stop zuerst; Close-Out der Session; 1 Tick Slippage je Fill (Stress 2).",
            "Minutenpfad = Näherung: Bruch und Delta erst am Kerzenschluss bekannt (Delta der ganzen Bruchkerze statt laufendem Delta), keine Fillzeit innerhalb der Minute.");
        File.WriteAllText(Path.Combine(dir, "summary.json"), JsonSerializer.Serialize(run, Json));
        return run;
    }

    /// <summary>Eingabe der Session i – identisch für den Lauf und die spätere Wiederholung einer einzelnen Session.</summary>
    private (PpMinuteInput Inp, MinuteFootprint?[] Fps) PpInput(List<Sess> all, int i, Func<int, IReadOnlyDictionary<decimal, decimal>?> vol, decimal tick, decimal grid)
    {
        var s = all[i];
        PoiSessionData? Prev(string key) { for (int k = i - 1; k >= 0; k--) if (all[k].W.Key == key && all[k].W.EndUtc <= s.W.StartUtc) { var p = all[k]; return new PoiSessionData(key, p.W.Day, p.W.StartUtc, p.W.EndUtc, p.Bars.Max(b => b.High), p.Bars.Min(b => b.Low), vol(k)); } return null; }
        var (levels, _) = PoiCatalog.StaticLevels(Prev("London"), Prev("NewYork"), tick, grid);
        var map = Footprint(s);
        var fps = s.Bars.Select(b => map.TryGetValue(b.OpenTime, out var m) ? m : null).ToArray();
        return (new PpMinuteInput(s.W.Key, s.W.Day, s.Bars, fps, tick, grid, s.W.CloseOutUtc, levels), fps);
    }

    private readonly ConcurrentDictionary<string, decimal> _ppTick = new();

    private static string PpKey(PpCase c) => string.Join("|", c.Id, c.Status, c.BreakTime?.ToUnixTimeSeconds(), c.FullSignal, c.TriggerLine is { } l ? (double)l : 0, c.Stop is { } st ? (double)st : 0, c.EndReason);

    private static List<PpmRow> Rows(PpMinuteResult r, Sess s, decimal tick, decimal pv, decimal feeSide)
    {
        var tr = r.Trades.ToDictionary(t => t.CaseId);
        var sk = r.Skipped.ToDictionary(x => x.CaseId, x => x.Reason);
        decimal? Net(PpMinuteTrade t, int slip)
        {
            int dir = t.Long ? 1 : -1;
            decimal ef = t.EntryRaw + dir * slip * tick, xf = t.ExitRaw - dir * slip * tick;
            return (xf - ef) * dir * pv - 2 * feeSide;
        }
        return r.Cases.Where(c => c.ContactBarStart >= s.W.StartUtc).Select(c =>
        {
            tr.TryGetValue(c.Id, out var t);
            return new PpmRow(c.Id, DayOf(s), s.W.Key, c.Direction, c.Situation, string.Join(", ", c.ZoneLabels), Iso(c.ContactBarStart), c.BreakTime is { } bt ? Iso(bt) : null,
                c.TriggerLine, c.LastCounterHigh, c.Counters.Count, c.LastCounterDelta, c.DeltaAtBreak, c.DeltaRequired, c.DeltaResult, c.AbsorptionResult, c.FullEvaluable, c.FullSignal,
                c.Divergence, t is null ? null : Iso(t.EntryAt), t?.EntryRaw, c.Stop, t?.StopTicks, t?.Target, t?.ExitKind, t is null ? null : Iso(t.ExitAt), t?.ExitRaw,
                t is null ? null : Net(t, 1), t is null ? null : Net(t, 2), t?.Ambiguous ?? false, sk.GetValueOrDefault(c.Id), c.Status, c.EndReason, c.Sentence);
        }).ToList();
    }

    public PpmRun? GetPp(string id)
    {
        if (!ValidPpId(id)) return null;
        var p = Path.Combine(PpDir, id, "summary.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<PpmRun>(File.ReadAllText(p), Json) : null;
    }

    public IReadOnlyList<PpmRunSummary> ListPp()
    {
        if (!Directory.Exists(PpDir)) return Array.Empty<PpmRunSummary>();
        return Directory.GetDirectories(PpDir, "pp1-*").OrderByDescending(x => x).Select(d => GetPp(Path.GetFileName(d))).Where(r => r is not null)
            .Select(r => new PpmRunSummary(r!.RunId, r.CreatedUtc, r.Sessions, r.Breaks.Count, r.Breaks.Count(b => b.FullSignal), r.Comparison[0].Net1, r.Comparison[2].Net1)).ToList();
    }

    public PpmSessionDoc? PpSession(string id, string day, string session)
    {
        if (!ValidPpId(id) || !DateOnly.TryParseExact(day, "yyyy-MM-dd", Inv, DateTimeStyles.None, out _) || session is not ("London" or "NewYork")) return null;
        var p = Path.Combine(PpDir, id, "sessions", SessFile(day, session));
        if (!File.Exists(p)) return null;
        var doc = JsonSerializer.Deserialize<PpmSessionDoc>(File.ReadAllText(p), Json);
        if (doc is null) return null;
        // „Mein Blick“: Marker und Zonenstände sind nicht gespeichert – diese eine Session wird mit derselben Eingabe wiederholt (Millisekunden)
        // und gegen die gespeicherten Kandidaten geprüft. Weicht sie ab, werden die Marker trotzdem gezeigt, aber als nicht reproduziert markiert.
        try
        {
            var all = Sessions("MNQ");
            int i = all.FindIndex(x => DayOf(x) == day && x.W.Key == session);
            if (i < 0) return doc with { Reproduced = false, ReproNote = "Session nicht mehr im Datenbestand" };
            decimal tick = _ppTick.GetOrAdd(id, x => GetPp(x)?.TickSize ?? 0m);
            if (tick <= 0) return doc with { Reproduced = false, ReproNote = "Tickgröße des Laufs unbekannt" };
            decimal grid = tick * 4;
            var cache = new Dictionary<int, IReadOnlyDictionary<decimal, decimal>?>();
            var (inp, _) = PpInput(all, i, k => cache.TryGetValue(k, out var v) ? v : cache[k] = VolumeOf(Footprint(all[k])), tick, grid);
            var r = PoiPullbackMinute.Run(inp, i * 1000);
            bool same = r.Cases.Select(PpKey).SequenceEqual(doc.Cases.Select(PpKey));
            return doc with
            {
                Markers = r.Markers,
                Zones = r.ZonesAfter.Select(z => z is null ? null : (IReadOnlyList<PpmZone>)z.Select(x => new PpmZone(x.Label, x.Lower, x.Upper)).ToList()).ToList(),
                Reproduced = same, ReproNote = same ? null : "Wiederholung weicht von den gespeicherten Kandidaten ab",
            };
        }
        catch (Exception e) { return doc with { Reproduced = false, ReproNote = "Wiederholung nicht möglich: " + e.Message }; }
    }
}
