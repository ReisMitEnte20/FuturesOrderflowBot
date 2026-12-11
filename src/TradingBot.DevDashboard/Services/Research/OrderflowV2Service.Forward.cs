using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Backtesting.PropFirm;
using TradingBot.DevDashboard.Services.Mtf;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.DevDashboard.Services.Research;

// Vorwärtstest B/R0 (docs/LUCID_FORWARD_REGISTER.md, config/propfirms/lucid-forward.json): EIN simuliertes LucidFlex-50K-Konto auf neuen MNQ-Sessions nach dem Freeze.
// Daten: ATAS-Live-Mitschnitt (Rohstrom Scale 1, TickSessionInventory unverändert) → 1m-Kerzen + Footprint aus den Einzeltrades → dieselbe Signal- und Kontologik wie
// e60-20261211-011303. Jede Session wird genau einmal abgeschlossen (Register mit Fingerabdruck); das Konto wird bei jedem Abruf aus den gespeicherten Sessions neu gerechnet –
// erneutes Einlesen kann deshalb keinen Trade doppelt zählen. Nur Simulation: keine Orders, keine Broker-Verbindung.

public sealed record FwdMatchRule(int MaxMinutes, int MaxTicks, string Rule);
public sealed record FwdReference(string Path, string Sha256);
public sealed record FwdConfigFile(string Id, string FrozenAt, string FreezeUtc, string Note, string SourceRun, string Model, int PrimarySlip, int StressSlip, int[] Horizons,
    int ReceiptBusinessDays, string DllLabel, string[] MarketClosed, string MarketClosedNote, FwdMatchRule Match, List<FwdReference> References);
/// <summary>Abgeschlossene Session im Register. Status: vollständig | unvollständig. Einmal eingetragen, nie überschrieben.</summary>
public sealed record FwdLedgerEntry(string Session, string Day, string Status, string Reason, string CaptureId, string SourceFile, string Fingerprint, string RegisteredUtc,
    int Minutes, int Expected, long Trades);
/// <summary>Erwartete Session seit dem Freeze. Kind: Vorwärtssession | Vorlauf | Daten fehlen | läuft/noch nicht beendet | Börse geschlossen.</summary>
public sealed record FwdSessionRow(string Session, string Day, string StartUtc, string EndUtc, string Kind, string Reason, bool V1Ok, string? V1Why, int Signals, int Trades,
    decimal Net, string Compare, int MyMarks);
public sealed record FwdSignal(int Id, string Kind, string Session, string Day, bool Long, string DecidedAt, decimal RefPrice, decimal Stop, string? EntryUtc, decimal? Entry,
    string? ExitUtc, decimal? Exit, string? ExitReason, bool Taken, int Qty, decimal? Net, string? Note);
public sealed record FwdCut(int H, string Cut, string State, decimal? Balance, decimal? Net, decimal? Buffer, decimal? ToPass, decimal? Payable, decimal? Received, string Phase);
public sealed record FwdPayout(int No, string Request, string Receipt, decimal Gross, decimal Trader, bool ReceiptReached);
public sealed record FwdDayRow(string Day, string Phase, int Trades, decimal DayPnl, decimal Balance, decimal Mll, decimal Profit, decimal Required, decimal BestDay, decimal Possible,
    decimal Payout, string? Event);
public sealed record FwdAccount(int Slip, string? Start, string Status, string? Through, string? IncompleteFrom, string? IncompleteWhy, string Phase, decimal NetAfterCosts,
    decimal Balance, decimal Buffer, decimal? ToPass, string? ToPassNote, decimal PayableNow, decimal RequestedGross, decimal ReceivedTrader, decimal PendingTrader, int Trades,
    List<FwdPayout> Payouts, List<FwdCut> Cuts, List<FwdDayRow> Days);
public sealed record FwdDecision(string Id, string Session, string Day, string MarketTime, string CapturedUtc, string Source, string Mode, string ModeClaimed, string Verdict,
    decimal? Trigger, decimal? Stop, string? Reason, string? Amends, bool Probe);
public sealed record FwdDecisionRequest(string Session, string Day, string MarketTime, string? Mode, string Verdict, decimal? Trigger, decimal? Stop, string? Reason,
    string? Amends, bool BotVisible, string? SeenUntil, bool Probe, string? Source);
public sealed record FwdView(string GeneratedUtc, FwdConfigFile Config, string StrategyVersion, string? AccountStart, int Complete, int Missing, int Prerun, int Incomplete, int Pending,
    int SignalCount, int TradeCount, List<FwdSessionRow> Sessions, FwdAccount Primary, FwdAccount Stress, List<FwdSignal> Signals, List<L21Check> Checks,
    List<FwdLedgerEntry> Ledger, List<FwdDecision> Decisions, string NextCall, string LiveHint, List<string> Notes, List<FwdProbe> Probes);
public sealed record FwdProbe(string Session, string Day, string CaptureId, string Note);
/// <summary>Beleg, dass der Recorder schreibt: neueste Mitschnittdatei (nur lesend, Metadaten).</summary>
public sealed record FwdRecorder(string Root, string? CaptureId, string? File, long Bytes, string? LastWriteUtc, double? AgeSeconds, string Note);
public sealed record FwdIngestResult(List<string> Results, FwdView View);
public sealed record FwdTick(long T, decimal P, decimal V, int S);
public sealed record FwdReplay(string Session, string Day, string StartUtc, string EndUtc, string CloseOutUtc, string Source, bool Probe, bool TickData, List<FwdTick> Ticks,
    List<FwdSignal> Signals, List<FwdDecision> Decisions, string? Note);

public sealed partial class OrderflowV2Service
{
    private readonly Dictionary<string, string> _fpOverride = new();
    private string FwdDir => Path.Combine(Path.GetDirectoryName(_outDir)!, "forward", "b-r0");
    private string FwdLedgerPath => Path.Combine(FwdDir, "ledger.json");
    private string FwdDecisionsPath => Path.Combine(FwdDir, "decisions.ndjson");
    private static readonly object FwdLock = new();
    public const string FwdComplete = "vollständig", FwdIncompleteS = "unvollständig";
    public const string KForward = "Vorwärtssession", KPrerun = "Vorlauf (Profilaufbau, vor Kontostart)", KMissing = "Daten fehlen", KPending = "noch nicht beendet",
        KClosed = "Börse geschlossen", KAfterGap = "nach Datenlücke (Konto ab hier unvollständig)";

    private FwdConfigFile LoadFwdConfig() => JsonSerializer.Deserialize<FwdConfigFile>(File.ReadAllText(Path.Combine(RepoRoot, "config", "propfirms", "lucid-forward.json")), CfgJson)
        ?? throw new InvalidOperationException("Konfiguration lucid-forward.json leer.");

