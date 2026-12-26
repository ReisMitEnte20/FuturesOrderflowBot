using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using TradingBot.DevDashboard.Services.Research.Nexus;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>PROJECT NEXUS: kausale Fenster (Lab + Blind), Blind-Protokoll (Cursor, Hashkette, Unveränderlichkeit, Aufdecken,
/// nur DEV), Entscheidungsprotokoll-Prüfung, Kosten aus config. Nur synthetische Daten.</summary>
public sealed class NexusTests : IDisposable
{
    private readonly NexusTestKit _k = new();
    public void Dispose() => _k.Dispose();

    private const string Dev = "2022-03-16";

    // ------------------------------------------------------------------------------------------------ Fenster
    [Fact]
    public void Lab_window_holds_exactly_the_data_known_at_each_cursor()
    {
        var id = _k.AddSession(Dev, "lab");
        var lab = _k.Lab();
        var pkg = lab.Package(id)!;
        var mnq = pkg.Instruments["MNQ"];
        foreach (var cursor in new[] { 0, 1000, 7000, 123_000, 600_000, 1_199_000, 1_200_000 })
        {
            var (st, json, _) = lab.LabWindow(id, cursor);
            st.Should().Be(200);
            var w = NexusTestKit.Parse(json!);
            var m = w["instruments"]!["MNQ"]!;
            var s = NexusTestKit.Col(m["sec"]!, "s");
            s.Should().OnlyContain(x => (x + 1) * 1000 <= cursor, "Mikrobalken erst nach Ablauf ihrer Sekunde");
            s.Should().Equal(mnq.Sec["s"].Take(mnq.SecKnown(cursor)));
            NexusTestKit.Col(m["cell"]!, "p").Length.Should().Be(mnq.CellStart[mnq.SecKnown(cursor)]);
            foreach (var sc in new[] { "1", "4" })
            {
                var t1 = NexusTestKit.Col(m["rx"]![sc]!, "t1");
                t1.Should().OnlyContain(x => x < cursor, "4RxV-Kerze erst nach ihrem Bruchtrade");
                NexusTestKit.Col(m["rxl"]![sc]!, "s").Should().OnlyContain(x => (x + 1) * 1000 <= cursor);
            }
        }
    }

    [Fact]
    public void Windows_concatenate_to_the_prefix_window_prefix_invariance()
    {
        var id = _k.AddSession(Dev, "lab");
        var lab = _k.Lab();
        var pkg = lab.Package(id)!;
        byte[] W(int a, int b) => lab.WindowJson(pkg, a, b, null, false, _ => { });
        foreach (var (a, b) in new[] { (0, 1000), (5000, 9000), (100_000, 700_000), (1_199_000, 1_200_000) })
        {
            var whole = NexusTestKit.Parse(W(0, b))["instruments"]!["MNQ"]!;
            var head = NexusTestKit.Parse(W(0, a))["instruments"]!["MNQ"]!;
            var tail = NexusTestKit.Parse(W(a, b))["instruments"]!["MNQ"]!;
            foreach (var (grp, cols) in new[] { ("sec", new[] { "s", "o", "h", "l", "c", "v", "d", "n" }), ("cell", new[] { "p", "b", "a" }) })
                foreach (var c in cols)
                    NexusTestKit.Col(head[grp]!, c).Concat(NexusTestKit.Col(tail[grp]!, c)).Should().Equal(NexusTestKit.Col(whole[grp]!, c), $"{grp}.{c} {a}..{b}");
            foreach (var c in new[] { "t0", "t1", "o", "c", "v" })
                NexusTestKit.Col(head["rx"]!["4"]!, c).Concat(NexusTestKit.Col(tail["rx"]!["4"]!, c)).Should().Equal(NexusTestKit.Col(whole["rx"]!["4"]!, c));
            tail["sec"]!["i0"]!.GetValue<int>().Should().Be(head["sec"]!["len"]!.GetValue<int>());
        }
    }

    [Fact]
    public void Price_offset_shifts_only_price_columns_and_context()
    {
        var id = _k.AddSession(Dev, "lab");
        var lab = _k.Lab();
        var pkg = lab.Package(id)!;
        var off = new Dictionary<string, int> { ["MNQ"] = 400, ["ES"] = -800 };
        var a = NexusTestKit.Parse(lab.WindowJson(pkg, 0, 600_000, null, true, _ => { }));
        var b = NexusTestKit.Parse(lab.WindowJson(pkg, 0, 600_000, off, true, _ => { }));
        var am = a["instruments"]!["MNQ"]!; var bm = b["instruments"]!["MNQ"]!;
        foreach (var c in new[] { "o", "h", "l", "c" })
            NexusTestKit.Col(bm["sec"]!, c).Should().Equal(NexusTestKit.Col(am["sec"]!, c).Select(x => x + 400));
        foreach (var c in new[] { "s", "v", "d", "n" }) NexusTestKit.Col(bm["sec"]!, c).Should().Equal(NexusTestKit.Col(am["sec"]!, c));
        NexusTestKit.Col(bm["cell"]!, "p").Should().Equal(NexusTestKit.Col(am["cell"]!, "p"));
        NexusTestKit.Col(b["instruments"]!["ES"]!["rxl"]!["1"]!, "c").Should().Equal(NexusTestKit.Col(a["instruments"]!["ES"]!["rxl"]!["1"]!, "c").Select(x => x - 800));
        b["context"]!["MNQ"]!["prior"]!["poc"]!.GetValue<int>().Should().Be(40400);
        b["context"]!["ES"]!["daily"]!["h"]![1]!.GetValue<int>().Should().Be(40100 - 800);
    }

    [Fact]
    public void Tampered_package_is_rejected()
    {
        var id = _k.AddSession(Dev, "lab");
        var p = Path.Combine(_k.Root, "sessions", id, "MNQ.json.gz");
        var bytes = File.ReadAllBytes(p); bytes[^5] ^= 0x5a; File.WriteAllBytes(p, bytes);
        var (st, _, err) = _k.Lab().LabWindow(id, null);
        st.Should().Be(422);
        err.Should().Contain("Prüfsumme");
    }

    // ------------------------------------------------------------------------------------------------ Blind
    private static int Cursor(JsonObject w) => w["cursorMs"]!.GetValue<int>();

    [Fact]
    public void Blind_start_and_advance_never_deliver_data_beyond_the_granted_cursor_and_hide_the_date()
    {
        _k.AddSession(Dev, "blind", lenS: 7200, rthOpenS: 5400, rthCloseS: 7000);
        var b = _k.Blind();
        var raw = b.Start(new NexusStartRequest(true, "preRth"));
        var w = NexusTestKit.Parse(raw);
        var cursor = Cursor(w);
        cursor.Should().Be(5400_000 - 3600_000, "Start 60 min vor RTH");
        var text = Encoding.UTF8.GetString(raw);
        foreach (var bad in new[] { "\"day\"", "anchorUtcMs", "weekday", Dev }) text.Should().NotContain(bad);
        var total = 0;
        foreach (var step in new[] { 1000, 59_000, 5000, 600_000 })
        {
            var old = cursor;
            var a = NexusTestKit.Parse(b.Advance(w["runId"]!.GetValue<string>(), new NexusAdvanceRequest(old + step, null)));
            cursor = Cursor(a);
            cursor.Should().Be(old + step);
            var s = NexusTestKit.Col(a["instruments"]!["MNQ"]!["sec"]!, "s");
            s.Should().OnlyContain(x => x * 1000 >= old && (x + 1) * 1000 <= cursor, "nur das neu gewährte Intervall");
            NexusTestKit.Col(a["instruments"]!["ES"]!["rx"]!["1"]!, "t1").Should().OnlyContain(x => x >= old && x < cursor);
            total += s.Length;
        }
        total.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Blind_cursor_only_moves_forward_and_is_clamped_to_the_session()
    {
        _k.AddSession(Dev, "blind");
        var b = _k.Blind();
        var w = NexusTestKit.Parse(b.Start(new NexusStartRequest(false, "session")));
        var run = w["runId"]!.GetValue<string>();
        Cursor(w).Should().Be(0);
        Cursor(NexusTestKit.Parse(b.Advance(run, new NexusAdvanceRequest(300_500, null)))).Should().Be(300_000, "volle Sekunden");
        var back = NexusTestKit.Parse(b.Advance(run, new NexusAdvanceRequest(10_000, null)));
        Cursor(back).Should().Be(300_000, "nie rückwärts");
        back["instruments"]!["MNQ"]!["sec"]!["len"]!.GetValue<int>().Should().Be(0);
        Cursor(NexusTestKit.Parse(b.Advance(run, new NexusAdvanceRequest(int.MaxValue, null)))).Should().Be(1_200_000, "höchstens Sitzungsende");
    }

    [Fact]
    public void Blind_cursor_survives_a_restart()
    {
        _k.AddSession(Dev, "blind");
        var b = _k.Blind();
        var run = NexusTestKit.Parse(b.Start(new NexusStartRequest(false, "session")))["runId"]!.GetValue<string>();
        b.Advance(run, new NexusAdvanceRequest(450_000, null));
        var again = _k.Blind();                                                  // neuer Prozess
        Cursor(NexusTestKit.Parse(again.Window(run, false))).Should().Be(450_000);
        NexusTestKit.Parse(again.Start(new NexusStartRequest(false, "session")))["resumed"]!.GetValue<bool>().Should().BeTrue();
    }

    [Fact]
    public void Decisions_are_stored_immediately_with_server_cursor_wall_clock_and_hash_chain()
    {
        _k.AddSession(Dev, "blind");
        var b = _k.Blind();
        var w = NexusTestKit.Parse(b.Start(new NexusStartRequest(false, "session")));
        var run = w["runId"]!.GetValue<string>();
        var a = NexusTestKit.Parse(b.Advance(run, new NexusAdvanceRequest(200_000, null)));
        var last = NexusTestKit.Col(a["instruments"]!["MNQ"]!["sec"]!, "c")[^1] * 0.25m;
        var r = b.Decide(run, new NexusDecideRequest("long", last - 5m, last + 10m, "Test – Überlegung mit Umlauten äöü", 3, null));
        r["cursorMs"]!.GetValue<int>().Should().Be(200_000);
        var path = Path.Combine(_k.Root, "blind", "runs", run + ".jsonl");
        var lines = File.ReadAllLines(path);
        lines.Should().HaveCount(2, "start + Entscheidung, sofort geschrieben");
        var rec = (JsonObject)JsonNode.Parse(lines[1])!;
        rec["type"]!.GetValue<string>().Should().Be("decide");
        rec["cursorMs"]!.GetValue<int>().Should().Be(200_000);
        rec["wallUtc"]!.GetValue<string>().Should().StartWith("2026-12-26T12:00:");
        rec["prevHash"]!.GetValue<string>().Should().Be(((JsonObject)JsonNode.Parse(lines[0])!)["hash"]!.GetValue<string>());
        NexusBlindService.VerifyChain(lines).Ok.Should().BeTrue();
        b.Verify(run)["ok"]!.GetValue<bool>().Should().BeTrue();
        b.Decide(run, new NexusDecideRequest("skip", null, null, "", 2, null));
        NexusBlindService.VerifyChain(File.ReadAllLines(path)).Records.Should().Be(3);
    }

    [Fact]
    public void Decision_is_immutable_once_the_cursor_moved_and_the_log_is_append_only()
    {
        _k.AddSession(Dev, "blind");
        var b = _k.Blind();
        var run = NexusTestKit.Parse(b.Start(new NexusStartRequest(false, "session")))["runId"]!.GetValue<string>();
        b.Advance(run, new NexusAdvanceRequest(100_000, null));
        var first = b.Decide(run, new NexusDecideRequest("skip", null, null, "erst", 2, null))["seq"]!.GetValue<int>();
        var fix = b.Decide(run, new NexusDecideRequest("skip", null, null, "korrigiert", 4, first));          // gleicher Cursor: erlaubt
        fix["decisions"]!.AsArray().Single(d => d!["seq"]!.GetValue<int>() == first)!["replaced"]!.GetValue<bool>().Should().BeTrue();
        var path = Path.Combine(_k.Root, "blind", "runs", run + ".jsonl");
        var before = File.ReadAllBytes(path);
        b.Advance(run, new NexusAdvanceRequest(101_000, null));
        var act = () => b.Decide(run, new NexusDecideRequest("skip", null, null, "nachträglich", 5, fix["seq"]!.GetValue<int>()));
        act.Should().Throw<NexusBlindException>().Which.Status.Should().Be(409);
        File.ReadAllBytes(path).Should().Equal(before, "nichts angehängt, nichts verändert");
        b.Decide(run, new NexusDecideRequest("skip", null, null, "neu", 1, null));
        File.ReadAllBytes(path).Take(before.Length).Should().Equal(before, "append-only");
    }

    [Fact]
    public void Tampering_breaks_the_chain_and_blocks_the_run()
    {
        _k.AddSession(Dev, "blind");
        var b = _k.Blind();
        var run = NexusTestKit.Parse(b.Start(new NexusStartRequest(false, "session")))["runId"]!.GetValue<string>();
        b.Advance(run, new NexusAdvanceRequest(100_000, null));
        b.Decide(run, new NexusDecideRequest("skip", null, null, "original", 2, null));
        var path = Path.Combine(_k.Root, "blind", "runs", run + ".jsonl");
        File.WriteAllText(path, File.ReadAllText(path).Replace("original", "geändert"));
        var fresh = _k.Blind();
        fresh.Verify(run)["ok"]!.GetValue<bool>().Should().BeFalse();
        var act = () => fresh.Decide(run, new NexusDecideRequest("skip", null, null, "x", 1, null));
        act.Should().Throw<NexusBlindException>().Which.Status.Should().Be(409);
    }

    [Fact]
    public void Reveal_only_after_finish_and_each_session_is_played_once()
    {
        _k.AddSession(Dev, "blind");
        var b = _k.Blind();
        var run = NexusTestKit.Parse(b.Start(new NexusStartRequest(true, "session")))["runId"]!.GetValue<string>();
        var early = () => b.Reveal(run);
        early.Should().Throw<NexusBlindException>().Which.Status.Should().Be(409);
        b.Status()["runs"]![0]!.AsObject().ContainsKey("day").Should().BeFalse();
        b.Finish(run)["early"]!.GetValue<bool>().Should().BeTrue();
        var rv = b.Reveal(run);
        rv["day"]!.GetValue<string>().Should().Be(Dev);
        rv["weekday"]!.GetValue<string>().Should().Be("Mittwoch");
        (rv["priceOffset"]!["ticks"]!["MNQ"]!.GetValue<int>() % 400).Should().Be(0, "Versatz in ganzen 100-Punkt-Schritten");
        rv["bot"]!["available"]!.GetValue<bool>().Should().BeFalse();
        rv["bot"]!["reason"]!.GetValue<string>().Should().Be("Keine Entscheidungsdaten des Strategiekerns für diese Sitzung");
        b.Reveal(run);
        File.ReadAllLines(Path.Combine(_k.Root, "blind", "runs", run + ".jsonl")).Count(l => l.Contains("\"type\":\"reveal\"")).Should().Be(1);
        var advance = () => b.Advance(run, new NexusAdvanceRequest(5000, null));
        advance.Should().Throw<NexusBlindException>().Which.Status.Should().Be(409);
        var again = () => b.Start(new NexusStartRequest(true, "session"));
        again.Should().Throw<NexusBlindException>().Which.Status.Should().Be(409, "die einzige Sitzung ist gespielt");
        b.Status()["progress"]!["finished"]!.GetValue<int>().Should().Be(1);
        _k.Lab().Sessions(b.RevealedSessionIds())["items"]!.AsArray().Should().ContainSingle(x => x!["source"]!.GetValue<string>() == "blind");
    }

    [Fact]
    public void Blind_pool_is_dev_only()
    {
        _k.AddSession("2024-08-01", "blind");                                    // VAL
        _k.AddSession("2020-06-02", "blind");                                    // Y2020
        var b = _k.Blind();
        b.Status()["poolSize"]!.GetValue<int>().Should().Be(0);
        var act = () => b.Start(new NexusStartRequest(true, null));
        act.Should().Throw<NexusBlindException>().Which.Status.Should().Be(409);
        _k.AddSession(Dev, "blind");
        var c = _k.Blind();
        c.Status()["poolSize"]!.GetValue<int>().Should().Be(1);
        var run = NexusTestKit.Parse(c.Start(new NexusStartRequest(true, null)))["runId"]!.GetValue<string>();
        c.Finish(run);
        c.Reveal(run)["day"]!.GetValue<string>().Should().Be(Dev);
    }

    [Fact]
    public void Lab_lists_only_its_own_pool_with_dates()
    {
        var lab = _k.AddSession("2023-05-10", "lab");
        _k.AddSession(Dev, "blind");
        var items = _k.Lab().Sessions()["items"]!.AsArray();
        items.Should().ContainSingle();
        items[0]!["id"]!.GetValue<string>().Should().Be(lab);
        items[0]!["day"]!.GetValue<string>().Should().Be("2023-05-10");
        _k.Lab().LabWindow(_k.Blind().Sessions()["items"]![0]!["id"]!.GetValue<string>(), null).Status.Should().Be(404, "Blind-Sitzungen nie über das Lab");
        _k.Lab().LabDecisions(lab).Body["reason"]!.GetValue<string>().Should().Be("Keine Entscheidungsdaten des Strategiekerns für diese Sitzung");
    }

    // ------------------------------------------------------------------------------------------------ Virtuelle Trades + Vergleich
    private static NexusTestKit.PricePath Ramp => s => s < 100 ? 40000 : s < 400 ? 40000 + (s - 100) : 40300 - (s - 400);

    private JsonObject BotLog(string day, params JsonObject[] trades)
    {
        var a = NexusTestKit.StartNs(day);
        return new JsonObject
        {
            ["schema"] = "nexus-decisions-1", ["day"] = day, ["strategy"] = "Testkern", ["version"] = "0.0.1", ["generatedUtc"] = "2026-12-26T00:00:00Z",
            ["events"] = new JsonArray(
                new JsonObject { ["t"] = a + 105_000_000_000, ["level"] = "setup", ["key"] = "s1", ["label"] = "Setup", ["value"] = 1.5, ["unit"] = null, ["threshold"] = "≥ 1", ["met"] = true, ["updated"] = a + 104_000_000_000, ["source"] = "MNQ-Ticks" }),
            ["trades"] = new JsonArray(trades.Cast<JsonNode>().ToArray()),
            ["skipped"] = new JsonObject { ["dayFilter"] = false, ["reason"] = null },
        };
    }

    private static JsonObject BotTrade(long a, int side, int decS, int entryS, decimal entryPx, decimal stopPx, int exitS, decimal exitPx, string reason, decimal net) => new()
    {
        ["tDec"] = a + decS * 1_000_000_000L, ["side"] = side, ["entryT"] = a + entryS * 1_000_000_000L, ["entryPx"] = entryPx, ["stopPx"] = stopPx, ["targetPx"] = null,
        ["exitT"] = a + exitS * 1_000_000_000L, ["exitPx"] = exitPx, ["reason"] = reason, ["contracts"] = 1, ["feesUsd"] = 1.0m, ["slippageTicks"] = 2m,
        ["grossUsd"] = net + 1.0m, ["netUsd"] = net,
    };

    [Fact]
    public void Virtual_trade_uses_costs_from_config_and_comparison_with_the_bot()
    {
        _k.AddSession(Dev, "blind", lenS: 1200, mnq: Ramp);
        var a = NexusTestKit.StartNs(Dev);
        _k.WriteDecisionLog(Dev, BotLog(Dev,
            BotTrade(a, 1, 109, 110, 10002.50m, 10000.00m, 130, 10007.50m, "target", 4.0m),     // überschneidet die Mensch-Position
            BotTrade(a, -1, 599, 600, 10050.00m, 10055.00m, 610, 10052.50m, "stop", -3.25m)));   // Mensch ohne Position → vermiedener Verlust
        var b = _k.Blind();
        var run = NexusTestKit.Parse(b.Start(new NexusStartRequest(false, "session")))["runId"]!.GetValue<string>();
        b.Advance(run, new NexusAdvanceRequest(100_000, null));
        var d = b.Decide(run, new NexusDecideRequest("long", 39990 * 0.25m, 40020 * 0.25m, "Ausbruch", 4, null));
        d["position"]!["openState"]!.GetValue<string>().Should().Be("pending", "Einstieg erst in der nächsten Sekunde");
        var tooEarly = () => b.Decide(run, new NexusDecideRequest("short", 40100 * 0.25m, null, "", 3, null));
        tooEarly.Should().Throw<NexusBlindException>().Which.Status.Should().Be(409, "nur eine virtuelle Position");
        var mid = NexusTestKit.Parse(b.Advance(run, new NexusAdvanceRequest(110_000, null)));
        mid["position"]!["openState"]!.GetValue<string>().Should().Be("open");
        b.Advance(run, new NexusAdvanceRequest(1_200_000, null));
        b.Finish(run)["early"]!.GetValue<bool>().Should().BeFalse();
        var rv = b.Reveal(run);
        var t = rv["user"]!["trades"]![0]!;
        t["entryPxTrue"]!.GetValue<decimal>().Should().Be(40001 * 0.25m, "Eröffnung der ersten Sekunde ab Cursor + 1 Tick Slippage");
        t["exitReason"]!.GetValue<string>().Should().Be("target");
        t["exitPxTrue"]!.GetValue<decimal>().Should().Be(40019 * 0.25m, "Ziel − 1 Tick Slippage");
        t["feesUsd"]!.GetValue<decimal>().Should().Be(1.00m, "2 × 0,50 USD aus config/nexus");
        t["netUsd"]!.GetValue<decimal>().Should().Be(18 * 0.50m - 1.00m, "18 Ticks × Tickwert aus config/instruments");
        var cmp = rv["comparison"]!;
        cmp["available"]!.GetValue<bool>().Should().BeTrue();
        cmp["avoidedLossesUsd"]!.GetValue<decimal>().Should().Be(3.25m);
        cmp["missedGainsUsd"]!.GetValue<decimal>().Should().Be(0m);
        var pair = cmp["pairs"]!.AsArray().Single()!;
        pair["entryDeltaS"]!.GetValue<double>().Should().Be(-10);
        pair["stopDistBotTicks"]!.GetValue<int>().Should().Be(10);
        pair["stopDistUserTicks"]!.GetValue<int>().Should().Be(11);
        rv["bot"]!["trades"]![0]!["entryPxTrue"]!.GetValue<decimal>().Should().Be(10002.50m);
        rv["chain"]!["ok"]!.GetValue<bool>().Should().BeTrue();
    }

    [Fact]
    public void Offset_prices_are_converted_back_and_validated_on_the_tick_grid()
    {
        _k.AddSession(Dev, "blind", mnq: Ramp);
        var b = _k.Blind();
        var w = NexusTestKit.Parse(b.Start(new NexusStartRequest(true, "session")));
        var run = w["runId"]!.GetValue<string>();
        var a = NexusTestKit.Parse(b.Advance(run, new NexusAdvanceRequest(100_000, null)));
        var shownLast = NexusTestKit.Col(a["instruments"]!["MNQ"]!["sec"]!, "c")[^1];
        var offset = shownLast - 40000;
        (offset % 400).Should().Be(0);
        var offGrid = () => b.Decide(run, new NexusDecideRequest("long", shownLast * 0.25m - 0.1m, null, "", 3, null));
        offGrid.Should().Throw<NexusBlindException>().Which.Status.Should().Be(400);
        var wrongSide = () => b.Decide(run, new NexusDecideRequest("long", shownLast * 0.25m + 1m, null, "", 3, null));
        wrongSide.Should().Throw<NexusBlindException>().Which.Status.Should().Be(400);
        b.Decide(run, new NexusDecideRequest("long", (shownLast - 10) * 0.25m, null, "", 3, null));
        var line = File.ReadAllLines(Path.Combine(_k.Root, "blind", "runs", run + ".jsonl"))[1];
        ((JsonObject)JsonNode.Parse(line)!)["stopTicksTrue"]!.GetValue<int>().Should().Be(39990, "angezeigter Preis − Versatz");
    }

    // ------------------------------------------------------------------------------------------------ Entscheidungsprotokoll
    [Fact]
    public void Decision_log_is_validated_strictly_and_converted_causally()
    {
        var a = NexusTestKit.StartNs(Dev);
        var end = a + 1200L * 1_000_000_000;
        var ok = BotLog(Dev, BotTrade(a, 1, 109, 110, 10002.50m, 10000.00m, 130, 10007.50m, "target", 4.0m));
        var (log, errs) = NexusDecisionLog.Parse(ok.ToJsonString(), Dev, a, end, 0.25m);
        errs.Should().BeEmpty();
        var client = log!.ToClient(a, 0, 0.25m, false);
        client["events"]![0]!["t"]!.GetValue<long>().Should().Be(105_000);
        client["trades"]![0]!["exitT"]!.GetValue<long>().Should().Be(130_000);
        NexusDecisionLog.RelMs(a + 1, a).Should().Be(1, "aufrunden: erst sichtbar, wenn vollständig vorbei");

        JsonObject Mut(Action<JsonObject> f) { var x = (JsonObject)ok.DeepClone(); f(x); return x; }
        var bad = new[]
        {
            Mut(x => x["schema"] = "nexus-decisions-0"),
            Mut(x => x["day"] = "2022-03-17"),
            Mut(x => x["events"]![0]!["updated"] = a + 106_000_000_000),                 // Zukunftswert
            Mut(x => x["events"]![0]!["level"] = "magic"),
            Mut(x => x["events"]![0]!["value"] = new JsonObject()),
            Mut(x => x["events"]![0]!["t"] = end + 1),
            Mut(x => x["trades"]![0]!["entryPx"] = 10002.30m),                            // nicht auf dem Tickraster
            Mut(x => x["trades"]![0]!["stopPx"] = 10010.00m),                             // Stopp auf falscher Seite
            Mut(x => x["trades"]![0]!["side"] = 0),
            Mut(x => x["trades"]![0]!["reason"] = "gefühlt"),
            Mut(x => x.Remove("skipped")),
        };
        foreach (var m in bad) NexusDecisionLog.Parse(m.ToJsonString(), Dev, a, end, 0.25m).Log.Should().BeNull(m.ToJsonString());
        NexusDecisionLog.Parse("{nicht json", Dev, a, end, 0.25m).Errors.Should().NotBeEmpty();
    }

    [Fact]
    public void Lab_rejects_a_malformed_decision_log_without_showing_parts_of_it()
    {
        var id = _k.AddSession(Dev, "lab");
        _k.WriteDecisionLog(Dev, new JsonObject { ["schema"] = "nexus-decisions-1", ["day"] = Dev });
        var (st, body) = _k.Lab().LabDecisions(id);
        st.Should().Be(200);
        body["available"]!.GetValue<bool>().Should().BeFalse();
        body["invalid"]!.GetValue<bool>().Should().BeTrue();
        body.ContainsKey("events").Should().BeFalse();
    }

    [Fact]
    public void Costs_come_from_config_files()
    {
        var c = _k.Config();
        c.Costs!.FeePerSideUsd.Should().Be(0.50m);
        c.Costs.TickValue.Should().Be(0.50m);
        c.Costs.SlippageTicksPerSide.Should().Be(1m);
        c.IsDev(new DateOnly(2024, 6, 30)).Should().BeTrue();
        c.IsDev(new DateOnly(2024, 7, 1)).Should().BeFalse();
        File.Delete(Path.Combine(_k.Repo, "config", "nexus", "nexus.json"));
        _k.Config().Costs.Should().BeNull("ohne Konfiguration keine Annahmen");
    }

    /// <summary>Formatgleichheit Python ↔ C#: echte, lokal exportierte Pakete laden (nur wenn auf diesem Rechner vorhanden).</summary>
    [Fact]
    public void Locally_exported_packages_load_and_verify_if_present()
    {
        var root = Environment.GetEnvironmentVariable("FOB_NEXUS_ROOT") ?? @"A:\FOB-Data\_state\nexus";
        var dir = Path.Combine(root, "sessions");
        if (!Directory.Exists(dir)) return;
        foreach (var d in Directory.GetDirectories(dir).Where(x => NexusLabService.ValidId(Path.GetFileName(x))).Take(2))
        {
            var pkg = NexusSessionPackage.Load(d);
            pkg.Instruments.Keys.Should().BeEquivalentTo(["MNQ", "ES"]);
            foreach (var ins in pkg.Instruments.Values)
            {
                ins.SecKnown(pkg.SessionLenMs).Should().Be(ins.Sec.Count);
                foreach (var sc in pkg.Scales) ins.RxKnown(sc, pkg.SessionLenMs).Should().Be(ins.Rx[sc].Count - 1, "Sitzungsende-Kerze bleibt laufend");
            }
        }
    }

    /// <summary>Entscheidungsprotokolle des Strategiekerns (research/nexus/nexus_core.py decisions) bestehen die strenge Prüfung
    /// (Sitzungsgrenzen, Tickraster, updated ≤ t, Trades) – nur wenn auf diesem Rechner vorhanden. Meldungen ohne Datum.</summary>
    [Fact]
    public void Locally_produced_decision_logs_validate_if_present()
    {
        var root = Environment.GetEnvironmentVariable("FOB_NEXUS_ROOT") ?? @"A:\FOB-Data\_state\nexus";
        if (!Directory.Exists(Path.Combine(root, "decisions"))) return;
        var repo = TradingBot.Tests.AtasDemo.TestRolls.RepoRoot();
        var lab = new NexusLabService(NexusConfig.Load(repo, root));
        var entries = new List<(string Id, DateOnly Day, long StartNs)>();
        foreach (var idx in new[] { Path.Combine(root, "sessions", "_lab.json"), Path.Combine(root, "blind", "mapping.json") })
        {
            if (!File.Exists(idx) || JsonNode.Parse(File.ReadAllText(idx))?["sessions"] is not JsonArray arr) continue;
            foreach (var n in arr)
                if (n?["id"]?.GetValue<string>() is { } id && DateOnly.TryParse(n["day"]?.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture, out var d)
                    && n["startNs"] is JsonValue sv && sv.TryGetValue<long>(out var st))
                    entries.Add((id, d, st));
        }
        var errors = new List<string>();
        var found = 0;
        foreach (var (id, day, startNs) in entries)
        {
            var pkg = lab.Package(id);
            if (pkg is null) continue;
            var (ok, log, errs) = lab.LoadDecisionLog(id, day, startNs, pkg);
            if (!ok) continue;
            found++;
            if (log is null) errors.Add($"{id}: " + System.Text.RegularExpressions.Regex.Replace(string.Join("; ", errs), @"\d{4}-\d{2}-\d{2}", "####-##-##"));
        }
        var dec = Path.Combine(root, "decisions");
        var expected = entries.Count(e => lab.PackageDir(e.Id) is { } pd && Directory.Exists(pd)
            && (File.Exists(Path.Combine(dec, e.Id + ".json")) || File.Exists(Path.Combine(dec, e.Day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ".json"))));
        found.Should().Be(expected, "jede vorhandene Protokolldatei einer exportierten Sitzung wird gefunden");
        errors.Should().BeEmpty($"alle {found} vorhandenen Entscheidungsprotokolle müssen gültig sein");
    }
}
