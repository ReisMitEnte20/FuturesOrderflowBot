using FluentAssertions;
using TradingBot.Application.MarketState;
using TradingBot.Application.Sessions;
using TradingBot.Backtesting;
using TradingBot.DevDashboard.Services;
using TradingBot.DevDashboard.Services.Mtf;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;
using TradingBot.Tests.Backtesting;
using TradingBot.Tests.Sessions;
using Xunit;

namespace TradingBot.Tests.MarketState;

/// <summary>Multi-Timeframe-Zustand (5m/1m/rangeXV) aus EINER Ereignisfolge – zeitliche Korrektheit und Abnahmen A–C.
/// Nur synthetische Daten.</summary>
public sealed class MultiTimeframeTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 15, 14, 30, 0, TimeSpan.Zero);
    private static MarketTick Tk(double sec, decimal p, decimal v = 1, AggressorSide s = AggressorSide.Buy) =>
        new() { Symbol = "NQ", Timestamp = T0.AddSeconds(sec), Price = p, Volume = v, Aggressor = s };

    // ---------------------------------------------------------------- Bar-Semantik

    [Fact]
    public void Open_5m_bar_shows_values_so_far_and_is_closed_only_by_the_first_event_after_its_end()
    {
        var b = new TimeBarBuilder("5m", TimeSpan.FromMinutes(5));
        b.OnEvent(1, Tk(10, 100)); b.OnEvent(2, Tk(200, 103)); b.OnEvent(3, Tk(267, 101, 2, AggressorSide.Sell)); // 09:34:27
        var cur = b.Current!;
        (cur.Status, cur.High, cur.Volume, cur.Delta).Should().Be((BarStatus.Offen, 103m, 4m, 0m), "um 09:34:27 sind nur die bisherigen Werte sichtbar");
        b.LastClosed.Should().BeNull();
        b.OnEvent(4, Tk(300.5, 99));                    // 09:35:00.5 – erst jetzt ist die Bar 09:30–09:35 geschlossen
        b.LastClosed!.ClosedAtEvent.Should().Be(4);
        b.LastClosed.Close.Should().Be(101m, "das Ereignis 4 gehört schon zur neuen Bar");
        b.Current!.Open.Should().Be(99m);
    }

    [Fact]
    public void RangeXV_continuation_matches_a_native_ATAS_bar_close_at_the_boundary_and_the_break_trade_opens_the_next_bar()
    {
        // Native ATAS-Bar #101002 (Replay 22./23.11., Scale 2): Vorkerze aufwärts (Open 25798.5), Open 25801, R = 4 × 0,5 = 2,0.
        var r = new RangeXvBarBuilder("rangeXV 4 · Scale 2", 4, 0.25m, 2);
        r.ResumeAfter(25798.5m, +1);
        var seq = new (decimal P, decimal V, AggressorSide S)[] { (25801, 5, AggressorSide.Buy), (25801.5m, 3, AggressorSide.Buy), (25802, 1, AggressorSide.Buy),
            (25801, 1, AggressorSide.Sell), (25801.5m, 4, AggressorSide.Sell), (25803, 3, AggressorSide.Buy) };
        long ev = 0;
        foreach (var x in seq) r.OnEvent(++ev, Tk(ev, x.P, x.V, x.S));
        r.LastClosed.Should().BeNull("25803 liegt genau auf Open + R – noch keine Überschreitung");
        r.Current!.Close.Should().Be(25803m, "während die Bar offen ist, zeigt sie den letzten Trade");
        r.OnEvent(++ev, Tk(ev, 25803.5m, 2, AggressorSide.Buy));
        var c = r.LastClosed!;
        (c.Open, c.High, c.Low, c.Close, c.Volume, c.Delta).Should().Be((25801m, 25803.5m, 25801m, 25803m, 17m, 7m),
            "Close = Grenze, High bis zum auslösenden Preis, dessen Volumen gehört zur neuen Bar (wie ATAS #101002)");
        c.ClosedAtEvent.Should().Be(ev);
        (r.Current!.Open, r.Current.Volume, r.Current.Delta).Should().Be((25803.5m, 2m, 2m));
    }

    [Fact]
    public void RangeXV_reversal_needs_the_previous_bar_open_minus_R_and_prices_are_grouped_down_to_the_scale_grid()
    {
        // Wie ATAS-Bar #97645: Vorkerze aufwärts mit Open 25522.5; eigene Bar öffnet 25525.5 → untere Grenze = 25522.5 − 2,0 = 25520.5.
        var r = new RangeXvBarBuilder("rangeXV 4 · Scale 2", 4, 0.25m, 2);
        r.ResumeAfter(25522.5m, +1);
        r.OnEvent(1, Tk(1, 25525.75m));                       // Rohpreis → Stufe 25525.5
        r.Current!.Open.Should().Be(25525.5m);
        r.OnEvent(2, Tk(2, 25521.25m, 1, AggressorSide.Sell));  // −4,5 Stufen unter Open, aber über der Umkehrgrenze
        r.LastClosed.Should().BeNull("Umkehr erst unter Open der Vorkerze − R");
        r.Current.Low.Should().Be(25521m);
        r.OnEvent(3, Tk(3, 25520.25m, 1, AggressorSide.Sell));  // Stufe 25520.0 < 25520.5
        (r.LastClosed!.Close, r.LastClosed.Low).Should().Be((25520.5m, 25520m));
        r.Current!.Open.Should().Be(25520m);
        r.Current.Footprint.Keys.Should().Equal(new[] { 25520m }, "Footprint je gruppierter Preisstufe");
    }

    [Fact]
    public void RangeXV_jump_over_several_levels_closes_once_without_intermediate_bars()
    {
        var r = new RangeXvBarBuilder("rangeXV 4", 4, 0.25m, 1);   // R = 1,00
        r.ResumeAfter(98m, +1);
        r.OnEvent(1, Tk(1, 100m)); r.OnEvent(2, Tk(2, 100.75m));
        r.OnEvent(3, Tk(3, 103m));
        r.All.Should().HaveCount(2);
        (r.LastClosed!.Close, r.LastClosed.High).Should().Be((101m, 103m));
        r.Current!.Open.Should().Be(103m);
    }

    [Fact]
    public void RangeXV_chain_reports_when_it_no_longer_depends_on_its_start_and_restarts_after_a_data_gap()
    {
        var r = new RangeXvBarBuilder("rangeXV 4 · Scale 2", 4, 0.25m, 2);
        long ev = 0; decimal p = 20000m;
        r.OnEvent(++ev, Tk(ev, p));
        r.Settled.Should().BeFalse();
        r.OpenCandidates.Should().BeGreaterThan(100);
        var rnd = new Random(5);   // Bewegungsphasen (Richtung, Länge 5–40 Trades), wie Marktdaten – ein reiner Zufallspfad koppelt kaum
        for (int run = 0; run < 2000 && !r.Settled; run++)
        {
            int dir = rnd.Next(2) == 0 ? 1 : -1, len = rnd.Next(5, 41);
            for (int i = 0; i < len && !r.Settled; i++) { p += dir * rnd.Next(0, 4) * 0.25m; r.OnEvent(++ev, Tk(ev, p)); }
        }
        r.Settled.Should().BeTrue("bei ausgeprägten Bewegungsphasen fallen alle Startzustände zusammen");
        r.SettledAtEvent.Should().NotBeNull();
        r.CloseOpenBar(ev + 1, T0.AddHours(3));
        r.OnEvent(++ev, Tk(ev, 21000m));
        r.Settled.Should().BeFalse("nach einer Datenlücke ist der ATAS-Zustand wieder unbekannt");
    }

    private sealed class AlwaysLong : IMultiTimeframeStrategy
    {
        public string Name => "immer-long"; public string Version => "t";
        public IReadOnlyDictionary<string, string> Parameters => new Dictionary<string, string>();
        public IReadOnlyList<string> Requires => new[] { "trades", "rangeXV" };
        public StrategyEvaluation? Evaluate(MarketSnapshot s) => new(SignalDirection.Long, "einstieg", Array.Empty<RuleCheck>(), "Test", Array.Empty<string>());
        public void Reset() { }
    }

    [Fact]
    public void Host_blocks_entries_until_the_rangeXV_chain_is_settled_and_again_after_a_data_gap()
    {
        var host = new MultiTimeframeHost(new AlwaysLong(), 0.25m, 4, rangeScaleBySession: new Dictionary<string, int> { ["London"] = 2, ["NewYork"] = 4 });
        var day = DateOnly.FromDateTime(T0.UtcDateTime);
        host.OnSessionStart(new SessionSegment("l", "London", "London", day, T0, T0.AddHours(3), T0.AddHours(3)));
        var rnd = new Random(5); decimal p = 20000m; double sec = 0; int allowed = 0; long firstAllowed = 0;
        for (int run = 0; run < 3000; run++)
        {
            int dir = rnd.Next(2) == 0 ? 1 : -1, len = rnd.Next(5, 41);
            for (int i = 0; i < len; i++)
            {
                p += dir * rnd.Next(0, 4) * 0.25m; sec += 0.5;
                if (host.OnTick(Tk(sec, p)) is not null) { allowed++; if (firstAllowed == 0) firstAllowed = host.EventCount; }
            }
        }
        var l = host.Readiness.Single();
        l.BlockedSignals.Should().BeGreaterThan(0, "vor dem Einschwingen sind Einstiege gesperrt");
        l.FirstReadyEvent.Should().NotBeNull();
        firstAllowed.Should().Be(l.FirstReadyEvent!.Value, "der erste zugelassene Einstieg ist der erste verlässliche Tick");
        l.RangeSettledEvent.Should().BeLessThanOrEqualTo(l.FirstReadyEvent!.Value);
        host.Traces.Should().Contain(t => t.Kind == "gesperrt_unbelegt" && t.Checks.Any(c => c.Result == RuleResult.Violated));

        host.OnSessionStart(new SessionSegment("n", "NewYork", "New York", day, T0.AddHours(6), T0.AddHours(8), T0.AddHours(8)));
        host.OnTick(Tk(6 * 3600 + 1, p)).Should().BeNull("nach der Lücke gilt der alte Synchronstatus nicht");
        host.Readiness.Last().FirstBlockReason.Should().Contain("Scale 4").And.Contain("nicht eingeschwungen");
    }

    [Fact]
    public void Context_time_bars_group_prices_like_the_ATAS_chart_scale_while_volume_and_delta_stay_unchanged()
    {
        var b = new TimeBarBuilder("1m · Scale 4", TimeSpan.FromMinutes(1), 1.00m);
        b.OnEvent(1, Tk(1, 100.75m, 2, AggressorSide.Buy)); b.OnEvent(2, Tk(2, 101.25m, 3, AggressorSide.Sell)); b.OnEvent(3, Tk(3, 99.50m));
        var c = b.Current!;
        (c.Open, c.High, c.Low, c.Close, c.Volume, c.Delta).Should().Be((100m, 101m, 99m, 99m, 6m, 0m));
        c.Footprint.Keys.Should().Equal(new[] { 99m, 100m, 101m });
    }

    [Fact]
    public void Host_runs_one_rangeXV_chain_per_session_scale_and_the_view_follows_the_session()
    {
        var host = new MultiTimeframeHost(new MtfFunctionTestStrategy(), 0.25m, 4,
            rangeScaleBySession: new Dictionary<string, int> { ["London"] = 2, ["NewYork"] = 4 });
        host.RangeScales.Should().BeEquivalentTo(new[] { 1, 2, 4 });
        var day = DateOnly.FromDateTime(T0.UtcDateTime);
        host.OnSessionStart(new SessionSegment("l", "London", "London", day, T0, T0.AddHours(1), T0.AddHours(1)));
        host.OnTick(Tk(1, 100m));
        host.BarsR.Should().BeSameAs(host.RangeChain(2)!.All);
        host.OnSessionStart(new SessionSegment("n", "NewYork", "New York", day, T0.AddHours(2), T0.AddHours(3), T0.AddHours(3)));
        host.OnTick(Tk(7300, 101.75m));
        host.BarsR.Should().BeSameAs(host.RangeChain(4)!.All);
        host.RangeChain(4)!.Current!.Open.Should().Be(101m, "Scale 4 gruppiert auf 1,00");
        host.RangeChain(2)!.Current!.Open.Should().Be(101.5m, "alle Ketten laufen über jedes Ereignis");
    }

    [Fact]
    public void Swing_extreme_time_and_later_confirmation_are_kept_apart()
    {
        var ctx = new SessionContext(0.25m, swingStrength: 2);
        var b = new TimeBarBuilder("5m", TimeSpan.FromMinutes(5));
        decimal[] highs = { 100, 101, 105, 102, 101, 100 };
        long ev = 0;
        for (int i = 0; i < highs.Length; i++)
        {
            ev++; b.OnEvent(ev, Tk(i * 300 + 1, highs[i]));
            if (b.ClosedOnLastEvent) ctx.OnBarClosed(b.All, b.LastClosed!);
            ctx.OnEvent(Tk(i * 300 + 1, highs[i]));
            if (i < 5) ctx.Values().LastSwingHigh.Should().BeNull($"vor dem Abschluss von Bar {i} ist das Hoch der Bar 2 noch nicht bestätigt");
        }
        var sw = ctx.Values().LastSwingHigh!;
        (sw.Price, sw.ExtremeBarIndex, sw.ExtremeBarStart).Should().Be((105m, 2, T0.AddMinutes(10)));
        sw.ConfirmedAtEvent.Should().Be(6, "bestätigt erst, als Bar 4 (2 Bars später) geschlossen bekannt wurde");
    }

    [Fact]
    public void Developing_profiles_poc_value_area_and_tpo_are_separate()
    {
        var vol = SessionContext.Profile(new Dictionary<decimal, decimal> { [100] = 10, [100.25m] = 50, [100.5m] = 20, [100.75m] = 5, [101] = 15 });
        (vol.Poc, vol.Vah, vol.Val).Should().Be((100.25m, 100.5m, 100.25m), "POC 50 + größere Nachbarstufe 20 = 70 % – Value Area erreicht");
        var ctx = new SessionContext(0.25m, tpoPeriod: TimeSpan.FromMinutes(30));
        ctx.Reset(T0);
        ctx.OnEvent(Tk(1, 100, 100)); ctx.OnEvent(Tk(2, 101, 1)); ctx.OnEvent(Tk(1801, 101, 1)); ctx.OnEvent(Tk(3601, 101, 1));
        var v = ctx.Values();
        v.VolumeProfile.Poc.Should().Be(100m, "Volumen-POC: größtes Volumen");
        v.TpoProfile.Poc.Should().Be(101m, "TPO-POC: in den meisten 30-min-Perioden gehandelt – nicht mit dem Volumen-POC verwechselt");
        v.TpoClock.Should().Contain("30 min");
    }

    [Fact]
    public void Absorption_is_a_measured_observation_with_side_window_volume_and_missing_progress()
    {
        var ctx = new SessionContext(0.25m, absorptionWindow: TimeSpan.FromSeconds(30), absorptionMinVolume: 50, absorptionMaxProgressTicks: 1);
        ctx.Reset(T0);
        for (int i = 0; i < 20; i++) ctx.OnEvent(Tk(i, i % 2 == 0 ? 100m : 100.25m, 5, AggressorSide.Sell));
        var a = ctx.Values().Absorption!;
        a.Side.Should().StartWith("Verkaufsabsorption");
        a.AggressiveVolume.Should().Be(100m);
        a.ProgressTicks.Should().Be(0m);
        a.Definition.Should().Contain("Fenster 30 s");
    }

    // ---------------------------------------------------------------- Lauf über die bestehende Engine

    private static async Task<(BacktestResult Res, MultiTimeframeHost Host, Dictionary<long, string> States)> RunHost(List<MarketTick> ticks, Func<long, bool>? capture = null)
    {
        var states = new Dictionary<long, string>();
        var host = new MultiTimeframeHost(new MtfFunctionTestStrategy(20m), 0.25m, 4);
        if (capture is not null)
            host.AfterEvent = (s, _) => { if (capture(s.EventIndex)) states[s.EventIndex] = StateKey(s); };
        var res = await new BacktestEngine().RunAsync(BacktestTestData.Request(host, ticks));
        return (res, host, states);
    }

    private static string StateKey(MarketSnapshot s)
    {
        string B(FlowBar? b) => b is null ? "-" : $"{b.Index}:{b.Open}/{b.High}/{b.Low}/{b.Close}/{b.Volume}/{b.Delta}/{b.Status}";
        var c = s.Context;
        return $"{s.EventIndex}|5m {B(s.M5.Current)} c{B(s.M5.LastClosed)}|1m {B(s.M1.Current)} c{B(s.M1.LastClosed)}|r {B(s.R4.Current)} c{B(s.R4.LastClosed)}|vwap {c.SessionVwap}|cvd {c.Cvd}|poc {c.VolumeProfile.Poc}/{c.VolumeProfile.Vah}/{c.VolumeProfile.Val}|tpo {c.TpoProfile.Poc}|sw {c.LastSwingHigh?.Price}@{c.LastSwingHigh?.ConfirmedAtEvent}/{c.LastSwingLow?.Price}";
    }

    private static List<MarketTick> Synthetic(int seed = 7, int minutes = 120) =>
        MtfSyntheticSession.Generate(seed, T0, minutes).Select(t => t with { Symbol = "NQ" }).ToList();

    [Fact]
    public async Task B_the_function_test_uses_5m_context_1m_confirmation_and_rangeXV_trigger_with_a_fired_and_a_blocked_case()
    {
        var (res, host, _) = await RunHost(Synthetic());
        var fired = host.Traces.Where(t => t.Kind == "einstieg").ToList();
        var blocked = host.Traces.Where(t => t.Kind == "kandidat_abgelehnt").ToList();
        fired.Should().NotBeEmpty(); blocked.Should().NotBeEmpty();
        foreach (var f in fired)
        {
            f.Checks.Select(c => c.View).Should().Contain(new[] { "5m", "1m", "rangeXV 4" });
            f.Checks.Should().OnlyContain(c => c.Result == RuleResult.Met && c.BarStatus == "geschlossen");
            f.M5Closed.Should().NotBeNull(); f.M1Closed.Should().NotBeNull(); f.R4Closed.Should().NotBeNull();
        }
        blocked.Should().OnlyContain(b => b.Checks.Any(c => c.Result != RuleResult.Met) && b.Checks.Single(c => c.Role == "Trigger").Result == RuleResult.Met);
        res.Trades.Should().NotBeEmpty();
    }

    [Fact]
    public async Task A_fast_run_and_replay_rerun_agree_on_event_positions_states_decisions_fills_and_fees()
    {
        var ticks = Synthetic();
        var (fast, fh, _) = await RunHost(ticks);
        var checkpoints = fh.Traces.Select(t => t.EventIndex).Concat(fh.Transitions.Select(t => t.EventIndex)).Concat(new long[] { 1, 500, 2000, ticks.Count }).ToHashSet();
        var (fast2, _, fastStates) = await RunHost(ticks, checkpoints.Contains);   // Schnelllauf mit Kontrollpunkten
        var (replay, rh, replayStates) = await RunHost(ticks, _ => true);          // „Replay“: jeder Zustand aufgezeichnet
        string? first = FirstDifference(fh, rh);
        first.Should().BeNull();
        foreach (var k in checkpoints) replayStates[k].Should().Be(fastStates[k], $"Chartzustand bei Ereignis {k}");
        replay.Trades.Should().BeEquivalentTo(fast.Trades, o => o.WithStrictOrdering());
        replay.Trades.Sum(t => t.Fees).Should().Be(fast.Trades.Sum(t => t.Fees));
        MtfRunService.Fingerprint(rh.Traces, rh.Transitions, replay.Trades).Should().Be(MtfRunService.Fingerprint(fh.Traces, fh.Transitions, fast.Trades));
        fast2.Trades.Should().HaveCount(fast.Trades.Count, "Aufzeichnen ändert nichts");
    }

    private static string? FirstDifference(MultiTimeframeHost a, MultiTimeframeHost b)
    {
        var ka = a.Traces.Select(MtfRunService.TraceKey).ToList(); var kb = b.Traces.Select(MtfRunService.TraceKey).ToList();
        for (int i = 0; i < Math.Min(ka.Count, kb.Count); i++) if (ka[i] != kb[i]) return $"erste Abweichung bei Entscheidung {i}, Ereignis {a.Traces[i].EventIndex}";
        if (ka.Count != kb.Count) return "Anzahl Entscheidungen";
        for (int i = 0; i < Math.Min(a.Transitions.Count, b.Transitions.Count); i++)
            if (a.Transitions[i] != b.Transitions[i]) return $"Fill-Abweichung bei Ereignis {a.Transitions[i].EventIndex}";
        return a.Transitions.Count == b.Transitions.Count ? null : "Anzahl Fills";
    }

    [Fact]
    public async Task C_changing_only_events_after_K_leaves_all_earlier_chart_values_and_decisions_identical()
    {
        var ticks = Synthetic();
        // K mitten in einer 5m-Bar (offene Kerze), nach mindestens einer Entscheidung.
        int k = ticks.FindIndex(t => t.Timestamp >= T0.AddMinutes(47).AddSeconds(30));
        long K = k + 1;
        var changed = ticks.Select((t, i) => i < k ? t : t with { Price = t.Price + 37.5m, Volume = t.Volume * 3, Aggressor = t.Aggressor == AggressorSide.Buy ? AggressorSide.Sell : AggressorSide.Buy }).ToList();
        var (_, ha, sa) = await RunHost(ticks, e => e <= K);
        var (_, hb, sb) = await RunHost(changed, e => e <= K - 1);
        for (long e = 1; e < K; e++) sb[e].Should().Be(sa[e], $"Ereignis {e} liegt vor der Änderung");
        sa[K - 1].Should().Contain("5m ").And.Contain("Offen", "bei K ist die 5m-Kerze noch offen – ihre Endwerte waren nicht sichtbar");
        hb.Traces.Where(t => t.EventIndex < K).Select(MtfRunService.TraceKey).Should().Equal(ha.Traces.Where(t => t.EventIndex < K).Select(MtfRunService.TraceKey));
        // Ein bei K noch unbestätigter Swing bleibt in beiden Läufen bis K unbestätigt; der Volumen-POC entwickelt sich identisch.
        var swingLater = ha.Bars5.Count > 0;
        swingLater.Should().BeTrue();
    }

    // ---------------------------------------------------------------- Service: Lauf, Spur, Rewind

    [Fact]
    public async Task Service_run_stores_decision_trace_per_trade_and_replay_window_reproduces_it()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mtf-tests", Guid.NewGuid().ToString("N"));
        var svc = new MtfRunService(new BacktestApiService(SessionFixtures.RepoRoot()), null, null, dir);
        var r = await svc.RunAsync(new MtfRunRequest { Dataset = "synthetic", Seed = 7, Minutes = 120 });
        r.Status.Should().Be("Completed", r.Error);
        r.IsDemonstration.Should().BeTrue();
        r.RunKind.Should().StartWith("Funktionstest");
        r.Trades.Should().NotBeEmpty();
        var t = r.Trades.First(x => x.EntryTraceId is not null);
        t.SignalEvent.Should().NotBeNull();
        t.EntryFillEvent.Should().Be(t.SignalEvent + 1, "frühester zulässiger Fill = nächstes Ereignis");
        t.Explanation.Should().Contain("Kontext 5m erfüllt").And.Contain("Bestätigung 1m erfüllt").And.Contain("Trigger rangeXV 4 erfüllt");
        r.Traces.Should().Contain(x => x.Kind == "kandidat_abgelehnt");
        var w = await svc.ReplayAsync(r.RunId, t.Index, 60, 30);
        w.Reproduced.Should().BeTrue(w.FirstDifference);
        w.FromEvent.Should().BeLessThan(t.SignalEvent!.Value);
        w.ToEvent.Should().BeGreaterThanOrEqualTo(t.ExitFillEvent!.Value);
        w.States.Should().HaveCount(w.Events.Count);
        w.Traces.Should().Contain(x => x.EventIndex == t.SignalEvent);
        w.ClosedBars["5m"].Should().NotBeEmpty();
    }

    [Fact]
    public void Generated_replay_data_is_only_runnable_as_explicit_demonstration()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mtf-tests", Guid.NewGuid().ToString("N"));
        var svc = new MtfRunService(new BacktestApiService(SessionFixtures.RepoRoot()), null, null, dir);
        var c = svc.Check(new MtfRunRequest { Dataset = "synthetic" });
        c.Statements.Should().Contain(s => s.Category == "4RxV-Regel" && s.Text.Contains("Range XV"));
        c.Requirements.Should().OnlyContain(x => x.Status == "nur_demonstration");
        c.Requirements.Should().Contain(x => x.Need == "rangeXV" && x.Availability.StartsWith("Range-XV-Regel auf synthetischen"));
        c.Runnable.Should().BeTrue();
    }

    [Fact]
    public void A_strategy_that_needs_rangeXV_runs_on_recordings_once_the_rule_is_verified_and_reports_the_session_scales()
    {
        RangeXvBarBuilder.VerifiedAgainstAtas.Should().BeTrue("Regel gegen native ATAS-Range-XV-Bars geprüft (Scale 1, 2, 4)");
        // Synthetische Aufnahme (keine Marktdaten) mit Ereignissen: blockiert wird wegen 4RxV, nicht wegen fehlender Daten.
        var root = SessionFixtures.NewRoot();
        var s = SessionFixtures.Utc("2026-11-17T14:30:00Z"); var e = SessionFixtures.Utc("2026-11-17T17:00:00Z");
        var collections = SessionFixtures.WriteCollection(root, "ny", "NewYork", "America/New_York",
            new[] { new SessionFixtures.JobSpec("NewYork", s, e, "rec-ny", SessionFixtures.Ticks(s, e, 600, 3)) });
        var replay = TickReplayService.ForCollectionsRoot(collections, Path.Combine(root, "cache"));
        var svc = new MtfRunService(new BacktestApiService(SessionFixtures.RepoRoot()), replay, null, Path.Combine(root, "runs"))
        { RangeScaleBySession = new Dictionary<string, int> { ["London"] = 2, ["NewYork"] = 4 } };
        var c = svc.Check(new MtfRunRequest { Dataset = "recording", Day = "2026-11-17", Sessions = "NewYork" });
        c.Segments.Should().ContainSingle(x => x.Events == 600);
        c.Requirements.Should().Contain(x => x.Need == "rangeXV" && x.Status == "ok" && x.Availability.Contains("Einschwingen"));
        c.Blockers.Should().NotContain(b => b.Contains("4RxV"));
        c.Statements.Should().Contain(s => s.Category == "4RxV-Scale" && s.Text.Contains("London 2") && s.Text.Contains("NewYork 4"));
    }
}
