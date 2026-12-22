using FluentAssertions;
using TradingBot.Application.Strategies.Research;
using TradingBot.AtasDemo;
using TradingBot.DevDashboard.Services.Demo;
using Xunit;

namespace TradingBot.Tests.AtasDemo;

/// <summary>Kette Journal (Adapter schreibt) → neuer Leser (nach „Neustart“) → Trade-Zeile mit getrennten Fill-Namen → Replay ab kurz vor dem Signal.
/// Testdaten sind künstlich (Temp-Ordner) – kein Strategie-Trade, kein Markt.</summary>
public class DemoJournalServiceTests
{
    [Fact]
    public void Journal_survives_restart_and_yields_trade_and_tick_replay_with_separate_fill_names()
    {
        var root = Path.Combine(Path.GetTempPath(), "fob-demo-svc-" + Guid.NewGuid().ToString("N"));
        var repo = Path.Combine(root, "repo");
        Directory.CreateDirectory(Path.Combine(repo, "config", "instruments"));
        Directory.CreateDirectory(Path.Combine(repo, "config", "fees"));
        File.WriteAllText(Path.Combine(repo, "config", "instruments", "mnq.example.json"), "{\"pointValue\": 2.0}");
        File.WriteAllText(Path.Combine(repo, "config", "fees", "amp-rithmic-mnq.example.json"), "{\"commissionPerSide\": 0.25, \"exchangeFeePerSide\": 0.10}");
        var jroot = Path.Combine(root, "journal");
        try
        {
            var t0 = new DateTimeOffset(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);
            var s = new Br0Signal("br0-v1-newyork-20261214t1500", "V1", "NewYork", "2026-12-14", true, t0, 21000m, 20990m, "test");
            using (var j = new DemoJournal(jroot, new DemoRunInfo { RunId = "run-a", Contract = "MNQ" }))
            {
                for (int m = -20; m < 15; m++)
                {
                    var o = t0.AddMinutes(m);
                    j.WriteBar(o, 21000m, 21001m, 20999m, 21000m, 10m, new[] { (21000m, 5m, 5m) }, true);
                    for (int k = 0; k < 4; k++) j.WriteTick(o.AddSeconds(k * 15), 21000m + k * 0.25m, 1m, k % 2 == 0 ? 'B' : 'S');
                }
                var c = new DemoOrderController(0.25m, 3, "sim-x", "MNQ", "run-a", j.TryClaim, j.Write, j.SaveOpenPosition);
                var e = c.OnSignal(s, t0.AddSeconds(1), t0.AddHours(2), new DemoGateResult(true, Array.Empty<string>(), "sim-x"), 21000m, 21000.25m)[0];
                c.OnAccepted(e.Tag, t0.AddSeconds(1));
                var prot = c.OnFill(e.Tag, 3, 21000.5m, t0.AddSeconds(2), t0.AddSeconds(2), null, "nicht gemeldet", true);
                var target = prot.OfType<PlaceLimit>().Single();
                c.OnFill(target.Tag, 3, target.Price, t0.AddMinutes(9), t0.AddMinutes(9), null, "nicht gemeldet", true);
                foreach (var cc in prot.OfType<PlaceStop>()) c.OnCanceled(cc.Tag, t0.AddMinutes(9));
                j.Write(new DemoEvent { T = DemoJson.Iso(t0.AddMinutes(1)), Mt = DemoJson.Iso(t0.AddMinutes(0)), Type = "model-fill", Sig = s.Id, FillKind = FillKinds.Model, Qty = 3, Px = 21000.25m, Side = "Long" });
                j.Write(new DemoEvent { T = DemoJson.Iso(t0.AddMinutes(9)), Mt = DemoJson.Iso(t0.AddMinutes(9)), Type = "model-exit", Sig = s.Id, FillKind = FillKinds.Model, Qty = 3, Px = 21020.75m, Reason = "TakeProfit", Side = "Long" });
            }
            // „Neustart“: neuer Leser, nur Dateien
            var svc = new DemoJournalService(repo, jroot);
            var row = svc.Trades().Single();
            row.Decision.Should().Be("gesendet");
            row.DemoEntry.Should().Be(21000.5m);                     // schlechterer Demo-Fill bleibt, wird nicht durch Modell ersetzt
            row.ModelEntry.Should().Be(21000.25m);
            row.DemoExitReason.Should().Be("Ziel");
            row.DemoQty.Should().Be(3);
            row.Fills.Select(f => f.Kind).Distinct().Should().BeEquivalentTo(new[] { FillKinds.AtasDemo, FillKinds.Model });
            row.DemoPoints.Should().Be(21m);                          // Ziel 2R ab tatsächlichem Fill: 21000.5 + 2 × 10.5
            row.DemoNetUsd.Should().Be(21m * 2m * 3 - 2 * 0.35m * 3);
            var rp = svc.Replay("run-a", s.Id);
            rp.Resolution.Should().Be("ticks");
            rp.StartMs.Should().Be(t0.AddMinutes(-15).ToUnixTimeMilliseconds());
            rp.Ticks.Should().NotBeEmpty().And.OnlyContain(x => x.T >= rp.StartMs && x.T < rp.EndMs);
            rp.Events.Should().Contain(x => x.Type == "fill" && x.FillKind == FillKinds.AtasDemo);
            rp.Events.Should().Contain(x => x.Type == "protect-send");
            rp.Events.Select(x => x.T).Should().BeInAscendingOrder();
            svc.Invoking(x => x.Replay("..", s.Id)).Should().Throw<ArgumentException>();
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public void Chart_blocker_is_shown_as_headline_and_reason()
    {
        var root = Path.Combine(Path.GetTempPath(), "fob-demo-chart-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var now = DateTimeOffset.UtcNow;
            File.WriteAllText(Path.Combine(root, "status.json"), $$$"""
            {"updatedUtc":"{{{DemoJson.Iso(now)}}}","state":"nicht scharf","blockers":["Chart-Scale 4 (Chart-Tick 1.00 statt 0.25) – bitte Scale 1 einstellen"],
             "chart":{"ok":false,"blockers":["Chart-Scale 4 (Chart-Tick 1.00 statt 0.25) – bitte Scale 1 einstellen"],"instrument":"MNQZ6","physicalTick":0.25,"chartTick":1.00,"scale":4,"chartType":"TimeFrame","timeFrame":"M1"},
             "feed":{"lastTradeWallUtc":"{{{DemoJson.Iso(now)}}}","connected":true}}
            """);
            var n = new DemoJournalService(root, root).Now(now);
            n.Headline.Should().StartWith("Chart passt nicht");
            n.Why.Should().Contain("Chart-Scale 4");
            n.Chart!.Ok.Should().BeFalse();
            n.Chart.Scale.Should().Be(4m);
            n.Today!.Signals.Should().Be(0);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Mode_reads_the_account_kind_reported_by_adapter_1_3_3_and_later()
    {
        // Ab Adapter 1.3.3 steht die Kontoart unter account.kind (nicht mehr accountKind oben) – sonst zeigte die Kopfzeile „Kontoart unbekannt“.
        var root = Path.Combine(Path.GetTempPath(), "fob-demo-kind-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var now = DateTimeOffset.UtcNow;
            File.WriteAllText(Path.Combine(root, "status.json"), $$$"""
            {"updatedUtc":"{{{DemoJson.Iso(now)}}}","state":"nicht scharf","ordersAllowed":false,"blockers":["Nicht scharf geschaltet"],
             "account":{"ok":true,"blockers":[],"kind":"Simulator","kindSource":"ATAS Sim: Portfolio gehört dem ATAS-Emulations-Connector (OFT.Sbe.SbeConnector), keine Broker-FCM/IB"},
             "feed":{"lastTradeWallUtc":"{{{DemoJson.Iso(now)}}}","connected":true}}
            """);
            new DemoJournalService(root, root).Now(now).Mode.Should().Be("ATAS-Simulator · keine Orders");
            File.WriteAllText(Path.Combine(root, "status.json"), $$$"""{"updatedUtc":"{{{DemoJson.Iso(now)}}}","state":"nicht scharf","account":{"ok":false,"blockers":["x"]},"feed":{"connected":true}}""");
            new DemoJournalService(root, root).Now(now).Mode.Should().Be("Kontoart unbekannt · keine Orders");
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Quote_age_and_expected_fill_are_reported_separately_from_signal_price_and_fills()
    {
        var root = Path.Combine(Path.GetTempPath(), "fob-demo-quote-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var now = DateTimeOffset.UtcNow;
            File.WriteAllText(Path.Combine(root, "status.json"), $$$"""
            {"updatedUtc":"{{{DemoJson.Iso(now)}}}","state":"wartet","feed":{"connected":true},
             "quote":{"bid":28000.25,"ask":28000.5,"bidSource":"BBO-Ereignis","askSource":"BBO-Ereignis","bidAgeMs":120,"askAgeMs":340,"maxAgeSeconds":30}}
            """);
            var q = new DemoJournalService(root, root).Now(now).Quote!;
            q.Ask.Should().Be(28000.5m); q.AskAgeMs.Should().Be(340); q.AskSource.Should().Be("BBO-Ereignis");
            q.StatusAgeSeconds.Should().BeLessThan(5);

            var t0 = new DateTimeOffset(2026, 12, 22, 15, 0, 0, TimeSpan.Zero);
            using (var j = new DemoJournal(root, new DemoRunInfo { RunId = "run-q", Contract = "MNQH7" }))
            {
                var sig = "br0-oip-p-newyork-20261222T1500";
                j.Write(new DemoEvent { T = DemoJson.Iso(t0), Type = "quote", Sig = sig, Kind = "OIP-P", Session = "NewYork", Day = "2026-12-22", Side = "Long", Ref = 28000m, Px = 28000.5m, Stop = 27990m,
                    Text = "Erwarteter Fill 28000.5 = Briefkurs (BBO-Ereignis)", Info = new Dictionary<string, string> { ["expectedSource"] = "Brief · BBO-Ereignis" } });
                j.Write(new DemoEvent { T = DemoJson.Iso(t0), Type = "signal", Sig = sig, Kind = "OIP-P", Session = "NewYork", Day = "2026-12-22", Side = "Long", Mt = DemoJson.Iso(t0), Ref = 28000m, Stop = 27990m });
                j.Write(new DemoEvent { T = DemoJson.Iso(t0.AddSeconds(1)), Type = "entry-send", Sig = sig, Kind = "OIP-P", Session = "NewYork", Day = "2026-12-22", Side = "Long", Qty = 3, Ref = 28000m, Stop = 27990m });
                j.Write(new DemoEvent { T = DemoJson.Iso(t0.AddSeconds(2)), Type = "fill", Sig = sig, Kind = "OIP-P", Session = "NewYork", Day = "2026-12-22", Side = "Long", Tag = "FOB:br0:E", FillKind = FillKinds.AtasDemo, Qty = 3, Px = 28000.75m, Mt = DemoJson.Iso(t0.AddSeconds(2)) });
            }
            var row = new DemoJournalService(root, root).Trades(false).Single();
            row.Ref.Should().Be(28000m);                 // Signalpreis
            row.ExpectedFill.Should().Be(28000.5m);      // erwarteter Fill (Brief)
            row.ExpectedSource.Should().Be("Brief · BBO-Ereignis");
            row.DemoEntry.Should().Be(28000.75m);        // bestätigter Simulator-Fill
        }
        finally { Directory.Delete(root, true); }
    }
}
