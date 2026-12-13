using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TradingBot.Alpha;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.AlphaLab;

/// <summary>Eine Zeile je Ursprungssignal (auch abgelehnte) – Austauschformat ALPHA2-PAIR-01.</summary>
public sealed record PairDecision(string Variant, int Slip, int SignalId, string Day, string Session, string Kind, string Side, string Decision, string Reason,
    int? BlockingId, string DecidedUtc, AlphaTrade? Trade, string? Detail);

/// <summary>Kontozustand eines Starts am Stichtag (oder beim früheren Terminalereignis).</summary>
public sealed record PairAccount(string Variant, int Slip, string Stress, string Start, int Horizon, bool Fair60, string Status, string? PassDay, decimal? Net, decimal? BestDay,
    decimal? Buffer, string? LostDay, string? BlockReason);

/// <summary>
/// ALPHA2-PAIR-01 (docs/alpha/ALPHA2_PAIR_REGISTER.md): P0–P5 je auf einem eigenen chronologischen Konto, 1/2 Ticks, Stresstests ohne 13.11. bzw. ohne
/// 25.06./31.07./20.10. Erst Referenzprüfung (Trade für Trade + Konten), sonst keine Rangliste. Nur Simulation auf gespeicherten Forschungsdaten.
/// </summary>
public static class Pair
{
    public const int Seed = 13122026;
    public const string RuleVersion = "ALPHA2-PAIR-01 v1";
    public static readonly int[] Horizons = { 14, 21, 30, 45, 60, 90 };
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture, De = CultureInfo.GetCultureInfo("de-DE");
    private static readonly HashSet<string> RiskCodes = new() { "WAITING_FOR_SETUP", "ACCOUNT_VETO" };

    public sealed record Variant(string Key, string Text, bool Exploratory, Func<AlphaSpec, AlphaSpec> Apply);

    public static readonly Variant[] Variants =
    {
        new("P0", "B/R0 unverändert (OIP-P nur vor dem ersten ausgeführten V1 des Tages)", false, s => s),
        new("P1", "B/R0 nur Short (Filter vor Tagesregel)", false, s => s with { Direction = "short" }),
        new("P2", "B/R0 nur Long (Filter vor Tagesregel)", false, s => s with { Direction = "long" }),
        new("P3", "V1 + OIP-P ohne OIP-P-Tagesregel (Position sperrt weiter)", true, s => s with { SupplementScope = "none" }),
        new("P4", "Sperre nach V1 nur in derselben Session", true, s => s with { SupplementScope = "session" }),
        new("P5", "Sperre nach V1 nur für OIP-P derselben Richtung", true, s => s with { SupplementScope = "side" }),
    };

    public static readonly (string Key, List<string>? Days)[] Stresses =
    {
        ("base", null), ("drop_nov13", new() { "2026-11-13" }), ("drop_three", new() { "2026-06-25", "2026-07-31", "2026-10-20" }),
    };

    private static DateTime D(string d) => DateTime.ParseExact(d, "yyyy-MM-dd", Inv);
    private static string F(decimal? d) => d is { } v ? v.ToString("0.00", Inv) : "";
    private static string U(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv);
    private static string E(decimal d) => d.ToString("N2", De);

    public static AlphaSpec Spec(AlphaRunner run, Variant v, int slip, List<string>? drop) =>
        v.Apply(Studies.Base(run, "br0") with { SlipTicks = slip, ExcludeDays = drop });

    // ------------------------------------------------------------------ Entscheidungen je Signal (1 Kontrakt, ohne Kontoregeln)
    public static (List<PairDecision> Rows, List<AlphaTrade> Taken) Decide(AlphaRunner run, Variant v, AlphaSpec spec)
    {
        var kinds = AlphaSignals.Families[spec.Strategy];
        var sim = new AlphaSim(run.Instrument.TickSize, run.Instrument.PointValue, spec.FeePerSide, spec.SlipTicks);
        var rows = new List<PairDecision>(); var cands = new List<AlphaTrade>();
        PairDecision Row(AlphaSignal s, string dec, string reason, int? block, AlphaTrade? t, string? detail) =>
            new(v.Key, spec.SlipTicks, s.Id, s.Day, s.Session, s.Kind, s.Long ? "long" : "short", dec, reason, block, U(s.DecidedAt), t, detail);
        foreach (var s in run.Signals.Where(x => kinds.Contains(x.Kind) && (spec.Sessions == "both" || x.Session == spec.Sessions)))
        {
            if (spec.Direction == "long" && !s.Long || spec.Direction == "short" && s.Long) { rows.Add(Row(s, "skipped", "direction", null, null, null)); continue; }
            if (spec.ExcludeDays is { } ex && ex.Contains(s.Day)) { rows.Add(Row(s, "skipped", "other", null, null, "Stresstest: Tag ausgelassen")); continue; }
            if (spec.ExcludeSignals is { } xs && xs.Contains(s.Id)) { rows.Add(Row(s, "skipped", "other", null, null, "Stresstest: Signal verpasst")); continue; }
            var t = sim.Simulate(run.Data.Sessions[s.SessionIndex], s, spec, out var why);
            if (t is null)
            {
                string code = why switch
                {
                    { } w when w.StartsWith("Einstiegskerze fehlt", StringComparison.Ordinal) => "gap",
                    { } w when w.StartsWith("Close-Out", StringComparison.Ordinal) => "close_out",
                    { } w when w.StartsWith("Stop nach Gap", StringComparison.Ordinal) => "invalid_stop",
                    _ => "other",
                };
                rows.Add(Row(s, "skipped", code, null, null, why)); continue;
            }
            cands.Add(t);
        }
        decimal planned = 2m * spec.FeePerSide + 2m * run.Instrument.TickSize * run.Instrument.PointValue;
        var ctl = new LtDayControl(run.Rules(spec, planned) with { Veto = false, CostPerContract = 0m });
        var byId = cands.ToDictionary(c => c.Lt.Id);
        var byDay = AlphaRunner.ByDay(cands.Select(c => c.Lt));
        var taken = new List<AlphaTrade>();
        foreach (var d in run.Data.Days)
        {
            ctl.NewDay(d);
            if (!byDay.TryGetValue(d, out var l)) continue;
            foreach (var lt in l)
            {
                var c = byId[lt.Id];
                if (ctl.Block(lt, 0m, 1) is { } b)
                {
                    string code = b.Code switch
                    {
                        "POSITION_OPEN" => "busy", "SUPPLEMENT_AFTER_V1" => "v1_day", "SUPPLEMENT_AFTER_V1_SESSION" => "v1_session",
                        "SUPPLEMENT_AFTER_V1_SIDE" => "v1_side", _ => "other",
                    };
                    rows.Add(Row(c.Signal, "skipped", code, ctl.LastBlockingId >= 0 ? ctl.LastBlockingId : null, null, b.Reason));
                    continue;
                }
                ctl.Taken(lt); taken.Add(c);
                rows.Add(Row(c.Signal, "taken", "", null, c, null));
            }
        }
        rows = rows.OrderBy(r => r.Day, StringComparer.Ordinal).ThenBy(r => r.DecidedUtc, StringComparer.Ordinal).ThenBy(r => r.Kind == "V1" ? 0 : 1).ThenBy(r => r.SignalId).ToList();
        return (rows, taken);
    }