    private List<FwdLedgerEntry> LoadFwdLedger() => File.Exists(FwdLedgerPath)
        ? JsonSerializer.Deserialize<List<FwdLedgerEntry>>(File.ReadAllText(FwdLedgerPath), CfgJson) ?? new() : new();

    /// <summary>Register: eine Session genau einmal. Gleicher Fingerabdruck → unverändert; anderer → abgelehnt (der erste Abschluss bleibt).</summary>
    public static (List<FwdLedgerEntry> Ledger, string Result) FwdRegister(List<FwdLedgerEntry> ledger, FwdLedgerEntry e)
    {
        var old = ledger.FirstOrDefault(x => x.Session == e.Session && x.Day == e.Day);
        if (old is null) return (ledger.Append(e).OrderBy(x => x.Day, StringComparer.Ordinal).ThenBy(x => x.Session, StringComparer.Ordinal).ToList(), "neu");
        return (ledger, old.Fingerprint == e.Fingerprint ? "unverändert" : "abgelehnt: anderer Datenstand für eine bereits abgeschlossene Session – der erste Abschluss bleibt");
    }

    /// <summary>1m-Kerzen und Footprint (Bid = Verkäufer-Aggressor, Ask = Käufer-Aggressor) aus Einzeltrades eines Fensters. Minuten ohne Trade fehlen (nichts erfunden).</summary>
    public static (List<Candle> Bars, List<(DateTimeOffset T, decimal Ask, decimal Bid, List<(decimal P, decimal B, decimal A, int N)> Lv)> Fp) FwdBars(IReadOnlyList<MarketTick> ticks, string symbol)
    {
        var bars = new List<Candle>(); var fp = new List<(DateTimeOffset, decimal, decimal, List<(decimal, decimal, decimal, int)>)>();
        foreach (var g in ticks.GroupBy(t => new DateTimeOffset(t.Timestamp.UtcDateTime.Ticks - t.Timestamp.UtcDateTime.Ticks % TimeSpan.TicksPerMinute, TimeSpan.Zero)).OrderBy(g => g.Key))
        {
            var l = g.ToList();
            bars.Add(new Candle { Symbol = symbol, OpenTime = g.Key, CloseTime = g.Key.AddMinutes(1), Open = l[0].Price, High = l.Max(x => x.Price), Low = l.Min(x => x.Price), Close = l[^1].Price, Volume = l.Sum(x => x.Volume) });
            var lv = l.GroupBy(x => x.Price).OrderBy(x => x.Key).Select(x => (x.Key, x.Where(y => y.Aggressor == AggressorSide.Sell).Sum(y => y.Volume),
                x.Where(y => y.Aggressor == AggressorSide.Buy).Sum(y => y.Volume), x.Count())).ToList();
            fp.Add((g.Key, lv.Sum(x => x.Item3), lv.Sum(x => x.Item2), lv));
        }
        return (bars, fp);
    }

