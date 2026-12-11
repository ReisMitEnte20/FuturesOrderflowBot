using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TradingBot.Application.MarketState;
using TradingBot.Application.MarketState.Parity;
using TradingBot.Application.MarketState.Setups;
using TradingBot.Application.Sessions;
using TradingBot.Backtesting;
using TradingBot.DevDashboard.Services.Live;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;
using TradingBot.Infrastructure.MarketData;
using TradingBot.Core.Interfaces;
using TradingBot.Research.Orderflow;

namespace TradingBot.DevDashboard.Services.Mtf;

// =====================================================================================================================
// Multi-Timeframe-Orderflow-Lauf (5m / 1m / rangeXV gleichzeitig) über die BESTEHENDE Tick-Engine. Datenprüfung vor dem
// Start, Entscheidungsspur beim Entscheiden, deterministischer Trade-Rewind durch Wiederholung ab Sessionbeginn.
// =====================================================================================================================

public sealed record MtfRunRequest
{
    /// <summary>synthetic | recording | atas-capture (Referenzmitschnitt der Bridge: ein geordneter Marktstrom)</summary>
    public string Dataset { get; init; } = "synthetic";
    public int Seed { get; init; } = 7;
    public int Minutes { get; init; } = 90;
    /// <summary>Handelstag (yyyy-MM-dd) bei Dataset=recording.</summary>
    public string? Day { get; init; }
    /// <summary>London | NewYork | both</summary>
    public string Sessions { get; init; } = "NewYork";
    public string Strategy { get; init; } = MtfFunctionTestStrategy.Id;
    public decimal OneMinuteDeltaMin { get; init; } = 20m;
    public int RangePeriod { get; init; } = 4;
    /// <summary>4RxV-Scale für alle Sessions erzwingen (sonst: je Session aus dem Sessionplan; beim ATAS-Mitschnitt aus dem Chart).</summary>
    public int? RangeScale { get; init; }
    /// <summary>Ausdrücklich gewählter Demonstrationslauf auf generierten Replay-Ereignissen (bleibt im Bericht erkennbar).</summary>
    public bool DemoWithGenerated { get; init; }
    public decimal InitialBalance { get; init; } = 10_000m;
    public int CloseOutMinutes { get; init; } = 5;
    /// <summary>Mitschnitt-Id bei Dataset=atas-capture.</summary>
    public string? CaptureId { get; init; }
    /// <summary>Marktzeiten T (ISO, UTC), an denen der Beobachter den Zustand aller drei Sichten festhält.</summary>
    public IReadOnlyList<string>? Checkpoints { get; init; }
    /// <summary>Quelle (Chart), deren Tradestrom der Bot erhält (Standard: erste Quelle mit hello).</summary>
    public int? CaptureMarketSource { get; init; }
    /// <summary>Daten nur bis einschließlich dieser Marktzeit (Prüfung „Lauf bis T = längerer Lauf bis T“).</summary>
    public string? CutAtUtc { get; init; }
    /// <summary>Scale der Kontextcharts ausdrücklich setzen (z. B. wenn im Mitschnitt kein 1m-/5m-Chart lief): 1m / 5m.</summary>
    public int? M1Scale { get; init; }
    public int? M5Scale { get; init; }
    /// <summary>Start C im Lauf: ATAS-Range-XV-Quelle des Mitschnitts, deren Zwischenstand die 4RxV-Kette einmal übernimmt.</summary>
    public int? StartCRefSource { get; init; }
    /// <summary>Dataset=synthetic-setup: Abnahmeszenario (long-ziel | short-stop | filter-vergleich).</summary>
    public string? Scenario { get; init; }
    /// <summary>Testfenster-Beginn (UTC): Daten davor dienen nur dem Aufbau der Indikatoren (Vorlauf); Einstiege und Zählung erst ab hier.
    /// Ende = <see cref="CutAtUtc"/> (spätere Daten werden nicht geladen). Session-Close <see cref="CloseOutMinutes"/> vor dem Ende.</summary>
    public string? EvaluateFromUtc { get; init; }
    /// <summary>Paper: Marktzeit, zu der „Paper stoppen“ gedrückt wurde (danach keine Einstiege, offene Position wird glattgestellt).</summary>
    public string? PaperStopAtUtc { get; init; }
    /// <summary>Dataset=tick-sessions: letzter Handelstag (yyyy-MM-dd) des Zeitraums [Day, ToDay].</summary>
    public string? ToDay { get; init; }
    /// <summary>Slippage je Fill in Ticks (leer = Gebührenprofil). Nur für die Kosten-Sensitivität.</summary>
    public decimal? SlippageTicks { get; init; }
}

/// <summary>Ergebnis des Setup-Beobachters (gespeicherte Entscheidungen; das Dashboard rechnet nichts nach).</summary>
public sealed record MtfSetupReport(string Rule, string Version, IReadOnlyList<SetupCandidate> Candidates, IReadOnlyList<SetupLevel> Levels, IReadOnlyList<SetupStep> Notes,
    string? StartC, string Fingerprint)
{
    /// <summary>Beobachter | Basis | Basis + HVN + Heavy Absorption</summary>
    public string Variant { get; init; } = "Beobachter";
    public string? TestModel { get; init; }
    /// <summary>Kennzahlen je Variante (gezählt im Backend aus den gespeicherten Entscheidungen).</summary>
    public IReadOnlyList<MtfCount> Counts { get; init; } = Array.Empty<MtfCount>();
    /// <summary>Nur synthetische Abnahme: vor dem Lauf festgelegte Handrechnung neben dem Engine-Ergebnis.</summary>
    public IReadOnlyList<MtfHandCalcRow> HandCalc { get; init; } = Array.Empty<MtfHandCalcRow>();
    public IReadOnlyList<string> ExpectedVerdicts { get; init; } = Array.Empty<string>();
    public string? HandCalcText { get; init; }
    /// <summary>Testfenster (UTC); Kennzahlen zählen nur Kandidaten mit Ausbruch darin. null = ganzer Lauf.</summary>
    public DateTimeOffset? WindowFrom { get; init; }
    public DateTimeOffset? WindowTo { get; init; }
}
public sealed record MtfCount(string Label, int Count, string? Note = null);
public sealed record MtfHandCalcRow(string Case, string Field, string Expected, string Engine, bool Equal);

public sealed record MtfDataStatement(string Category, string Text);
public sealed record MtfRequirement(string Need, string Availability, string Status, string Text);
/// <summary>Datenherkunft des Segments: „Generierte Replay-Ticks“ | „Echte Einzeltrades belegt“ | „Herkunft unbekannt“ (+ Beleg).</summary>
public sealed record MtfSegmentInfo(string Id, string Session, string Day, string WindowStartUtc, string WindowEndUtc, string? RecordingId, string Provenance,
    IReadOnlyDictionary<string, string> Streams, long? Drops, string? Conflict, long Events)
{
    public string Origin { get; init; } = TradingBot.DevDashboard.Services.Live.DataOrigin.Unknown;
    public string OriginEvidence { get; init; } = "";
}
public sealed record MtfDataCheck(string Dataset, string Label, IReadOnlyList<MtfSegmentInfo> Segments, IReadOnlyList<MtfDataStatement> Statements,
    IReadOnlyList<MtfRequirement> Requirements, bool Runnable, bool RequiresDemoFlag, IReadOnlyList<string> Blockers, string RangeSemantics);

public sealed record MtfTradeEvent(string Kind, long EventIndex, string TimeUtc, decimal? Price, string Text);
public sealed record MtfTrade(int Index, string Session, string Side, int Qty, string EntryTimeUtc, decimal EntryPrice, string ExitTimeUtc, decimal ExitPrice,
    decimal GrossPnL, decimal Fees, decimal NetPnL, decimal BalanceAfter, int? EntryTraceId, int? ExitTraceId, long? SignalEvent, long? EntryFillEvent,
    long? ExitSignalEvent, long? ExitFillEvent, IReadOnlyList<MtfTradeEvent> Events, string Explanation, string? EntrySignalId, string? EntryOrderId, string? EntryFillId,
    string? ExitOrderId, string? ExitFillId);

public sealed record MtfRunResult
{
    public string RunId { get; init; } = "";
    public string CreatedUtc { get; init; } = "";
    public string Status { get; init; } = "";
    public string? Error { get; init; }
    public MtfRunRequest Request { get; init; } = new();
    public MtfDataCheck? DataCheck { get; init; }
    public bool IsDemonstration { get; init; }
    public string RunKind { get; init; } = "";
    public string Strategy { get; init; } = "";
    public string StrategyVersion { get; init; } = "";
    public IReadOnlyDictionary<string, string> Parameters { get; init; } = new Dictionary<string, string>();
    public string Symbol { get; init; } = "";
    public decimal TickSize { get; init; }
    public decimal PointValue { get; init; }
    public decimal FeePerSide { get; init; }
    public decimal SlippageTicks { get; init; }
    public string RangeSemantics { get; init; } = "";
    public string ProcessingOrder { get; init; } = "";
    public long Events { get; init; }
    public IReadOnlyList<MtfTrade> Trades { get; init; } = Array.Empty<MtfTrade>();
    public IReadOnlyList<DecisionTrace> Traces { get; init; } = Array.Empty<DecisionTrace>();
    public IReadOnlyList<PositionTransition> Transitions { get; init; } = Array.Empty<PositionTransition>();
    public decimal StartBalance { get; init; }
    public decimal EndBalance { get; init; }
    public decimal NetPnL { get; init; }
    public decimal GrossPnL { get; init; }
    public decimal Fees { get; init; }
    public decimal MaxDrawdown { get; init; }
    public string FinalPosition { get; init; } = "Flat";
    public decimal OpenValuation { get; init; }
    public string Fingerprint { get; init; } = "";
    public double ElapsedSeconds { get; init; }
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();
    /// <summary>Nur beim ATAS-Paritätsbeobachter: was die Strategie je Sicht lesen konnte.</summary>
    public IReadOnlyList<ParityObservation> ParityObservations { get; init; } = Array.Empty<ParityObservation>();
    public string? ParitySessionRule { get; init; }
    public CaptureStreamCheck? CaptureStream { get; init; }
    /// <summary>Ab wann jede Session verlässlich auswertbar war (4RxV eingeschwungen, vollständige Kerzen) und wie viele Einstiege gesperrt wurden.</summary>
    public IReadOnlyList<SegmentReadiness> Readiness { get; init; } = Array.Empty<SegmentReadiness>();
    public int BlockedSignals { get; init; }
    /// <summary>Scales der Kontextcharts im Lauf (1m, 5m); 0 = Rohpreis.</summary>
    public IReadOnlyDictionary<string, int> ContextScales { get; init; } = new Dictionary<string, int>();
    /// <summary>Nur beim Setup-Beobachter.</summary>
    public MtfSetupReport? Setup { get; init; }
    /// <summary>Nur bei „POI-Pullback V1“ (echte Ticks): Kandidaten, Schatten, Trichter, Vergleich.</summary>
    public MtfPullbackReport? PoiPullback { get; init; }
}

public sealed record MtfReplayWindow(string RunId, int Trade, string FromUtc, string ToUtc, long FromEvent, long ToEvent, bool Reproduced, string? FirstDifference,
    IReadOnlyList<object[]> Events, IReadOnlyList<object[]> States, IReadOnlyDictionary<string, IReadOnlyList<object[]>> ClosedBars,
    IReadOnlyList<DecisionTrace> Traces, IReadOnlyList<PositionTransition> Transitions, MtfTrade? TradeInfo, string StateLegend, string BarLegend)
{
    public SetupCandidate? Setup { get; init; }
    /// <summary>„POI-Pullback V1“: der geöffnete Kandidat (gelbe Box, Schritte mit Ereignis/Zeit).</summary>
    public TradingBot.Application.Strategies.Research.PoiPullback.PpCase? Pullback { get; init; }
    /// <summary>„POI-Pullback V1“: alle Heavy-Absorption-Marker (1m, Nachbau), die die Wiederholung im Fenster kannte – je mit Ereignis, ab dem sie bekannt waren.</summary>
    public IReadOnlyList<TradingBot.Application.Strategies.Research.PoiPullback.PpAbsorption> PullbackMarkers { get; init; } = Array.Empty<TradingBot.Application.Strategies.Research.PoiPullback.PpAbsorption>();
    /// <summary>Ereignis, auf das der Cursor beim Öffnen springt (15 s vor Trigger/letztem Schritt, begrenzt auf die Aufnahme).</summary>
    public long? StartEvent { get; init; }
    public IReadOnlyList<SetupLevel> Levels { get; init; } = Array.Empty<SetupLevel>();
    /// <summary>Hinweise der Regel (Level gültig, Level-Bilanz, Vorgeschichte fehlt); die Anzeige zeigt nur, was am Cursor schon bekannt war.</summary>
    public IReadOnlyList<SetupStep> SetupNotes { get; init; } = Array.Empty<SetupStep>();
    public string? SetupStartC { get; init; }
}