    // ------------------------------------------------------------------ Konten (LucidFlex 50K, 3 MNQ, wie E60) mit Tagesdetail
    public sealed record StartDetail(string Start, string? PassDay, string? LostDay, string Until, List<LtTaken> Taken);

    public static List<PairAccount> Accounts(AlphaRunner run, Variant v, AlphaSpec spec1, string stress, out AlphaLucidResult check) => Accounts(run, v, spec1, stress, out check, out _);

    public static List<PairAccount> Accounts(AlphaRunner run, Variant v, AlphaSpec spec1, string stress, out AlphaLucidResult check, out List<StartDetail> details)
    {
        details = new List<StartDetail>();
        var spec = spec1 with { Contracts = 3, Lucid = "Flex" };
        var cands = run.Candidates(spec).Cands.Select(c => c.Lt).ToList();
        var days = run.Data.Days; var gapDays = run.Data.GapDays; var gaps = gapDays.Select(D).ToList(); var lastD = D(days[^1]);
        var by = AlphaRunner.ByDay(cands);
        decimal planned = 2m * spec.FeePerSide + 2m * run.Instrument.TickSize * run.Instrument.PointValue;
        var cfg = AlphaLucid.Config(run, spec, planned) with { KeepDetail = true };
        var prof = run.Profile("Flex");
        var starts = AlphaLucid.Starts(days, 30, gapDays); var fair = AlphaLucid.Starts(days, 60, gapDays).ToHashSet();
        int maxH = AlphaLucid.Horizons.Max();
        var res = new List<PairAccount>();
        foreach (var i in starts)
        {
            var st = D(days[i]);
            var (lim, _) = AlphaLucid.ObsLimit(st, lastD, gaps);
            var stop = st.AddDays(maxH - 1) < lim ? st.AddDays(maxH - 1) : lim;
            int end = i; while (end < days.Count && D(days[end]) <= stop) end++;
            var r = LucidTraderEngine.Run(prof, days, by, i, cfg, end);
            string? passDay = r.EvalStatus == LucidTraderEngine.Passed ? r.PassDay : null, lostDay = r.EvalStatus == LucidTraderEngine.Failed ? r.PassDay : null;
            var evSkips = r.Skips.Where(s => s.Phase == "Evaluation").ToList();
            var rows = (r.Days ?? new List<LtDay>()).Where(x => x.Phase == "Evaluation").ToList();
            details.Add(new StartDetail(days[i], passDay, lostDay, days[Math.Max(i, end - 1)], r.Taken.Where(t => t.Phase == "Evaluation").ToList()));
            foreach (var h in Horizons)
            {
                var cut = st.AddDays(h - 1);
                string? why = null; bool blocked = false;
                var lastCand = by.Where(kv => D(kv.Key) >= st && D(kv.Key) <= cut && D(kv.Key) <= stop).SelectMany(kv => kv.Value).OrderBy(t => t.EntryUtc).LastOrDefault();
                if (lastCand is not null && evSkips.LastOrDefault(s => s.Id == lastCand.Id) is { } ls && RiskCodes.Contains(ls.Code)) { blocked = true; why = $"{lastCand.Day}: {ls.Reason ?? ls.Code}"; }
                string status = AlphaLucid.StatusAt(st, h, lim, passDay, lostDay, blocked) switch
                {
                    AlphaLucid.SPassed => "passed", AlphaLucid.SLost => "lost", AlphaLucid.SBlocked => "blocked", AlphaLucid.SOpen => "open", _ => "missing",
                };
                LtDay? at = status switch
                {
                    "passed" => rows.LastOrDefault(x => x.Day == passDay),
                    "lost" => rows.LastOrDefault(x => x.Day == lostDay),
                    "missing" => null,
                    _ => rows.LastOrDefault(x => D(x.Day) <= cut),
                };
                res.Add(new PairAccount(v.Key, spec.SlipTicks, stress, days[i], h, fair.Contains(i), status, status == "passed" ? passDay : null,
                    at is null ? (status is "open" or "blocked" ? 0m : null) : at.Balance - prof.StartBalance, at?.BestDay ?? (status is "open" or "blocked" ? 0m : null),
                    at is null ? (status is "open" or "blocked" ? prof.MaxLossLimit : null) : at.Balance - at.Mll, status == "lost" ? lostDay : null, why));
            }
        }
        check = run.Run(spec, keepTrades: false).Lucid!;
        return res;
    }

    // ------------------------------------------------------------------ Kennzahlen (1 MNQ)
    public sealed record Metrics(int Trades, decimal Net, decimal Avg, decimal? Pf, int PosMonths, int Months, int MaxLossStreak, decimal MaxDd, decimal MaxTradeMaeUsd,
        decimal WorstIntradayUsd, decimal NoBest5Days, decimal NoBest10Days, decimal Dev, decimal Test, decimal London, decimal NewYork, int Days);