    public static string FwdFingerprint(IReadOnlyList<MarketTick> ticks)
    {
        using var sha = SHA256.Create();
        var sb = new StringBuilder();
        foreach (var t in ticks) sb.Append(t.Timestamp.UtcTicks).Append(';').Append(t.Price.ToString(Inv)).Append(';').Append(t.Volume.ToString(Inv)).Append(';').Append((int)t.Aggressor).Append('\n');
        return Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString())))[..16];
    }

    /// <summary>Lückenlos von Sessionbeginn bis Sessionende (NY-POC braucht das volle Fenster 09:30–12:00): erster Trade ≤ Start + 60 s, letzter ≥ Ende − 60 s, keine Lücke &gt; 60 s.</summary>
    public static (bool Ok, string Why) FwdCoverage(IReadOnlyList<MarketTick> ticks, PlannedSessionWindow w)
    {
        if (ticks.Count == 0) return (false, "keine Live-Rohtrades im Fenster");
        if ((ticks[0].Timestamp - w.StartUtc).TotalSeconds > 60) return (false, $"erst ab {ticks[0].Timestamp:HH:mm:ss} UTC (Beginn {w.StartUtc:HH:mm} UTC)");
        if ((w.EndUtc - ticks[^1].Timestamp).TotalSeconds > 60) return (false, $"nur bis {ticks[^1].Timestamp:HH:mm:ss} UTC (Ende {w.EndUtc:HH:mm} UTC) – Feed abgebrochen?");
        for (int i = 1; i < ticks.Count; i++)
            if ((ticks[i].Timestamp - ticks[i - 1].Timestamp).TotalSeconds > 60) return (false, $"Lücke {ticks[i - 1].Timestamp:HH:mm:ss}–{ticks[i].Timestamp:HH:mm:ss} UTC");
        return (true, "lückenlos");
    }

    private static void WriteFwdSession(string path, PlannedSessionWindow w, string captureId, List<Candle> bars,
        List<(DateTimeOffset T, decimal Ask, decimal Bid, List<(decimal P, decimal B, decimal A, int N)> Lv)> fp)
    {
        var minutes = bars.Select((b, i) => new Dictionary<string, object>
        {
            ["t"] = Iso(b.OpenTime), ["o"] = b.Open, ["h"] = b.High, ["l"] = b.Low, ["c"] = b.Close, ["v"] = b.Volume, ["ask"] = fp[i].Ask, ["bid"] = fp[i].Bid,
            ["lv"] = fp[i].Lv.Select(x => new object[] { x.P, x.B, x.A, x.N }).ToList(),
        }).ToList();
        var doc = new Dictionary<string, object> { ["session"] = w.Key, ["day"] = w.Day.ToString("yyyy-MM-dd", Inv), ["source"] = $"atas-capture/{captureId}", ["start"] = Iso(w.StartUtc), ["end"] = Iso(w.EndUtc), ["minutes"] = minutes };
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var fs = File.Create(path); using var gz = new GZipStream(fs, CompressionLevel.SmallestSize);
        JsonSerializer.Serialize(gz, doc);
    }

    private static List<Candle> ReadFwdBars(string path, string symbol)
    {
        using var fs = File.OpenRead(path); using var gz = new GZipStream(fs, CompressionMode.Decompress); using var doc = JsonDocument.Parse(gz);
        return doc.RootElement.GetProperty("minutes").EnumerateArray().Select(m =>
        {
            var t = DateTimeOffset.Parse(m.GetProperty("t").GetString()!, Inv);
            return new Candle { Symbol = symbol, OpenTime = t, CloseTime = t.AddMinutes(1), Open = m.GetProperty("o").GetDecimal(), High = m.GetProperty("h").GetDecimal(),
                Low = m.GetProperty("l").GetDecimal(), Close = m.GetProperty("c").GetDecimal(), Volume = m.GetProperty("v").GetDecimal() };
        }).ToList();
    }

    private string FwdSessionPath(string key, string day) => Path.Combine(FwdDir, "sessions", $"{key}_{day}.json.gz");
    private string FwdTapePath(string key, string day) => Path.Combine(FwdDir, "sessions", $"{key}_{day}.tape.json.gz");

    /// <summary>Neue Mitschnitte einlesen: jede beendete Session nach dem Freeze genau einmal abschließen. Danach Ansicht (aus dem Register neu gerechnet).</summary>
    public FwdIngestResult ForwardIngest(DateTimeOffset? nowOverride = null)
    {
        var cf = LoadFwdConfig();
        var now = nowOverride ?? DateTimeOffset.UtcNow;
        var freeze = DateTimeOffset.Parse(cf.FreezeUtc, Inv);
        var results = new List<string>();
        lock (FwdLock)
        {
            var ledger = LoadFwdLedger();
            var inv = TickSessionInventory.Build(CaptureRoot, TickCacheDir, _plan, 0.25m);
            foreach (var ts in inv.Sessions.Where(s => s.DuplicateOf is null))
            {
                var w = _plan.WindowsFor(DateOnly.ParseExact(ts.Day, "yyyy-MM-dd", Inv)).FirstOrDefault(x => x.Key == ts.Key);
                if (w is null || w.StartUtc < freeze) continue;                       // vor dem Freeze: kein Vorwärtstag (auch nicht nachträglich importiert)
                if (now < w.EndUtc.AddMinutes(5)) { results.Add($"{ts.Key} {ts.Day}: läuft noch – wird nach Sessionende abgeschlossen"); continue; }
                var ticks = TickSessionInventory.LoadTicks(CaptureRoot, ts.CaptureId, ts.SourceFile, w.StartUtc, w.EndUtc, "MNQ").Where(t => t.Timestamp < w.EndUtc).ToList();
                var (ok, why) = FwdCoverage(ticks, w);
                var (bars, fp) = FwdBars(ticks, "MNQ");
                int expected = (int)(w.EndUtc - w.StartUtc).TotalMinutes;
                var e = new FwdLedgerEntry(ts.Key, ts.Day, ok ? FwdComplete : FwdIncompleteS, ok ? $"lückenlos, {bars.Count} von {expected} Minuten mit Trades" : why, ts.CaptureId, ts.SourceFile,
                    FwdFingerprint(ticks), Iso(now), bars.Count, expected, ticks.Count);
                var (next, res) = FwdRegister(ledger, e);
                if (res == "neu")
                {
                    WriteFwdSession(FwdSessionPath(ts.Key, ts.Day), w, ts.CaptureId, bars, fp);
                    WriteTape(FwdTapePath(ts.Key, ts.Day), ticks);
                    ledger = next;
                }
                results.Add($"{ts.Key} {ts.Day}: {res} ({e.Status}: {e.Reason})");
            }
            Directory.CreateDirectory(FwdDir);
            File.WriteAllText(FwdLedgerPath, JsonSerializer.Serialize(ledger, new JsonSerializerOptions { WriteIndented = true }));
            return new FwdIngestResult(results, ForwardViewCore(now));
        }
    }

    private static void WriteTape(string path, IReadOnlyList<MarketTick> ticks)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var fs = File.Create(path); using var gz = new GZipStream(fs, CompressionLevel.SmallestSize);
        JsonSerializer.Serialize(gz, ticks.Select(t => new FwdTick(t.Timestamp.ToUnixTimeMilliseconds(), t.Price, t.Volume, t.Aggressor == AggressorSide.Buy ? 1 : t.Aggressor == AggressorSide.Sell ? -1 : 0)).ToList(), Json);
    }

    private static List<FwdTick> ReadTape(string path)
    {
        using var fs = File.OpenRead(path); using var gz = new GZipStream(fs, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<List<FwdTick>>(gz, Json) ?? new();
    }

    /// <summary>Signale und Kandidaten wie im Referenzlauf: V1 = S1 am NY-POC des vorherigen Wochentags (Konfiguration s1-ny-poc), OIP-P aus der Session selbst;
    /// Einzelsimulation je Kandidat (1 MNQ) mit Gebühr und Slippage. <paramref name="idxs"/> = auszuwertende Sessions in <paramref name="all"/>.</summary>
    private (Dictionary<int, Dictionary<string, List<LtTrade>>> Cands, List<OfV2Row> V1Rows, List<(OipResult R, Sess S)> Oip) FwdCandidates(List<Sess> all, IReadOnlyList<int> idxs,
        decimal tick, decimal pv, decimal fee, IEnumerable<int> slips)
    {
        var byKey = all.ToDictionary(s => (s.W.Key, s.W.Day));
        var rows = new List<OfV2Row>(); int id = 1;
        var oip = new List<(OipResult R, Sess S)>();
        var none = new List<IReadOnlyList<TradingBot.Application.Strategies.Research.OrderflowV2.FiveBar>>();
        foreach (var idx in idxs)
        {
            var s = all[idx]; var map = Footprint(s); _vol[s.W.Id] = VolumeOf(map);
            var (_, sig) = Evaluate(idx, all, byKey, tick, map, none, ref id);   // Regime ist für s1-ny-poc ohne Bedeutung (InConfig ohne Regime)
            var ix = OrderflowV2Simulator.Index(s.Bars);
            foreach (var g in sig) rows.Add(Row(g, s, ix, null));
            oip.Add(DetectOip(s, tick));
        }
        var sel = SelectRows("s1-ny-poc", rows);
        var list = idxs.Select(i => all[i]).ToList();
        return (slips.Distinct().ToDictionary(sl => sl, sl => L21Candidates(sel, list, oip, tick, pv, fee, sl).Cands), sel, oip);
    }

    private bool FwdClosed(FwdConfigFile cf, DateOnly d) => cf.MarketClosed.Contains(d.ToString("yyyy-MM-dd", Inv));

    /// <summary>Kontotage: Start am ersten Tag (nicht Börse geschlossen), an dem London und New York vollständig sind und das NY-Vortagsprofil vorliegt.
    /// Danach zählt jeder Tag nur, wenn alle beendeten Sessions vollständig sind. Eine fehlende Session ist KEIN Nulltag: das Konto ist ab diesem Tag unvollständig.
    /// Vor dem Start sind vollständige Sessions „Vorlauf“. Noch nicht beendete Sessions sind offen (weder fehlend noch Nulltag).</summary>
    public static (string? Start, List<string> Days, string? IncompleteFrom, string? IncompleteWhy) FwdAccountDays(IEnumerable<PlannedSessionWindow> expected,
        Func<PlannedSessionWindow, bool> complete, Func<DateOnly, bool> closed, Func<DateOnly, (bool Ok, string? Why)> v1Prior, Func<PlannedSessionWindow, string> why, DateTimeOffset now)
    {
        string? start = null, incFrom = null, incWhy = null;
        var days = new List<string>();
        foreach (var g in expected.GroupBy(w => w.Day).OrderBy(g => g.Key))
        {
            var d = g.Key; string ds = d.ToString("yyyy-MM-dd", Inv);
            if (closed(d)) continue;
            var ended = g.Where(w => now >= w.EndUtc.AddMinutes(5)).OrderBy(w => w.StartUtc).ToList();
            if (start is null)
            {
                if (ended.Count == g.Count() && g.All(complete) && v1Prior(d).Ok) { start = ds; days.Add(ds); }
                continue;
            }
            if (ended.Count == 0) continue;
            var bad = ended.FirstOrDefault(w => !complete(w));
            if (bad is not null) { incFrom = ds; incWhy = $"{bad.Label} {d:dd.MM.}: {why(bad)}"; break; }
            var v1 = v1Prior(d);
            if (!v1.Ok) { incFrom = ds; incWhy = v1.Why; break; }
            days.Add(ds);
        }
        return (start, days, incFrom, incWhy);
    }

    /// <summary>Ansicht aus dem Register (ohne Einlesen; deterministisch).</summary>
    public FwdView ForwardView(DateTimeOffset? nowOverride = null) { lock (FwdLock) return ForwardViewCore(nowOverride); }

    private FwdView ForwardViewCore(DateTimeOffset? nowOverride)
    {
        var cf = LoadFwdConfig();
        var now = nowOverride ?? DateTimeOffset.UtcNow;
        var freeze = DateTimeOffset.Parse(cf.FreezeUtc, Inv);
        var e60 = GetE60(cf.SourceRun) ?? throw new InvalidOperationException($"Referenzlauf {cf.SourceRun} fehlt.");
        var src = GetE30(e60.SourceRun) ?? throw new InvalidOperationException($"Eval30-Lauf {e60.SourceRun} fehlt.");
        var e30 = src.Config; var profile = e60.Profile;
        decimal tick = src.TickSize, pv = src.PointValue, fee = e30.FeePerSideUsd, plannedCost = 2m * fee + 2m * e30.PlannedSlipTicks * tick * pv;
        var model = e60.Models.First(m => m.Key == cf.Model);
        var ledger = LoadFwdLedger();
        var checks = new List<L21Check>();

        // ---------------- Referenzen unverändert (historischer Bericht bekommt keine neuen Zahlen)
        foreach (var r in cf.References)
        {
            var p = Path.Combine(RepoRoot, r.Path.Replace('/', Path.DirectorySeparatorChar));
            string act = File.Exists(p) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))).ToLowerInvariant() : "fehlt";
            checks.Add(new($"Referenz unverändert: {r.Path}", r.Sha256[..12], act.Length > 12 ? act[..12] : act, act == r.Sha256));
        }

        // ---------------- Sessions: Forschung + abgeschlossene vollständige Vorwärtssessions
        var research = Sessions("MNQ");
        var fwd = new List<Sess>();
        foreach (var e in ledger.Where(x => x.Status == FwdComplete))
        {
            var d = DateOnly.ParseExact(e.Day, "yyyy-MM-dd", Inv);
            var w = _plan.WindowsFor(d).FirstOrDefault(x => x.Key == e.Session);
            var p = FwdSessionPath(e.Session, e.Day);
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
            if (FwdClosed(cf, pd)) return (true, $"Vortag {pd:dd.MM.} Börse geschlossen – wie in der Referenz kein NY-POC-Level");
            return (false, $"NY-Vortagsprofil {pd:dd.MM.yyyy} 09:30–12:00 fehlt – kein Ersatzlevel");
        }

        // ---------------- Kandidaten (alle Vorwärtssessions) für 1 und 2 Ticks
        var fIdx = all.Select((s, i) => (s, i)).Where(x => complete.ContainsKey((x.s.W.Key, x.s.W.Day))).Select(x => x.i).ToList();
        var (cands, v1rows, oipRes) = fIdx.Count > 0 ? FwdCandidates(all, fIdx, tick, pv, fee, new[] { cf.PrimarySlip, cf.StressSlip })
            : (new[] { cf.PrimarySlip, cf.StressSlip }.Distinct().ToDictionary(x => x, _ => new Dictionary<string, List<LtTrade>> { ["V1"] = new(), ["OIP-P"] = new(), ["OIP-D"] = new() }), new List<OfV2Row>(), new List<(OipResult, Sess)>());

        // ---------------- Kontrolle: der Vorwärtspfad reproduziert die Referenzkandidaten auf den letzten drei Forschungstagen mit beiden Sessions
        {
            var refC = JsonSerializer.Deserialize<Dictionary<string, List<LtTrade>>>(File.ReadAllText(Path.Combine(E60Dir, cf.SourceRun, $"cands.{cf.PrimarySlip}.json")), Json)!;
            var both = research.GroupBy(s => s.W.Day).Where(g => g.Count() == 2).Select(g => g.Key).OrderBy(d => d).TakeLast(3).ToHashSet();
            var idx = research.Select((s, i) => (s, i)).Where(x => both.Contains(x.s.W.Day)).Select(x => x.i).ToList();
            var (pc, _, _) = FwdCandidates(research, idx, tick, pv, fee, new[] { cf.PrimarySlip });
            string Key(LtTrade t) => $"{t.Kind}|{t.Day}|{t.Session}|{t.EntryUtc:O}|{t.Entry}|{t.Exit}|{t.Net1}";
            var days = both.Select(d => d.ToString("yyyy-MM-dd", Inv)).ToHashSet();
            var a = model.Kinds.SelectMany(k => pc[cf.PrimarySlip][k]).Select(Key).OrderBy(x => x, StringComparer.Ordinal).ToList();
            var b = model.Kinds.SelectMany(k => refC[k]).Where(t => days.Contains(t.Day)).Select(Key).OrderBy(x => x, StringComparer.Ordinal).ToList();
            checks.Add(new($"Vorwärtspfad = Referenzpfad: Kandidaten V1 + OIP-P an {string.Join(", ", days.OrderBy(x => x))} wie {cf.SourceRun}", $"{b.Count} Trades",
                $"{a.Count} Trades, {(a.SequenceEqual(b) ? "identisch" : "abweichend")}", a.SequenceEqual(b)));
        }

        // ---------------- Erwartete Sessions seit dem Freeze und Kontotage
        var rows = new List<FwdSessionRow>();
        var expected = new List<PlannedSessionWindow>();
        for (var d = DateOnly.FromDateTime(freeze.UtcDateTime); d <= DateOnly.FromDateTime(now.UtcDateTime); d = d.AddDays(1))
            expected.AddRange(_plan.WindowsFor(d).Where(w => w.StartUtc >= freeze && (w.Key is "London" or "NewYork")));
        var byLedger = ledger.ToDictionary(x => (x.Session, x.Day));
        var (accStart, accDays, incompleteFrom, incompleteWhy) = FwdAccountDays(expected, w => complete.ContainsKey((w.Key, w.Day)), d => FwdClosed(cf, d), V1Prior,
            w => byLedger.TryGetValue((w.Key, w.Day.ToString("yyyy-MM-dd", Inv)), out var le) ? le.Reason : "nicht aufgenommen", now);

        // ---------------- Konto: ein Lauf je Slippage, fortlaufend über alle Kontotage
        var md = new E30ModelDef(model.Key, model.Kinds.Contains("OIP-P") ? "B" : "A", "R0", 3, 0m);
        FwdAccount Account(int slip)
        {
            var c = cands[slip];
            var by = model.Kinds.SelectMany(k => c.GetValueOrDefault(k) ?? new()).Where(t => accDays.Contains(t.Day)).GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));
            var empty = new List<FwdCut>();
            if (accDays.Count == 0)
                return new FwdAccount(slip, null, accStart is null ? "noch nicht gestartet" : "gestartet", null, incompleteFrom, incompleteWhy, "Evaluation", 0m, profile.StartBalance,
                    profile.StartBalance - (profile.StartBalance - profile.MaxLossLimit), profile.ProfitTarget, "Ziel laut Profil", 0m, 0m, 0m, 0m, 0, new(),
                    cf.Horizons.Select(h => new FwdCut(h, "–", "noch nicht gestartet", null, null, null, null, null, null, "–")).ToList(), new());
            var cfg = E30Cfg(LtOpenLoss.OpenSure, E30Risk(md, plannedCost, e30.MaxContracts), plannedCost, pv, slip, tick, keep: true);
            var r = LucidTraderEngine.Run(profile, accDays, by, 0, cfg, accDays.Count);
            var ld = r.Days ?? Array.Empty<LtDay>();
            var drows = ld.Select(x => new FwdDayRow(x.Day, x.Phase, x.Trades, x.DayPnl + x.Payout, x.Balance, x.Mll, x.Profit, x.Required, x.BestDay, x.PossiblePayout, x.Payout, x.Event)).ToList();
            var pays = r.Payouts.Select(p => { var rc = AddBusinessDays(D(p.Day), cf.ReceiptBusinessDays); return new FwdPayout(p.No, p.Day, rc.ToString("yyyy-MM-dd", Inv), p.Gross, p.Trader, rc.Date <= now.UtcDateTime.Date); }).ToList();
            var last = drows.Count > 0 ? drows[^1] : null;
            string phase = r.EvalStatus == LucidTraderEngine.Failed ? "Evaluation verloren" : r.EvalStatus == LucidTraderEngine.Passed
                ? (r.FundedStatus == LucidTraderEngine.Failed ? "Funded verloren" : r.FundedStatus == LucidTraderEngine.Live ? "Live (nicht simuliert)" : "Funded") : "Evaluation";
            decimal? toPass = null; string? toPassNote = null;
            if (phase == "Evaluation" && last is not null) { toPass = Math.Max(0m, last.Required - last.Profit); toPassNote = $"Ziel {last.Required:N0} USD inkl. Consistency (bester Tag {last.BestDay:N2}), Gewinn {last.Profit:N2}"; }
            decimal net = drows.Sum(x => x.DayPnl);
            FwdCut Cut(int h)
            {
                var cut = D(accStart!).AddDays(h - 1); string cs = cut.ToString("yyyy-MM-dd", Inv);
                if (cut.Date > now.UtcDateTime.Date) return new(h, cs, "noch nicht erreicht", null, null, null, null, null, null, "–");
                if (incompleteFrom is not null && string.CompareOrdinal(cs, incompleteFrom) >= 0) return new(h, cs, $"unbekannt – Daten fehlen ab {incompleteFrom}", null, null, null, null, null, null, "–");
                var upto = drows.Where(x => string.CompareOrdinal(x.Day, cs) <= 0).ToList();
                if (upto.Count == 0) return new(h, cs, "erreicht", profile.StartBalance, 0m, null, null, 0m, 0m, "Evaluation");
                var u = upto[^1];
                decimal req = pays.Where(p => string.CompareOrdinal(p.Request, cs) <= 0).Sum(p => p.Gross);
                decimal rec = pays.Where(p => string.CompareOrdinal(p.Receipt, cs) <= 0).Sum(p => p.Trader);
                string ph = ld.FirstOrDefault(x => x.Day == u.Day)?.Phase ?? "–";
                return new(h, cs, "erreicht", u.Balance, upto.Sum(x => x.DayPnl), u.Balance - u.Mll, ph == "Evaluation" ? Math.Max(0m, u.Required - u.Profit) : null, req + u.Possible, rec, ph);
            }
            return new FwdAccount(slip, accStart, incompleteFrom is null ? "fortlaufend" : "unvollständig", accDays[^1], incompleteFrom, incompleteWhy, phase, net,
                last?.Balance ?? profile.StartBalance, last is null ? 0m : last.Balance - last.Mll, toPass, toPassNote, last?.Possible ?? 0m, pays.Sum(p => p.Gross),
                pays.Where(p => p.ReceiptReached).Sum(p => p.Trader), pays.Where(p => !p.ReceiptReached).Sum(p => p.Trader), r.Taken.Count, pays,
                cf.Horizons.Select(Cut).ToList(), drows);
        }
        var prim = Account(cf.PrimarySlip);
        var stress = Account(cf.StressSlip);

        // ---------------- Signale (alle Vorwärtssessions) mit Ausführung im Primärkonto
        var takenIds = new HashSet<int>();
        if (accDays.Count > 0)
        {
            var c = cands[cf.PrimarySlip];
            var by = model.Kinds.SelectMany(k => c.GetValueOrDefault(k) ?? new()).Where(t => accDays.Contains(t.Day)).GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));
            var r = LucidTraderEngine.Run(profile, accDays, by, 0, E30Cfg(LtOpenLoss.OpenSure, E30Risk(md, plannedCost, e30.MaxContracts), plannedCost, pv, cf.PrimarySlip, tick, keep: true), accDays.Count);
            foreach (var t in r.Taken) takenIds.Add(t.Id);
        }
        var qty = 3;
        var signals = new List<FwdSignal>();
        var pc1 = cands[cf.PrimarySlip];
        foreach (var r in v1rows)
        {
            var t = pc1["V1"].FirstOrDefault(x => x.Id == r.Id);
            bool tk = t is not null && takenIds.Contains(t.Id);
            signals.Add(new FwdSignal(r.Id, "V1", r.Session, r.Day, r.Long, r.DecidedAt, r.RefPrice, r.Stop, t is null ? null : Iso(t.EntryUtc), t?.Entry, t is null ? null : Iso(t.ExitUtc), t?.Exit,
                t?.ExitReason, tk, tk ? qty : 0, tk ? t!.Net1 * qty : null, t is null ? "kein Trade (Simulation)" : !accDays.Contains(r.Day) ? "außerhalb des Kontoverlaufs" : tk ? null : "Tagessteuerung/Risiko: nicht genommen"));
        }
        for (int q = 0; q < oipRes.Count; q++)
        {
            var (res, s) = oipRes[q];
            if (res.Price is not { } sg) continue;
            int id = 500000 + q;
            var t = pc1["OIP-P"].FirstOrDefault(x => x.Id == id);
            bool tk = t is not null && takenIds.Contains(t.Id);
            signals.Add(new FwdSignal(id, "OIP-P", s.W.Key, DayOf(s), sg.Long, Iso(sg.DecidedAt), sg.RefPrice, sg.Stop, t is null ? null : Iso(t.EntryUtc), t?.Entry, t is null ? null : Iso(t.ExitUtc), t?.Exit,
                t?.ExitReason, tk, tk ? qty : 0, tk ? t!.Net1 * qty : null, t is null ? "kein Trade (Simulation)" : !accDays.Contains(DayOf(s)) ? "außerhalb des Kontoverlaufs" : tk ? null : "nur vor dem ersten V1-Trade erlaubt / Risiko"));
        }
        signals = signals.OrderBy(s => s.DecidedAt, StringComparer.Ordinal).ToList();

        // ---------------- Meine Entscheidungen und Sessionzeilen
        var decisions = LoadDecisions();
        foreach (var w in expected.OrderBy(w => w.StartUtc))
        {
            string ds = w.Day.ToString("yyyy-MM-dd", Inv);
            string kind, reason; bool v1ok = true; string? v1why = null;
            var (v1o, v1w) = V1Prior(w.Day); v1ok = v1o; v1why = v1w;
            if (FwdClosed(cf, w.Day)) { kind = KClosed; reason = cf.MarketClosedNote; }
            else if (now < w.EndUtc.AddMinutes(5)) { kind = KPending; reason = now < w.StartUtc ? "noch nicht begonnen" : "läuft – Abschluss nach Sessionende"; }
            else if (!complete.ContainsKey((w.Key, w.Day))) { kind = KMissing; reason = byLedger.TryGetValue((w.Key, ds), out var le) ? le.Reason : "nicht aufgenommen (kein Live-Rohstrom im Fenster)"; }
            else if (accDays.Contains(ds)) { kind = KForward; reason = byLedger[(w.Key, ds)].Reason; }
            else if (accStart is null || string.CompareOrdinal(ds, accStart) < 0) { kind = KPrerun; reason = "vollständig aufgenommen; Konto startet erst, wenn London, New York und das NY-Vortagsprofil eines Tages vollständig sind"; }
            else { kind = KAfterGap; reason = incompleteWhy ?? "–"; }
            var sg = signals.Where(s => s.Session == w.Key && s.Day == ds).ToList();
            var mine = decisions.Where(x => !x.Probe && x.Session == w.Key && x.Day == ds && x.Amends is null).ToList();
            rows.Add(new FwdSessionRow(w.Key, ds, Iso(w.StartUtc), Iso(w.EndUtc), kind, reason, v1ok, v1why, sg.Count, sg.Count(s => s.Taken), Math.Round(sg.Where(s => s.Taken).Sum(s => s.Net ?? 0m), 2),
                ForwardCompare(sg, mine, cf.Match, 0.25m), mine.Count));
        }

        var probes = ProbeSessions(freeze);
        string next = NextCall(now, freeze, rows, accStart);
        var notes = new List<string>
        {
            "Historische Prognose (mny-20261211-015000), neuer simulierter Vorwärtsverlauf und echte Bankzahlungen sind getrennt: hier stehen nur simulierte Werte; echte Auszahlungen sind ohne Zahlungsbeleg keine ausgewiesen.",
            $"Tagesgrenze: {cf.DllLabel}.",
            "Primär 1 Tick Slippage je Fill (wie Referenz); 2 Ticks nur als getrennter Stressvergleich.",
            cf.Match.Rule,
        };
        return new FwdView(Iso(now), cf, $"B/R0 aus {cf.SourceRun} · {model.Label} · Kandidaten wie Referenz (V1 s1-ny-poc + OIP-P ohne Delta), Market-Einstieg, 3 MNQ fest, Tagessteuerung wie Eval30, Gebühr {fee:0.00} USD/Seite",
            accStart, rows.Count(r => r.Kind == KForward), rows.Count(r => r.Kind == KMissing), rows.Count(r => r.Kind == KPrerun), ledger.Count(x => x.Status == FwdIncompleteS),
            rows.Count(r => r.Kind == KPending), signals.Count(s => accDays.Contains(s.Day)), prim.Trades, rows, prim, stress, signals, checks, ledger, decisions, next,
            "Live-Empfang: /api/marketdata/live/state (Marktdaten → Live). Merkmal: Status „verbunden“, Instrument MNQ…, Tickgröße 0,25, letzter Trade wenige Sekunden alt.", notes, probes);
    }

    /// <summary>Pre-Freeze-Sessions mit echtem Tick-Strom: nur zum Üben im Replay (zählen nie als Vorwärtstag).</summary>
    private List<FwdProbe> ProbeSessions(DateTimeOffset freeze)
    {
        try
        {
            var inv = TickSessionInventory.Build(CaptureRoot, TickCacheDir, _plan, 0.25m);
            return inv.Sessions.Where(s => s.DuplicateOf is null && s.Status == TickSessionInventory.Suitable && DateTimeOffset.Parse(s.StartUtc, Inv) < freeze)
                .Select(s => new FwdProbe(s.Key, s.Day, s.CaptureId, "Übung: vor dem Freeze aufgenommen – zählt nicht als Vorwärtstag")).ToList();
        }
        catch (IOException) { return new(); }
    }

    private static string NextCall(DateTimeOffset now, DateTimeOffset freeze, List<FwdSessionRow> rows, string? accStart)
    {
        var d = DateOnly.FromDateTime(now.UtcDateTime);
        while (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) d = d.AddDays(1);
        string need = accStart is null
            ? "Für den Kontostart braucht es zuerst eine vollständige NY-Session als Vorlauf (NY-POC), am nächsten Handelstag dann London UND New York vollständig."
            : "Jede London- und New-York-Session vollständig mitschneiden; eine fehlende Session macht das Konto ab dort unvollständig.";
        return $"{need} Vor jeder Session: Backend starten (dotnet run --project src\\TradingBot.DevDashboard\\TradingBot.DevDashboard.csproj --launch-profile http; empfängt die Bridge auf 127.0.0.1:5036 und schreibt nach artifacts/atas-capture), " +
            "in ATAS an einen MNQ-1m-Chart mit Scale 1 (Tickgröße 0,25) den Indikator „OF Live Bridge (read-only)“ hängen, ab 10 Minuten vor Sessionbeginn verbunden lassen. " +
            "Nach Sessionende im Dashboard „Neue Sessions einlesen“ klicken.";
    }

    public FwdRecorder ForwardRecorder()
    {
        var root = CaptureRoot;
        if (!Directory.Exists(root)) return new(Path.GetRelativePath(RepoRoot, root), null, null, 0, null, null, "Noch kein Mitschnittordner – Backend läuft, aber ATAS hat noch nichts gesendet.");
        var f = new DirectoryInfo(root).EnumerateDirectories().SelectMany(d => d.EnumerateFiles("source-*.ndjson")).OrderByDescending(x => x.LastWriteTimeUtc).FirstOrDefault();
        if (f is null) return new(Path.GetRelativePath(RepoRoot, root), null, null, 0, null, null, "Kein Mitschnitt vorhanden.");
        double age = (DateTime.UtcNow - f.LastWriteTimeUtc).TotalSeconds;
        return new(Path.GetRelativePath(RepoRoot, root), f.Directory!.Name, f.Name, f.Length, Iso(new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero)), Math.Round(age, 1),
            age < 30 ? "schreibt gerade (letzte Änderung vor weniger als 30 s)" : "schreibt nicht – letzte Änderung älter als 30 s");
    }

    // ---------------- Meine Entscheidungen (nur anhängen: die erste bleibt, spätere Änderungen sind Nachträge)

    private List<FwdDecision> LoadDecisions()
    {
        if (!File.Exists(FwdDecisionsPath)) return new();
        var res = new List<FwdDecision>();
        foreach (var l in File.ReadLines(FwdDecisionsPath))
        {
            if (string.IsNullOrWhiteSpace(l)) continue;
            try { if (JsonSerializer.Deserialize<FwdDecision>(l, CfgJson) is { } d) res.Add(d); } catch (JsonException) { }
        }
        return res;
    }

    public static readonly string[] FwdVerdicts = { "Long", "Short", "Auslassen" };
    public const string MLive = "während der Session markiert", MBlind = "später im blinden Replay markiert", MKnown = "Ausgang schon bekannt";

    /// <summary>Modus aus den Fakten: „während der Session“ nur, wenn die Erfassung im Sessionfenster liegt; sonst blind, außer Bot war sichtbar oder das Replay lief schon über die Stelle hinaus.</summary>
    public static string DecisionMode(PlannedSessionWindow? w, DateTimeOffset captured, DateTimeOffset market, bool botVisible, DateTimeOffset? seenUntil, bool probe)
    {
        if (!probe && w is not null && captured >= w.StartUtc && captured <= w.EndUtc.AddMinutes(5) && (captured - market).TotalMinutes <= 5) return MLive;
        if (botVisible || (seenUntil is { } su && su > market.AddSeconds(59))) return MKnown;
        return MBlind;
    }

    public FwdDecision AddDecision(FwdDecisionRequest q, DateTimeOffset? nowOverride = null)
    {
        if (q.Session is not ("London" or "NewYork")) throw new ArgumentException("Session London oder NewYork.");
        if (!DateOnly.TryParseExact(q.Day, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var day)) throw new ArgumentException("Tag yyyy-MM-dd.");
        if (!FwdVerdicts.Contains(q.Verdict)) throw new ArgumentException("Entscheidung Long, Short oder Auslassen.");
        if (!DateTimeOffset.TryParse(q.MarketTime, Inv, DateTimeStyles.AssumeUniversal, out var market)) throw new ArgumentException("Marktzeit fehlt.");
        if (q.Verdict != "Auslassen" && q.Trigger is null) throw new ArgumentException("Long/Short braucht einen Triggerpreis.");
        var w = _plan.WindowsFor(day).FirstOrDefault(x => x.Key == q.Session);
        if (w is null || market < w.StartUtc.AddMinutes(-30) || market > w.EndUtc) throw new ArgumentException("Marktzeit liegt nicht in der Session.");
        var now = nowOverride ?? DateTimeOffset.UtcNow;
        DateTimeOffset? seen = DateTimeOffset.TryParse(q.SeenUntil, Inv, DateTimeStyles.AssumeUniversal, out var su) ? su : null;
        lock (FwdLock)
        {
            var all = LoadDecisions();
            if (q.Amends is not null && all.All(d => d.Id != q.Amends)) throw new ArgumentException("Nachtrag zu unbekannter Markierung.");
            string root = q.Amends is null ? null! : (all.First(d => d.Id == q.Amends).Amends ?? q.Amends);
            string mode = DecisionMode(w, now, market, q.BotVisible, seen, q.Probe);
            var d = new FwdDecision($"m{now.ToUnixTimeMilliseconds():x}{all.Count:x}", q.Session, q.Day, Iso(market), Iso(now),
                (q.Source ?? "Tick-Replay atas-capture").Trim()[..Math.Min(80, (q.Source ?? "Tick-Replay atas-capture").Trim().Length)], mode, q.Mode ?? "–", q.Verdict, q.Trigger, q.Stop,
                string.IsNullOrWhiteSpace(q.Reason) ? null : q.Reason.Trim()[..Math.Min(200, q.Reason.Trim().Length)], root, q.Probe);
            Directory.CreateDirectory(FwdDir);
            File.AppendAllText(FwdDecisionsPath, JsonSerializer.Serialize(d, Json) + "\n");
            return d;
        }
    }

    /// <summary>Vergleich je Session: „Bot und ich“, „nur Bot“, „nur ich“, „nicht bewertet“ (keine Markierung = nicht bewertet, nie „kein Setup“).</summary>
    public static string ForwardCompare(IReadOnlyList<FwdSignal> bot, IReadOnlyList<FwdDecision> mine, FwdMatchRule rule, decimal tick)
    {
        if (mine.Count == 0) return "nicht bewertet";
        var marks = mine.Where(m => m.Verdict is "Long" or "Short").ToList();
        var used = new HashSet<string>(); int both = 0, onlyBot = 0;
        foreach (var s in bot)
        {
            var hit = marks.FirstOrDefault(m => !used.Contains(m.Id) && Same(s, m, rule, tick));
            if (hit is not null) { used.Add(hit.Id); both++; } else onlyBot++;
        }
        int onlyMe = marks.Count(m => !used.Contains(m.Id));
        var parts = new List<string>();
        if (both > 0) parts.Add($"Bot und ich {both}"); if (onlyBot > 0) parts.Add($"nur Bot {onlyBot}"); if (onlyMe > 0) parts.Add($"nur ich {onlyMe}");
        return parts.Count == 0 ? "beide kein Einstieg" : string.Join(" · ", parts);
    }

    public static bool Same(FwdSignal s, FwdDecision m, FwdMatchRule rule, decimal tick) =>
        m.Session == s.Session && m.Day == s.Day && (m.Verdict == "Long") == s.Long && m.Verdict != "Auslassen"
        && Math.Abs((DateTimeOffset.Parse(m.MarketTime, Inv) - DateTimeOffset.Parse(s.DecidedAt, Inv)).TotalMinutes) <= rule.MaxMinutes
        && m.Trigger is { } tr && Math.Abs(tr - s.RefPrice) / tick <= rule.MaxTicks;

    /// <summary>Replay-Daten einer Session: echte Trades (Vorwärts aus dem Register, Übung direkt aus dem Mitschnitt), Bot-Signale, meine Markierungen.</summary>
    public FwdReplay? ForwardReplay(string key, string day, bool probe) { lock (FwdLock) return ForwardReplayCore(key, day, probe); }

    private FwdReplay? ForwardReplayCore(string key, string day, bool probe)
    {
        if (key is not ("London" or "NewYork") || !DateOnly.TryParseExact(day, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var d)) return null;
        var w = _plan.WindowsFor(d).FirstOrDefault(x => x.Key == key);
        if (w is null) return null;
        var decisions = LoadDecisions().Where(x => x.Session == key && x.Day == day && x.Probe == probe).ToList();
        if (!probe)
        {
            var tp = FwdTapePath(key, day);
            if (!File.Exists(tp)) return new FwdReplay(key, day, Iso(w.StartUtc), Iso(w.EndUtc), Iso(w.CloseOutUtc), "–", false, false, new(), new(), decisions, "keine abgeschlossene Vorwärtssession mit Trades");
            var view = ForwardView();
            var le = view.Ledger.First(x => x.Session == key && x.Day == day);
            return new FwdReplay(key, day, Iso(w.StartUtc), Iso(w.EndUtc), Iso(w.CloseOutUtc), $"atas-capture/{le.CaptureId}/{le.SourceFile} (Rohstrom Scale 1)", false, true, ReadTape(tp),
                view.Signals.Where(s => s.Session == key && s.Day == day).ToList(), decisions, null);
        }
        var inv = TickSessionInventory.Build(CaptureRoot, TickCacheDir, _plan, 0.25m);
        var ts = inv.Sessions.FirstOrDefault(s => s.Key == key && s.Day == day && s.DuplicateOf is null && s.Status == TickSessionInventory.Suitable);
        if (ts is null) return null;
        var ticks = TickSessionInventory.LoadTicks(CaptureRoot, ts.CaptureId, ts.SourceFile, w.StartUtc, w.EndUtc, "MNQ").Where(t => t.Timestamp < w.EndUtc).ToList();
        var tape = ticks.Select(t => new FwdTick(t.Timestamp.ToUnixTimeMilliseconds(), t.Price, t.Volume, t.Aggressor == AggressorSide.Buy ? 1 : t.Aggressor == AggressorSide.Sell ? -1 : 0)).ToList();
        // Bot-Signale der Übungssession mit demselben Pfad (V1 nur, wenn das NY-Vortagsprofil vorliegt)
        var (bars, fp) = FwdBars(ticks, "MNQ");
        var probePath = Path.Combine(FwdDir, "probe", $"{key}_{day}.json.gz");
        WriteFwdSession(probePath, w, ts.CaptureId, bars, fp);
        _fpOverride[w.Id] = probePath;
        var research = Sessions("MNQ");
        var all = research.Concat(new[] { new Sess(w, bars) }).OrderBy(s => s.W.StartUtc).ToList();
        int idx = all.FindIndex(s => s.W.Id == w.Id);
        var cf = LoadFwdConfig(); var e60 = GetE60(cf.SourceRun)!; var src = GetE30(e60.SourceRun)!;
        var (c, v1, oip) = FwdCandidates(all, new[] { idx }, src.TickSize, src.PointValue, src.Config.FeePerSideUsd, new[] { cf.PrimarySlip });
        _fpOverride.Remove(w.Id); _vol.Remove(w.Id);
        var sig = new List<FwdSignal>();
        foreach (var r in v1) { var t = c[cf.PrimarySlip]["V1"].FirstOrDefault(x => x.Id == r.Id); sig.Add(new FwdSignal(r.Id, "V1", key, day, r.Long, r.DecidedAt, r.RefPrice, r.Stop, t is null ? null : Iso(t.EntryUtc), t?.Entry, t is null ? null : Iso(t.ExitUtc), t?.Exit, t?.ExitReason, false, 0, t is null ? null : t.Net1 * 3, "Übung – kein Konto")); }
        if (oip.Count > 0 && oip[0].R.Price is { } op) { var t = c[cf.PrimarySlip]["OIP-P"].FirstOrDefault(); sig.Add(new FwdSignal(500000, "OIP-P", key, day, op.Long, Iso(op.DecidedAt), op.RefPrice, op.Stop, t is null ? null : Iso(t.EntryUtc), t?.Entry, t is null ? null : Iso(t.ExitUtc), t?.Exit, t?.ExitReason, false, 0, t is null ? null : t.Net1 * 3, "Übung – kein Konto")); }
        bool v1ok = all.Any(s => s.W.Key == "NewYork" && s.W.Day == NyPocReactionV1.PreviousWeekday(d));
        return new FwdReplay(key, day, Iso(w.StartUtc), Iso(w.EndUtc), Iso(w.CloseOutUtc), $"atas-capture/{ts.CaptureId}/{ts.SourceFile} (Rohstrom Scale 1)", true, true, tape,
            sig.OrderBy(s => s.DecidedAt, StringComparer.Ordinal).ToList(), decisions, v1ok ? "Übung vor dem Freeze – zählt nicht." : "Übung vor dem Freeze – zählt nicht. V1 nicht auswertbar: NY-Vortagsprofil fehlt (kein Ersatzlevel); gezeigt nur OIP-P.");
    }
}