public sealed class MtfRunService
{
    public const string Order = "Je Ereignis: (1) offene Orders der Engine werden mit diesem Ereignis gefüllt, (2) Barabschlüsse aller drei Sichten werden erkannt, (3) das Ereignis fließt in Bars und Sessionkontext, (4) die Strategie entscheidet auf diesem Zustand, (5) eine Order daraus ist frühestens beim nächsten Ereignis füllbar. Zeitbars gelten als geschlossen mit dem ersten Ereignis ab ihrem Ende. Gleiche Zeitstempel: Reihenfolge der Quelldatei.";

    private readonly BacktestApiService _bt;
    private readonly TickReplayService? _replay;
    private readonly RecordingProvenanceService? _prov;
    private readonly string _dir;
    /// <summary>4RxV-Scale je Session (Sessionplan „rangeXvScale“, z. B. London 2, NewYork 4).</summary>
    public IReadOnlyDictionary<string, int> RangeScaleBySession { get; init; } = new Dictionary<string, int>();
    /// <summary>Scale der Kontextcharts wie im ATAS-Workspace (Sessionplan „contextChartScales“, z. B. 1m 4, 5m 6).</summary>
    public IReadOnlyDictionary<string, int> ContextChartScales { get; init; } = new Dictionary<string, int>();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Ordner der Referenzmitschnitte (artifacts/atas-capture).</summary>
    public string? CaptureRoot { get; init; }
    /// <summary>Paper-Läufe (artifacts/paper-runs/&lt;Lauf&gt;/ticks.ndjson = exakt die Trades, die der Paper-Lauf verarbeitet hat).</summary>
    public string? PaperRoot { get; init; }
    /// <summary>Sessionplan (London + New York) für den Paper-Modus.</summary>
    public TradingSessionSchedule? Schedule { get; init; }
    /// <summary>Zwischenspeicher des Tick-Session-Inventars (je Dateistand).</summary>
    public string? InventoryCacheDir { get; init; }

    /// <summary>Paper und Backtest „echte Tick-Sessions“ verwenden denselben Pfad (PaperSessionGate + Sessionplan).</summary>
    public static bool UsesPaperPath(MtfRunRequest r) => r.Dataset is "paper" or "tick-sessions";
    /// <summary>Vorlauf vor Sessionbeginn (wie der Paper-Modus beim Nachlesen des Mitschnitts).</summary>
    public const double WarmupHours = 8;

    /// <summary>Welche London-/New-York-Sessions der Mitschnitte echte Tick-Reihenfolge haben (Rohstrom, live, lückenlos).</summary>
    public async Task<TickSessionInventoryResult> TickSessionsAsync(CancellationToken ct = default)
    {
        if (Schedule is null || CaptureRoot is null) throw new InvalidOperationException("Sessionplan oder Mitschnittordner fehlt.");
        decimal tick = await InstrumentTickAsync(ct);
        return TickSessionInventory.Build(CaptureRoot, InventoryCacheDir ?? Path.Combine(_dir, "..", "tick-sessions"), Schedule, tick);
    }

    private TickSessionInventoryResult? _inv;
    private TickSessionInventoryResult Inventory() => _inv is { } i && DateTimeOffset.UtcNow - AtasLiveFeed.ParseTime(i.CreatedUtc) < TimeSpan.FromMinutes(2) ? i
        : _inv = TickSessionsAsync().GetAwaiter().GetResult();

    /// <summary>Ausgewählte geeignete Sessions eines tick-sessions-Laufs (Zeitraum [Day, ToDay], Sessions).</summary>
    public List<TickSession> SelectedSessions(MtfRunRequest r)
    {
        string from = r.Day ?? "0000-00-00", to = r.ToDay ?? r.Day ?? "9999-99-99";
        var keys = r.Sessions == "both" ? new[] { "London", "NewYork" } : new[] { r.Sessions };
        return Inventory().Sessions.Where(x => x.Status == TickSessionInventory.Suitable && keys.Contains(x.Key)
            && string.CompareOrdinal(x.Day, from) >= 0 && string.CompareOrdinal(x.Day, to) <= 0).ToList();
    }

    private TradingSessionSchedule ScheduleFor(MtfRunRequest r)
    {
        if (Schedule is null) throw new InvalidOperationException("Sessionplan fehlt.");
        if (r.Dataset != "tick-sessions" || r.Sessions == "both") return Schedule;
        return new TradingSessionSchedule(Schedule.Definitions.Where(d => d.Key == r.Sessions).ToList(), Schedule.CloseOutBeforeEnd);
    }

    private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    public MtfRunService(BacktestApiService bt, TickReplayService? replay, RecordingProvenanceService? prov, string runsDir)
    {
        _bt = bt; _replay = replay; _prov = prov; _dir = runsDir;
    }

    // ------------------------------------------------------------------------------------------------ Datensatz

    private sealed record Segment(SessionSegment Seg, MtfSegmentInfo Info, Func<CancellationToken, Task<List<MarketTick>>> Load);