    public static Metrics Measure(IReadOnlyList<AlphaTrade> taken, decimal pv)
    {
        var nets = taken.Select(t => t.Lt.Net1).ToList();
        decimal net = nets.Sum(), win = nets.Where(x => x > 0).Sum(), loss = -nets.Where(x => x < 0).Sum();
        decimal eq = 0, pk = 0, dd = 0; int streak = 0, maxStreak = 0;
        foreach (var x in nets) { eq += x; pk = Math.Max(pk, eq); dd = Math.Max(dd, pk - eq); streak = x < 0 ? streak + 1 : 0; maxStreak = Math.Max(maxStreak, streak); }
        var months = taken.GroupBy(t => t.Lt.Day[..7]).Select(g => g.Sum(t => t.Lt.Net1)).ToList();
        var byDay = taken.GroupBy(t => t.Lt.Day).Select(g => (Day: g.Key, Net: g.Sum(t => t.Lt.Net1))).OrderByDescending(x => x.Net).ToList();
        decimal NoBest(int n) => net - byDay.Take(n).Where(x => x.Net > 0).Sum(x => x.Net);
        // Intraday-Risiko getrennt vom realisierten DD: größte offene Gegenbewegung (MAE inkl. Kosten des Trades) und schlechtester Tagestiefpunkt
        // (realisiert bis zum Einstieg + offene Gegenbewegung des laufenden Trades).
        decimal maxMae = 0m, worstDay = 0m;
        foreach (var g in taken.GroupBy(t => t.Lt.Day))
        {
            decimal real = 0m;
            foreach (var t in g.OrderBy(t => t.Lt.EntryUtc))
            {
                decimal mae = t.MaePoints * pv + t.Lt.Fees1;
                maxMae = Math.Max(maxMae, mae);
                worstDay = Math.Min(worstDay, Math.Min(real - mae, real + t.Lt.Net1));
                real += t.Lt.Net1;
            }
        }
        bool Dev(AlphaTrade t) => string.CompareOrdinal(t.Lt.Day, Studies.TestFrom) < 0;
        return new Metrics(taken.Count, net, taken.Count == 0 ? 0 : Math.Round(net / taken.Count, 2), loss > 0 ? Math.Round(win / loss, 3) : null, months.Count(m => m > 0), months.Count,
            maxStreak, dd, maxMae, worstDay, NoBest(5), NoBest(10), taken.Where(Dev).Sum(t => t.Lt.Net1), taken.Where(t => !Dev(t)).Sum(t => t.Lt.Net1),
            taken.Where(t => t.Lt.Session == "London").Sum(t => t.Lt.Net1), taken.Where(t => t.Lt.Session == "NewYork").Sum(t => t.Lt.Net1), byDay.Count);
    }

    // ------------------------------------------------------------------ Referenzprüfung
    public sealed record RefCheck(string Name, string Expected, string Actual, bool Ok);

