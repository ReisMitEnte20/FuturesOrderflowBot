using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Backtesting.PropFirm;
using TradingBot.DevDashboard.Services.Mtf;
using TradingBot.Domain.Models;

namespace TradingBot.DevDashboard.Services.Research;

// ALPHA3-SHADOW-01 (docs/alpha/ALPHA3_FORWARD_REGISTER.md, config/propfirms/alpha3-shadow.json): P0 (B/R0 unverändert) und P1 (nur Short) nebeneinander,
// rein virtuell, auf DENSELBEN abgeschlossenen Vorwärtssessions des B/R0-Registers (nur lesend; optional aus einem anderen Verzeichnis über FOB_SHADOW_FORWARD_DIR).
// Kein eigenes Einlesen, kein Recorder-Zugriff, keine Orders, keine Kontoverbindung. Der eingefrorene B/R0-Vorwärtspfad (Forward.cs) bleibt unverändert.

public sealed record ShadowStrategyDef(string Key, string Label, string Direction);
public sealed record ShadowConfigFile(string Id, string FrozenAt, string FreezeUtc, string Note, string BaseConfig, bool OrderPermission, int Qty, int PrimarySlip, int StressSlip,
    int[] JournalSlips, List<ShadowStrategyDef> Strategies);
public sealed record ShadowSignal(string Strategy, int Id, string Kind, string Session, string Day, bool Long, string DecidedAt, decimal RefPrice, decimal Stop, decimal? StopPts,
    string? EntryUtc, decimal? Entry, string? ExitUtc, decimal? Exit, string? ExitReason, string Decision, string? Reason, int Qty, decimal? Net,
    Dictionary<string, decimal?> NetBySlip, decimal? MaePts, decimal? MfePts, decimal? MaeR, decimal? MfeR, decimal? MovePts, decimal? MissedNet);
public sealed record ShadowSide(string Strategy, string Label, FwdAccount Primary, FwdAccount Stress, int Signals, int Taken, int RejectedByRules, int DroppedByDirection,
    decimal MissedNet);
public sealed record ShadowView(string GeneratedUtc, ShadowConfigFile Config, string ConfigSha256, string SourceDir, bool SourceIsOwn, string? AccountStart, List<string> AccountDays,
    string? IncompleteFrom, string? IncompleteWhy, int CompleteSessions, List<ShadowSide> Sides, List<ShadowSignal> Signals, List<L21Check> Checks, List<string> Notes);

public sealed partial class OrderflowV2Service
{
    public const string ShDecTaken = "genommen", ShDecRejected = "abgelehnt (Tages-/Positionsregel)", ShDecDropped = "verworfen (Richtung)",
        ShDecNoTrade = "kein Trade (Simulation)", ShDecOutside = "außerhalb des Kontoverlaufs";

    private string ShadowDir => Path.Combine(Path.GetDirectoryName(_outDir)!, "forward", "alpha3-shadow");
    private string ShadowConfigPath => Path.Combine(RepoRoot, "config", "propfirms", "alpha3-shadow.json");

    /// <summary>Quelle der Vorwärtssessions: eigenes B/R0-Register oder (nur lesend) ein anderes, z. B. das der Demo-Installation.</summary>
    private string ShadowSourceDir => Environment.GetEnvironmentVariable("FOB_SHADOW_FORWARD_DIR") is { Length: > 0 } d ? d : FwdDir;

    private ShadowConfigFile LoadShadowConfig()
    {
        var cf = JsonSerializer.Deserialize<ShadowConfigFile>(File.ReadAllText(ShadowConfigPath), CfgJson) ?? throw new InvalidOperationException("alpha3-shadow.json leer.");
        if (cf.OrderPermission) throw new InvalidOperationException("Shadow-Konfiguration verlangt Orderberechtigung – nicht zulässig (nur virtuell).");
        return cf;
    }

    /// <summary>SHA256 der Shadow-Konfiguration mit LF-Zeilenenden (unabhängig von core.autocrlf des Klons).</summary>
    public static string ShadowConfigSha(byte[] raw) =>
        Convert.ToHexString(SHA256.HashData(raw.Where(b => b != (byte)'\r').ToArray())).ToLowerInvariant();

    /// <summary>P1-Filter: Richtung vor Positions- und Tagessteuerung.</summary>
    public static bool ShadowAllows(string direction, bool isLong) => direction switch { "short" => !isLong, "long" => isLong, _ => true };

