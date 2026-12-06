using System.Globalization;
using System.Text;
using FluentAssertions;
using TradingBot.Application.MarketState;
using TradingBot.Application.MarketState.Parity;
using TradingBot.DevDashboard.Services;
using TradingBot.DevDashboard.Services.Live;
using TradingBot.DevDashboard.Services.Mtf;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.MarketState;

/// <summary>ATAS-Parität: Regeln (Heavy Absorption, HVN, Kerzen-VWAP, Max-Level) und der Weg Mitschnitt → Backtest-Einstieg → Bericht.
/// Alle Marktdaten hier sind TESTDATEN – sie prüfen Regeln und Verdrahtung, ersetzen keinen ATAS-Vergleich.</summary>
public sealed class AtasParityTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 27, 14, 30, 0, TimeSpan.Zero);
    private static MarketTick Tick(DateTimeOffset t, decimal p, decimal v, AggressorSide s) => new() { Symbol = "MNQ", Timestamp = t, Price = p, Volume = v, Aggressor = s };

    private static ParityBar Bar(int i, decimal o, decimal c, params (decimal P, decimal Bid, decimal Ask)[] lv)
    {
        var d = lv.ToDictionary(x => x.P, x => new ParityLevel(x.Bid, x.Ask, x.Bid + x.Ask, 1));
        return new ParityBar(i, T0.AddMinutes(i), T0.AddMinutes(i).AddSeconds(59), true, o, lv.Max(x => x.P), lv.Min(x => x.P), c,
            d.Values.Sum(x => x.Volume), lv.Sum(x => x.Ask - x.Bid), 0, 0, d);
    }

    [Fact]
    public void FlowBar_tracks_intrabar_max_and_min_delta_and_trades_per_level()
    {
        var b = new TimeBarBuilder("1m", TimeSpan.FromMinutes(1));
        b.OnEvent(1, Tick(T0, 100, 5, AggressorSide.Buy));            // Δ 5
        b.OnEvent(2, Tick(T0.AddSeconds(1), 100, 2, AggressorSide.Sell)); // Δ 3
        b.OnEvent(3, Tick(T0.AddSeconds(2), 99.75m, 9, AggressorSide.Sell)); // Δ −6
        b.OnEvent(4, Tick(T0.AddSeconds(3), 100, 1, AggressorSide.Buy));   // Δ −5
        var c = b.Current!;
        (c.Delta, c.MaxDelta, c.MinDelta).Should().Be((-5m, 5m, -6m), "Max/Min sind der Verlauf innerhalb der Bar, nicht das Enddelta");
        c.LevelTrades[100m].Should().Be(3);
        c.LevelVolume[100m].Should().Be(8);
    }

    [TwinFact]
    public void Heavy_absorption_uses_mean_plus_two_stdev_of_all_bid_and_ask_levels_over_the_lookback_including_the_current_bar()
    {
        var rule = new HeavyAbsorptionRule { Lookback = 3 };
        var bars = new List<ParityBar>
        {
            Bar(0, 100, 100.5m, (100, 10, 10), (100.25m, 10, 10)),
            Bar(1, 100, 100.5m, (100, 10, 10), (100.25m, 10, 10)),
            // offene/aktuelle Bar: Körper 100.25–100.5; große Ask-Stufe ÜBER dem Körper (Docht) und eine IM Körper
            Bar(2, 100.25m, 100.5m, (100.25m, 1, 1), (100.5m, 1, 200), (100.75m, 1, 300), (101m, 1, 300)),
        };
        var (thr, markers, missing) = rule.Evaluate(bars, 2);
        missing.Should().BeNull();
        var s = new List<decimal> { 10, 10, 10, 10, 10, 10, 10, 10, 1, 1, 200, 1, 300, 1, 300, 1 };
        decimal mean = s.Average(), sd = (decimal)Math.Sqrt((double)(s.Sum(x => (x - mean) * (x - mean)) / s.Count));
        thr.Should().Be(mean + sd * 2.0m);
        markers.Should().ContainSingle();
        var m = markers[0];
        (m.Side, m.Price, m.Volume).Should().Be(("Buy", 100.75m, 600m), "nur Dochtstufen > Körperoberkante zählen; Preis = größte Stufe, bei Gleichstand die niedrigere; Zahl = Summe");
        rule.Evaluate(bars, 1).Missing.Should().Contain("Vorgeschichte unvollständig");
    }

    [TwinFact]
    public void Hvn_zones_grow_from_peaks_by_drop_off_get_minimum_width_merge_and_are_touched_only_after_the_grace_bars()
    {
        var m = new HvnProfileModel(0.25m) { TimeFrameMinutes = 15 };
        // Periode 14:30–14:45: Spitze 100.00 (100), Nachbar 100.25 (85) → Zone 100.00–100.25, auf 5 Ticks erweitert
        var levels = new (decimal, decimal, decimal)[] { (99.5m, 5, 5), (100m, 50, 50), (100.25m, 40, 45), (100.5m, 5, 5), (101.5m, 5, 5) };
        m.OnBarClosed(Bar(0, 100, 100.25m, levels));
        // Folgeperiode (Bar 1 ab 14:45) schließt das Profil ab
        var b1 = Bar(1, 103, 103, (103m, 1, 1)) with { Start = T0.AddMinutes(15), LastTime = T0.AddMinutes(15).AddSeconds(59) };
        m.OnBarClosed(b1);
        var z = m.ZonesNow(null).Where(x => !x.ProfileOpen).ToList();
        z.Should().ContainSingle();
        (z[0].Low, z[0].High, z[0].ContainsPoc).Should().Be((99.5m, 100.5m, true), "Breite 2 Ticks → +3 Ticks (2 unten, 1 oben)");
        m.Touch(Bar(3, 100, 100, (100m, 1, 1)), T0.AddMinutes(20));
        m.ZonesNow(null).Single(x => !x.ProfileOpen).Touched.Should().BeFalse("Berührung erst nach Profilende + 5 Bars");
        m.Touch(Bar(6, 100, 100, (100m, 1, 1)), T0.AddMinutes(21));
        var t = m.ZonesNow(null).Single(x => !x.ProfileOpen);
        (t.Touched, t.TouchBar).Should().Be((true, 6));
    }

    [Fact]
    public void Candle_vwap_weights_each_bar_close_by_its_volume_and_reports_missing_when_the_session_started_before_the_data()
    {
        var model = new CandleSessionModel(_ => T0, "Test-Session ab T0");
        model.OnBarClosed(Bar(0, 100, 101, (101m, 1, 1)), T0);    // close 101, vol 2
        model.OnBarClosed(Bar(1, 101, 102, (102m, 3, 3)), T0);    // close 102, vol 6
        model.Values(null, T0).Vwap.Value.Should().Be(((101m * 2 + 102m * 6) / 8).ToString(CultureInfo.InvariantCulture));
        var late = new CandleSessionModel(_ => T0, "Test");
        late.OnBarClosed(Bar(0, 100, 101, (101m, 1, 1)), T0.AddMinutes(1));
        late.Values(null, T0.AddMinutes(1)).Vwap.Status.Should().Be(ParityValue.Absent);
    }

    [Fact]
    public void Max_level_names_all_prices_on_a_tie_instead_of_guessing_the_atas_rule()
    {
        var b = Bar(0, 100, 100, (100m, 5, 5), (100.25m, 4, 6));
        MaxLevel.ByVolume(b).Should().Match<ParityValue>(v => v.Status == ParityValue.Provisional && v.Value!.Contains("100 / 100.25"));
    }

    // ------------------------------------------------------------------------------------------- Weg Mitschnitt → Backtest → Bericht

    private static List<MarketTick> Trades(int n)
    {
        var r = new Random(11); var list = new List<MarketTick>(); decimal p = 20000;
        for (int i = 0; i < n; i++)
        {
            p += r.Next(-2, 3) * 0.25m;
            var t = T0.AddMilliseconds(i * 1500 - (i % 7 == 3 ? 1500 : 0));   // einige Trades mit gleichem Zeitstempel
            list.Add(Tick(t, p, r.Next(1, 6), i % 3 == 0 ? AggressorSide.Sell : AggressorSide.Buy));
        }
        return list;
    }

    private static string J(MarketTick t, long seq) => FormattableString.Invariant(
        $"{{\"type\":\"trade\",\"seq\":{seq},\"t\":\"{t.Timestamp.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffffff}Z\",\"r\":\"x\",\"p\":{t.Price},\"v\":{t.Volume},\"d\":\"{t.Aggressor}\"}}");

    private static void WriteCapture(string dir, List<MarketTick> trades, int corruptBar)
    {
        Directory.CreateDirectory(dir);
        var srcs = new[] { ("TimeFrame", "1", (BarBuilder)new TimeBarBuilder("1m", TimeSpan.FromMinutes(1))), ("TimeFrame", "5", new TimeBarBuilder("5m", TimeSpan.FromMinutes(5))),
            ("RangeXV", "4", new RangeXvBarBuilder("rangeXV 4", 4, 0.25m)) };
        for (int s = 0; s < srcs.Length; s++)
        {
            var (ct, tf, bb) = srcs[s];
            var sb = new StringBuilder();
            sb.Append(FormattableString.Invariant($"{{\"type\":\"hello\",\"schema\":\"atas-live-1\",\"source\":\"test\",\"instrument\":\"MNQ-TEST\",\"chartType\":\"{ct}\",\"timeFrame\":\"{tf}\",\"bridge\":\"TESTDATEN\",\"chartKey\":\"MNQ-TEST|{ct}|{tf}\"}}\n"));
            long seq = 0;
            for (int i = 0; i < trades.Count; i++)
            {
                var closed = bb.OnEvent(i + 1, trades[i]);
                sb.Append(J(trades[i], ++seq)).Append('\n');
                if (closed is null) continue;
                decimal delta = closed.Delta + (s == 0 && closed.Index == corruptBar ? 1 : 0);   // absichtliche Abweichung im 1m-Chart
                var fp = string.Join(",", closed.Footprint.Select(f => FormattableString.Invariant($"{{\"p\":{f.Key},\"b\":{f.Value.Bid},\"a\":{f.Value.Ask}}}")));
                sb.Append(FormattableString.Invariant(
                    $"{{\"type\":\"bar\",\"seq\":{++seq},\"bar\":{closed.Index},\"closed\":true,\"ns\":false,\"hist\":false,\"t\":\"{closed.Start.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffffff}Z\",\"tLast\":\"{closed.LastTime.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffffff}Z\",\"tm\":\"{trades[i].Timestamp.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffffff}Z\",\"o\":{closed.Open},\"h\":{closed.High},\"l\":{closed.Low},\"c\":{closed.Close},\"v\":{closed.Volume},\"delta\":{delta},\"maxDelta\":{closed.MaxDelta},\"minDelta\":{closed.MinDelta},\"fp\":[{fp}]}}\n"));
            }
            File.WriteAllText(Path.Combine(dir, $"source-{s + 1}.ndjson"), sb.ToString());
        }
    }

    [Fact]
    public async Task Capture_runs_through_the_normal_backtest_entry_once_per_trade_is_reproducible_prefix_stable_and_reports_the_first_deviation()
    {
        var root = Path.Combine(Path.GetTempPath(), "fob-parity-" + Guid.NewGuid().ToString("N"));
        try
        {
            var trades = Trades(1500);
            WriteCapture(Path.Combine(root, "cap", "TEST"), trades, corruptBar: 7);
            var mtf = new MtfRunService(new BacktestApiService(TradingBot.Tests.Sessions.SessionFixtures.RepoRoot()), null, null, Path.Combine(root, "runs"))
                { CaptureRoot = Path.Combine(root, "cap") };
            var svc = new AtasParityService(mtf, Path.Combine(root, "cap"), Path.Combine(root, "rep"));
            var rep = await svc.RunAsync("TEST", new[] { T0.AddMinutes(12).ToString("O", CultureInfo.InvariantCulture) }, null);

            rep.Stream!.Trades.Should().Be(trades.Count, "jeder Trade genau einmal – aus EINER Quelle, obwohl drei Quellen ihn liefern");
            rep.Stream.OtherSourcesTradeCounts.Should().HaveCount(2).And.OnlyContain(x => x.Contains("Preis gleich 1500/1500") && x.Contains("Zeit/Volumen/Seite gleich 1500/1500"));
            rep.Stream.StreamGroups.Should().ContainSingle("identische Ströme bilden eine Gruppe");
            rep.Stream.SameTimestampGroups.Should().BeGreaterThan(0);
            rep.Determinism.Should().Contain(": reproduzierbar").And.NotContain("NICHT");
            rep.Prefix.Should().Contain(": bestätigt").And.NotContain("ABWEICHEND");
            Directory.Exists(Path.Combine(root, "runs")).Should().BeFalse("Diagnoseläufe landen nicht in der normalen Ergebnisliste");

            var r1Delta = rep.Rows.Single(r => r.Chart == "MNQ 1m" && r.Output.StartsWith("Delta", StringComparison.Ordinal));
            r1Delta.Verdict.Should().Be("abweichend");
            r1Delta.FirstDeviation.Should().Contain("ATAS-Bar #7").And.Contain("Delta");
            rep.Rows.Single(r => r.Chart == "MNQ 5m" && r.Output.StartsWith("Delta", StringComparison.Ordinal)).Verdict.Should().Be("für diesen Prüfumfang bestätigt");
            rep.Rows.Single(r => r.Chart == "MNQ 1m" && r.Output.StartsWith("Footprint", StringComparison.Ordinal)).Verdict.Should().Be("für diesen Prüfumfang bestätigt");
            rep.Rows.Single(r => r.Chart == "MNQ 4RXV" && r.Output.StartsWith("Barbeginn", StringComparison.Ordinal)).Verdict.Should().Be("für diesen Prüfumfang bestätigt");
            rep.Rows.Single(r => r.Chart == "MNQ 4RXV" && r.Output.StartsWith("Heavy", StringComparison.Ordinal)).Verdict.Should().Match(v => v.StartsWith("nicht prüfbar", StringComparison.Ordinal) || v.StartsWith("kein Ereignis", StringComparison.Ordinal));
            rep.Rows.Single(r => r.Chart == "ES Smart Tape").Verdict.Should().Contain("MNQ-Daten sind kein Ersatz");
            rep.Checkpoints.Should().Contain(c => c.Chart == "MNQ 5m" && c.Fields.Any(f => f.Name == "Strategie: vwap"));
            rep.Checkpoints.SelectMany(c => c.Fields).Where(f => f.Name.StartsWith("Strategie:", StringComparison.Ordinal) && f.Diff == ParityValue.Absent)
                .Should().OnlyContain(f => f.Bot.StartsWith("fehlt: ", StringComparison.Ordinal), "fehlende Werte sind als „fehlt“ mit Grund gekennzeichnet, nie als 0/null");
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public async Task The_observer_never_sends_a_signal_or_order()
    {
        var root = Path.Combine(Path.GetTempPath(), "fob-parity-" + Guid.NewGuid().ToString("N"));
        try
        {
            WriteCapture(Path.Combine(root, "cap", "TEST"), Trades(400), corruptBar: -1);
            var mtf = new MtfRunService(new BacktestApiService(TradingBot.Tests.Sessions.SessionFixtures.RepoRoot()), null, null, Path.Combine(root, "runs"))
                { CaptureRoot = Path.Combine(root, "cap") };
            var r = await mtf.RunUnsavedAsync(new MtfRunRequest { Dataset = "atas-capture", CaptureId = "TEST", Strategy = AtasParityObserver.Id });
            r.Status.Should().Be("Completed");
            (r.Trades.Count, r.Traces.Count).Should().Be((0, 0));
            r.ParityObservations.Should().NotBeEmpty();
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }
}