    private static List<RefCheck> Reference(AlphaRunner run, string home, Dictionary<(string, int, string), (List<PairDecision> Rows, List<AlphaTrade> Taken)> dec,
        Dictionary<(string, int, string), List<PairAccount>> acc)
    {
        var l = new List<RefCheck>();
        var v1 = run.Run(Studies.Base(run, "v1"), keepTrades: false);
        l.Add(new("V1 · 1 Tick · 0,50 USD/Seite", "142 / 3.849,50", $"{v1.Stats.Trades} / {E(v1.Stats.Net)}", v1.Stats.Trades == 142 && v1.Stats.Net == 3849.50m));
        foreach (var (slip, exp) in new[] { (1, 4386.00m), (2, 4232.00m) })
        {
            var tk = dec[("P0", slip, "base")].Taken;
            decimal net = tk.Sum(t => t.Lt.Net1);
            l.Add(new($"B/R0 (P0) · {slip} Tick(s)", $"172 / {E(exp)}", $"{tk.Count} / {E(net)}", tk.Count == 172 && net == exp));
            // Trade für Trade gegen den vor der Engine-Änderung exportierten, in Python unabhängig nachgerechneten Referenzbestand
            var refPath = Path.Combine(home, "export-staging", "reference", $"trades_br0_fee050_slip{slip}.csv");
            if (File.Exists(refPath))
            {
                var refRows = File.ReadLines(refPath).Skip(1).Select(x => x.Split(',')).Select(c =>
                    $"{c[0]}|{c[5]}|{c[6]}|{c[7]}|{c[8]}|{c[9]}|{c[10]}|{c[11]}|{decimal.Parse(c[12], Inv):0.00}|{decimal.Parse(c[13], Inv):0.00}").ToList();
                var mine = tk.Select(t => $"{t.Signal.Id}|{U(t.Lt.EntryUtc)}|{U(t.Lt.ExitUtc)}|{t.Lt.Entry:0.00}|{t.Lt.Stop:0.00}|{(t.Lt.Target is { } tg ? tg.ToString("0.00", Inv) : "")}|{t.Lt.Exit:0.00}|{t.Lt.ExitReason}|{t.Lt.Net1:0.00}|{t.Lt.Fees1:0.00}").ToList();
                int first = Enumerable.Range(0, Math.Max(refRows.Count, mine.Count)).FirstOrDefault(i => i >= refRows.Count || i >= mine.Count || refRows[i] != mine[i], -1);
                l.Add(new($"B/R0 (P0) · {slip} Tick(s) · Reihenfolge, Signal-ID, Zeiten, Preise, Grund, Stop, Ziel, Kosten, Netto je Trade = Referenzbestand 20261213",
                    $"{refRows.Count} identische Zeilen", first < 0 ? $"{mine.Count} identisch" : $"erste Abweichung an Position {first + 1}: Referenz {(first < refRows.Count ? refRows[first] : "–")} · Alpha {(first < mine.Count ? mine[first] : "–")}", first < 0 && refRows.Count == mine.Count));
            }
            else l.Add(new($"B/R0 (P0) · {slip} Tick(s) · Trade für Trade", "Referenzdatei vorhanden", "fehlt", false));
            // gegen die gespeicherten Kandidaten des Originallaufs e30 + Referenz-Tagessteuerung (Standardregeln)
            var cPath = Path.Combine(AlphaHome.Reference(home), "lucid-eval30-runs", "e30-20261210-192233", $"cands.{slip}.json");
            if (File.Exists(cPath))
            {
                var refC = JsonSerializer.Deserialize<Dictionary<string, List<LtTrade>>>(File.ReadAllText(cPath), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
                var all = refC.Values.SelectMany(x => x).ToList();
                var (rt, _) = LtDayControl.Continuous(run.Data.Days, AlphaRunner.ByDay(all), new LtControlRules(int.MaxValue, null, new Dictionary<string, decimal?>(), false, 0m));
                string K(LtTrade t) => $"{t.Kind}|{t.Day}|{U(t.EntryUtc)}|{t.Long}|{t.Entry:0.00}|{t.Stop:0.00}|{t.Exit:0.00}|{t.ExitReason}|{t.Net1:0.00}";
                bool same = rt.Select(K).SequenceEqual(tk.Select(t => K(t.Lt)));
                l.Add(new($"B/R0 (P0) · {slip} Tick(s) · gespeicherte Kandidaten e30 + Referenz-Tagesregel", $"{rt.Count} Trades in gleicher Reihenfolge", same ? $"{tk.Count} identisch" : "Abweichung", same));
            }
        }
        var a1 = acc[("P0", 1, "base")];
        int P(int h, bool fairOnly) => a1.Count(a => a.Horizon == h && (!fairOnly || a.Fair60) && a.Status == "passed");
        int N(int h, bool fairOnly) => a1.Count(a => a.Horizon == h && (!fairOnly || a.Fair60));
        l.Add(new("Konten P0 · Flex 50K · 3 MNQ · 1 Tick", "Tag 30: 15/165 · Tag 60: 81/165 · fair60 Tag 60: 59/129",
            $"Tag 30: {P(30, false)}/{N(30, false)} · Tag 60: {P(60, false)}/{N(60, false)} · fair60 Tag 60: {P(60, true)}/{N(60, true)}",
            P(30, false) == 15 && N(30, false) == 165 && P(60, false) == 81 && P(60, true) == 59 && N(60, true) == 129));
        return l;
    }

    // ------------------------------------------------------------------ Gesamtlauf
    public static int Run(AlphaRunner run, string home, string outDir, JsonSerializerOptions json)
    {
        var dec = new Dictionary<(string, int, string), (List<PairDecision> Rows, List<AlphaTrade> Taken)>();
        var acc = new Dictionary<(string, int, string), List<PairAccount>>();
        var met = new Dictionary<(string, int, string), Metrics>();
        var consistency = new List<string>();
        var startDetails = new Dictionary<string, List<StartDetail>>();
        foreach (var v in Variants) foreach (var slip in new[] { 1, 2 }) foreach (var (sk, drop) in Stresses)
        {
            var spec = Spec(run, v, slip, drop);
            var d = Decide(run, v, spec);
            dec[(v.Key, slip, sk)] = d;
            met[(v.Key, slip, sk)] = Measure(d.Taken, run.Instrument.PointValue);
            int engineTrades = run.Run(spec, keepTrades: false).Stats.Trades;
            if (engineTrades != d.Taken.Count) consistency.Add($"{v.Key}/{slip}/{sk}: Engine {engineTrades} vs. Entscheidungen {d.Taken.Count}");
            acc[(v.Key, slip, sk)] = Accounts(run, v, spec, sk, out var chk, out var det);
            if (sk == "base") startDetails[$"{v.Key}|{slip}"] = det;
            // Konsistenz: eigene Kontoschleife = AlphaLucid (Status je Start und Stichtag)
            foreach (var a in acc[(v.Key, slip, sk)])
            {
                var ca = chk.Accounts.First(x => x.Start == a.Start);
                string exp = ca.Status[a.Horizon.ToString(Inv)] switch { AlphaLucid.SPassed => "passed", AlphaLucid.SLost => "lost", AlphaLucid.SBlocked => "blocked", AlphaLucid.SOpen => "open", _ => "missing" };
                if (exp != a.Status) { consistency.Add($"{v.Key}/{slip}/{sk} {a.Start} Tag {a.Horizon}: {a.Status} vs. AlphaLucid {exp}"); break; }
            }
        }
        var refs = Reference(run, home, dec, acc);
        bool valid = refs.All(r => r.Ok) && consistency.Count == 0;
        Directory.CreateDirectory(outDir);
        Write(run, home, outDir, dec, acc, met, refs, consistency, valid, json);
        // Laufordner (privat, für das Dashboard): Entscheidungen, Konten, Kontodetails je Start (Trades der Evaluation, 3 MNQ)
        var runsDir = Path.Combine(AlphaHome.Runs(home), "ALPHA2-PAIR-01");
        foreach (var f in new[] { "decisions.csv", "accounts.csv", "summary.csv", "report.md" }) File.Copy(Path.Combine(outDir, f), Path.Combine(runsDir, f), true);
        File.WriteAllText(Path.Combine(runsDir, "starts.json"), JsonSerializer.Serialize(startDetails), new UTF8Encoding(false));
        foreach (var r in refs) Console.WriteLine($"[{(r.Ok ? "OK " : "ABW")}] {r.Name}: erwartet {r.Expected} · Alpha {r.Actual}");
        foreach (var c in consistency) Console.WriteLine($"[KONSISTENZ] {c}");
        Console.WriteLine(valid ? $"PAIR: Referenz exakt – Ergebnisse in {outDir}" : "PAIR: Referenz NICHT reproduziert – keine Rangliste.");
        return valid ? 0 : 1;
    }

    // ------------------------------------------------------------------ Vergleich gegen P0 und Ausgabe
    public sealed record Compare(int NewPass, int LostPass, List<string> NewStarts, List<string> LostStarts, int Added, decimal AddedNet, int Displaced, decimal DisplacedNet, List<string> DiffDays);

    public static Compare Versus(List<PairAccount> a, List<PairAccount> p0, List<AlphaTrade> t, List<AlphaTrade> t0, int h = 60)
    {
        var s0 = p0.Where(x => x.Fair60 && x.Horizon == h).ToDictionary(x => x.Start, x => x.Status);
        var s1 = a.Where(x => x.Fair60 && x.Horizon == h).ToDictionary(x => x.Start, x => x.Status);
        var nw = s1.Where(kv => kv.Value == "passed" && s0.GetValueOrDefault(kv.Key) != "passed").Select(kv => kv.Key).OrderBy(x => x).ToList();
        var lo = s0.Where(kv => kv.Value == "passed" && s1.GetValueOrDefault(kv.Key) != "passed").Select(kv => kv.Key).OrderBy(x => x).ToList();
        var ids0 = t0.Select(x => x.Signal.Id).ToHashSet(); var ids = t.Select(x => x.Signal.Id).ToHashSet();
        var add = t.Where(x => !ids0.Contains(x.Signal.Id)).ToList(); var disp = t0.Where(x => !ids.Contains(x.Signal.Id)).ToList();
        var days = add.Concat(disp).Select(x => x.Lt.Day).Distinct().OrderBy(x => x).ToList();
        return new Compare(nw.Count, lo.Count, nw, lo, add.Count, add.Sum(x => x.Lt.Net1), disp.Count, disp.Sum(x => x.Lt.Net1), days);
    }

    private static void Write(AlphaRunner run, string home, string outDir, Dictionary<(string, int, string), (List<PairDecision> Rows, List<AlphaTrade> Taken)> dec,
        Dictionary<(string, int, string), List<PairAccount>> acc, Dictionary<(string, int, string), Metrics> met, List<RefCheck> refs, List<string> consistency, bool valid,
        JsonSerializerOptions json)
    {
        // decisions.csv (Basisdaten, je Variante und Kostenstufe)
        var sb = new StringBuilder("variant,slip,signal_id,day,session,kind,side,decision,reason,blocking_signal_id,entry_utc,exit_utc,entry,stop,target,exit,exit_reason,net_usd_1c\n");
        foreach (var v in Variants) foreach (var slip in new[] { 1, 2 })
            foreach (var r in dec[(v.Key, slip, "base")].Rows)
            {
                var t = r.Trade?.Lt;
                sb.Append(string.Join(",", r.Variant, r.Slip, r.SignalId, r.Day, r.Session, r.Kind, r.Side, r.Decision, r.Reason, r.BlockingId?.ToString(Inv) ?? "",
                    t is null ? "" : U(t.EntryUtc), t is null ? "" : U(t.ExitUtc), F(t?.Entry), F(t?.Stop), F(t?.Target), F(t?.Exit), t?.ExitReason ?? "", F(t?.Net1))).Append('\n');
            }
        File.WriteAllText(Path.Combine(outDir, "decisions.csv"), sb.ToString(), new UTF8Encoding(false));

        sb = new StringBuilder("variant,slip,stress,start,horizon,fair60,status,pass_day,net_usd,best_day_usd,remaining_buffer_usd\n");
        foreach (var kv in acc.OrderBy(k => k.Key.Item1).ThenBy(k => k.Key.Item2).ThenBy(k => Array.FindIndex(Stresses, s => s.Key == k.Key.Item3)))
            foreach (var a in kv.Value.OrderBy(a => a.Start, StringComparer.Ordinal).ThenBy(a => a.Horizon))
                sb.Append(string.Join(",", a.Variant, a.Slip, a.Stress, a.Start, a.Horizon, a.Fair60 ? "1" : "0", a.Status, a.PassDay ?? "", F(a.Net), F(a.BestDay), F(a.Buffer))).Append('\n');
        File.WriteAllText(Path.Combine(outDir, "accounts.csv"), sb.ToString(), new UTF8Encoding(false));

        // summary.csv
        var hdr = new List<string> { "variant", "slip", "stress", "trades", "net_usd", "avg_usd", "pf", "positive_months", "months", "max_loss_streak", "max_dd_usd", "max_trade_mae_usd",
            "worst_intraday_usd", "net_no_best5_days", "net_no_best10_days", "net_until_aug", "net_from_sep", "net_london", "net_newyork", "trade_days" };
        foreach (var h in Horizons) hdr.AddRange(new[] { $"fair_pass_d{h}", $"fair_lost_d{h}", $"fair_blocked_d{h}", $"fair_open_d{h}", $"all_pass_d{h}", $"all_missing_d{h}" });
        hdr.AddRange(new[] { "fair_n", "all_n", "new_pass_d60_vs_p0", "lost_pass_d60_vs_p0", "added_trades_vs_p0", "added_net_vs_p0", "displaced_trades_vs_p0", "displaced_net_vs_p0", "diff_market_days_vs_p0" });
        sb = new StringBuilder(string.Join(",", hdr) + "\n");
        var cmp = new Dictionary<(string, int, string), Compare>();
        foreach (var v in Variants) foreach (var slip in new[] { 1, 2 }) foreach (var (sk, _) in Stresses)
        {
            var k = (v.Key, slip, sk); var m = met[k]; var a = acc[k];
            var c = Versus(a, acc[("P0", slip, sk)], dec[k].Taken, dec[("P0", slip, sk)].Taken); cmp[k] = c;
            var cells = new List<string> { v.Key, slip.ToString(Inv), sk, m.Trades.ToString(Inv), F(m.Net), F(m.Avg), m.Pf?.ToString("0.000", Inv) ?? "", m.PosMonths.ToString(Inv), m.Months.ToString(Inv),
                m.MaxLossStreak.ToString(Inv), F(m.MaxDd), F(m.MaxTradeMaeUsd), F(m.WorstIntradayUsd), F(m.NoBest5Days), F(m.NoBest10Days), F(m.Dev), F(m.Test), F(m.London), F(m.NewYork), m.Days.ToString(Inv) };
            foreach (var h in Horizons)
            {
                var fa = a.Where(x => x.Horizon == h && x.Fair60).ToList(); var al = a.Where(x => x.Horizon == h).ToList();
                cells.AddRange(new[] { fa.Count(x => x.Status == "passed"), fa.Count(x => x.Status == "lost"), fa.Count(x => x.Status == "blocked"), fa.Count(x => x.Status == "open"),
                    al.Count(x => x.Status == "passed"), al.Count(x => x.Status == "missing") }.Select(x => x.ToString(Inv)));
            }
            cells.AddRange(new[] { a.Count(x => x.Horizon == 60 && x.Fair60).ToString(Inv), a.Count(x => x.Horizon == 60).ToString(Inv), c.NewPass.ToString(Inv), c.LostPass.ToString(Inv),
                c.Added.ToString(Inv), F(c.AddedNet), c.Displaced.ToString(Inv), F(c.DisplacedNet), c.DiffDays.Count.ToString(Inv) });
            sb.Append(string.Join(",", cells)).Append('\n');
        }
        File.WriteAllText(Path.Combine(outDir, "summary.csv"), sb.ToString(), new UTF8Encoding(false));

        // Entscheidung je Variante (Registerregel)
        int FP(string v, int s, string st, string what = "passed") => acc[(v, s, st)].Count(x => x.Horizon == 60 && x.Fair60 && x.Status == what);
        var verdicts = new List<object>(); var verdictText = new List<string>();
        foreach (var v in Variants.Skip(1))
        {
            var conds = new List<(string, bool, string)>
            {
                ("mehr bestandene fair60-Starts als P0 bei 1 Tick", FP(v.Key, 1, "base") > FP("P0", 1, "base"), $"{FP(v.Key, 1, "base")} vs. {FP("P0", 1, "base")}"),
                ("mehr bestandene fair60-Starts als P0 bei 2 Ticks", FP(v.Key, 2, "base") > FP("P0", 2, "base"), $"{FP(v.Key, 2, "base")} vs. {FP("P0", 2, "base")}"),
                ("verlorene fair60-Starts nicht mehr (1 und 2 Ticks)", FP(v.Key, 1, "base", "lost") <= FP("P0", 1, "base", "lost") && FP(v.Key, 2, "base", "lost") <= FP("P0", 2, "base", "lost"),
                    $"{FP(v.Key, 1, "base", "lost")}/{FP(v.Key, 2, "base", "lost")} vs. {FP("P0", 1, "base", "lost")}/{FP("P0", 2, "base", "lost")}"),
                ("risikoblockierte fair60-Starts nicht mehr (1 und 2 Ticks)", FP(v.Key, 1, "base", "blocked") <= FP("P0", 1, "base", "blocked") && FP(v.Key, 2, "base", "blocked") <= FP("P0", 2, "base", "blocked"),
                    $"{FP(v.Key, 1, "base", "blocked")}/{FP(v.Key, 2, "base", "blocked")} vs. {FP("P0", 1, "base", "blocked")}/{FP("P0", 2, "base", "blocked")}"),
                ("Netto > 0 bei 1 und 2 Ticks", met[(v.Key, 1, "base")].Net > 0 && met[(v.Key, 2, "base")].Net > 0, $"{E(met[(v.Key, 1, "base")].Net)} / {E(met[(v.Key, 2, "base")].Net)}"),
                ("Vorteil bleibt ohne 13.11. (2 Ticks)", FP(v.Key, 2, "drop_nov13") > FP("P0", 2, "drop_nov13"), $"{FP(v.Key, 2, "drop_nov13")} vs. {FP("P0", 2, "drop_nov13")}"),
                ("Vorteil bleibt im Dreitagesstress (2 Ticks)", FP(v.Key, 2, "drop_three") > FP("P0", 2, "drop_three"), $"{FP(v.Key, 2, "drop_three")} vs. {FP("P0", 2, "drop_three")}"),
            };
            var c2 = cmp[(v.Key, 2, "base")];
            bool all = conds.All(c => c.Item2);
            // Registerregel „≤ 3 Starts / ≤ 3 Markttage → unklar“: strenge Lesart = kleinster Vorsprung über BEIDE Kostenstufen (der Vorteil wird bei 1 und 2 Ticks verlangt);
            // die Lesart „nur Primärvergleich 2 Ticks“ wird zusätzlich ausgewiesen (Klarstellung im Register v1.1, strengere Lesart gilt).
            int edge1 = FP(v.Key, 1, "base") - FP("P0", 1, "base"), edge2 = FP(v.Key, 2, "base") - FP("P0", 2, "base");
            // Markttage, die den Unterschied an Bestehen tragen: verschiedene Bestehenstage der neu bestandenen Starts (Variante) und der entfallenen (P0).
            var passNew = c2.NewStarts.Select(s => acc[(v.Key, 2, "base")].First(a => a.Start == s && a.Horizon == 60).PassDay).Distinct().Count();
            var passLost = c2.LostStarts.Select(s => acc[("P0", 2, "base")].First(a => a.Start == s && a.Horizon == 60).PassDay).Distinct().Count();
            bool smallStrict = c2.DiffDays.Count <= 3 || Math.Min(edge1, edge2) <= 3 || passNew <= 3;
            bool smallPrimary = c2.DiffDays.Count <= 3 || edge2 <= 3;
            string verdict = !all ? "verworfen" : smallStrict ? "unklar" : "Beobachtungskandidat";
            string verdictPrimary = !all ? "verworfen" : smallPrimary ? "unklar" : "Beobachtungskandidat";
            bool identical = dec[(v.Key, 1, "base")].Taken.Select(t => t.Signal.Id).SequenceEqual(dec[("P0", 1, "base")].Taken.Select(t => t.Signal.Id))
                             && dec[(v.Key, 2, "base")].Taken.Select(t => t.Signal.Id).SequenceEqual(dec[("P0", 2, "base")].Taken.Select(t => t.Signal.Id));
            verdicts.Add(new { variant = v.Key, text = v.Text, exploratory = v.Exploratory, verdict, verdictPrimaryOnly = verdictPrimary, edge1, edge2, passDaysNew = passNew, passDaysLost = passLost,
                identicalToP0 = identical, diffDays = c2.DiffDays, newPass = c2.NewStarts, lostPass = c2.LostStarts,
                conditions = conds.Select(c => new { name = c.Item1, ok = c.Item2, detail = c.Item3 }).ToList() });
            verdictText.Add($"| {v.Key} | {v.Text}{(v.Exploratory ? " (explorativ)" : "")} | {(identical ? "identisch mit P0" : $"{c2.DiffDays.Count} Markttage mit anderen Trades")} | " +
                $"{FP(v.Key, 2, "base")} / {FP(v.Key, 1, "base")} | +{c2.NewPass} / −{c2.LostPass} (Bestehenstage {passNew} / {passLost}) | **{verdict}**" +
                $"{(all ? (verdict != verdictPrimary ? $" (nur Primärlesart: {verdictPrimary}; Vorsprung 1 Tick {edge1:+0;-0;0}, 2 Ticks {edge2:+0;-0;0})" : "") : ": " + string.Join("; ", conds.Where(c => !c.Item2).Select(c => c.Item1)))} |");
        }

        // Identische Varianten (Basisdaten)
        var ident = new List<string>();
        foreach (var slip in new[] { 1, 2 })
            foreach (var g in Variants.GroupBy(v => string.Join(";", dec[(v.Key, slip, "base")].Taken.Select(t => t.Signal.Id))).Where(g => g.Count() > 1))
                ident.Add($"{slip} Tick(s): {string.Join(" = ", g.Select(v => v.Key))} (identische Trades)");

        // Kontrollfall 13.11. und betroffene Tage
        var nov = new StringBuilder();
        foreach (var v in Variants)
            foreach (var r in dec[(v.Key, 1, "base")].Rows.Where(r => r.Day == "2026-11-13"))
                nov.Append($"| {v.Key} | #{r.SignalId} {r.Kind} {r.Session} {r.Side} | Entscheidung {r.DecidedUtc[11..16]} UTC | {r.Decision}{(r.Reason == "" ? "" : $" ({r.Reason}{(r.BlockingId is { } b ? $", gesperrt durch #{b}" : "")})")} | " +
                           $"{(r.Trade is { } t ? $"{U(t.Lt.EntryUtc)[11..16]}–{U(t.Lt.ExitUtc)[11..16]} UTC · {t.Lt.ExitReason} · {E(t.Lt.Net1)} USD" : "–")} |\n");
        var affected = Variants.Skip(1).ToDictionary(v => v.Key, v => new[] { 1, 2 }.ToDictionary(s => s, s => cmp[(v.Key, s, "base")].DiffDays));
        var t0 = dec[("P0", 1, "base")].Taken.Select(t => t.Signal.Id).ToHashSet();
        var t1 = dec[("P1", 1, "base")].Taken.Select(t => t.Signal.Id).ToHashSet(); var t2 = dec[("P2", 1, "base")].Taken.Select(t => t.Signal.Id).ToHashSet();
        var union = t1.Union(t2).ToHashSet();
        var onlySplit = union.Except(t0).OrderBy(x => x).ToList(); var onlyP0 = t0.Except(union).OrderBy(x => x).ToList();

        // manifest + JSON-Ergebnis
        var manifest = new
        {
            id = "ALPHA2-PAIR-01", team = "CLAUDE", rule_version = RuleVersion, created_utc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), data_version = run.Data.Version,
            export = "20261213", repro_commit = "0686e527", engine = AlphaHash.EngineVersion, signals = AlphaSignals.Version, seed = Seed, valid,
            costs = new { tick_points = run.Instrument.TickSize, usd_per_point = run.Instrument.PointValue, fee_per_side_usd = run.Instrument.LucidFeePerSide, slip_ticks = new[] { 1, 2 } },
            account = new { product = "LucidFlex 50K (lucidflex-50k.json, wie Referenz E60)", contracts = 3, open_loss = "OpenSure", consistency = "C0", payout = "P0", dll = 1200, horizons = Horizons },
            stress = Stresses.ToDictionary(s => s.Key, s => s.Days ?? new List<string>()),
            limitations = new[]
            {
                "1m-Kerzen + 1m-Footprint; Reihenfolge innerhalb der Minute unbekannt (Stop vor Ziel bei Mehrdeutigkeit); keine Intrabar-Ticks abgeleitet.",
                "Alle 448 Sessions sind mehrfach verwendete Forschungshistorie; kein Holdout.",
                "Überlappende Kontostarts sind keine unabhängigen Versuche.",
                "Datenende 24.11.2026 (NY bis 18.11.); Stichtage nach der Beobachtungsgrenze = missing.",
                "P3–P5 explorativ (nach Sichtung von Signal 176 entstanden).",
            },
        };
        File.WriteAllText(Path.Combine(outDir, "manifest.json"), JsonSerializer.Serialize(manifest, json), new UTF8Encoding(false));
        var result = new
        {
            manifest, refs, consistency, verdicts, identical = ident, onlySplit, onlyP0,
            affectedDays = affected,
            counts = acc.Select(kv => new { variant = kv.Key.Item1, slip = kv.Key.Item2, stress = kv.Key.Item3,
                h = Horizons.ToDictionary(h => h.ToString(Inv), h => new[] { true, false }.ToDictionary(f => f ? "fair60" : "all", f =>
                {
                    var l = kv.Value.Where(a => a.Horizon == h && (!f || a.Fair60)).ToList();
                    return new { n = l.Count, passed = l.Count(a => a.Status == "passed"), lost = l.Count(a => a.Status == "lost"), blocked = l.Count(a => a.Status == "blocked"),
                        open = l.Count(a => a.Status == "open"), missing = l.Count(a => a.Status == "missing") };
                })) }).ToList(),
            cases = Variants.SelectMany(v => new[] { 1, 2 }.SelectMany(sl => dec[(v.Key, sl, "base")].Rows.Where(r => r.Day == "2026-11-13" || r.Day == "2026-10-21" && r.Kind == "OIP-P")
                .Select(r => new { variant = v.Key, slip = sl, r.SignalId, r.Day, r.Session, r.Kind, r.Side, r.Decision, r.Reason, r.BlockingId, decided = r.DecidedUtc,
                    entryUtc = r.Trade is null ? null : U(r.Trade.Lt.EntryUtc), exitUtc = r.Trade is null ? null : U(r.Trade.Lt.ExitUtc), net1 = r.Trade?.Lt.Net1, exitReason = r.Trade?.Lt.ExitReason, lockText = r.Detail })))
                .ToList(),
            metrics = met.Select(kv => new { variant = kv.Key.Item1, slip = kv.Key.Item2, stress = kv.Key.Item3, m = kv.Value }).ToList(),
            compare = cmp.Select(kv => new { variant = kv.Key.Item1, slip = kv.Key.Item2, stress = kv.Key.Item3, c = kv.Value }).ToList(),
        };
        var runsDir = Path.Combine(AlphaHome.Runs(home), "ALPHA2-PAIR-01"); Directory.CreateDirectory(runsDir);
        File.WriteAllText(Path.Combine(runsDir, "result.json"), JsonSerializer.Serialize(result, json), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "result.json"), JsonSerializer.Serialize(result, json), new UTF8Encoding(false));