    /// <summary>MAE/MFE in Punkten aus 1m-Kerzen zwischen Einstieg und Ausstieg (Näherung: Einstiegs- und Ausstiegskerze vollständig; MAE höchstens bis zum Stop).</summary>
    public static (decimal Mae, decimal Mfe) ShadowExcursion(IReadOnlyList<TradingBot.Domain.Models.Candle> bars, DateTimeOffset entry, DateTimeOffset exit, bool isLong, decimal entryPx, decimal stop)
    {
        decimal mae = 0m, mfe = 0m;
        foreach (var b in bars)
        {
            if (b.CloseTime <= entry || b.OpenTime > exit) continue;
            var fav = isLong ? b.High - entryPx : entryPx - b.Low;
            var adv = isLong ? entryPx - b.Low : b.High - entryPx;
            mfe = Math.Max(mfe, fav); mae = Math.Max(mae, adv);
        }
        return (Math.Min(mae, Math.Abs(entryPx - stop)), mfe);
    }

    public ShadowView ShadowCompare(DateTimeOffset? nowOverride = null) { lock (FwdLock) return ShadowCore(nowOverride); }

    private ShadowView ShadowCore(DateTimeOffset? nowOverride)
    {
        var sc = LoadShadowConfig();
        string cfgSha = ShadowConfigSha(File.ReadAllBytes(ShadowConfigPath));
        var cf = LoadFwdConfig();
        var now = nowOverride ?? DateTimeOffset.UtcNow;
        var freeze = DateTimeOffset.Parse(sc.FreezeUtc, Inv);
        var e60 = GetE60(cf.SourceRun) ?? throw new InvalidOperationException($"Referenzlauf {cf.SourceRun} fehlt.");
        var src = GetE30(e60.SourceRun) ?? throw new InvalidOperationException($"Eval30-Lauf {e60.SourceRun} fehlt.");
        var e30 = src.Config; var profile = e60.Profile;
        decimal tick = src.TickSize, pv = src.PointValue, fee = e30.FeePerSideUsd, plannedCost = 2m * fee + 2m * e30.PlannedSlipTicks * tick * pv;
        var model = e60.Models.First(m => m.Key == cf.Model);
        var checks = new List<L21Check>();
        string srcDir = ShadowSourceDir; bool own = string.Equals(Path.GetFullPath(srcDir), Path.GetFullPath(FwdDir), StringComparison.OrdinalIgnoreCase);

        // ---------------- Sessions: Forschung + abgeschlossene vollständige Vorwärtssessions der Quelle (nur lesend)
        var ledgerPath = Path.Combine(srcDir, "ledger.json");
        var ledger = File.Exists(ledgerPath) ? JsonSerializer.Deserialize<List<FwdLedgerEntry>>(File.ReadAllText(ledgerPath), CfgJson) ?? new() : new();
        var research = Sessions("MNQ");
        var fwd = new List<Sess>();
        foreach (var e in ledger.Where(x => x.Status == FwdComplete))
        {
            var d = DateOnly.ParseExact(e.Day, "yyyy-MM-dd", Inv);
            var w = _plan.WindowsFor(d).FirstOrDefault(x => x.Key == e.Session);
            var p = Path.Combine(srcDir, "sessions", $"{e.Session}_{e.Day}.json.gz");
            if (w is null || !File.Exists(p)) continue;
            _fpOverride[w.Id] = p;
            fwd.Add(new Sess(w, ReadFwdBars(p, "MNQ").Where(b => b.OpenTime >= w.StartUtc && b.OpenTime < w.EndUtc).ToList()));
        }
        var all = research.Concat(fwd).OrderBy(s => s.W.StartUtc).ToList();
        var complete = fwd.ToDictionary(s => (s.W.Key, s.W.Day));
        bool HaveNy(DateOnly d) => all.Any(s => s.W.Key == "NewYork" && s.W.Day == d);
        (bool Ok, string? Why) V1Prior(DateOnly d)
        {
            var pd = NyPocReactionV1.PreviousWeekday(d);
            if (HaveNy(pd)) return (true, null);
            if (FwdClosed(cf, pd)) return (true, $"Vortag {pd:dd.MM.} Börse geschlossen");
            return (false, $"NY-Vortagsprofil {pd:dd.MM.yyyy} fehlt – kein Ersatzlevel");
        }

        var slips = sc.JournalSlips.Append(sc.PrimarySlip).Append(sc.StressSlip).Distinct().OrderBy(x => x).ToArray();
        var fIdx = all.Select((s, i) => (s, i)).Where(x => complete.ContainsKey((x.s.W.Key, x.s.W.Day))).Select(x => x.i).ToList();
        var (cands, v1rows, oipRes) = fIdx.Count > 0 ? FwdCandidates(all, fIdx, tick, pv, fee, slips)
            : (slips.ToDictionary(x => x, _ => new Dictionary<string, List<LtTrade>> { ["V1"] = new(), ["OIP-P"] = new(), ["OIP-D"] = new() }), new List<OfV2Row>(), new List<(OipResult, Sess)>());

        // ---------------- Kontrolle 1: derselbe Kandidatenpfad wie die Referenz (letzte drei Forschungstage mit beiden Sessions)
        {
            var refC = JsonSerializer.Deserialize<Dictionary<string, List<LtTrade>>>(File.ReadAllText(Path.Combine(E60Dir, cf.SourceRun, $"cands.{cf.PrimarySlip}.json")), Json)!;
            var both = research.GroupBy(s => s.W.Day).Where(g => g.Count() == 2).Select(g => g.Key).OrderBy(d => d).TakeLast(3).ToHashSet();
            var idx = research.Select((s, i) => (s, i)).Where(x => both.Contains(x.s.W.Day)).Select(x => x.i).ToList();
            var (pc, _, _) = FwdCandidates(research, idx, tick, pv, fee, new[] { cf.PrimarySlip });
            string Key(LtTrade t) => $"{t.Kind}|{t.Day}|{t.Session}|{t.EntryUtc:O}|{t.Entry}|{t.Exit}|{t.Net1}";
            var days = both.Select(d => d.ToString("yyyy-MM-dd", Inv)).ToHashSet();
            var a = model.Kinds.SelectMany(k => pc[cf.PrimarySlip][k]).Select(Key).OrderBy(x => x, StringComparer.Ordinal).ToList();
            var b = model.Kinds.SelectMany(k => refC[k]).Where(t => days.Contains(t.Day)).Select(Key).OrderBy(x => x, StringComparer.Ordinal).ToList();
            checks.Add(new("Shadow-Pfad = Referenzpfad (Kandidaten V1 + OIP-P)", $"{b.Count} Trades", $"{a.Count} Trades, {(a.SequenceEqual(b) ? "identisch" : "abweichend")}", a.SequenceEqual(b)));
        }
        checks.Add(new("Keine Orderberechtigung", "false", sc.OrderPermission.ToString().ToLowerInvariant(), !sc.OrderPermission));
        checks.Add(new("Quelle nur lesend", own ? "eigenes Register" : "fremdes Register", srcDir, true));

        // ---------------- Kontotage ab dem Shadow-Freeze (für P0 und P1 identisch)
        var expected = new List<PlannedSessionWindow>();
        for (var d = DateOnly.FromDateTime(freeze.UtcDateTime); d <= DateOnly.FromDateTime(now.UtcDateTime); d = d.AddDays(1))
            expected.AddRange(_plan.WindowsFor(d).Where(w => w.StartUtc >= freeze && (w.Key is "London" or "NewYork")));
        var byLedger = ledger.GroupBy(x => (x.Session, x.Day)).ToDictionary(g => g.Key, g => g.First());
        var (accStart, accDays, incFrom, incWhy) = FwdAccountDays(expected, w => complete.ContainsKey((w.Key, w.Day)), d => FwdClosed(cf, d), V1Prior,
            w => byLedger.TryGetValue((w.Key, w.Day.ToString("yyyy-MM-dd", Inv)), out var le) ? le.Reason : "nicht aufgenommen", now);
        var accSet = accDays.ToHashSet();
        var md = new E30ModelDef(model.Key, model.Kinds.Contains("OIP-P") ? "B" : "A", "R0", sc.Qty, 0m);

        Dictionary<string, List<LtTrade>> By(int slip, string dir) => model.Kinds.SelectMany(k => cands[slip].GetValueOrDefault(k) ?? new())
            .Where(t => accSet.Contains(t.Day) && ShadowAllows(dir, t.Long)).GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));
        LtResult? RunAcc(int slip, string dir) => accDays.Count == 0 ? null
            : LucidTraderEngine.Run(profile, accDays, By(slip, dir), 0, E30Cfg(LtOpenLoss.OpenSure, E30Risk(md, plannedCost, e30.MaxContracts), plannedCost, pv, slip, tick, keep: true), accDays.Count);

        FwdAccount Account(int slip, string dir)
        {
            var r = RunAcc(slip, dir);
            if (r is null)
                return new FwdAccount(slip, null, accStart is null ? "noch nicht gestartet" : "gestartet", null, incFrom, incWhy, "Evaluation", 0m, profile.StartBalance,
                    profile.MaxLossLimit, profile.ProfitTarget, "Ziel laut Profil", 0m, 0m, 0m, 0m, 0, new(), new(), new());
            var ld = r.Days ?? Array.Empty<LtDay>();
            var drows = ld.Select(x => new FwdDayRow(x.Day, x.Phase, x.Trades, x.DayPnl + x.Payout, x.Balance, x.Mll, x.Profit, x.Required, x.BestDay, x.PossiblePayout, x.Payout, x.Event)).ToList();
            var pays = r.Payouts.Select(p => { var rc = AddBusinessDays(D(p.Day), cf.ReceiptBusinessDays); return new FwdPayout(p.No, p.Day, rc.ToString("yyyy-MM-dd", Inv), p.Gross, p.Trader, rc.Date <= now.UtcDateTime.Date); }).ToList();
            var last = drows.Count > 0 ? drows[^1] : null;
            string phase = r.EvalStatus == LucidTraderEngine.Failed ? "Evaluation verloren" : r.EvalStatus == LucidTraderEngine.Passed
                ? (r.FundedStatus == LucidTraderEngine.Failed ? "Funded verloren" : r.FundedStatus == LucidTraderEngine.Live ? "Live (nicht simuliert)" : "Funded") : "Evaluation";
            decimal? toPass = phase == "Evaluation" && last is not null ? Math.Max(0m, last.Required - last.Profit) : null;
            return new FwdAccount(slip, accStart, incFrom is null ? "fortlaufend" : "unvollständig", accDays[^1], incFrom, incWhy, phase, drows.Sum(x => x.DayPnl),
                last?.Balance ?? profile.StartBalance, last is null ? 0m : last.Balance - last.Mll, toPass, last is null ? null : $"Ziel {last.Required:N0} USD inkl. Consistency",
                last?.Possible ?? 0m, pays.Sum(p => p.Gross), pays.Where(p => p.ReceiptReached).Sum(p => p.Trader), pays.Where(p => !p.ReceiptReached).Sum(p => p.Trader),
                r.Taken.Count, pays, new(), drows);
        }

        // ---------------- Journal je Strategie: jede Entscheidung, auch verworfene und abgelehnte Signale
        var barsBy = all.ToDictionary(s => (s.W.Key, DayOf(s)), s => s.Bars);
        var raw = new List<(int Id, string Kind, string Session, string Day, bool Long, string DecidedAt, decimal Ref, decimal Stop)>();
        foreach (var r in v1rows) raw.Add((r.Id, "V1", r.Session, r.Day, r.Long, r.DecidedAt, r.RefPrice, r.Stop));
        for (int q = 0; q < oipRes.Count; q++)
            if (oipRes[q].Item1.Price is { } sg) raw.Add((500000 + q, "OIP-P", oipRes[q].Item2.W.Key, DayOf(oipRes[q].Item2), sg.Long, Iso(sg.DecidedAt), sg.RefPrice, sg.Stop));
        var signals = new List<ShadowSignal>(); var sides = new List<ShadowSide>();
        foreach (var st in sc.Strategies)
        {
            var taken = RunAcc(sc.PrimarySlip, st.Direction)?.Taken.Select(t => t.Id).ToHashSet() ?? new HashSet<int>();
            int nTaken = 0, nRej = 0, nDrop = 0; decimal missed = 0m;
            foreach (var g in raw)
            {
                var t = cands[sc.PrimarySlip].GetValueOrDefault(g.Kind)?.FirstOrDefault(x => x.Id == g.Id);
                bool allowed = ShadowAllows(st.Direction, g.Long);
                string dec = t is null ? ShDecNoTrade : !accSet.Contains(g.Day) ? ShDecOutside : !allowed ? ShDecDropped : taken.Contains(t.Id) ? ShDecTaken : ShDecRejected;
                bool tk = dec == ShDecTaken;
                decimal? miss = (dec is ShDecDropped or ShDecRejected) && t is not null ? Math.Round(t.Net1 * sc.Qty, 2) : null;
                if (tk) nTaken++; if (dec == ShDecRejected) nRej++; if (dec == ShDecDropped) nDrop++; if (miss is { } m) missed += m;
                decimal? mae = null, mfe = null, mv = null, sp = null;
                if (t is not null && barsBy.TryGetValue((g.Session, g.Day), out var bars) && bars.Count > 0)
                {
                    var (a, f) = ShadowExcursion(bars, t.EntryUtc, t.ExitUtc, t.Long, t.Entry, t.Stop);
                    mae = a; mfe = f; sp = Math.Abs(t.Entry - t.Stop);
                    mv = g.Long ? bars[^1].Close - g.Ref : g.Ref - bars[^1].Close;
                }
                var bySlip = slips.ToDictionary(sl => sl.ToString(Inv), sl => cands[sl].GetValueOrDefault(g.Kind)?.FirstOrDefault(x => x.Id == g.Id) is { } ts ? (decimal?)Math.Round(ts.Net1 * sc.Qty, 2) : null);
                signals.Add(new ShadowSignal(st.Key, g.Id, g.Kind, g.Session, g.Day, g.Long, g.DecidedAt, g.Ref, g.Stop, sp, t is null ? null : Iso(t.EntryUtc), t?.Entry,
                    t is null ? null : Iso(t.ExitUtc), t?.Exit, t?.ExitReason, dec, dec == ShDecDropped ? "Long-Signal: P1 handelt nur Short" : null, tk ? sc.Qty : 0,
                    tk ? Math.Round(t!.Net1 * sc.Qty, 2) : null, bySlip, mae, mfe, sp is > 0 ? Math.Round(mae!.Value / sp.Value, 2) : null,
                    sp is > 0 ? Math.Round(mfe!.Value / sp.Value, 2) : null, mv, miss));
            }
            sides.Add(new ShadowSide(st.Key, st.Label, Account(sc.PrimarySlip, st.Direction), Account(sc.StressSlip, st.Direction), raw.Count(g => accSet.Contains(g.Day)),
                nTaken, nRej, nDrop, missed));
        }
        signals = signals.OrderBy(s => s.DecidedAt, StringComparer.Ordinal).ThenBy(s => s.Strategy, StringComparer.Ordinal).ToList();

        // ---------------- Kontrolle 2: P1-Signale sind eine Teilmenge der P0-Signale (gleicher Datenstrom)
        var p0Ids = signals.Where(s => s.Strategy == "P0").Select(s => (s.Kind, s.Id)).ToHashSet();
        checks.Add(new("P1 nutzt dieselben Signale wie P0", "Teilmenge", signals.Where(s => s.Strategy == "P1").All(s => p0Ids.Contains((s.Kind, s.Id))) ? "Teilmenge" : "abweichend",
            signals.Where(s => s.Strategy == "P1").All(s => p0Ids.Contains((s.Kind, s.Id)))));

        AppendShadowJournal(signals, accSet, cfgSha, now);

        var notes = new List<string>
        {
            "Nur Vorwärtsdaten ab dem Shadow-Freeze; keine historische Forschung in diesen Zahlen.",
            "P0 hier = B/R0 auf denselben Kontotagen wie P1 (gemeinsames Fenster). Das offizielle B/R0-Register beginnt früher (11.12.2026) und wird unter „Vorwärtstest“ separat geführt.",
            "Echte Demo-Fills aus ATAS sind ein getrenntes Journal und werden hier nicht eingemischt.",
            "MAE/MFE: 1m-Näherung (Einstiegs- und Ausstiegskerze vollständig, MAE höchstens bis Stop). Marktbewegung = Sessionschluss gegen Signalkurs in Signalrichtung.",
            "Ein guter Tag ist keine Bestätigung. Ein schlechter Tag ist keine Widerlegung.",
        };
        return new ShadowView(Iso(now), sc, cfgSha, srcDir, own, accStart, accDays, incFrom, incWhy, fwd.Count, sides, signals, checks, notes);
    }

    /// <summary>Getrenntes Journal (nur anhängen, erster Eintrag bleibt): je Strategie und Signal eine Zeile, sobald der Signaltag ein Kontotag ist.</summary>
    private void AppendShadowJournal(List<ShadowSignal> signals, HashSet<string> accSet, string cfgSha, DateTimeOffset now)
    {
        try
        {
            Directory.CreateDirectory(ShadowDir);
            var path = Path.Combine(ShadowDir, "journal.ndjson");
            var have = File.Exists(path) ? File.ReadLines(path).Select(l => { using var d = JsonDocument.Parse(l); return $"{d.RootElement.GetProperty("Strategy").GetString()}|{d.RootElement.GetProperty("Kind").GetString()}|{d.RootElement.GetProperty("Id").GetInt32()}|{d.RootElement.GetProperty("Day").GetString()}"; }).ToHashSet()
                : new HashSet<string>();
            var sb = new StringBuilder();
            foreach (var s in signals.Where(s => accSet.Contains(s.Day)))
            {
                var k = $"{s.Strategy}|{s.Kind}|{s.Id}|{s.Day}";
                if (have.Add(k)) sb.Append(JsonSerializer.Serialize(new { s.Strategy, s.Kind, s.Id, s.Day, Logged = Iso(now), ConfigSha256 = cfgSha, Signal = s })).Append('\n');
            }
            if (sb.Length > 0) File.AppendAllText(path, sb.ToString());
        }
        catch (IOException) { }
    }
}
