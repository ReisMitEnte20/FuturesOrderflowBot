using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.DevDashboard.Services.Research;

// Funded-Cashflow (docs/LUCID_CASHFLOW_REGISTER.md, config/propfirms/lucid-cashflow.json): EIN Funded-Konto je Start, Entnahmevarianten A/B/C,
// LucidFlex (zwei Lesarten der 2. Auszahlung) und LucidPro auf denselben historischen Funded-Starttagen. B/R0 unverändert. Nur Simulation.

public sealed record CfVariant(string Key, string Label, string Payout, decimal? BufferFlex, decimal? BufferPro, string Rule);
public sealed record CfInterp(string Key, string Base, string Rule);
public sealed record CfSet(string Key, string Rule);
public sealed record CashflowConfig(string Id, string FrozenAt, string FreezeUtc, string Note, string SourceRun, string FundedStartsFrom, string Model, int[] SlipTicks,
    int[] Horizons, int ReceiptBusinessDays, List<CfVariant> Variants, List<CfInterp> FlexInterpretations, List<CfSet> StartSets, string RulesCheckedUtc, string RulesNote);

/// <summary>Ein Funded-Konto. Weight = Anzahl Eval-Starts des Geldlaufs, die an diesem Tag Funded wurden (nur Startmenge „geldlauf“).</summary>
public sealed record CfAcc(string FundedStart, int Weight, string ObsLimit, string? LostDay, string? LiveDay, List<MoneyPayout> Payouts, Dictionary<string, MoneyCut> Cuts,
    Dictionary<string, int> AliveDays, decimal EndBalance);

public sealed record CfRow(string Plan, string Interp, string Variant, int Slip, string Set, int H, int Starts, int Known, int Unknown, int Lost, int Alive, int NoPay,
    int Req1, int Req2, int Req3, int Req4, int LostAfterFirst, decimal Sum, decimal Median, decimal P25, decimal P75, decimal Mean,
    int WKnown, decimal WMean, int WLost, decimal? Buf1Med, decimal? Buf1Min, decimal? Buf2Med, decimal? Buf2Min, decimal? Buf3Med, decimal? Buf3Min, decimal MeanAliveDays);

public sealed record CfAnswer(string Question, string Set, string Plan, string Interp, int Slip, string Answer);

public sealed record CashflowRun(string RunId, string CreatedUtc, CashflowConfig Config, string StrategyVersion, Dictionary<string, string> Fingerprint,
    List<string> PrimaryStarts, Dictionary<string, int> Weights, int AllDays, string FirstDay, string LastDay, List<CfRow> Rows, Dictionary<string, List<CfAcc>> Accounts,
    List<CfAnswer> Answers, List<string> Notes, List<L21Check> Checks, double Seconds);

public sealed record CashflowRunSummary(string RunId, string CreatedUtc, string Headline);

public sealed partial class OrderflowV2Service
{
    private string CashflowDir => Path.Combine(Path.GetDirectoryName(_outDir)!, "lucid-cashflow-runs");
    private static bool ValidCashflowId(string id) => id.StartsWith("cfl-", StringComparison.Ordinal) && id.All(c => char.IsLetterOrDigit(c) || c == '-');

    public async Task<CashflowRun> RunCashflowAsync(CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein V2-/Lucid-Lauf.");
        try { return await Task.Run(() => RunCashflowCore(ct), ct); }
        finally { _one.Release(); }
    }