    private List<Segment> Segments(MtfRunRequest r, int closeOut)
    {
        var res = new List<Segment>();
        if (r.Dataset == "synthetic-setup")
        {
            var sc = SetupScenarios.Get(r.Scenario ?? "long-ziel");
            var seg = new SessionSegment($"synthetic-setup:{sc.Key}", "NewYork", sc.Label, DateOnly.FromDateTime(sc.Start.UtcDateTime), sc.Start, sc.End, sc.End.AddMinutes(-closeOut));
            res.Add(new Segment(seg, new MtfSegmentInfo(seg.Id, "NewYork", sc.Start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Iso(sc.Start), Iso(sc.End), null,
                "synthetisch (Abnahme, keine Marktdaten): " + sc.Description,
                new Dictionary<string, string> { ["Trades"] = "synthetisch (festgelegt)", ["Tape"] = "fehlt", ["BBO"] = "fehlt", ["DOM"] = "fehlt" }, 0, null, sc.Ticks.Count)
                { Origin = "Synthetisch (keine Marktdaten)", OriginEvidence = "festgelegte Abnahmefälle" }, _ => Task.FromResult(sc.Ticks.ToList())));
            return res;
        }
        if (r.Dataset == "synthetic")
        {
            var start = new DateTimeOffset(2026, 1, 15, 14, 30, 0, TimeSpan.Zero);
            var end = start.AddMinutes(Math.Clamp(r.Minutes, 10, 390));
            var seg = new SessionSegment("synthetic", "NewYork", "Synthetisch (New York)", DateOnly.FromDateTime(start.UtcDateTime), start, end, end.AddMinutes(-closeOut));
            var ticks = MtfSyntheticSession.Generate(r.Seed, start, (int)(end - start).TotalMinutes);
            res.Add(new Segment(seg, new MtfSegmentInfo("synthetic", "NewYork", "2026-01-15", Iso(start), Iso(end), null, "synthetisch (Funktionstest, keine Marktdaten)",
                new Dictionary<string, string> { ["Trades"] = "synthetisch", ["Tape"] = "fehlt", ["BBO"] = "fehlt", ["DOM"] = "fehlt" }, 0, null, ticks.Count)
                { Origin = "Synthetisch (keine Marktdaten)", OriginEvidence = "Funktionstest" },
                _ => Task.FromResult(ticks)));
            return res;
        }
        if (r.Dataset == "atas-capture")
        {
            if (CaptureRoot is null || string.IsNullOrWhiteSpace(r.CaptureId)) throw new ArgumentException("Mitschnitt fehlt (CaptureId).");
            var cap = AtasCaptureReader.Load(CaptureRoot, r.CaptureId!, "MNQ", r.CaptureMarketSource);
            var ticks = cap.Ticks.ToList();
            if (r.CutAtUtc is { Length: > 0 } cut) { var c = AtasLiveFeed.ParseTime(cut); ticks = ticks.Where(t => t.Timestamp <= c).ToList(); }
            var start = cap.FirstTrade ?? DateTimeOffset.UtcNow; var end = (ticks.LastOrDefault()?.Timestamp ?? start).AddTicks(1);
            // Beobachtet ab Verbindung der Marktquelle (empfängt ab dann jeden Trade), auch wenn der erste Trade später kommt (z. B. Globex-Eröffnung).
            if (cap.Sources.FirstOrDefault(x => x.Source == cap.Stream.MarketSource)?.ConnectedUtc is { } con && con < start) start = con;
            var capDay = DateOnly.FromDateTime(start.UtcDateTime);
            var origin = CaptureOrigin(cap, ticks);
            bool live = origin.Origin == TradingBot.DevDashboard.Services.Live.DataOrigin.Real;
            string key = live ? "ATAS-Live" : "ATAS-Replay";
            // Datenlücken (> 60 s ohne Trade) teilen den Mitschnitt in Abschnitte: danach beginnen Bars, 4RxV-Ketten, Setup-Kandidaten und
            // Filter-Vorgeschichte neu; kein Trade geht verloren (DataGaps.Split). Je Lücke: Börsenpause, belegter Feed-Ausfall oder unbelegt.
            var bounds = DataGaps.Split(ticks, start, end, LoadFeedOutages(r.CaptureId!));
            DateTimeOffset? evalFrom = r.EvaluateFromUtc is { Length: > 0 } ef ? AtasLiveFeed.ParseTime(ef) : null;
            for (int k = 0; k < bounds.Count; k++)
            {
                var bk = bounds[k];
                var part = ticks.GetRange(bk.From, bk.To - bk.From);
                var s0 = bk.StartUtc; var s1 = bk.EndUtc;
                var close = k == bounds.Count - 1 && evalFrom is not null ? s1.AddMinutes(-r.CloseOutMinutes) : s1;
                string sid = bounds.Count == 1 ? $"capture:{r.CaptureId}" : $"capture:{r.CaptureId}:{k + 1}";
                string label = (live ? "ATAS-Live (Mitschnitt)" : "ATAS-Replay (Mitschnitt)")
                    + (bounds.Count == 1 ? "" : $" · Abschnitt {k + 1}/{bounds.Count}" + (bk.GapBefore is { } g0 ? $" nach Datenlücke ab {s0:HH:mm:ss} UTC ({g0.KindText})" : ""));
                var seg = new SessionSegment(sid, key, label, DateOnly.FromDateTime(s0.UtcDateTime), s0, s1, close);
                string gapNote = bk.GapBefore is { } g ? $"; Datenlücke {g.Seconds:0} s davor: {g.KindText} – {g.Evidence}" : "";
                res.Add(new Segment(seg, new MtfSegmentInfo(seg.Id, key, DateOnly.FromDateTime(s0.UtcDateTime).ToString("yyyy-MM-dd"), Iso(s0), Iso(s1), r.CaptureId,
                    $"{(live ? "ATAS live" : "ATAS-Replay")} über OF Live Bridge, Marktquelle = Quelle {cap.Stream.MarketSource}; jeder Trade genau einmal{gapNote}",
                    new Dictionary<string, string> { ["Trades"] = live ? "ATAS live (Bridge, eine Quelle)" : "ATAS-Replay (Bridge, eine Quelle)", ["Tape"] = "fehlt", ["BBO"] = "nicht verwendet", ["DOM"] = "nicht verwendet" },
                    k == 0 ? cap.Stream.SeqMissing : 0, null, part.Count) { Origin = origin.Origin, OriginEvidence = origin.Evidence }, _ => Task.FromResult(part)));
            }
            return res;
        }
        if (r.Dataset == "tick-sessions")
        {
            if (CaptureRoot is null) throw new InvalidOperationException("Mitschnittordner fehlt.");
            // Je Aufnahme-Datei: Vorlauf (bis 8 h, wie Paper) + Session; überlappende Bereiche zusammengelegt → jeder Trade genau einmal.
            foreach (var g in SelectedSessions(r).GroupBy(x => (x.CaptureId, x.SourceFile)))
            {
                var ranges = g.Select(x => (From: Later(AtasLiveFeed.ParseTime(x.StartUtc).AddHours(-WarmupHours), AtasLiveFeed.ParseTime(x.CoverageFromUtc!)), To: AtasLiveFeed.ParseTime(x.EndUtc), S: x))
                    .OrderBy(x => x.From).ToList();
                var merged = new List<(DateTimeOffset From, DateTimeOffset To, List<TickSession> S)>();
                foreach (var x in ranges)
                    if (merged.Count > 0 && x.From <= merged[^1].To) merged[^1] = (merged[^1].From, Later(merged[^1].To, x.To), merged[^1].S.Append(x.S).ToList());
                    else merged.Add((x.From, x.To, new List<TickSession> { x.S }));
                foreach (var m in merged)
                {
                    var (cap, file) = g.Key; var mm = m;
                    string sid = $"ticks:{cap}:{m.From:yyyyMMddHHmm}";
                    var seg = new SessionSegment(sid, m.S[0].Key, string.Join(" + ", m.S.Select(x => $"{x.Label} {x.Day}")), DateOnly.FromDateTime(m.From.UtcDateTime), m.From, m.To, m.To);
                    res.Add(new Segment(seg, new MtfSegmentInfo(sid, string.Join("+", m.S.Select(x => x.Key)), m.S[0].Day, Iso(m.From), Iso(m.To), cap,
                        $"ATAS live über OF Live Bridge, Rohstrom {file} (Scale 1), echte Tick-Reihenfolge; Vorlauf ab {m.From:HH:mm} UTC nur für Indikatoren",
                        new Dictionary<string, string> { ["Trades"] = "ATAS live (Rohstrom Scale 1)", ["Tape"] = "fehlt", ["BBO"] = "nicht verwendet", ["DOM"] = "nicht verwendet" },
                        0, null, (int)Math.Min(int.MaxValue, m.S.Sum(x => x.SessionTrades)))
                        { Origin = TradingBot.DevDashboard.Services.Live.DataOrigin.Real, OriginEvidence = string.Join("; ", m.S.Select(x => $"{x.Label} {x.Day}: {x.Evidence}")) },
                        _ => Task.FromResult(TickSessionInventory.LoadTicks(CaptureRoot, cap, file, mm.From, mm.To, "MNQ"))));
                }
            }
            res.Sort((a, b) => a.Seg.StartUtc.CompareTo(b.Seg.StartUtc));
            return res;
        }
        if (r.Dataset == "paper")
        {
            // Paper-Lauf: genau die Trades, die der Lauf live verarbeitet hat (in derselben Reihenfolge), bis CutAtUtc.
            var ticks = PaperTicks.Load(PaperTickFile(r.CaptureId), r.CutAtUtc is { Length: > 0 } pc ? AtasLiveFeed.ParseTime(pc) : null);
            var s0 = ticks.FirstOrDefault()?.Timestamp ?? DateTimeOffset.UtcNow; var s1 = (ticks.LastOrDefault()?.Timestamp ?? s0).AddTicks(1);
            var seg = new SessionSegment($"paper:{r.CaptureId}", "Paper", "Paper (ATAS live)", DateOnly.FromDateTime(s0.UtcDateTime), s0, s1, s1);
            res.Add(new Segment(seg, new MtfSegmentInfo(seg.Id, "Paper", DateOnly.FromDateTime(s0.UtcDateTime).ToString("yyyy-MM-dd"), Iso(s0), Iso(s1), r.CaptureId,
                "Paper-Lauf: ATAS live über OF Live Bridge (Rohquelle Scale 1), jeder verarbeitete Trade mitgeschrieben",
                new Dictionary<string, string> { ["Trades"] = "ATAS live (Bridge, Rohquelle Scale 1)", ["Tape"] = "fehlt", ["BBO"] = "nicht verwendet", ["DOM"] = "nicht verwendet" }, 0, null, ticks.Count)
                { Origin = TradingBot.DevDashboard.Services.Live.DataOrigin.Real, OriginEvidence = "nur Trades mit Empfang − Marktzeit ≤ 30 s (live) angenommen" }, _ => Task.FromResult(ticks)));
            return res;
        }
        if (_replay is null) throw new InvalidOperationException("Keine Aufnahmen konfiguriert.");
        if (!DateOnly.TryParseExact(r.Day ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) throw new ArgumentException("Handelstag fehlt (yyyy-MM-dd).");
        var want = r.Sessions == "both" ? new[] { "London", "NewYork" } : new[] { r.Sessions };
        var jobs = _replay.ResolvedJobs().Where(j => j.Day == day && want.Contains(j.Session)).OrderBy(j => j.StartUtc).ToList();
        foreach (var s in want)
        {
            var js = jobs.Where(j => j.Session == s).ToList();
            if (js.Count == 0) { res.Add(new Segment(new SessionSegment($"{s}:{day:yyyy-MM-dd}", s, s, day, default, default, default),
                new MtfSegmentInfo("", s, day.ToString("yyyy-MM-dd"), "", "", null, "fehlt", new Dictionary<string, string>(), null, "keine Aufnahme für diese Session", 0), _ => Task.FromResult(new List<MarketTick>()))); continue; }
            var j = js.FirstOrDefault(x => x.Usable) ?? js[0];
            string? conflict = js.Count > 1 && j.Selection == "conflict" ? $"Quellenkonflikt: {j.SelectionNote}" : !j.Usable ? "Aufnahme nicht nutzbar (Drops/Summary)" : null;
            var p = _prov?.Get(j.RecordingId);
            var label = s == "NewYork" ? "New York" : s;
            res.Add(new Segment(new SessionSegment(j.Id, s, label, day, j.StartUtc, j.EndUtc, j.EndUtc.AddMinutes(-closeOut)),
                new MtfSegmentInfo(j.Id, s, day.ToString("yyyy-MM-dd"), Iso(j.StartUtc), Iso(j.EndUtc), j.RecordingId, p?.Banner ?? "Herkunft ungeklärt",
                    p?.Streams ?? new Dictionary<string, string>(), j.RecorderDrops, conflict, j.Rows)
                { Origin = _prov?.Origin(j.RecordingId).Origin ?? TradingBot.DevDashboard.Services.Live.DataOrigin.Unknown, OriginEvidence = _prov?.Origin(j.RecordingId).Evidence ?? "kein Herkunftsinventar" },
                async ct => (await _replay.LoadMarketTicksAsync(j.Id, ct)).Ticks));
        }
        return res;
    }

    public MtfDataCheck Check(MtfRunRequest r)
    {
        var segs = Segments(r, r.CloseOutMinutes);
        var strat = BuildStrategy(r);
        var st = new List<MtfDataStatement>();
        var blockers = new List<string>();
        bool synthetic = r.Dataset is "synthetic" or "synthetic-setup";
        bool generated = segs.Any(s => s.Info.Streams.GetValueOrDefault("Trades", "").StartsWith("Minutenaggregat", StringComparison.Ordinal));
        foreach (var s in segs)
        {
            if (s.Info.Conflict is not null) blockers.Add($"{s.Info.Session}: {s.Info.Conflict}");
            if (s.Info.Drops is > 0) blockers.Add($"{s.Info.Session}: {s.Info.Drops} Recorder-Drops");
        }
        if (synthetic)
        {
            st.Add(new("generierte Ereignisse", "Synthetische, deterministische Ereignisfolge (Seed) – Funktionstest, keine Marktdaten."));
            st.Add(new("fehlende Daten", "Keine Quotes (Bid/Ask), kein DOM, kein Tape."));
        }
        else
        {
            st.Add(new("ATAS-Minutenwerte", "Minutenwerte (OHLC, Volumen, Bid/Ask-Volumen je Minute) stammen aus ATAS-Minutenkerzen."));
            if (generated) st.Add(new("generierte Replay-Ereignisse", "Reihenfolge, Zeitpunkt und Einzelgröße der Ereignisse INNERHALB einer Minute wurden im ATAS-Replay generiert – nicht die Börsenreihenfolge. Range-Bars, Absorption und Fills darauf sind daher nicht mit echten Börsentrades belegt."));
            st.Add(new("fehlende Daten", "Historische Quotes und historisches DOM: nicht vorhanden (im Replay generiert, eine Preisstufe je Seite)."));
        }
        st.Add(new("eigene Berechnungen", "5m/1m/rangeXV-Bars, Session-VWAP, CVD, Volumen- und TPO-Profil, Swings, Absorption: von uns aus der Ereignisfolge berechnet."));
        st.Add(new("4RxV-Regel", RangeXvBarBuilder.SemanticsNote));
        st.Add(new("4RxV-Scale", r.RangeScale is > 0 ? $"Scale {r.RangeScale} für alle Sessions (ausdrücklich gesetzt)."
            : r.Dataset == "atas-capture" ? "Scale des Range-XV-Charts im Mitschnitt (Tickgröße der Bridge)."
            : RangeScaleBySession.Count > 0 ? "Je Session aus dem Sessionplan: " + string.Join(", ", RangeScaleBySession.Select(x => $"{x.Key} {x.Value}")) + ". Alle Scales laufen als eigene Ketten über jedes Ereignis; nach jeder Datenlücke (Sessionbeginn) schwingt jede Kette neu ein."
            : "Scale 1 (kein Eintrag im Sessionplan)."));
        var cs = r.Dataset == "atas-capture" ? null : ContextChartScales;
        st.Add(new("Kontextcharts 1m/5m", cs is { Count: > 0 }
            ? $"Preise wie der ATAS-Chart gruppiert ({string.Join(", ", cs.Select(x => $"{x.Key} Scale {x.Value}"))}): OHLC und Footprint je gruppierter Stufe, Volumen, Delta, Barbeginn/-ende "
              + "entsprechen dem ATAS-Chart, wenn der Strom derselbe ist. Ohne Scale-Eintrag wären es Rohpreis-Kerzen (OHLC/Footprint dann NICHT ATAS-gleich)."
            : r.Dataset == "atas-capture" ? "Scale der 1m-/5m-Charts aus dem Mitschnitt (Tickgröße der Bridge)." : "Rohpreis-Kerzen: OHLC und Footprint sind NICHT gleich einem ATAS-Chart mit Scale > 1."));
        st.Add(new("Max/Min-Delta", "Getrennt gekennzeichnet: weicht in 4–8 % der Kerzen von ATAS ab (laufendes Delta berührt/kreuzt 0; ATAS-Regel ungeklärt). Nicht als ATAS-gleich verwenden."));
        st.Add(new("Einstiegssperre", "Simulierte Einstiege sind gesperrt, bis je Session die 4RxV-Kette eingeschwungen ist und je Sicht eine vollständige Kerze seit Datenbeginn vorliegt; nach jeder Datenlücke (Sessionwechsel) beginnt das neu."));
        var req = new List<MtfRequirement>();
        foreach (var need in strat.Requires)
        {
            string avail = need == "rangeXV"
                ? (synthetic ? "Range-XV-Regel auf synthetischen Ereignissen" : RangeXvBarBuilder.VerifiedAgainstAtas
                    ? "gegen ATAS-4RxV geprüft (Entscheidungen erst nach Einschwingen der Kette)" : "nicht gegen ATAS-4RxV geprüft")
                : synthetic ? "synthetisch" : need switch
            {
                "trades" or "aggressor" when r.Dataset == "atas-capture" => "ATAS-Replay über Bridge (Referenzstrom)",
                "trades" or "aggressor" when r.Dataset == "paper" => "ATAS live über Bridge (Paper)",
                "trades" or "aggressor" when r.Dataset == "tick-sessions" => "ATAS live, Rohstrom Scale 1 (echte Tick-Reihenfolge)",
                "trades" or "aggressor" => generated ? "generiert (aus ATAS-Minutenkerzen)" : "beobachtet/ungeklärt",
                "dom_historisch" or "quotes_historisch" => "fehlt",
                _ => "ungeklärt"
            };
            string status = avail == "fehlt" || avail == "nicht gegen ATAS-4RxV geprüft" ? "blockiert"
                : avail.StartsWith("generiert") || avail == "synthetisch" || avail.StartsWith("Range-XV-Regel auf synthetischen") ? "nur_demonstration" : "ok";
            req.Add(new MtfRequirement(need, avail, status, (need, status) switch
            {
                ("rangeXV", "blockiert") => $"Regel entscheidet auf ATAS-4RxV (rangeXV, Periode {r.RangePeriod}). Unser Range-Modell ist nicht gegen originale ATAS-4RxV-Bars geprüft – kein Ersatz durch gewöhnliche Range-Bars oder einen anderen Zeitrahmen.",
                ("rangeXV", "nur_demonstration") => "Geprüfte Range-XV-Regel, aber auf synthetischen Ereignissen – nur als technischer Funktionstest.",
                ("rangeXV", "ok") => "Range-XV wie ATAS (Scale je Session). Nach jedem Kettenstart erst ab „eingeschwungen“ identisch mit ATAS – die Sicht meldet das (MarketView.Range.Settled).",
                (_, var x) => x switch
                {
                    "blockiert" => $"Regel braucht „{need}“ – die Quelle liefert es nicht. Kein Ersatzwert.",
                    "nur_demonstration" => $"„{need}“ ist {avail} – Lauf nur als ausdrücklich gewählter Demonstrations-/Funktionslauf.",
                    _ => $"„{need}“ verfügbar."
                },
            }));
        }
        if (req.Any(x => x.Need == "rangeXV" && x.Status == "blockiert"))
            blockers.Add("Start gesperrt: Die Strategie braucht verifiziertes ATAS-4RxV. Das Range-Modell ist nicht gegen originale 4RxV-Bars geprüft – es fehlt der Referenzexport des 4RxV-Charts (siehe docs/MTF_BACKTEST.md).");
        if (req.Any(x => x.Status == "blockiert")) blockers.Add("Datenbedarf der Strategie nicht gedeckt.");
        if (segs.All(s => s.Info.Events == 0)) blockers.Add("Keine Ereignisse im gewählten Datensatz.");
        bool demo = req.Any(x => x.Status == "nur_demonstration") && !synthetic;
        return new MtfDataCheck(r.Dataset, r.Dataset == "synthetic-setup" ? SetupScenarios.Get(r.Scenario ?? "long-ziel").Label : synthetic ? $"Synthetisch · Seed {r.Seed} · {r.Minutes} min" : r.Dataset == "paper" ? $"Paper {r.CaptureId}" : r.Dataset == "tick-sessions" ? $"Echte Tick-Sessions {r.Day}–{r.ToDay ?? r.Day} · {(r.Sessions == "both" ? "London + New York" : r.Sessions)} · {segs.Count(x => x.Info.Events > 0)} Aufnahmeabschnitt(e)" : $"Aufnahme {r.Day} · {r.Sessions}",
            segs.Select(s => s.Info).ToList(), st, req, blockers.Count == 0, demo, blockers, RangeXvBarBuilder.SemanticsNote);
    }

    private static IMultiTimeframeStrategy BuildStrategy(MtfRunRequest r) => r.Strategy switch
    {
        MtfFunctionTestStrategy.Id => new MtfFunctionTestStrategy(r.OneMinuteDeltaMin),
        AtasParityObserver.Id => new AtasParityObserver((r.Checkpoints ?? Array.Empty<string>()).Select(AtasLiveFeed.ParseTime)),
        SetupObserverStrategy.Id => new SetupObserverStrategy(),
        var id when SetupBacktestStrategy.IsSetupId(id) => SetupBacktestStrategy.ForId(id),
        var id when PoiPullbackMtfStrategy.IsId(id) => PoiPullbackMtfStrategy.ForId(id),
        _ => throw new ArgumentException($"Unbekannte Multi-Timeframe-Strategie: {r.Strategy}")
    };

    // ------------------------------------------------------------------------------------------------ Lauf

    private sealed record Executed(BacktestResult Engine, MultiTimeframeHost Host, List<MarketTick> Ticks, InstrumentProfile Instrument, decimal FeePerSide, decimal Slippage)
    {
        public string? StartCNote { get; init; }
        /// <summary>Paper-Pfad: Sessionplan des Laufs (Zählung der Kandidaten je offener Session).</summary>
        public TradingSessionSchedule? Schedule { get; init; }
    }

    /// <summary>Paper: Verdrahtung des Laufs (für Status/Journal; nur lesend verwenden).</summary>
    public sealed record PaperWiring(PaperSessionGate Gate, SetupBacktestStrategy Strategy, MultiTimeframeHost Host, InstrumentProfile Instrument, decimal FeePerSide, decimal SlippageTicks);

    private async Task<Executed> Execute(MtfRunRequest r, List<Segment> segs, Action<MarketSnapshot, MarketTick>? after, CancellationToken ct,
        IMarketDataProvider? live = null, Action<PaperWiring>? onPaper = null)
    {
        var runReq = new BacktestRunRequest { DataSourceId = "mtf", Symbol = "MNQ", InitialBalance = r.InitialBalance, ApplyFees = true, Strategy = "deltaflow", Params = new Dictionary<string, string>() };
        var (instrument, fee, _, _) = await _bt.ResolveProfilesAsync(runReq, ct);
        var orq = _bt.Ticks.BuildRequest(runReq, Array.Empty<MarketTick>(), instrument, fee, "mtf", "", strategy: "deltaflow");
        if (UsesPaperPath(r)) return await ExecutePaper(r, segs, after, ct, live, onPaper, instrument, orq);
        var ticks = new List<MarketTick>();
        var used = segs.Where(s => s.Info.Events > 0).ToList();
        foreach (var s in used)
            foreach (var t in await s.Load(ct))
                if (t.Timestamp >= s.Seg.StartUtc && t.Timestamp < s.Seg.EndUtc) ticks.Add(t with { Symbol = instrument.Symbol });
        var strategy = BuildStrategy(r);
        if (strategy is PoiPullbackMtfStrategy pps) pps.TickSize = instrument.TickSize;
        if (strategy is SetupBacktestStrategy sbs)
        {
            sbs.TickSize = instrument.TickSize;
            if (sbs.Filter is { } flt && r.Dataset == "atas-capture" && CaptureRoot is not null && r.CaptureId is { Length: > 0 })
            {
                // Geladene Kerzen des ATAS-1m-Charts (Scale des Kontextcharts): je Bridge-Verbindung Beginn der mitgeschickten Historie.
                var cap1 = AtasCaptureReader.Load(CaptureRoot, r.CaptureId, "MNQ", r.CaptureMarketSource);
                decimal g1 = instrument.TickSize * (r.M1Scale ?? 4);
                var conns = cap1.Sources.Where(x => x.View == "1m" && x.TickSize == g1 && x.ConnectedUtc is not null && x.HistStartUtc is not null)
                    .Select(x => (Connected: x.ConnectedUtc!.Value, Hist: x.HistStartUtc!.Value)).OrderBy(x => x.Connected).ToList();
                flt.ChartHistoryAt = t => conns.LastOrDefault(x => x.Connected <= t) is { Connected: var c } x && c != default ? (x.Hist, c) : null;
            }
        }
        bool synSetup = r.Dataset == "synthetic-setup";
        var (scaleMap, defScale) = RangeScales(r, instrument.TickSize);
        var ctxScales = ContextScales(r, instrument.TickSize);
        var host = new MultiTimeframeHost(strategy, instrument.TickSize, r.RangePeriod,
            parity: strategy is AtasParityObserver ? new ParityHub(instrument.TickSize) : null,
            rangeScaleBySession: scaleMap, defaultRangeScale: defScale,
            m1Scale: r.M1Scale ?? (synSetup ? 4 : ctxScales.GetValueOrDefault("1m")), m5Scale: r.M5Scale ?? (synSetup ? 6 : ctxScales.GetValueOrDefault("5m"))) { AfterEvent = after };
        string? startC = null;
        if (synSetup)
        {
            // Synthetischer 4RxV-Startzustand vor dem ersten Trade (wie Start C, ausdrücklich als „synthetisch“ gekennzeichnet).
            var sc = SetupScenarios.Get(r.Scenario ?? "long-ziel"); bool up = sc.SeedDirection > 0;
            host.ResumeRange(defScale, sc.SeedPrevOpen, sc.SeedDirection, new RangeBarSeed(sc.Start, sc.SeedOpen, sc.SeedOpen, sc.SeedOpen, sc.SeedOpen, up ? 1 : 0, up ? 0 : 1, 1,
                new Dictionary<decimal, (decimal, decimal)> { [sc.SeedOpen] = up ? (0m, 1m) : (1m, 0m) }, null, null, sc.Start, "synthetischer Startzustand"));
            startC = $"synthetischer 4RxV-Startzustand vor dem ersten Trade (Open {sc.SeedOpen}, Vorkerze {(up ? "aufwärts" : "abwärts")}) – Abnahme, keine ATAS-Daten";
        }
        if (r.StartCRefSource is { } refSrc)
        {
            // Start C im Abschnitt, in dem das Testfenster beginnt (nach einer Datenlücke startet jede Kette neu).
            DateTimeOffset? evalFrom = r.EvaluateFromUtc is { Length: > 0 } ef ? AtasLiveFeed.ParseTime(ef) : null;
            var segAt = evalFrom is { } e0 ? used.LastOrDefault(s => s.Seg.StartUtc <= e0)?.Seg.StartUtc : null;
            startC = ScheduleStartC(r, refSrc, host, ticks, instrument.TickSize, defScale, segAt);
        }
        if (strategy is IGatedSetupStrategy sbw && r.EvaluateFromUtc is { Length: > 0 } ef2)
        { sbw.EntriesFromUtc = AtasLiveFeed.ParseTime(ef2); sbw.EntriesToUtc = r.CutAtUtc is { Length: > 0 } ct2 ? AtasLiveFeed.ParseTime(ct2) : null; }
        var gate = new SessionGateStrategy(host, used.Select(s => s.Seg).ToList());
        var res = await new BacktestEngine().RunAsync(new BacktestRequest
        {
            MarketData = new ReplayMarketDataProvider(ticks, ReplayOptions.Fast), Symbol = instrument.Symbol, Strategy = gate, Instrument = instrument, Fee = orq.Fee,
            Broker = orq.Broker, Risk = orq.Risk, Account = orq.Account, Config = new BacktestConfiguration { SlippageTicksOverride = orq.SlippageTicksOverride },
            TickGuard = c => gate.BeforeTick(c.NextTick.Timestamp, c.PositionQuantity, c.PendingOrders),
            FillGuard = strategy is IGatedSetupStrategy g ? (o, price) => g.CheckFill(o.Side == OrderSide.Buy, price) : null,
        }, ct);
        (strategy as AtasParityObserver)?.Finish();
        (strategy as SetupObserverStrategy)?.Finish();
        (strategy as IGatedSetupStrategy)?.Finish();
        if (startC is not null && host.RangeResumeNote is { } rn) startC += " " + rn;
        decimal feeSide = orq.Fee.CommissionPerSide + orq.Fee.ExchangeFeePerSide + orq.Fee.ClearingFeePerSide + orq.Fee.RoutingFeePerSide + orq.Fee.NfaFeePerSide + orq.Fee.OtherFeePerSide;
        return new Executed(res, host, ticks, instrument, feeSide, orq.SlippageTicksOverride ?? orq.Fee.EstimatedSlippageTicks) { StartCNote = startC };
    }

    /// <summary>
    /// Paper: dieselbe Engine (simulierter Execution-Adapter, Fillmodell, Slippage/Gebühren aus dem Profil, RiskManager, OrderManager), dieselbe Regel
    /// und dieselben Chart-Builder wie der Backtest – nur die Sessionregel ist die des durchgehenden Stroms (<see cref="PaperSessionGate"/>).
    /// Live: <paramref name="live"/> liefert die Trades, sobald sie eintreffen. Wiederholung: die mitgeschriebenen Trades des Laufs.
    /// Beide Wege verwenden ausschließlich Marktzeiten → identische Entscheidungen.
    /// </summary>
    private async Task<Executed> ExecutePaper(MtfRunRequest r, List<Segment> segs, Action<MarketSnapshot, MarketTick>? after, CancellationToken ct,
        IMarketDataProvider? live, Action<PaperWiring>? onPaper, InstrumentProfile instrument, OrderflowRunRequest orq)
    {
        if (Schedule is null) throw new InvalidOperationException("Paper braucht den Sessionplan (config/sessions/london-newyork*.json).");
        IGatedSetupStrategy strategy = SetupBacktestStrategy.IsSetupId(r.Strategy) ? SetupBacktestStrategy.ForId(r.Strategy)
            : PoiPullbackMtfStrategy.IsId(r.Strategy) ? PoiPullbackMtfStrategy.ForId(r.Strategy)
            : throw new ArgumentException("Paper/Tick-Sessions unterstützen nur „Gescheiterter Ausbruch mit Delta-Bestätigung“ und „POI-Pullback V1“.");
        strategy.TickSize = instrument.TickSize;
        var (scaleMap, defScale) = RangeScales(r, instrument.TickSize);
        var ctx = ContextScales(r, instrument.TickSize);
        var host = new MultiTimeframeHost(strategy, instrument.TickSize, r.RangePeriod, rangeScaleBySession: scaleMap, defaultRangeScale: defScale,
            m1Scale: r.M1Scale ?? ctx.GetValueOrDefault("1m", 4), m5Scale: r.M5Scale ?? ctx.GetValueOrDefault("5m", 6)) { AfterEvent = after };
        var from = r.EvaluateFromUtc is { Length: > 0 } ef ? AtasLiveFeed.ParseTime(ef) : DateTimeOffset.MinValue;
        var gate = new PaperSessionGate(host, strategy, ScheduleFor(r), from);
        if (r.PaperStopAtUtc is { Length: > 0 } ps) gate.StopAtUtc = AtasLiveFeed.ParseTime(ps);
        decimal feeSide = orq.Fee.CommissionPerSide + orq.Fee.ExchangeFeePerSide + orq.Fee.ClearingFeePerSide + orq.Fee.RoutingFeePerSide + orq.Fee.NfaFeePerSide + orq.Fee.OtherFeePerSide;
        decimal? slipOverride = r.SlippageTicks ?? orq.SlippageTicksOverride;
        decimal slip = slipOverride ?? orq.Fee.EstimatedSlippageTicks;
        if (strategy is SetupBacktestStrategy paperStrat) onPaper?.Invoke(new PaperWiring(gate, paperStrat, host, instrument, feeSide, slip));
        var ticks = new List<MarketTick>();
        // Wiederholung: Abschnitte in Zeitreihenfolge; die Marktzeit läuft nie rückwärts (überlappende Aufnahmen → jeder Zeitpunkt aus EINER Aufnahme).
        if (live is null)
            foreach (var s in segs.OrderBy(x => x.Seg.StartUtc))
            {
                var part = await s.Load(ct);
                var floor = ticks.Count > 0 ? ticks[^1].Timestamp : DateTimeOffset.MinValue;
                foreach (var t in part) if (t.Timestamp > floor) ticks.Add(t with { Symbol = instrument.Symbol });
            }
        var res = await new BacktestEngine().RunAsync(new BacktestRequest
        {
            MarketData = live is null ? new ReplayMarketDataProvider(ticks, ReplayOptions.Fast) : new SymbolMappedProvider(live, instrument.Symbol),
            Symbol = instrument.Symbol, Strategy = gate, Instrument = instrument, Fee = orq.Fee,
            Broker = orq.Broker, Risk = orq.Risk, Account = orq.Account, Config = new BacktestConfiguration { SlippageTicksOverride = slipOverride },
            FillGuard = (o, price) => strategy.CheckFill(o.Side == OrderSide.Buy, price),
        }, ct);
        strategy.Finish();
        return new Executed(res, host, ticks, instrument, feeSide, slip) { Schedule = gate is { } ? ScheduleFor(r) : null };
    }

    /// <summary>Paper live: Lauf über den eingehenden Tradestrom; Ergebnis wird unter <paramref name="runId"/> gespeichert (Ergebnisse/Replay).</summary>
    public async Task<MtfRunResult> RunPaperLiveAsync(MtfRunRequest r, string runId, IMarketDataProvider live, Action<PaperWiring> onPaper,
        Action<MarketSnapshot, MarketTick>? after, Func<MtfRunRequest> finalRequest, CancellationToken ct = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var ex = await Execute(r, new List<Segment>(), after, ct, live, onPaper);
        var rr = finalRequest();   // Stand nach dem Lauf: CutAtUtc = letzter verarbeiteter Trade, ggf. PaperStopAtUtc
        var check = Check(rr);
        var baseRes = new MtfRunResult { RunId = runId, CreatedUtc = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture), Request = rr, DataCheck = check, ProcessingOrder = Order, RangeSemantics = RangeXvBarBuilder.SemanticsNote };
        return await Save(Build(baseRes, rr, check, ex) with { RunKind = "Paper (ATAS live, simulierte Fills)", ElapsedSeconds = Math.Round(sw.Elapsed.TotalSeconds, 2) }, ct);
    }