        // report.md (Zahlen aus diesem Lauf)
        var rp = new StringBuilder();
        rp.Append($"# ALPHA2-PAIR-01 · Team CLAUDE · Bericht\n\nRegel {RuleVersion} · Datenversion {run.Data.Version} · Seed {Seed} · Engine {AlphaHash.EngineVersion} · erstellt {manifest.created_utc}\n\n");
        rp.Append(valid ? "**Referenz exakt reproduziert – Vergleich gültig.**\n\n" : "**REFERENZ NICHT REPRODUZIERT – keine Rangliste gültig.**\n\n");
        rp.Append("## Referenzprüfung\n\n| Prüfung | erwartet | Ergebnis | ok |\n|---|---|---|---|\n");
        foreach (var r in refs) rp.Append($"| {r.Name} | {r.Expected} | {r.Actual} | {(r.Ok ? "✔" : "✘")} |\n");
        if (consistency.Count > 0) rp.Append("\nKonsistenzfehler: " + string.Join("; ", consistency) + "\n");
        rp.Append("\n## Entscheidung je Variante (primär fair60 Tag 60, 2 Ticks; Kontrolle 1 Tick)\n\n| Variante | Regel | Unterschied | bestanden fair60 2T / 1T | neu / entfallen (2T) | Urteil |\n|---|---|---|---|---|---|\n");
        rp.Append($"| P0 | {Variants[0].Text} | – | {FP("P0", 2, "base")} / {FP("P0", 1, "base")} | – | Referenz |\n");
        foreach (var l in verdictText) rp.Append(l).Append('\n');
        rp.Append("\n## Identische Varianten\n\n").Append(ident.Count == 0 ? "keine" : string.Join("\n", ident.Select(x => "- " + x))).Append('\n');
        rp.Append("\n## Kontrollfall 13.11.2026 (1 Tick)\n\n| Variante | Signal | Entscheidungszeit | Entscheidung | Trade |\n|---|---|---|---|---|\n").Append(nov);
        rp.Append($"\nGetrennte Richtungskonten (P1 ∪ P2) enthalten Signale, die P0 nicht nimmt: {string.Join(", ", onlySplit.Select(x => "#" + x))}; P0 nimmt Signale, die in keinem Richtungskonto vorkommen: {(onlyP0.Count == 0 ? "keine" : string.Join(", ", onlyP0.Select(x => "#" + x)))}. " +
                  $"Daher {t1.Count} + {t2.Count} = {t1.Count + t2.Count} statt {t0.Count} Trades.\n");
        rp.Append("\n## Alle Tage mit OIP-P-Tagessperre in P0 (Grund v1_day) und Verhalten in P3–P5 (1 Tick)\n\n| Tag | Signal | gesperrt durch | P3 | P4 | P5 |\n|---|---|---|---|---|---|\n");
        foreach (var r in dec[("P0", 1, "base")].Rows.Where(r => r.Reason == "v1_day"))
        {
            string Of(string k) { var x = dec[(k, 1, "base")].Rows.First(y => y.SignalId == r.SignalId); return x.Decision == "taken" ? $"genommen {U(x.Trade!.Lt.EntryUtc)[11..16]} UTC, {E(x.Trade.Lt.Net1)} USD" : $"abgelehnt ({x.Reason})"; }
            var b = dec[("P0", 1, "base")].Rows.First(y => y.SignalId == r.BlockingId);
            rp.Append($"| {r.Day} | #{r.SignalId} {r.Kind} {r.Session} {r.Side}, Entscheidung {r.DecidedUtc[11..16]} UTC | #{b.SignalId} {b.Kind} {b.Session} {b.Side} {U(b.Trade!.Lt.EntryUtc)[11..16]}–{U(b.Trade.Lt.ExitUtc)[11..16]} UTC | {Of("P3")} | {Of("P4")} | {Of("P5")} |\n");
        }
        rp.Append("\nDie Tagesregel greift nur nach einem tatsächlich ausgeführten V1; eine noch offene Position sperrt davon unabhängig (Grund busy, in allen Varianten). Ausstieg und neuer Einstieg in derselben Minute sind wie in der Referenz erlaubt.\n");
        rp.Append("\n## Betroffene Markttage je Variante (gegenüber P0)\n\n");
        foreach (var (k, m) in affected) rp.Append($"- {k}: 1 Tick {string.Join(", ", m[1])} · 2 Ticks {string.Join(", ", m[2])}\n");
        rp.Append("\n## Kennzahlen (1 MNQ)\n\n| Variante | Ticks | Daten | Trades | Netto | Ø | PF | pos. Monate | Verlustserie | MaxDD | max. offen/Trade | schlechtester Tag intraday | ohne beste 5 / 10 Tage | bis Aug / ab Sep | London / NY |\n|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|\n");
        foreach (var kv in met.OrderBy(k => k.Key.Item1).ThenBy(k => k.Key.Item2).ThenBy(k => Array.FindIndex(Stresses, s => s.Key == k.Key.Item3)))
        {
            var m = kv.Value;
            rp.Append($"| {kv.Key.Item1} | {kv.Key.Item2} | {kv.Key.Item3} | {m.Trades} | {E(m.Net)} | {E(m.Avg)} | {m.Pf?.ToString("0.00", De)} | {m.PosMonths}/{m.Months} | {m.MaxLossStreak} | {E(m.MaxDd)} | {E(m.MaxTradeMaeUsd)} | {E(m.WorstIntradayUsd)} | {E(m.NoBest5Days)} / {E(m.NoBest10Days)} | {E(m.Dev)} / {E(m.Test)} | {E(m.London)} / {E(m.NewYork)} |\n");
        }
        rp.Append("\n## Konten (Flex 50K, 3 MNQ) – bestanden / verloren / risikoblockiert / offen, fair60 (129) und alle (165)\n\n| Variante | Ticks | Daten | " + string.Join(" | ", Horizons.Select(h => $"Tag {h} fair60")) + " | Tag 60 alle (fehlend) |\n|---|---|---|" + string.Concat(Horizons.Select(_ => "---|")) + "---|\n");
        foreach (var kv in acc.OrderBy(k => k.Key.Item1).ThenBy(k => k.Key.Item2).ThenBy(k => Array.FindIndex(Stresses, s => s.Key == k.Key.Item3)))
        {
            var a = kv.Value;
            rp.Append($"| {kv.Key.Item1} | {kv.Key.Item2} | {kv.Key.Item3} | ");
            foreach (var h in Horizons) { var f = a.Where(x => x.Horizon == h && x.Fair60).ToList(); rp.Append($"{f.Count(x => x.Status == "passed")}/{f.Count(x => x.Status == "lost")}/{f.Count(x => x.Status == "blocked")}/{f.Count(x => x.Status == "open")} | "); }
            var al = a.Where(x => x.Horizon == 60).ToList();
            rp.Append($"{al.Count(x => x.Status == "passed")}/{al.Count} ({al.Count(x => x.Status == "missing")}) |\n");
        }
        rp.Append("\n## Vergleich je Start gegen P0 (fair60, Tag 60)\n\n| Variante | Ticks | Daten | neu bestanden | vorher bestanden, jetzt verfehlt | zusätzliche Trades (Netto) | verdrängte Trades (Netto) | unterschiedliche Markttage |\n|---|---|---|---|---|---|---|---|\n");
        foreach (var kv in cmp.Where(k => k.Key.Item1 != "P0").OrderBy(k => k.Key.Item1).ThenBy(k => k.Key.Item2).ThenBy(k => Array.FindIndex(Stresses, s => s.Key == k.Key.Item3)))
        {
            var c = kv.Value;
            rp.Append($"| {kv.Key.Item1} | {kv.Key.Item2} | {kv.Key.Item3} | {c.NewPass}{(c.NewStarts.Count > 0 ? " (" + string.Join(", ", c.NewStarts.Take(6)) + (c.NewStarts.Count > 6 ? " …" : "") + ")" : "")} | {c.LostPass}{(c.LostStarts.Count > 0 ? " (" + string.Join(", ", c.LostStarts.Take(6)) + (c.LostStarts.Count > 6 ? " …" : "") + ")" : "")} | {c.Added} ({E(c.AddedNet)}) | {c.Displaced} ({E(c.DisplacedNet)}) | {c.DiffDays.Count} |\n");
        }
        rp.Append("\n## Einschränkungen\n\n").Append(string.Join("\n", manifest.limitations.Select(x => "- " + x))).Append('\n');
        File.WriteAllText(Path.Combine(outDir, "report.md"), rp.ToString(), new UTF8Encoding(false));
    }

    /// <summary>SHA-256 je Datei (relativer Pfad, „/“), sortiert – aus dem tatsächlich vorhandenen Bestand.</summary>
    public static void Checksums(string dir)
    {
        var lines = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Where(f => Path.GetFileName(f) != "checksums.sha256")
            .Select(f => (Rel: Path.GetRelativePath(dir, f).Replace('\\', '/'), F: f)).OrderBy(x => x.Rel, StringComparer.Ordinal)
            .Select(x => $"{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(x.F))).ToLowerInvariant()}  {x.Rel}");
        File.WriteAllText(Path.Combine(dir, "checksums.sha256"), string.Join("\n", lines) + "\n", new UTF8Encoding(false));
    }
}