    public CashflowRun? GetCashflow(string id)
    {
        if (!ValidCashflowId(id)) return null;
        var p = Path.Combine(CashflowDir, id, "summary.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<CashflowRun>(File.ReadAllText(p), Json) : null;
    }

    public IReadOnlyList<CashflowRunSummary> ListCashflow() => !Directory.Exists(CashflowDir) ? Array.Empty<CashflowRunSummary>()
        : Directory.EnumerateDirectories(CashflowDir).Select(Path.GetFileName).Where(n => n is not null && ValidCashflowId(n)).OrderByDescending(n => n, StringComparer.Ordinal)
            .Select(n => new CashflowRunSummary(n!, n!.Substring(4), "Funded-Cashflow A/B/C · Flex + Pro")).ToList();

    /// <summary>Kennzahlen je Stichtag. Gezählt wird nur, was bis zum Stichtag bekannt ist; unbekannt ≠ 0.</summary>
    public static CfRow CashflowRow(string plan, string interp, string variant, int slip, string set, int h, IReadOnlyList<CfAcc> accs)
    {
        string hk = h.ToString(Inv);
        var known = accs.Where(a => a.Cuts[hk].Known).ToList();
        var vals = known.Select(a => a.Cuts[hk].Received).OrderBy(v => v).ToList();
        DateTime cut(CfAcc a) => D(a.FundedStart).AddDays(h - 1);
        List<MoneyPayout> Req(CfAcc a) => a.Payouts.Where(p => D(p.Request) <= cut(a)).ToList();
        int lost = known.Count(a => a.Cuts[hk].State == MLost);
        int lostAfter = known.Count(a => a.Cuts[hk].State == MLost && a.LostDay is { } l && a.Payouts.Any(p => D(p.Request) < D(l) || p.Request == l));
        (decimal?, decimal?) Buf(int no)
        {
            var b = known.SelectMany(a => Req(a).Where(p => p.No == no)).Select(p => p.BufferAfter).OrderBy(x => x).ToList();
            return b.Count == 0 ? (null, null) : (Quantile(b, 0.5m), b[0]);
        }
        var (b1m, b1n) = Buf(1); var (b2m, b2n) = Buf(2); var (b3m, b3n) = Buf(3);
        int wKnown = known.Sum(a => a.Weight);
        decimal wMean = wKnown > 0 ? Math.Round(known.Sum(a => a.Weight * a.Cuts[hk].Received) / wKnown, 2) : 0m;
        return new CfRow(plan, interp, variant, slip, set, h, accs.Count, known.Count, accs.Count - known.Count, lost, known.Count - lost,
            known.Count(a => a.Cuts[hk].Received == 0),
            known.Count(a => Req(a).Count >= 1), known.Count(a => Req(a).Count >= 2), known.Count(a => Req(a).Count >= 3), known.Count(a => Req(a).Count >= 4),
            lostAfter, vals.Sum(), Quantile(vals, 0.5m), Quantile(vals, 0.25m), Quantile(vals, 0.75m), vals.Count > 0 ? Math.Round(vals.Average(), 2) : 0m,
            wKnown, wMean, known.Where(a => a.Cuts[hk].State == MLost).Sum(a => a.Weight), b1m, b1n, b2m, b2n, b3m, b3n,
            known.Count > 0 ? Math.Round((decimal)known.Average(a => a.AliveDays[hk]), 1) : 0m);
    }

    private CashflowRun RunCashflowCore(CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var cf = JsonSerializer.Deserialize<CashflowConfig>(File.ReadAllText(Path.Combine(RepoRoot, "config", "propfirms", "lucid-cashflow.json")), CfgJson)
            ?? throw new InvalidOperationException("lucid-cashflow.json leer.");
        var e60 = GetE60(cf.SourceRun) ?? throw new InvalidOperationException($"Quelllauf {cf.SourceRun} fehlt.");
        var src = GetE30(e60.SourceRun) ?? throw new InvalidOperationException($"Eval30-Lauf {e60.SourceRun} fehlt.");
        var money = GetMoney(cf.FundedStartsFrom) ?? throw new InvalidOperationException($"Geldlauf {cf.FundedStartsFrom} fehlt.");
        var e30 = src.Config;
        decimal tick = src.TickSize, pv = src.PointValue, fee = e30.FeePerSideUsd, plannedCost = 2m * fee + 2m * e30.PlannedSlipTicks * tick * pv;
        var days = Sessions("MNQ").Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        var gaps = e30.DataGaps.Select(g => g.Day).Distinct().Select(D).ToList();
        DateTime lastD = D(days[^1]);
        var model = e60.Models.First(m => m.Key == cf.Model);
        var profiles = new Dictionary<string, PropFirmProfile>
        {
            ["Flex"] = PropFirmProfile.Load(Path.Combine(RepoRoot, "config", "propfirms", "lucidflex-50k.json")),
            ["Pro"] = PropFirmProfile.Load(Path.Combine(RepoRoot, "config", "propfirms", "lucidpro-50k.json")),
        };
        // Startmengen
        var weights = money.Accounts[$"{cf.Model}|1|base"].Where(a => a.FundedStart is not null).GroupBy(a => a.FundedStart!)
            .ToDictionary(g => g.Key, g => g.Count());
        var primary = weights.Keys.Where(days.Contains).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var sets = new Dictionary<string, List<string>> { ["geldlauf"] = primary, ["jeder-tag"] = days.ToList() };
        var srcDir = Path.Combine(E60Dir, cf.SourceRun);
        var cands = cf.SlipTicks.ToDictionary(s => s, s => JsonSerializer.Deserialize<Dictionary<string, List<LtTrade>>>(File.ReadAllText(Path.Combine(srcDir, $"cands.{s}.json")), Json)!);
        var md = new E30ModelDef("M", model.Kinds.Contains("OIP-P") ? "B" : "A", "R0", 3, 0m);

        var rows = new List<CfRow>();
        var keep = new Dictionary<string, List<CfAcc>>();
        var combos = new List<(string Plan, string Interp, string Base)> { ("Pro", "-", "total") };
        combos.InsertRange(0, cf.FlexInterpretations.Select(i => ("Flex", i.Key, i.Base)));
        foreach (int slip in cf.SlipTicks)
        {
            var by = model.Kinds.SelectMany(k => cands[slip].GetValueOrDefault(k) ?? new()).GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));
            var baseCfg = E30Cfg(LtOpenLoss.OpenSure, E30Risk(md, plannedCost, e30.MaxContracts), plannedCost, pv, slip, tick, keep: true);
            foreach (var (plan, interp, bas) in combos)
                foreach (var v in cf.Variants)
                {
                    var cfg = baseCfg with { Payout = v.Payout, P1Buffer = (plan == "Pro" ? v.BufferPro : v.BufferFlex) ?? 1000m, FlexProfitBase = bas };
                    foreach (var (setKey, starts) in sets)
                    {
                        ct.ThrowIfCancellationRequested();
                        var accs = starts.Select(f => CashflowAccount(profiles[plan], days, by, f, cfg, cf, gaps, lastD, setKey == "geldlauf" ? weights[f] : 1)).ToList();
                        foreach (var h in cf.Horizons) rows.Add(CashflowRow(plan, interp, v.Key, slip, setKey, h, accs));
                        if (setKey == "geldlauf") keep[$"{plan}|{interp}|{v.Key}|{slip}"] = accs;
                    }
                }
        }
        // Kontrolle: Flex · gesamt · A · 1 Tick = Funded-Teil des Geldlaufs (gleiche Engine, gleiche Regeln) – Auszahlungen je Funded-Starttag identisch
        var checks = new List<L21Check>();
        if (keep.TryGetValue($"Flex|{cf.FlexInterpretations[0].Key}|A|1", out var ctl))
        {
            int same = 0, diff = 0;
            foreach (var ma in money.Accounts[$"{cf.Model}|1|base"].Where(a => a.FundedStart is not null))
            {
                var c = ctl.First(x => x.FundedStart == ma.FundedStart);
                bool eq = c.Payouts.Count == ma.Payouts.Count && c.Payouts.Zip(ma.Payouts).All(z => z.First.Request == z.Second.Request && z.First.Gross == z.Second.Gross)
                    && c.LostDay == ma.FundedLostDay;
                if (eq) same++; else diff++;
            }
            checks.Add(new($"Kontrolle Flex · gesamt · A · 1 Tick = Funded-Teil von {cf.FundedStartsFrom} (Auszahlungen + Verlusttag je Konto)", $"{same + diff} gleich", $"{same} gleich, {diff} abweichend", diff == 0));
        }
        var answers = CashflowAnswers(rows, cf);
        string Sha(string path) => File.Exists(path) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))[..16] : "fehlt";
        var fp = new Dictionary<string, string>
        {
            [$"{cf.SourceRun}/cands.1.json"] = Sha(Path.Combine(srcDir, "cands.1.json")), [$"{cf.SourceRun}/cands.2.json"] = Sha(Path.Combine(srcDir, "cands.2.json")),
            ["config/propfirms/lucid-cashflow.json"] = Sha(Path.Combine(RepoRoot, "config", "propfirms", "lucid-cashflow.json")),
            ["config/propfirms/lucidflex-50k.json"] = Sha(Path.Combine(RepoRoot, "config", "propfirms", "lucidflex-50k.json")),
            ["config/propfirms/lucidpro-50k.json"] = Sha(Path.Combine(RepoRoot, "config", "propfirms", "lucidpro-50k.json")),
        };
        var notes = new List<string>
        {
            "Alle Zahlungen modelliert: Lucid-Regeln (Abruf 2026-12-13) auf historische Kurse 2026. Keine beobachteten Auszahlungen.",
            $"Primäre Startmenge: {primary.Count} verschiedene Funded-Starttage aus {cf.FundedStartsFrom} ({weights.Values.Sum()} Eval-Konten). Konten am selben Funded-Starttag rechnen identisch (frisches Funded-Konto) – deshalb verschiedene Tage + Gewichtung.",
            "Gleiche Funded-Starttage für Flex und Pro, 1 und 2 Ticks. Die Evaluation des jeweiligen Plans ist nicht Teil dieses Laufs.",
            "Flex: MLL fest bei 50.100 ab dem Auszahlungsantrag; nach 5 Auszahlungen Live → danach unbekannt. Pro: Anzahl bis Live nicht dokumentiert → nicht begrenzt.",
            "Puffer = Kontostand nach der Auszahlung − 50.100 (Abstand zur fixen Verlustgrenze).",
            "Die Strategie wurde auf diesen Daten entwickelt; Rückschau, keine Erfolgswahrscheinlichkeit.",
        };
        var runId = "cfl-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", Inv);
        var dir = Path.Combine(CashflowDir, runId); Directory.CreateDirectory(dir);
        File.Copy(Path.Combine(RepoRoot, "config", "propfirms", "lucid-cashflow.json"), Path.Combine(dir, "config.frozen.json"));
        var run = new CashflowRun(runId, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), cf,
            $"B/R0 aus {cf.SourceRun} (V1 + OIP-P ohne Delta, 3 MNQ, Market, Gebühr {fee:0.00} USD/Seite, Slippage 1/2 Ticks), unverändert", fp,
            primary, weights, days.Count, days[0], days[^1], rows, keep, answers, notes, checks, Math.Round(sw.Elapsed.TotalSeconds, 1));
        File.WriteAllText(Path.Combine(dir, "summary.json"), JsonSerializer.Serialize(run, Json));
        return run;
    }

    private static CfAcc CashflowAccount(PropFirmProfile p, List<string> days, Dictionary<string, List<LtTrade>> by, string fStart, LtConfig cfg, CashflowConfig cf,
        List<DateTime> gaps, DateTime lastD, int weight)
    {
        int i = days.IndexOf(fStart);
        var f0 = D(fStart);
        var (lim, _) = E60ObsLimit(f0, lastD, gaps);
        int end = i; while (end < days.Count && D(days[end]) <= lim) end++;
        var r = LucidTraderEngine.Run(p, days, by, i, cfg, end, fundedOnly: true);
        string? lost = r.FundedStatus == LucidTraderEngine.Failed ? r.FundedEnd : null, live = r.FundedStatus == LucidTraderEngine.Live ? r.FundedEnd : null;
        var rowsD = r.Days ?? Array.Empty<LtDay>();
        var pays = r.Payouts.Select(x => new MoneyPayout(x.No, x.Day, AddBusinessDays(D(x.Day), cf.ReceiptBusinessDays).ToString("yyyy-MM-dd", Inv), x.Gross, x.Trader,
            x.BalanceAfter, x.BufferAfter, x.FundedDay)).ToList();
        var pnl = rowsD.Select(d => (D(d.Day), d.DayPnl + d.Payout)).ToList();
        var cuts = cf.Horizons.ToDictionary(h => h.ToString(Inv), h => MoneyCutAt(f0.AddDays(h - 1), lim, fStart, null, lost, live, pays, pnl, true));
        var alive = cf.Horizons.ToDictionary(h => h.ToString(Inv), h =>
        {
            var c = f0.AddDays(h - 1);
            var stop = lost is { } l && D(l) <= c ? D(l) : c < lim ? c : lim;
            return rowsD.Count(d => D(d.Day) <= stop);
        });
        return new CfAcc(fStart, weight, lim.ToString("yyyy-MM-dd", Inv), lost, live, pays, cuts, alive, rowsD.Count > 0 ? rowsD[^1].Balance : p.StartBalance);
    }

    /// <summary>Vorab festgelegte Antworten (Register): höchster Mittelwert je Stichtag; längster Erhalt = höchster Anteil nicht verlorener Konten bei Tag 120.</summary>
    private static List<CfAnswer> CashflowAnswers(List<CfRow> rows, CashflowConfig cf)
    {
        var res = new List<CfAnswer>();
        foreach (var g in rows.GroupBy(r => (r.Set, r.Plan, r.Interp, r.Slip)))
        {
            foreach (var h in cf.Horizons)
            {
                var hs = g.Where(r => r.H == h).OrderByDescending(r => r.Mean).ToList();
                if (hs.Count == 0 || hs[0].Known == 0) continue;
                string ans = hs.Count > 1 && hs[0].Mean - hs[1].Mean < 50m
                    ? $"gleich (< 50 USD Abstand): {string.Join(", ", hs.Select(r => $"{r.Variant} {r.Mean:0} USD"))} · bekannt {hs[0].Known}"
                    : $"{hs[0].Variant} ({hs[0].Mean:0} USD im Mittel, Median {hs[0].Median:0}) vor {string.Join(", ", hs.Skip(1).Select(r => $"{r.Variant} {r.Mean:0}"))} · bekannt {hs[0].Known}";
                res.Add(new CfAnswer($"Höchster Cashflow bis Tag {h}", g.Key.Set, g.Key.Plan, g.Key.Interp, g.Key.Slip, ans));
            }
            var hmax = cf.Horizons.Max();
            var s = g.Where(r => r.H == hmax && r.Known > 0).Select(r => (r, Share: (decimal)r.Alive / r.Known)).OrderByDescending(x => x.Share).ToList();
            if (s.Count > 0)
                res.Add(new CfAnswer($"Erhält das Konto am längsten (Tag {hmax})", g.Key.Set, g.Key.Plan, g.Key.Interp, g.Key.Slip,
                    string.Join(" · ", s.Select(x => $"{x.r.Variant}: {x.r.Alive}/{x.r.Known} nicht verloren, Ø {x.r.MeanAliveDays:0.#} Handelstage aktiv"))));
        }
        return res;
    }
}