    /// <summary>Paper-Zwischenstand: Wiederholung über die bis <c>CutAtUtc</c> mitgeschriebenen Trades, gespeichert unter fester Lauf-ID (für „Im Replay öffnen“).</summary>
    public async Task<MtfRunResult> RunPaperSnapshotAsync(MtfRunRequest r, string runId, CancellationToken ct = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var check = Check(r);
        var ex = await Execute(r, Segments(r, r.CloseOutMinutes), null, ct);
        var baseRes = new MtfRunResult { RunId = runId, CreatedUtc = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture), Request = r, DataCheck = check, ProcessingOrder = Order, RangeSemantics = RangeXvBarBuilder.SemanticsNote };
        return await Save(Build(baseRes, r, check, ex) with { RunKind = "Paper (ATAS live, simulierte Fills) – Zwischenstand", ElapsedSeconds = Math.Round(sw.Elapsed.TotalSeconds, 2) }, ct);
    }

    public string PaperTickFile(string? runId)
    {
        if (PaperRoot is null || string.IsNullOrWhiteSpace(runId) || runId.Any(c => !(char.IsLetterOrDigit(c) || c == '-'))) throw new ArgumentException("Paper-Lauf fehlt oder ungültig.");
        return Path.Combine(PaperRoot, runId, "ticks.ndjson");
    }

    /// <summary>Start C im echten Lauf: Übergabe aus dem ersten zur Laufzeit eindeutigen ATAS-Zwischenstand; Rohtrade j ↔ Ereignis j+1,
    /// abgesichert über Zeit und Preis. Passt etwas nicht, bleibt die Kette beim Kaltstart (kein Trigger vor dem Einschwingen).</summary>
    /// <summary>Belegte Ausfälle des Datenanschlusses zu einem Mitschnitt (optional, aus dem ATAS-Log extrahiert:
    /// research/atas-live-bridge/feed_outages.py → artifacts/atas-capture-feed/&lt;Mitschnitt&gt;.json). Ohne Datei: keine Belege.</summary>
    private IReadOnlyList<FeedOutage>? LoadFeedOutages(string captureId)
    {
        if (CaptureRoot is null) return null;
        var f = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(CaptureRoot))!, "atas-capture-feed", captureId + ".json");
        if (!File.Exists(f)) return null;
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(f));
        string src = doc.RootElement.TryGetProperty("source", out var so) ? so.GetString() ?? "" : "";
        return doc.RootElement.GetProperty("outages").EnumerateArray().Select(o => new FeedOutage(
            AtasLiveFeed.ParseTime(o.GetProperty("fromUtc").GetString()!), AtasLiveFeed.ParseTime(o.GetProperty("toUtc").GetString()!),
            $"{src}: {o.GetProperty("evidence").GetString()}")).ToList();
    }

    private string ScheduleStartC(MtfRunRequest r, int refSrc, MultiTimeframeHost host, List<MarketTick> ticks, decimal tick, int scale, DateTimeOffset? at = null)
    {
        if (r.Dataset != "atas-capture" || CaptureRoot is null || r.CaptureId is null || r.CaptureMarketSource is not { } rawSrc)
            return "Start C nicht möglich: nur beim ATAS-Mitschnitt mit ausdrücklicher Marktquelle.";
        if (ticks.Count == 0) return "Start C nicht möglich: keine Trades.";
        var p = RangeXvStartC.Plan(CaptureRoot, r.CaptureId, rawSrc, refSrc, scale, tick, at ?? ticks[0].Timestamp);
        if (p.Blocked) return "Start C gesperrt: " + string.Join("; ", p.Checks);
        if (p.Handover is not { } h || p.Seed is null) return $"Start C: kein Zwischenstand zur Laufzeit eindeutig ({p.Skipped.Count} geprüft).";
        long j = h.FirstBotTrade!.Value, u = h.UsableFromTrade!.Value;
        if (j >= ticks.Count || u >= ticks.Count || ticks[(int)j].Timestamp != p.FirstBotTime || ticks[(int)j].Price != p.FirstBotPrice
            || ticks[(int)u].Timestamp != p.UsableTime || ticks[(int)u].Price != p.UsablePrice)
            return "Start C nicht zuordenbar: Rohtrade-Index passt nicht zum Lauf (Zeit/Preis).";
        host.ScheduleRangeResume(scale, h.PrevOpen, h.PrevDirection, p.Seed, j + 1, u + 1);
        return FormattableString.Invariant($"Start C aus Quelle {refSrc}: Zwischenstand seq {h.SnapshotSeq} (#{h.SnapshotBar}, {h.Resolution}), Übernahme vor Trade {j} ({p.FirstBotTime:HH:mm:ss.fff} UTC), verwendbar ab Trade {u} ({p.UsableTime:HH:mm:ss.fff} UTC); {p.Skipped.Count} frühere Zwischenstände nicht eindeutig.");
    }

    /// <summary>4RxV-Scale: ausdrücklich gesetzt → überall; ATAS-Mitschnitt → Scale des Range-XV-Charts (Tickgröße der Bridge / Instrument-Tick);
    /// Aufnahmen → je Session aus dem Sessionplan.</summary>
    private (IReadOnlyDictionary<string, int> Map, int Default) RangeScales(MtfRunRequest r, decimal tick)
    {
        if (r.RangeScale is > 0) return (new Dictionary<string, int>(), r.RangeScale.Value);
        if (r.Dataset == "synthetic-setup") return (new Dictionary<string, int>(), 4);
        // Paper: je Session aus dem Sessionplan (London 2, New York 4); außerhalb der Sessions die London-Scale.
        if (UsesPaperPath(r)) return (RangeScaleBySession, RangeScaleBySession.GetValueOrDefault("London", 2));
        if (r.Dataset == "atas-capture" && CaptureRoot is not null && r.CaptureId is { Length: > 0 })
        {
            var cap = AtasCaptureReader.Load(CaptureRoot, r.CaptureId, "MNQ", r.CaptureMarketSource);
            var rx = cap.Sources.FirstOrDefault(s => s.View.StartsWith("rangeXV", StringComparison.Ordinal) && s.TickSize is > 0);
            if (rx?.TickSize is { } ts && tick > 0) return (new Dictionary<string, int>(), Math.Max(1, (int)Math.Round(ts / tick)));
        }
        return (RangeScaleBySession, 1);
    }

    /// <summary>Herkunft eines Mitschnitts: Live (Empfang ≈ Marktzeit, |Δ| ≤ 5 s an Anfang und Ende) = echte Einzeltrades; sonst Zeitmuster
    /// (erster Tick je Minute auf :00.0000000, ≥ 95 % gleiche Abstände) in ≥ 90 % von ≥ 3 Minuten = generiert; sonst unbekannt.</summary>
    public static (string Origin, string Evidence) CaptureOrigin(AtasCapture cap, IReadOnlyList<MarketTick> ticks)
    {
        var src = cap.Sources.FirstOrDefault(s => s.Source == cap.Stream.MarketSource);
        if (src?.RecvLagFirstSec is { } a && src.RecvLagLastSec is { } b && Math.Abs(a) <= 5 && Math.Abs(b) <= 5)
            return (TradingBot.DevDashboard.Services.Live.DataOrigin.Real, $"Live-Mitschnitt: Empfang − Marktzeit {a:0.0} s / {b:0.0} s (Quelle {src.Source})");
        int tested = 0, gen = 0;
        foreach (var g in ticks.GroupBy(t => t.Timestamp.UtcTicks / TimeSpan.TicksPerMinute).Skip(1).SkipLast(1).Take(200))
        {
            var ts = g.Select(t => t.Timestamp.UtcTicks).ToList();
            if (ts.Count < 5) continue;
            tested++;
            var d = ts.Zip(ts.Skip(1), (x, y) => y - x).Where(x => x > 0).ToList();
            if (d.Count == 0) continue;
            long mode = d.GroupBy(x => x).OrderByDescending(x => x.Count()).First().Key;
            if (ts[0] % TimeSpan.TicksPerMinute == 0 && d.Count(x => Math.Abs(x - mode) <= 11) >= 0.95 * d.Count) gen++;
        }
        if (tested >= 3 && gen >= 0.9 * tested) return (TradingBot.DevDashboard.Services.Live.DataOrigin.Generated, $"Replay: Zeitmuster generiert in {gen}/{tested} Minuten");
        string lag = src?.RecvLagFirstSec is { } l ? $"Empfang − Marktzeit {l:0} s" : "ohne Empfangszeit";
        return (TradingBot.DevDashboard.Services.Live.DataOrigin.Unknown, $"{lag}; Zeitmuster {gen}/{tested} Minuten");
    }

    /// <summary>Kontextchart-Scales: ATAS-Mitschnitt → Scale der 1m-/5m-Charts im Mitschnitt; sonst Sessionplan; fehlt beides → Rohpreis (0).</summary>
    private Dictionary<string, int> ContextScales(MtfRunRequest r, decimal tick)
    {
        var res = new Dictionary<string, int>();
        if (r.Dataset == "atas-capture" && CaptureRoot is not null && r.CaptureId is { Length: > 0 })
        {
            var cap = AtasCaptureReader.Load(CaptureRoot, r.CaptureId, "MNQ", r.CaptureMarketSource);
            // Nur Charts, die zur selben Zeit wie der Marktstrom liefen (ein Mitschnitt-Ordner kann mehrere Abschnitte enthalten).
            var m = cap.Sources.FirstOrDefault(s => s.Source == cap.Stream.MarketSource);
            foreach (var v in new[] { "1m", "5m" })
                if (cap.Sources.FirstOrDefault(s => s.View == v && s.TickSize is > 0 && m?.FirstTradeUtc is { } mf && m.LastTradeUtc is { } ml
                        && s.FirstTradeUtc <= mf.AddMinutes(1) && s.LastTradeUtc >= ml.AddMinutes(-1)) is { TickSize: { } ts } && tick > 0)
                    res[v] = Math.Max(1, (int)Math.Round(ts / tick));
            return res;
        }
        foreach (var kv in ContextChartScales) if (kv.Value > 0) res[kv.Key] = kv.Value;
        return res;
    }

    /// <summary>Instrument-Tick aus der Instrumentkonfiguration (für den Range-XV-Abgleich).</summary>
    public async Task<decimal> InstrumentTickAsync(CancellationToken ct = default)
    {
        var runReq = new BacktestRunRequest { DataSourceId = "mtf", Symbol = "MNQ", Strategy = "deltaflow", Params = new Dictionary<string, string>() };
        var (instrument, _, _, _) = await _bt.ResolveProfilesAsync(runReq, ct);
        return instrument.TickSize;
    }

    private static string VariantSlug(string id) => id switch
    {
        SetupBacktestStrategy.IdBase => "basis", SetupBacktestStrategy.IdFiltered => "filter", SetupBacktestStrategy.IdHvnOnly => "hvn", SetupBacktestStrategy.IdHaOnly => "ha", SetupBacktestStrategy.IdWithoutOrderflow => "ohne-of", PoiPullbackMtfStrategy.IdBase => "pp-basis", PoiPullbackMtfStrategy.IdFull => "pp-voll", _ => "lauf",
    };

    public async Task<MtfRunResult> RunAsync(MtfRunRequest r, CancellationToken ct = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var check = Check(r);
        string runId = r.Dataset == "tick-sessions" ? $"mtf-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}-ticks-{(r.Day ?? "").Replace("-", "")}-{VariantSlug(r.Strategy)}{(r.SlippageTicks is { } st0 ? $"-slip{st0:0}" : "")}"
            : $"mtf-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}-{(r.Dataset == "synthetic" ? $"syn{r.Seed}" : r.Dataset == "synthetic-setup" ? $"syn-{r.Scenario ?? "long-ziel"}-{(r.Strategy == SetupBacktestStrategy.IdFiltered ? "filter" : "basis")}" : (r.Day ?? r.CaptureId ?? "lauf").Replace("-", ""))}";
        var baseRes = new MtfRunResult { RunId = runId, CreatedUtc = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture), Request = r, DataCheck = check, ProcessingOrder = Order, RangeSemantics = RangeXvBarBuilder.SemanticsNote };
        if (!check.Runnable) return await Save(baseRes with { Status = "Blocked", Error = string.Join(" ", check.Blockers) }, ct);
        if (check.RequiresDemoFlag && !r.DemoWithGenerated)
            return await Save(baseRes with { Status = "Blocked", Error = "Der Datensatz enthält generierte Replay-Ereignisse. Starten nur als ausdrücklich gewählter Demonstrationslauf („Demonstration mit generierten Ereignissen“)." }, ct);
        var ex = await Execute(r, Segments(r, r.CloseOutMinutes), null, ct);
        var result = Build(baseRes, r, check, ex) with { ElapsedSeconds = Math.Round(sw.Elapsed.TotalSeconds, 2) };
        return await Save(result, ct);
    }

    /// <summary>Lauf über denselben Engine-Einstieg, aber OHNE Ablage in der normalen Ergebnisliste (Diagnose/Abnahme).</summary>
    public async Task<MtfRunResult> RunUnsavedAsync(MtfRunRequest r, CancellationToken ct = default)
    {
        var check = Check(r);
        var baseRes = new MtfRunResult { RunId = $"diag-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}", CreatedUtc = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            Request = r, DataCheck = check, ProcessingOrder = Order, RangeSemantics = RangeXvBarBuilder.SemanticsNote };
        if (!check.Runnable) return baseRes with { Status = "Blocked", Error = string.Join(" ", check.Blockers) };
        var ex = await Execute(r, Segments(r, r.CloseOutMinutes), null, ct);
        return Build(baseRes, r, check, ex);
    }

    private static MtfRunResult Build(MtfRunResult b, MtfRunRequest r, MtfDataCheck check, Executed ex)
    {
        var res = ex.Engine; var host = ex.Host;
        var orders = res.Orders.ToDictionary(o => o.OrderId);
        var traceBySignal = host.Traces.Where(t => t.SignalId is not null).ToDictionary(t => t.SignalId!.Value);
        var entries = host.Transitions.Where(t => t.From == "Flat").ToList();
        var exits = host.Transitions.Where(t => t.From != "Flat" && t.To == "Flat").ToList();
        decimal bal = r.InitialBalance, peak = bal, dd = 0;
        var trades = new List<MtfTrade>();
        for (int i = 0; i < res.Trades.Count; i++)
        {
            var t = res.Trades[i];
            var link = i < res.TradeLinks.Count ? res.TradeLinks[i] : null;
            DecisionTrace? et = link is not null && orders.TryGetValue(link.EntryOrderId, out var eo) && traceBySignal.TryGetValue(eo.SignalId, out var a) ? a : null;
            DecisionTrace? xt = link is not null && orders.TryGetValue(link.ExitOrderId, out var xo) && traceBySignal.TryGetValue(xo.SignalId, out var bb) ? bb : null;
            var ef = i < entries.Count ? entries[i] : null;
            var xf = i < exits.Count ? exits[i] : null;
            bal += t.NetPnL; peak = Math.Max(peak, bal); dd = Math.Max(dd, peak - bal);
            var evs = new List<MtfTradeEvent>();
            if (et is not null) evs.Add(new("signal", et.EventIndex, Iso(et.MarketTime), et.Price, et.Summary));
            if (ef is not null) evs.Add(new("einstieg_fill", ef.EventIndex, Iso(ef.MarketTime), t.EntryPrice, $"simulierter Fill @ {N(t.EntryPrice)} (Markt {N(ef.TickPrice)}, Slippage {N(ex.Slippage)} Tick)"));
            if (xt is not null) evs.Add(new("ausstieg_signal", xt.EventIndex, Iso(xt.MarketTime), xt.Price, xt.Summary));
            else evs.Add(new("ausstieg_signal", -1, "", null, "Ausstieg ohne Strategiesignal (z. B. Session-Close-Regel)"));
            if (xf is not null) evs.Add(new("ausstieg_fill", xf.EventIndex, Iso(xf.MarketTime), t.ExitPrice, $"simulierter Fill @ {N(t.ExitPrice)} (Markt {N(xf.TickPrice)})"));
            string expl = Explain(et, ef, xt, xf, t);
            trades.Add(new MtfTrade(i, et?.Session ?? "", t.Side.ToString(), t.Quantity, Iso(t.EntryTime), t.EntryPrice, Iso(t.ExitTime), t.ExitPrice, t.GrossPnL, t.Fees, t.NetPnL, bal,
                et?.Id, xt?.Id, et?.EventIndex, ef?.EventIndex, xt?.EventIndex, xf?.EventIndex, evs, expl, et?.SignalId?.ToString(), link?.EntryOrderId.ToString(),
                link?.EntryFillId.ToString(), link?.ExitOrderId.ToString(), link?.ExitFillId.ToString()));
        }
        bool demo = check.RequiresDemoFlag;
        var strat = BuildStrategy(r);
        return b with
        {
            Status = res.Status == BacktestRunStatus.Completed ? "Completed" : res.Status == BacktestRunStatus.Stopped ? "Incomplete" : res.Status.ToString(),
            Error = res.Status == BacktestRunStatus.Completed ? null : res.Message,
            IsDemonstration = demo || r.Dataset is "synthetic" or "synthetic-setup",
            RunKind = r.Dataset == "synthetic-setup" ? "Abnahme (synthetische, festgelegte Ereignisse)" : r.Dataset == "synthetic" ? "Funktionstest (synthetische Ereignisse)" : demo ? "DEMONSTRATIONSLAUF auf generierten Replay-Ereignissen" : "Lauf auf beobachteten Ereignissen",
            Strategy = strat.Name, StrategyVersion = strat.Version, Parameters = strat.Parameters, Symbol = ex.Instrument.Symbol, TickSize = ex.Instrument.TickSize,
            PointValue = ex.Instrument.PointValue, FeePerSide = ex.FeePerSide, SlippageTicks = ex.Slippage, Events = host.EventCount, Trades = trades,
            Traces = host.Traces.ToList(), Transitions = host.Transitions.ToList(), StartBalance = r.InitialBalance, EndBalance = bal,
            NetPnL = trades.Sum(x => x.NetPnL), GrossPnL = trades.Sum(x => x.GrossPnL), Fees = trades.Sum(x => x.Fees), MaxDrawdown = dd,
            FinalPosition = res.FinalPositionSide == PositionSide.Flat ? "Flat" : $"{res.FinalPositionSide} {res.FinalPositionQuantity}",
            OpenValuation = res.FinalPositionUnrealizedAtLastTick,
            Fingerprint = Fingerprint(host.Traces, host.Transitions, res.Trades),
            Notes = new[] { "Kontostand, Tageslimit und Indikator-Reset sind getrennt: Konto/Tagesrisiko laufen über Sessions weiter, Bars/VWAP/CVD/Profile starten je Session neu." },
            ParityObservations = host.Strategy is AtasParityObserver o ? o.Observations.ToList() : Array.Empty<ParityObservation>(),
            ParitySessionRule = host.Parity?.SessionRule,
            Readiness = host.Readiness.ToList(), BlockedSignals = host.BlockedSignals,
            ContextScales = new Dictionary<string, int> { ["1m"] = ScaleOf(host.Bars1Grid, ex.Instrument.TickSize), ["5m"] = ScaleOf(host.Bars5Grid, ex.Instrument.TickSize) },
            Setup = host.Strategy switch
            {
                SetupObserverStrategy so => SetupReport(so.Rule, ex.StartCNote, "Beobachter", null),
                SetupBacktestStrategy sb => BacktestSetupReport(sb, r, ex.StartCNote, trades, ex.Schedule),
                _ => null,
            },
            PoiPullback = host.Strategy is PoiPullbackMtfStrategy pp ? PoiPullbackReport.Build(pp, r, trades, ex.Schedule, ex.Instrument.TickSize, ex.Instrument.PointValue, ex.FeePerSide, ex.Slippage) : null,
        };
    }

    private static MtfSetupReport SetupReport(FailedBreakoutDeltaSetup rule, string? startC, string variant, string? testModel) =>
        new(FailedBreakoutDeltaSetup.RuleName, FailedBreakoutDeltaSetup.RuleVersion, rule.Candidates.ToList(), rule.Levels.ToList(), rule.Notes.ToList(), startC, SetupFingerprint(rule))
        { Variant = variant, TestModel = testModel };

    /// <summary>Backtest-Variante: Engine-Fills an die Signalprotokolle hängen, Kennzahlen zählen, Handrechnung (synthetisch) gegenüberstellen.</summary>
    private static MtfSetupReport BacktestSetupReport(SetupBacktestStrategy sb, MtfRunRequest r, string? startC, IReadOnlyList<MtfTrade> trades, TradingSessionSchedule? sched)
    {
        // Paper: Einstiegsfenster wechseln je Session – gezählt wird jeder Kandidat mit Ausbruch ab dem Paper-Start.
        // Paper-Pfad (Paper, echte Tick-Sessions): gezählt wird jeder Kandidat, dessen Ausbruch in einer offenen Session lag (ab Paper-Start).
        bool paperPath = UsesPaperPath(r) && sched is not null;
        DateTimeOffset? paperFrom = paperPath ? (r.EvaluateFromUtc is { Length: > 0 } pf ? AtasLiveFeed.ParseTime(pf) : DateTimeOffset.MinValue) : null;
        var cands = sb.Rule.Candidates.Where(c => paperPath ? c.BreakTime >= paperFrom && sched!.StateAt(c.BreakTime).Phase == SessionPhase.Open : sb.InWindow(c)).ToList();
        foreach (var c in cands)
        {
            if (c.Trade is not { } t || trades.FirstOrDefault(x => x.SignalEvent == t.SignalEvent) is not { } mt) continue;
            t.TradeIndex = mt.Index; t.EntryEvent = mt.EntryFillEvent ?? t.EntryEvent; t.EntryPrice = mt.EntryPrice; t.ExitEvent = mt.ExitFillEvent ?? t.ExitEvent;
            t.ExitTime = DateTimeOffset.Parse(mt.ExitTimeUtc, CultureInfo.InvariantCulture); t.ExitPrice = mt.ExitPrice; t.GrossPnL = mt.GrossPnL; t.Fees = mt.Fees; t.NetPnL = mt.NetPnL;
        }
        int Cnt(Func<SetupCandidate, bool> f) => cands.Count(f);
        var counts = new List<MtfCount>
        {
            new("Basiskandidaten (Ausbruch)", cands.Count),
            new("1m bestätigt", Cnt(c => c.ConfirmEvent is not null)),
            new("4RxV-Trigger (Signale)", Cnt(c => c.TriggerEvent is not null)),
        };
        if (sb.WithFilters)
        {
            string? V(SetupCandidate c) => c.ConfirmEvent is null && sb.Mode == SetupFilterMode.HvnOnly ? (c.Filter?.Hvn is null ? null : SetupVerdict.NoDecision) : sb.Verdict(c).Result;
            counts.Add(new("Filter erfüllt", Cnt(c => V(c) == SetupVerdict.Met), "beim bestätigenden 1m-Schluss"));
            counts.Add(new("Filter nicht erfüllt", Cnt(c => V(c) == SetupVerdict.NotMet), "Daten vollständig, Zone oder Marker fehlt"));
            counts.Add(new("nicht auswertbar", Cnt(c => V(c) == SetupVerdict.NotEvaluable), "Vorgeschichte/Daten fehlen"));
            counts.Add(new("ohne Filterentscheidung", Cnt(c => V(c) is null or SetupVerdict.NoDecision or SetupVerdict.Open), "vor dem 1m-Schluss beendet"));
        }
        counts.Add(new("simulierte Trades", trades.Count));
        counts.Add(new("Signal ohne Einstieg", Cnt(c => c.Trade?.Status == "nicht eingestiegen")));
        var calc = new List<MtfHandCalcRow>(); string? calcText = null; IReadOnlyList<string> verdicts = Array.Empty<string>();
        if (r.Dataset == "synthetic-setup")
        {
            var sc = SetupScenarios.Get(r.Scenario ?? "long-ziel");
            verdicts = sc.ExpectedVerdicts;
            foreach (var e in sc.Expected)
            {
                calcText = e.Calculation;
                var t = cands.Select(c => c.Trade).FirstOrDefault(x => x?.SignalEvent == e.SignalEvent);
                void Row(string field, string exp, string? eng) => calc.Add(new MtfHandCalcRow(e.Case, field, exp, eng ?? "–", exp == (eng ?? "–")));
                Row("Signal (Ereignis · Rohpreis)", $"#{e.SignalEvent} · {N(e.SignalPrice)}", t is null ? null : $"#{t.SignalEvent} · {N(t.SignalRawPrice)}");
                Row("Einstiegs-Fill (Ereignis · Preis)", $"#{e.EntryEvent} · {N(e.EntryPrice)}", t?.EntryEvent is null ? null : $"#{t.EntryEvent} · {N(t.EntryPrice ?? 0)}");
                Row("Stop", N(e.Stop), t?.Stop is { } st ? N(st) : null);
                Row("R", N(e.R), t?.R is { } rr ? N(rr) : null);
                Row("Ziel (2R)", N(e.Target), t?.Target is { } tg ? N(tg) : null);
                Row("Ausstieg ausgelöst (Art · Ereignis)", $"{e.ExitKind} · #{e.ExitTriggerEvent}", t?.ExitKind is null ? null : $"{t.ExitKind} · #{t.ExitTriggerEvent}");
                Row("Ausstiegs-Fill (Ereignis · Preis)", $"#{e.ExitEvent} · {N(e.ExitPrice)}", t?.ExitEvent is null ? null : $"#{t.ExitEvent} · {N(t.ExitPrice ?? 0)}");
                Row("Brutto USD", N(e.Gross), t?.GrossPnL is { } g ? N(g) : null);
                Row("Gebühren USD", N(e.Fees), t?.Fees is { } f ? N(f) : null);
                Row("Netto USD", N(e.Net), t?.NetPnL is { } n ? N(n) : null);
            }
        }
        return SetupReport(sb.Rule, startC, sb.Variant, SetupBacktestStrategy.TestModel) with { Counts = counts, HandCalc = calc, HandCalcText = calcText, ExpectedVerdicts = verdicts,
            WindowFrom = paperPath ? (paperFrom == DateTimeOffset.MinValue ? null : paperFrom) : sb.EntriesFromUtc, WindowTo = paperPath ? null : sb.EntriesToUtc };
    }

    private static string SetupFingerprint(FailedBreakoutDeltaSetup rule)
    {
        var sb = new StringBuilder();
        foreach (var c in rule.Candidates) foreach (var s in c.Steps) sb.Append(FormattableString.Invariant($"{c.Id}|{s.Kind}|{s.Event}|{s.Text}\n"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16];
    }

    private static int ScaleOf(decimal grid, decimal tick) => grid > 0 && tick > 0 ? (int)Math.Round(grid / tick) : 0;

    private static string Explain(DecisionTrace? et, PositionTransition? ef, DecisionTrace? xt, PositionTransition? xf, BacktestTrade t)
    {
        if (et is null) return "Entscheidungsspur für diesen Einstieg nicht aufgezeichnet.";
        string Part(string role) => string.Join("; ", et.Checks.Where(c => c.Role == role).Select(c => $"{role} {c.View} {c.Result} ({c.Actual} | Soll {c.Expected})"));
        var sb = new StringBuilder();
        sb.Append(Part("Kontext")).Append("; ").Append(Part("Bestätigung")).Append("; ").Append(Part("Trigger"));
        sb.Append(FormattableString.Invariant($"; Signal bei Ereignis {et.EventIndex} ({et.MarketTime:HH:mm:ss.fff} UTC)"));
        if (ef is not null) sb.Append(FormattableString.Invariant($"; simulierter Fill bei Ereignis {ef.EventIndex} @ {t.EntryPrice}"));
        if (xt is not null) sb.Append(FormattableString.Invariant($"; Ausstieg: {xt.Checks.FirstOrDefault()?.Actual} bei Ereignis {xt.EventIndex}"));
        if (xf is not null) sb.Append(FormattableString.Invariant($"; Ausstiegs-Fill bei Ereignis {xf.EventIndex} @ {t.ExitPrice}"));
        return sb.ToString();
    }

    public static string Fingerprint(IEnumerable<DecisionTrace> traces, IEnumerable<PositionTransition> trans, IEnumerable<BacktestTrade> trades)
    {
        var sb = new StringBuilder();
        foreach (var t in traces) sb.Append(TraceKey(t)).Append('\n');
        foreach (var x in trans) sb.Append(FormattableString.Invariant($"P|{x.EventIndex}|{x.From}|{x.To}|{x.AvgPrice}\n"));
        foreach (var t in trades) sb.Append(FormattableString.Invariant($"T|{t.EntryTime:O}|{t.EntryPrice}|{t.ExitTime:O}|{t.ExitPrice}|{t.Fees}|{t.NetPnL}\n"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16];
    }

    public static string TraceKey(DecisionTrace t) =>
        FormattableString.Invariant($"D|{t.EventIndex}|{t.Kind}|{t.Direction}|{t.Price}|{string.Join(",", t.Checks.Select(c => $"{c.Rule}={c.Result}:{c.Actual}"))}|5m:{t.M5Closed?.Close}/{t.M5Open?.High}|1m:{t.M1Closed?.Delta}|r:{t.R4Closed?.Index}");

    // ------------------------------------------------------------------------------------------------ Trade-Rewind

    public const string StateLegend = "[ereignis, 5m:[bar,o,h,l,c,vol,buy,sell], 1m:[…], rangeXV:[…], vwap, cvd, vpoc, vvah, vval, tpoc, tvah, tval, swingHoch, swingHochBestätigtBeiEreignis, swingTief, swingTiefBestätigtBeiEreignis, absorption]";
    public const string BarLegend = "[bar, start, o, h, l, c, vol, buy, sell, ersterEreignis, geschlossenBeiEreignis]";

    public async Task<MtfReplayWindow> ReplayAsync(string runId, int tradeIndex, int prerollSeconds, int postrollSeconds, CancellationToken ct = default)
    {
        var run = Get(runId) ?? throw new KeyNotFoundException("Lauf nicht gefunden: " + runId);
        if (tradeIndex < 0 || tradeIndex >= run.Trades.Count) throw new ArgumentException("Trade nicht im Lauf.");
        var tr = run.Trades[tradeIndex];
        if (tr.SignalEvent is null) throw new InvalidOperationException("Für diesen Trade wurde damals keine Entscheidungsspur aufgezeichnet.");
        var sigTime = DateTimeOffset.Parse(tr.Events.First(e => e.Kind == "signal").TimeUtc, CultureInfo.InvariantCulture);
        var exitTime = DateTimeOffset.Parse(tr.ExitTimeUtc, CultureInfo.InvariantCulture);
        var from = sigTime.AddSeconds(-Math.Clamp(prerollSeconds, 5, 1800));
        var to = exitTime.AddSeconds(Math.Clamp(postrollSeconds, 0, 600));
        var (w, ex) = await Window(run, from, to, ct);
        string fp = Fingerprint(ex.Host.Traces, ex.Host.Transitions, ex.Engine.Trades);
        string? diff = fp == run.Fingerprint ? null : FirstDifference(run, ex);
        return w with { Trade = tradeIndex, Reproduced = diff is null, FirstDifference = diff, TradeInfo = tr,
            Traces = ex.Host.Traces.Where(t => t.EventIndex >= w.FromEvent && t.EventIndex <= w.ToEvent).ToList(),
            Transitions = ex.Host.Transitions.Where(t => t.EventIndex >= w.FromEvent && t.EventIndex <= w.ToEvent).ToList() };
    }

    /// <summary>„Setup ansehen“: Fenster vom Ausbruch (−10 s) bis Trigger/letzter Schritt (+<paramref name="postrollSeconds"/>); Cursor startet 15 s vor
    /// Trigger bzw. letztem erreichten Schritt, begrenzt auf die Aufnahme. Alle Schritte stammen aus dem gespeicherten Lauf.</summary>
    public async Task<MtfReplayWindow> ReplaySetupAsync(string runId, int? setupId, string? atUtc, int postrollSeconds, CancellationToken ct = default)
    {
        var run = Get(runId) ?? throw new KeyNotFoundException("Lauf nicht gefunden: " + runId);
        if (run.PoiPullback is { } ppr)
        {
            // POI-Pullback: Fenster ab 1 min vor der Kontaktkerze bis Bruch/Ende bzw. Ausstieg (+ Nachlauf); Cursor am Beginn der Kontaktkerze.
            var pc = ppr.Cases.FirstOrDefault(x => x.Id == setupId) ?? throw new ArgumentException("Kandidat nicht im Lauf.");
            int post = Math.Clamp(postrollSeconds, 0, 120);
            var pAnchor = pc.BreakTime ?? pc.EndTime ?? pc.ContactKnownAt;
            var pFrom = pc.ContactBarStart.AddMinutes(-1);
            var pTo = pAnchor.AddSeconds(post);
            if (pc.Trade?.ExitTime is { } pxt && pxt.AddSeconds(post) > pTo) pTo = pxt.AddSeconds(post);
            var (pw, pex) = await Window(run, pFrom, pTo, ct, compact: true);
            string? pdiff = pex.Host.Strategy is PoiPullbackMtfStrategy rpp && PoiPullbackReport.Fingerprint(rpp) != ppr.Fingerprint ? "Kandidaten-Schritte weichen bei der Wiederholung ab" : null;
            long? pStart = pw.Events.Count == 0 ? null
                : pw.Events.Where(e => DateTimeOffset.Parse((string)e[1], CultureInfo.InvariantCulture) <= pc.ContactBarStart).Select(e => (long?)(long)e[0]).LastOrDefault() ?? (long)pw.Events[0][0];
            var pMarks = pex.Host.Strategy is PoiPullbackMtfStrategy mpp
                ? mpp.Engine.Absorptions.Where(a => a.BarStart >= pFrom.AddMinutes(-10) && a.KnownAt <= pTo).ToList()
                : new List<TradingBot.Application.Strategies.Research.PoiPullback.PpAbsorption>();
            return pw with { Trade = -1, Reproduced = pdiff is null, FirstDifference = pdiff, Pullback = pc, StartEvent = pStart, PullbackMarkers = pMarks };
        }
        var rep = run.Setup ?? throw new ArgumentException("Lauf ohne Setup-Beobachter.");
        SetupCandidate? c = null; DateTimeOffset anchor, from;
        if (setupId is { } id)
        {
            c = rep.Candidates.FirstOrDefault(x => x.Id == id) ?? throw new ArgumentException("Setup nicht im Lauf.");
            anchor = c.AnchorTime;
            // vom Ausbruch an, aber höchstens 2 Minuten vor dem Startpunkt (frühere Schritte gelten am Fensterbeginn als bekannt)
            var earliest = anchor.AddSeconds(-135);
            from = c.BreakTime.AddSeconds(-10) < anchor.AddSeconds(-15) ? c.BreakTime.AddSeconds(-10) : anchor.AddSeconds(-15);
            if (from < earliest) from = earliest;
        }
        else
        {
            // gespeicherter Moment ohne Kandidat (z. B. „Level gültig“ / „Level-Bilanz“)
            anchor = DateTimeOffset.Parse(atUtc ?? throw new ArgumentException("id oder at fehlt."), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
            from = anchor.AddSeconds(-15);
        }
        var start = anchor.AddSeconds(-15);
        var to = anchor.AddSeconds(Math.Clamp(postrollSeconds, 0, 120));
        // Backtest: bis zum Ausstiegs-Fill (+ Nachlauf), damit Fill, Stop/Ziel und Ausstieg im selben Fenster liegen.
        if (c?.Trade?.ExitTime is { } xt && xt.AddSeconds(Math.Clamp(postrollSeconds, 0, 120)) > to) to = xt.AddSeconds(Math.Clamp(postrollSeconds, 0, 120));
        var (w, ex) = await Window(run, from, to, ct, compact: true);
        var replayRule = ex.Host.Strategy switch { SetupObserverStrategy so => so.Rule, SetupBacktestStrategy sb => sb.Rule, _ => null };
        string? diff = replayRule is not null && SetupFingerprint(replayRule) != rep.Fingerprint ? "Setup-Schritte weichen bei der Wiederholung ab" : null;
        // Cursor: letztes Ereignis bis 15 s vor dem Anker; liegt die Aufnahme später, ihr erstes Ereignis
        long? startEv = w.Events.Count == 0 ? null
            : w.Events.Where(e => DateTimeOffset.Parse((string)e[1], CultureInfo.InvariantCulture) <= start).Select(e => (long?)(long)e[0]).LastOrDefault() ?? (long)w.Events[0][0];
        return w with
        {
            Trade = -1, Reproduced = diff is null, FirstDifference = diff, Setup = c, StartEvent = startEv,
            Levels = rep.Levels.Where(l => l.KnownAtEvent <= w.ToEvent).ToList(),
            // Hinweise im Fenster + die letzten vor dem Fenster (Kontext); keine späteren.
            SetupNotes = rep.Notes.Where(n => n.Event < w.FromEvent).TakeLast(4).Concat(rep.Notes.Where(n => n.Event >= w.FromEvent && n.Event <= w.ToEvent)).ToList(), SetupStartC = rep.StartC,
        };
    }

    /// <summary>Wiederholung ab Sessionbeginn (reproduzierbar statt Kopie) und Aufzeichnung aller Ereignisse/Zustände in [from, to].</summary>
    private async Task<(MtfReplayWindow W, Executed Ex)> Window(MtfRunResult run, DateTimeOffset from, DateTimeOffset to, CancellationToken ct, bool compact = false)
    {
        var events = new List<object[]>(); var states = new List<object[]>();
        long first = -1, last = -1;
        static object[] B(FlowBar? b) => b is null ? Array.Empty<object>() : new object[] { b.Index, b.Open, b.High, b.Low, b.Close, b.Volume, b.BuyVolume, b.SellVolume };
        // Wiederholung ab Sessionbeginn (reproduzierbare Wiederherstellung statt Kopie der Session): Indikatoren und
        // Strategie haben am Fensterbeginn exakt ihren damaligen Zustand.
        var ex = await Execute(run.Request, Segments(run.Request, run.Request.CloseOutMinutes), (s, t) =>
        {
            if (t.Timestamp < from || t.Timestamp > to) return;
            if (first < 0) first = s.EventIndex;
            last = s.EventIndex;
            events.Add(new object[] { s.EventIndex, Iso(t.Timestamp), t.Price, t.Volume, t.Aggressor == AggressorSide.Buy ? 1 : t.Aggressor == AggressorSide.Sell ? -1 : 0 });
            var c = s.Context;
            states.Add(new object?[] { s.EventIndex, B(s.M5.Current), B(s.M1.Current), B(s.R4.Current), c.SessionVwap, c.Cvd, c.VolumeProfile.Poc, c.VolumeProfile.Vah, c.VolumeProfile.Val,
                c.TpoProfile.Poc, c.TpoProfile.Vah, c.TpoProfile.Val, c.LastSwingHigh?.Price, c.LastSwingHigh?.ConfirmedAtEvent, c.LastSwingLow?.Price, c.LastSwingLow?.ConfirmedAtEvent,
                c.Absorption?.Side }!);
        }, ct);
        IReadOnlyList<object[]> Closed(IReadOnlyList<FlowBar> bars, TimeSpan look) => bars
            .Where(b => b.ClosedAtEvent is { } ce && ce <= last && b.Start >= from - look)
            .Select(b => new object[] { b.Index, Iso(b.Start), b.Open, b.High, b.Low, b.Close, b.Volume, b.BuyVolume, b.SellVolume, b.FirstEvent, b.ClosedAtEvent! }).ToList();
        var closed = new Dictionary<string, IReadOnlyList<object[]>>
        {
            // „Setup ansehen“ (compact): kürzerer Rückblick, damit Level/Zone im Chart lesbar bleiben.
            ["5m"] = Closed(ex.Host.Bars5, compact ? TimeSpan.FromMinutes(60) : TimeSpan.FromHours(3)), ["1m"] = Closed(ex.Host.Bars1, compact ? TimeSpan.FromMinutes(10) : TimeSpan.FromMinutes(45)),
            ["rangeXV"] = Closed(ex.Host.BarsR, compact ? TimeSpan.FromMinutes(5) : TimeSpan.FromMinutes(15)),
        };
        return (new MtfReplayWindow(run.RunId, -1, Iso(from), Iso(to), first, last, true, null, events, states, closed,
            Array.Empty<DecisionTrace>(), Array.Empty<PositionTransition>(), null, StateLegend, BarLegend), ex);
    }

    private static string FirstDifference(MtfRunResult run, Executed ex)
    {
        var a = run.Traces.Select(TraceKey).ToList(); var b = ex.Host.Traces.Select(TraceKey).ToList();
        for (int i = 0; i < Math.Min(a.Count, b.Count); i++) if (a[i] != b[i]) return $"Entscheidung #{i}: gespeichert „{a[i]}“ ≠ wiederholt „{b[i]}“";
        if (a.Count != b.Count) return $"Anzahl Entscheidungen {a.Count} ≠ {b.Count}";
        var ta = run.Transitions.Select(x => $"{x.EventIndex}|{x.From}|{x.To}").ToList(); var tb = ex.Host.Transitions.Select(x => $"{x.EventIndex}|{x.From}|{x.To}").ToList();
        for (int i = 0; i < Math.Min(ta.Count, tb.Count); i++) if (ta[i] != tb[i]) return $"Positionswechsel #{i}: {ta[i]} ≠ {tb[i]}";
        return "Trades/Gebühren weichen ab";
    }

    // ------------------------------------------------------------------------------------------------ Ablage

    private async Task<MtfRunResult> Save(MtfRunResult r, CancellationToken ct)
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, r.RunId + ".json");
        await File.WriteAllTextAsync(path + ".tmp", JsonSerializer.Serialize(r, Json), ct);
        File.Move(path + ".tmp", path, overwrite: true);
        return r;
    }

    public IReadOnlyList<object> List() => !Directory.Exists(_dir) ? Array.Empty<object>() : Directory.EnumerateFiles(_dir, "mtf-*.json")
        .Select(f => { try { return JsonSerializer.Deserialize<MtfRunResult>(File.ReadAllText(f), Json); } catch (JsonException) { return null; } })
        .Where(r => r is not null).OrderByDescending(r => r!.CreatedUtc, StringComparer.Ordinal)
        .Select(r => (object)new { r!.RunId, r.CreatedUtc, r.Status, r.RunKind, r.Strategy, Trades = r.Trades.Count, r.NetPnL, r.IsDemonstration, Dataset = r.DataCheck?.Label }).ToList();

    public MtfRunResult? Get(string runId)
    {
        if (runId.Any(c => !(char.IsLetterOrDigit(c) || c == '-'))) return null;
        var p = Path.Combine(_dir, runId + ".json");
        return File.Exists(p) ? JsonSerializer.Deserialize<MtfRunResult>(File.ReadAllText(p), Json) : null;
    }

    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
    private static string N(decimal d) => d.ToString("0.####", CultureInfo.InvariantCulture);
}
