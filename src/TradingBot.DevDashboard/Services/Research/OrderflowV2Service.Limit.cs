using System.Text.Json;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.DevDashboard.Services.Research;

// LIM (docs/LUCID_LIMIT_REGISTER.md, config/propfirms/lucid-limit.json): V1 mit Limit-Einstieg an der Triggerlinie gegen V1 mit Market-Einstieg.
// Genau eine Änderung (Einstieg); gleiche Signale London + New York, gleiche Kosten, gleiche Sessionregeln, Ziel 2R ab eigenem Fill. Nur Simulation – keine Orders.

public sealed record LimConfigFile(string Id, string FrozenAt, string Note, string LimitAt, int ValidityMinutes, int ThroughTicks, int[] SlipTicks, int[] Horizons, int Contracts,
    int ReferenceTrades, decimal ReferenceNet, decimal ReferenceOldNet, int FundedObsDays);
/// <summary>Ein Ursprungssignal mit beiden Einstiegen (1 MNQ, unabhängig simuliert). Net = null: kein Trade.</summary>
public sealed record LimSignal(int Id, string Day, string Session, bool Long, string DecidedAt, decimal RefPrice, decimal Stop, decimal Trigger, decimal? MEntry, decimal? MTarget,
    string? MExit, decimal? MNet, string? MSkip, decimal? LEntry, decimal? LTarget, string? LExit, decimal? LNet, string? LSkip, string? LFillAt, bool Intrabar, bool FillBarTarget,
    decimal? LNetOpt, string Category);
public sealed record LimPair(int Slip, string Treatment, int Signals, int Both, decimal BothDiff, int BothSameExit, decimal BothSameExitDiff, int StopToTarget, decimal StopToTargetDiff,
    int TargetToStop, decimal TargetToStopDiff, int OtherChange, decimal OtherChangeDiff, int TargetShifted, int OnlyMarket, int MissedWins, decimal MissedWinsUsd, int AvoidedLosses,
    decimal AvoidedLossesUsd, int OnlyLimit, decimal OnlyLimitUsd, int Neither, decimal MarketTotal, decimal LimitTotal, decimal PerSignal, decimal PerFilledMarket, decimal PerFilledLimit,
    int FillBarAmbiguous, int GapSkips);
public sealed record LimSeq(string Variant, int Slip, string Treatment, int Trades, decimal Net, decimal? Pf, decimal WinRate, decimal MaxDd, decimal NetLondon, decimal NetNy,
    int SkippedBusy, int Expired, decimal PerTrade);
public sealed record LimAcc(string Variant, int Slip, string Treatment, int H, int N, int Passed, int Lost, int Blocked, int Open, int Uncertain, decimal? MedianPassCal);
public sealed record LimRun(string RunId, string CreatedUtc, LimConfigFile Config, decimal FeePerSide, decimal TickSize, decimal PointValue, List<L21Check> Checks, List<LimPair> Pairs,
    List<LimSeq> Seq, List<LimAcc> Accounts, List<L21Criterion> Criteria, bool LimitWins, bool DependsOnTreatment, string Verdict, List<string> Sentences, List<string> Notes,
    List<string> Limits, List<LimSignal> Signals, double Seconds);
public sealed record LimRunSummary(string RunId, string CreatedUtc, string Verdict);

public sealed partial class OrderflowV2Service
{
    private string LimDir => Path.Combine(Path.GetDirectoryName(_outDir)!, "lucid-limit-runs");
    private static bool ValidLimId(string id) => id.StartsWith("lim-", StringComparison.Ordinal) && id.All(c => char.IsLetterOrDigit(c) || c == '-');
    public static readonly string[] LimTreatments = { "pessimistisch", "optimistisch" };

    public async Task<LimRun> RunLimAsync(CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein V2-/Lucid-Lauf.");
        try { return await Task.Run(() => RunLimCore(ct), ct); }
        finally { _one.Release(); }
    }

    /// <summary>Triggerlinie je V1-Signal aus dem unveränderten V1-Detektor (NY-POC des vorherigen Wochentags); Schlüssel Signal-Id. Stop muss übereinstimmen.</summary>
    private Dictionary<int, decimal> LimTriggers(List<OfV2Row> sel, List<Sess> all, decimal tick, out int stopMismatch)
    {
        var byKey = all.ToDictionary(s => (s.W.Key, s.W.Day));
        var res = new Dictionary<int, decimal>(); stopMismatch = 0;
        foreach (var g in sel.GroupBy(r => (r.Day, r.Session)))
        {
            var s = all.FirstOrDefault(x => DayOf(x) == g.Key.Day && x.W.Key == g.Key.Session);
            if (s is null) continue;
            var (levels, _) = PoiCatalog.StaticLevels(PrevWeekday(byKey, "London", s.W.Day), PrevWeekday(byKey, "NewYork", s.W.Day), tick, _grid);
            var lvl = levels.FirstOrDefault(x => x.Type == "ny-poc");
            if (lvl is null) continue;
            var map = Footprint(s);
            var rxs = new PoiReactionDetector(tick, _grid, dynamicLevels: false).Run(s.W, s.Bars, t => map.GetValueOrDefault(t), new[] { lvl })
                .Where(x => x.Status == "bestätigt").ToList();
            foreach (var r in g)
            {
                var at = DateTimeOffset.Parse(r.DecidedAt, Inv);
                var rx = rxs.FirstOrDefault(x => x.DecidedAt == at && (x.Direction == "Long") == r.Long);
                if (rx?.TriggerLine is not { } tl) continue;
                if (rx.Stop != r.Stop) stopMismatch++;
                res[r.Id] = tl;
            }
        }
        return res;
    }

    private static string LimCategory(decimal? m, decimal? l) => (m, l) switch
    {
        ({ }, { }) => "beide",
        ({ } mn, null) => mn > 0 ? "nur Market (Gewinn entgangen)" : "nur Market (Verlust vermieden)",
        (null, { }) => "nur Limit",
        _ => "keiner",
    };

    private static LimPair LimPairOf(int slip, string treat, List<(V2SimTrade? M, V2SimTrade? L, bool Amb, string? LSkip)> x)
    {
        var both = x.Where(p => p.M is not null && p.L is not null).ToList();
        bool Tgt(V2SimTrade t) => t.ExitReason == nameof(OhlcExitReason.TakeProfit);
        bool Stp(V2SimTrade t) => t.ExitReason == nameof(OhlcExitReason.StopLoss);
        var same = both.Where(p => p.M!.ExitReason == p.L!.ExitReason).ToList();
        var s2t = both.Where(p => Stp(p.M!) && Tgt(p.L!)).ToList();
        var t2s = both.Where(p => Tgt(p.M!) && Stp(p.L!)).ToList();
        var other = both.Where(p => p.M!.ExitReason != p.L!.ExitReason && !(Stp(p.M!) && Tgt(p.L!)) && !(Tgt(p.M!) && Stp(p.L!))).ToList();
        var onlyM = x.Where(p => p.M is not null && p.L is null).ToList();
        var onlyL = x.Where(p => p.M is null && p.L is not null).ToList();
        decimal D(IEnumerable<(V2SimTrade? M, V2SimTrade? L, bool, string?)> l) => Math.Round(l.Sum(p => p.L!.Net - p.M!.Net), 2);
        decimal mt = x.Where(p => p.M is not null).Sum(p => p.M!.Net), lt = x.Where(p => p.L is not null).Sum(p => p.L!.Net);
        int nm = x.Count(p => p.M is not null), nl = x.Count(p => p.L is not null);
        return new LimPair(slip, treat, x.Count, both.Count, D(both), same.Count, D(same), s2t.Count, D(s2t), t2s.Count, D(t2s), other.Count, D(other),
            both.Count(p => p.M!.Target != p.L!.Target), onlyM.Count, onlyM.Count(p => p.M!.Net > 0), Math.Round(onlyM.Where(p => p.M!.Net > 0).Sum(p => p.M!.Net), 2),
            onlyM.Count(p => p.M!.Net <= 0), Math.Round(onlyM.Where(p => p.M!.Net <= 0).Sum(p => p.M!.Net), 2), onlyL.Count, Math.Round(onlyL.Sum(p => p.L!.Net), 2),
            x.Count(p => p.M is null && p.L is null), Math.Round(mt, 2), Math.Round(lt, 2), x.Count > 0 ? Math.Round((lt - mt) / x.Count, 2) : 0m,
            nm > 0 ? Math.Round(mt / nm, 2) : 0m, nl > 0 ? Math.Round(lt / nl, 2) : 0m, x.Count(p => p.Amb), x.Count(p => p.LSkip?.StartsWith("Stop nach Gap", StringComparison.Ordinal) == true));
    }

    private static LimSeq LimSeqOf(string variant, int slip, string treat, List<V2SimTrade> l, Func<V2SimTrade, string> sessOf, int busy, int expired)
    {
        decimal net = l.Sum(t => t.Net), win = l.Where(t => t.Net > 0).Sum(t => t.Net), loss = -l.Where(t => t.Net < 0).Sum(t => t.Net);
        decimal eq = 0, peak = 0, dd = 0;
        foreach (var t in l.OrderBy(t => t.EntryUtc)) { eq += t.Net; peak = Math.Max(peak, eq); dd = Math.Max(dd, peak - eq); }
        return new LimSeq(variant, slip, treat, l.Count, Math.Round(net, 2), loss > 0 ? Math.Round(win / loss, 2) : null, l.Count > 0 ? Math.Round(100m * l.Count(t => t.Net > 0) / l.Count, 1) : 0m,
            Math.Round(dd, 2), Math.Round(l.Where(t => sessOf(t) == "London").Sum(t => t.Net), 2), Math.Round(l.Where(t => sessOf(t) == "NewYork").Sum(t => t.Net), 2), busy, expired,
            l.Count > 0 ? Math.Round(net / l.Count, 2) : 0m);
    }

    private async Task<LimRun> RunLimCore(CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var path = Path.Combine(RepoRoot, "config", "propfirms", "lucid-limit.json");
        var cf = JsonSerializer.Deserialize<LimConfigFile>(File.ReadAllText(path), CfgJson) ?? throw new InvalidOperationException("Konfiguration leer.");
        var e30 = LoadE30Config();
        var profile = PropFirmProfile.Load(Path.Combine(RepoRoot, "config", "propfirms", "lucidflex-50k.json"));
        var (instrument, _, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        decimal tick = instrument.TickSize, pv = instrument.PointValue, fee = e30.FeePerSideUsd;
        decimal plannedCost = 2m * fee + 2m * e30.PlannedSlipTicks * tick * pv;
        var src = List().FirstOrDefault(r => r.Standard)?.RunId ?? throw new InvalidOperationException("Kein V2-Standardlauf vorhanden.");
        var sel = SelectRows("s1-ny-poc", Rows(src) ?? throw new InvalidOperationException("Signale des V2-Standardlaufs fehlen."));
        var all = Sessions("MNQ");
        var days = all.Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        var gapDays = e30.DataGaps.Select(g => g.Day).Distinct().ToList();
        var runId = "lim-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", Inv);
        var dir = Path.Combine(LimDir, runId); Directory.CreateDirectory(dir);
        File.Copy(path, Path.Combine(dir, "config.frozen.json"));
        var reg = Path.Combine(RepoRoot, "docs", "LUCID_LIMIT_REGISTER.md");
        if (File.Exists(reg)) File.Copy(reg, Path.Combine(dir, "register.frozen.md"));
        var checks = new List<L21Check>(); var notes = new List<string>(); var limits = new List<string>();
        var bySess = all.ToDictionary(s => (DayOf(s), s.W.Key));
        var sessOfId = sel.ToDictionary(r => r.Id, r => r.Session);

        // ---------------- Referenz (Market, Sequenzlauf, 1 MNQ, 1 Tick)
        var vs = all.OrderBy(s => s.W.StartUtc).Select(s => new V2SimSession(s.Bars, s.W.CloseOutUtc,
            sel.Where(r => r.Day == DayOf(s) && r.Session == s.W.Key).Select(Entry).ToList(), s.W.Key)).ToList();
        var (refOld, _) = new OrderflowV2Simulator(tick, pv, e30.OldFeePerSideUsd, 1).RunSequential(vs, _ => V2Exit.V1);
        var (refNew, _) = new OrderflowV2Simulator(tick, pv, fee, 1).RunSequential(vs, _ => V2Exit.V1);
        checks.Add(new($"Referenz Market, 1 MNQ, 1 Tick, Gebühr {e30.OldFeePerSideUsd:0.00} USD/Seite (altes Profil)", $"{cf.ReferenceTrades} / {cf.ReferenceOldNet:N2}",
            $"{refOld.Count} / {refOld.Sum(t => t.Net):N2}", refOld.Count == cf.ReferenceTrades && refOld.Sum(t => t.Net) == cf.ReferenceOldNet));
        bool refOk = refNew.Count == cf.ReferenceTrades && refNew.Sum(t => t.Net) == cf.ReferenceNet;
        checks.Add(new($"Referenz Market, 1 MNQ, 1 Tick, Gebühr {fee:0.00} USD/Seite (lucid-eval30.json)", $"{cf.ReferenceTrades} / {cf.ReferenceNet:N2}",
            $"{refNew.Count} / {refNew.Sum(t => t.Net):N2}", refOk));

        // ---------------- Triggerlinie je Signal
        var trig = LimTriggers(sel, all, tick, out int stopMismatch);
        checks.Add(new("Triggerlinie aus dem unveränderten V1-Detektor rekonstruiert (gleiche Entscheidungszeit, Richtung, Stop)", $"{sel.Count} von {sel.Count}, 0 Stop-Abweichungen",
            $"{trig.Count} von {sel.Count}, {stopMismatch} Stop-Abweichungen", trig.Count == sel.Count && stopMismatch == 0));
        int badSide = sel.Count(r => trig.TryGetValue(r.Id, out var tl) && (r.Long ? !(tl > r.Stop && tl < r.RefPrice) : !(tl < r.Stop && tl > r.RefPrice)));
        checks.Add(new("Triggerlinie liegt strikt zwischen Stop und Signalkurs", "0 Ausnahmen", $"{badSide} Ausnahmen", badSide == 0));
        if (!refOk || trig.Count != sel.Count) notes.Add("Referenz oder Triggerlinien stimmen nicht – Vergleich nur mit Vorbehalt.");

        // ---------------- je Slippage und Behandlung: unabhängig je Signal + chronologisch
        var pairs = new List<LimPair>(); var seq = new List<LimSeq>(); var signals = new List<LimSignal>();
        var seqTrades = new Dictionary<(string V, int S, string T), List<V2SimTrade>>();
        foreach (var slip in cf.SlipTicks)
        {
            ct.ThrowIfCancellationRequested();
            var sim = new OrderflowV2Simulator(tick, pv, fee, slip);
            var perSignal = new Dictionary<string, List<(V2SimTrade? M, V2SimTrade? L, bool Amb, string? LSkip)>> { ["pessimistisch"] = new(), ["optimistisch"] = new() };
            foreach (var r in sel.OrderBy(r => r.DecidedAt, StringComparer.Ordinal).ThenBy(r => r.Id))
            {
                var e = Entry(r);
                if (!bySess.TryGetValue((r.Day, r.Session), out var s) || !trig.TryGetValue(r.Id, out var tl)) continue;
                var ix = OrderflowV2Simulator.Index(s.Bars);
                int k0 = ix.TryGetValue(e.DecidedAt, out var k) ? k : -1;
                var m = sim.Simulate(s.Bars, k0, s.W.CloseOutUtc, e, V2Exit.V1, 1, out var mSkip);
                var lp = sim.SimulateLimit(s.Bars, k0, s.W.CloseOutUtc, e, tl, cf.ValidityMinutes, cf.ThroughTicks, false, V2Exit.V1, 1, out var fp, out var lSkip);
                var lo = sim.SimulateLimit(s.Bars, k0, s.W.CloseOutUtc, e, tl, cf.ValidityMinutes, cf.ThroughTicks, true, V2Exit.V1, 1, out _, out _);
                bool amb = fp.Filled && fp.Intrabar && lp?.Target is { } tg && (r.Long ? s.Bars[fp.FillIndex].High >= tg : s.Bars[fp.FillIndex].Low <= tg);
                perSignal["pessimistisch"].Add((m, lp, amb, lSkip));
                perSignal["optimistisch"].Add((m, lo, amb, lSkip));
                if (slip == 1)
                    signals.Add(new LimSignal(r.Id, r.Day, r.Session, r.Long, r.DecidedAt, r.RefPrice, r.Stop, tl, m?.Entry, m?.Target, m?.ExitReason, m?.Net, mSkip,
                        lp?.Entry, lp?.Target, lp?.ExitReason, lp?.Net, lSkip, fp.Filled ? Iso(s.Bars[fp.FillIndex].OpenTime) : null, fp.Filled && fp.Intrabar, amb, lo?.Net,
                        LimCategory(m?.Net, lp?.Net)));
            }
            foreach (var t in LimTreatments) pairs.Add(LimPairOf(slip, t, perSignal[t]));

            // chronologisch, höchstens eine Position (wartendes Limit belegt den Platz)
            var (mSeq, mSk) = sim.RunSequential(vs, _ => V2Exit.V1);
            seqTrades[("Market", slip, "–")] = mSeq;
            seq.Add(LimSeqOf("Market", slip, "–", mSeq, t => sessOfId[t.EntryId], mSk.Count(x => x.Reason == "Position offen"), 0));
            foreach (var treat in LimTreatments)
            {
                var l = new List<V2SimTrade>(); int busy = 0, expired = 0;
                DateTimeOffset busyUntil = DateTimeOffset.MinValue;
                foreach (var s in vs)
                {
                    var ix = OrderflowV2Simulator.Index(s.Bars);
                    foreach (var e in s.Entries.OrderBy(x => x.DecidedAt).ThenBy(x => x.Id))
                    {
                        if (e.DecidedAt < busyUntil) { busy++; continue; }
                        if (!trig.TryGetValue(e.Id, out var tl)) continue;
                        var t = sim.SimulateLimit(s.Bars, ix.TryGetValue(e.DecidedAt, out var k) ? k : -1, s.CloseOutUtc, e, tl, cf.ValidityMinutes, cf.ThroughTicks,
                            treat == "optimistisch", V2Exit.V1, 1, out var f, out _);
                        busyUntil = f.BusyUntil;
                        if (t is null) { if (!f.Filled) expired++; continue; }
                        l.Add(t);
                    }
                }
                seqTrades[("Limit", slip, treat)] = l;
                seq.Add(LimSeqOf("Limit", slip, treat, l, t => sessOfId[t.EntryId], busy, expired));
            }
        }

        // ---------------- Konten 3 MNQ fest, identische Starts
        var risk = new LtRisk("R0", cf.Contracts, CostPerContract: plannedCost, MaxContracts: cf.Contracts, SizeOnDecision: true);
        var rowById = sel.ToDictionary(r => r.Id);
        Dictionary<string, List<LtTrade>> ByOfSeq(List<V2SimTrade> l) => l.Select(t => { var r = rowById[t.EntryId]; return ToLt(t, r.Day, r.Session, "V1", r.RefPrice, r.Stop); })
            .GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));
        var startsH = cf.Horizons.ToDictionary(h => h, h => L21Starts(days, h, gapDays));
        var acc = new List<LimAcc>();
        foreach (var ((v, s, t), l) in seqTrades)
        {
            var by = ByOfSeq(l); var alt = by.ToDictionary(kv => kv.Key, kv => kv.Value.Select(x => TargetFirst(x, pv)).ToList());
            foreach (var h in cf.Horizons)
            {
                var o = H14Accounts(profile, days, by, alt, startsH[h], h, risk, plannedCost, pv, s, tick, gapDays, cf.FundedObsDays);
                var pass = o.Where(x => x.Eval == LucidTraderEngine.Passed).ToList();
                acc.Add(new LimAcc(v, s, t, h, o.Count, pass.Count, o.Count(x => x.Eval == LucidTraderEngine.Failed), o.Count(x => x.Blocked),
                    o.Count(x => x.Eval == LucidTraderEngine.Incomplete && !x.Blocked), o.Count(x => x.EvalBest != x.EvalWorst),
                    pass.Count > 0 ? Median(pass.Select(x => (decimal)x.PassCal!.Value).ToList()) : null));
            }
        }
        LimAcc A(string v, int s, string t, int h) => acc.First(a => a.Variant == v && a.Slip == s && a.Treatment == t && a.H == h);
        // Kontrolle: Market-Konten = Eval30/H14 A/R0
        {
            var a30 = A("Market", 1, "–", 30);
            checks.Add(new("Market-Konten 3 MNQ = Eval30 A/R0 (30 Tage, 1 Tick)", "9/0/0 von 165", $"{a30.Passed}/{a30.Lost}/{a30.Blocked} von {a30.N}",
                a30.N == 165 && a30.Passed == 9 && a30.Lost == 0 && a30.Blocked == 0));
        }

        // ---------------- Entscheidung (vorab): je Behandlung, Hauptregel pessimistisch
        LimSeq Sq(string v, int s, string t) => seq.First(x => x.Variant == v && x.Slip == s && x.Treatment == t);
        List<L21Criterion> CritOf(string treat)
        {
            var c = new List<L21Criterion>();
            foreach (var s in cf.SlipTicks)
            {
                var m = Sq("Market", s, "–"); var l = Sq("Limit", s, treat);
                c.Add(new($"{s} Tick: chronologisches Netto (1 MNQ) höher als Market", $"{l.Net:N2} vs. {m.Net:N2}", l.Net > m.Net));
                var m30 = A("Market", s, "–", 30); var l30 = A("Limit", s, treat, 30);
                c.Add(new($"{s} Tick: 30 Tage mehr bestanden", $"{l30.Passed} vs. {m30.Passed}", l30.Passed > m30.Passed));
                c.Add(new($"{s} Tick: 30 Tage nicht mehr verloren + blockiert", $"{l30.Lost + l30.Blocked} vs. {m30.Lost + m30.Blocked}", l30.Lost + l30.Blocked <= m30.Lost + m30.Blocked));
                var m14 = A("Market", s, "–", 14); var l14 = A("Limit", s, treat, 14);
                c.Add(new($"{s} Tick: 14 Tage nicht weniger bestanden", $"{l14.Passed} vs. {m14.Passed}", l14.Passed >= m14.Passed));
                c.Add(new($"{s} Tick: 14 Tage nicht mehr verloren + blockiert", $"{l14.Lost + l14.Blocked} vs. {m14.Lost + m14.Blocked}", l14.Lost + l14.Blocked <= m14.Lost + m14.Blocked));
            }
            return c;
        }
        var crit = CritOf("pessimistisch"); var critOpt = CritOf("optimistisch");
        bool wins = crit.All(c => c.Ok), winsOpt = critOpt.All(c => c.Ok);
        bool depends = wins != winsOpt;

        // ---------------- Sätze
        var p1 = pairs.First(p => p.Slip == 1 && p.Treatment == "pessimistisch"); var p2 = pairs.First(p => p.Slip == 2 && p.Treatment == "pessimistisch");
        var m1 = Sq("Market", 1, "–"); var l1 = Sq("Limit", 1, "pessimistisch"); var m2 = Sq("Market", 2, "–"); var l2 = Sq("Limit", 2, "pessimistisch");
        string verdict = wins ? "Limit ersetzt Market (vorab festgelegte Kriterien erfüllt)" : "Market-Einstieg bleibt";
        var sentences = new List<string>
        {
            $"Von {p1.Signals} V1-Signalen füllte das Limit an der Triggerlinie {p1.Both + p1.OnlyLimit}, der Market-Einstieg {p1.Both + p1.OnlyMarket}; beidseitig gefüllt {p1.Both}.",
            $"Pro ursprünglichem Signal: {p1.PerSignal:+0.00;-0.00;0.00} USD bei 1 Tick, {p2.PerSignal:+0.00;-0.00;0.00} USD bei 2 Ticks (1 MNQ); entgangene Gewinne {p1.MissedWinsUsd:N2}, vermiedene Verluste {p1.AvoidedLossesUsd:N2} (1 Tick).",
            $"Chronologisch: Limit {l1.Net:N2} vs. Market {m1.Net:N2} USD (1 Tick), {l2.Net:N2} vs. {m2.Net:N2} (2 Ticks).",
            $"Konten 3 MNQ, 30 Tage: Limit {A("Limit", 1, "pessimistisch", 30).Passed}/{A("Limit", 1, "pessimistisch", 30).Lost}/{A("Limit", 1, "pessimistisch", 30).Blocked} vs. Market {A("Market", 1, "–", 30).Passed}/{A("Market", 1, "–", 30).Lost}/{A("Market", 1, "–", 30).Blocked} (bestanden/verloren/blockiert, 1 Tick).",
            wins ? "Entscheidung: Limit-Einstieg ersetzt den Market-Einstieg – alle vorab festgelegten Bedingungen bei 1 und 2 Ticks erfüllt."
                 : "Entscheidung: Market-Einstieg bleibt – " + string.Join("; ", crit.Where(c => !c.Ok).Select(c => $"{c.Text} ({c.Value})")) + ".",
        };
        if (depends) sentences.Add($"Achtung: Mit der optimistischen Behandlung der Fill-Minute fiele die Entscheidung anders aus ({(winsOpt ? "Limit" : "Market")}). Maßgeblich bleibt die Hauptregel.");
        notes.Add($"Limit = Triggerlinie, aktiv ab Schluss der Triggerkerze, gültig {cf.ValidityMinutes} min (nie ab Close-Out), Fill nur bei ≥ {cf.ThroughTicks} Tick Durchhandel, ohne Slippage.");
        notes.Add("Slippage trifft Market-Einstieg, Stop- und Sessionschluss-Ausstiege; Limit-Einstieg und Ziel-Limit ohne Slippage.");
        notes.Add($"Fill-Minute mehrdeutig (Ziel in der Fill-Kerze erreichbar): {p1.FillBarAmbiguous} Signale (1 Tick). Hauptregel: Ziel in der Fill-Kerze zählt nicht.");
        limits.Add("Minutenkerzen: Reihenfolge innerhalb der Minute unbekannt; der Durchhandel um 1 Tick ist eine Modellannahme für die Warteschlange.");
        limits.Add("Die chronologische Liste geht unverändert in die Kontosimulation; die Kontoregeln selbst (Pass, Verlustgrenze) entscheiden danach wie bei Eval30.");
        limits.Add("Gleiche Daten, auf denen V1 entworfen wurde – der Vergleich ändert nur den Einstieg, ist aber kein Out-of-Sample-Test.");

        var run = new LimRun(runId, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), cf, fee, tick, pv, checks, pairs, seq, acc, crit.Concat(critOpt.Select(c => c with { Text = "optimistisch: " + c.Text })).ToList(),
            wins, depends, verdict, sentences, notes, limits, signals, Math.Round(sw.Elapsed.TotalSeconds, 1));
        File.WriteAllText(Path.Combine(dir, "summary.json"), JsonSerializer.Serialize(run, Json));
        return run;
    }

    public LimRun? GetLim(string id)
    {
        if (!ValidLimId(id)) return null;
        var p = Path.Combine(LimDir, id, "summary.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<LimRun>(File.ReadAllText(p), Json) : null;
    }

    public IReadOnlyList<LimRunSummary> ListLim() => !Directory.Exists(LimDir) ? Array.Empty<LimRunSummary>()
        : Directory.GetDirectories(LimDir).Select(d => GetLim(Path.GetFileName(d))).Where(r => r is not null)
            .Select(r => new LimRunSummary(r!.RunId, r.CreatedUtc, r.Verdict)).OrderByDescending(x => x.CreatedUtc, StringComparer.Ordinal).ToList();
}
