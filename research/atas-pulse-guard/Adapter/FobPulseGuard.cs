using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using ATAS.DataFeedsCore;
using ATAS.Indicators;
using ATAS.Strategies.Chart;
using AtasOrder = ATAS.DataFeedsCore.Order;
using MarketDataType = ATAS.Indicators.MarketDataType;
namespace PulseSim;

/// <summary>
/// PULSE R5 Guard 125 – ATAS-ChartStrategy, nur ATAS-Simulator. Ursprung: Codex 1.0.0 (unverändert unter original-codex-1.0.0/).
/// 1.1.0 (technische Korrekturen, Handelslogik unverändert – Rolltag wie Studie):
///  • Kerzen aus dem Footprint wie in der R5-Studie (Minute → Bar inkl. Bid/Ask-Verteilung); POC-Profil aus Volumen je Preis.
///  • Beobachtungsjournal ohne Freigabe (Signale, Entscheidungen, Gründe) + strukturierte Telemetrie (status.json, Schema pulse-guard-status/1).
///  • Veraltete Daten sperren nur Einstiege (weiche Sperre) statt die Freigabe zu löschen; Konto-/Kontrakt-/Fehlerzustände löschen sie weiterhin.
///  • Freigabe nach Controller-Sperre nur nach Abgleich (flach, keine eigenen Orders); unklarer Vorlauf → Tagessperre statt Dauerfehler.
///  • Ist-Risiko nach dem Fill im Journal (geplant vs. tatsächlich).
/// </summary>
[DisplayName("FOB · PULSE R5 Guard 125 · SIM")]
[Description("NY-Vortags-POC | M1 | London + NY | nur ATAS Sim. Standard: AUS. Version 1.1.1")]
public sealed class FobPulseGuard : ChartStrategy
{
    public const string AdapterVersion = "1.1.1";
    readonly object _lk = new();
    readonly DateTime _createdUtc = DateTime.UtcNow;
    readonly Dictionary<string, PulseSim.ModifyOrder> changes = new();
    readonly Dictionary<string, PulseSim.CancelOrder> cancels = new();
    readonly Dictionary<string, AtasOrder> _orders = new();
    readonly HashSet<string> _acked = new(), _seenMyTrades = new();
    readonly string run = DemoJournal.NewRunId(DateTimeOffset.UtcNow);
    DemoOrderController? _ctl; DemoOrderLock? _lock; DemoJournal? _journal, _observe;
    System.Threading.Timer? timer;
    Engine engine = new(); Risk book = new();
    string pinned = "", contract = "", history = "", reason = "Beobachtung", fault = "";
    int last = -1; bool armed, stopped;
    DateTimeOffset tick, armedAt;
    double skewMs;
    AnchorSignal? pending;
    decimal latest;
    long trades, barsSeen, fpMismatch;
    (decimal planned, int qty, decimal perContract)? plan;
    string? lastDecision; DateTimeOffset lastDecisionAt;
    static DateTimeOffset Now => DateTimeOffset.UtcNow;
    static DateTimeOffset Utc(DateTime t) => new(t.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(t, DateTimeKind.Utc) : t.ToUniversalTime());
    static string Hash(string id) => "sim-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(id)))[..10].ToLowerInvariant();
    static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FOB", "pulse-guard");
    string AccountRoot => Path.Combine(Root, Hash(pinned));
    string FileRisk => Path.Combine(AccountRoot, "risk.json");
    bool Started => State == ATAS.Strategies.StrategyStates.Started;

    [Display(Name = "Freigegebenes ATAS-Sim-Portfolio (exakt)", GroupName = "PULSE")]
    public string ApprovedPortfolio { get; set; } = "";
    [Display(Name = "Einstiege erlauben (einmal klicken)", GroupName = "PULSE")]
    public bool EnableEntry { get => false; set { if (value) ActionOnce(Arm); } }
    [Display(Name = "Neue Einstiege stoppen", GroupName = "PULSE")]
    public bool StopEntry { get => false; set { if (value) ActionOnce(() => Off("Manuell gesperrt")); } }
    [Display(Name = "Eigene Position schließen + sperren", GroupName = "PULSE")]
    public bool ExitPulse { get => false; set { if (value) ActionOnce(() => { Off("Glattstellen"); if (_ctl != null && Identity()) Exec(_ctl.FlattenOwn(Now, ReportedNet())); }); } }

    void ActionOnce(Action action) { lock (_lk) { try { action(); } catch (Exception e) { Fail(e); } } }
    void Off(string why) { if (armed) Observe("disarm", why); armed = false; pending = null; reason = why; }
    void Fail(Exception e) { fault = e.GetType().Name + ": " + e.Message; Off(fault); }

    // 1.1.1: Connector = Besitzer des Portfolios (ATAS 8.0.16 setzt ChartStrategy.Connector nie). Bedingungen sonst unverändert und zusätzlich
    // ohne Broker-Angaben (FCM/IB) – strenger, nie lockerer als 1.1.0. Suche höchstens alle 5 s (Reflexion), Portfoliowechsel → sofort neu.
    (Portfolio? P, IDataFeedConnector? C, DateTime At) _owner;
    IDataFeedConnector? Owner(Portfolio? p)
    {
        var o = _owner;
        if (p != null && ReferenceEquals(o.P, p) && (DateTime.UtcNow - o.At).TotalSeconds < 5) return o.C;
        IDataFeedConnector? c;
        try { c = PulseAccountProbe.Resolve(TradingManager, Connector, p).Owner; } catch { c = null; }
        _owner = (p, c, DateTime.UtcNow);
        return c;
    }
    bool Sim()
    {
        var p = Portfolio;
        if (p == null || string.IsNullOrWhiteSpace(p.AccountID) || p.IsRealAccount || ATAS.DataFeedsCore.Extensions.IsReplay(p)) return false;
        if (!(p.AccountKind == null || p.AccountKind.ToString() == "Simulator")) return false;
        bool broker; try { broker = PulseAccountProbe.HasBrokerInfo(p); } catch { broker = true; }
        var c = Owner(p);
        try { return !broker && c?.GetType().FullName == "OFT.Sbe.SbeConnector" && c.IsConnected && c.IsSupportedStopOrders; } catch { return false; }
    }
    bool Identity() => _lock != null && Sim() && Portfolio?.AccountID == pinned && Security?.Code == contract;

    // ---------- Sperren: jede Prüfung einzeln, für Gate und Telemetrie ----------
    sealed record Chk(string Id, string Name, bool Ok, bool Soft, string Why);
    List<Chk> Checks()
    {
        var l = new List<Chk>();
        void A(string id, string name, bool ok, string why, bool soft = false) => l.Add(new(id, name, ok, soft, why));
        A("started", "Strategie in ATAS gestartet", Started, "Strategie nicht gestartet");
        A("fault", "Kein Laufzeitfehler", fault == "", fault);
        bool sim = Sim();
        A("sim", "ATAS-Simulator-Konto (SbeConnector, kein Echtkonto, verbunden, Stop-Orders)", sim, "ATAS Sim prüfen (Konto, Verbindung, Stop-Orders)");
        bool approved = !string.IsNullOrWhiteSpace(ApprovedPortfolio) && Portfolio?.AccountID == ApprovedPortfolio.Trim();
        A("approved", "Freigegebenes Portfolio = gewähltes Portfolio", approved, string.IsNullOrWhiteSpace(ApprovedPortfolio) ? "Feld „Freigegebenes ATAS-Sim-Portfolio“ leer" : "Freigegebenes Portfolio stimmt nicht mit dem gewählten überein");
        A("identity", "Konto und Kontrakt unverändert seit Freigabe", _lock == null || Identity(), "Konto oder Kontrakt gewechselt");
        var front = Engine.Calendar.Front("MNQ", Engine.Day(Now))?.Code;
        A("contract", "Front-Kontrakt laut CME-Rollkalender", front != null && Security?.Code == front && InstrumentInfo?.Instrument == front && history == front,
            front == null ? "Rollkalender abgelaufen – neu installieren" : $"Chart auf {front} stellen (Chart: {Security?.Code ?? "?"})");
        A("chart", "M1 · Scale 1 · MNQ (Tick 0,25 / 0,50 USD)", Security?.TickSize == .25m && Security?.TickCost == .5m && InstrumentInfo?.TickSize == .25m && ChartInfo?.ChartType == "TimeFrame" && ChartInfo?.TimeFrame == "M1",
            "M1 · Scale 1 · MNQ erforderlich");
        A("fresh", "Frische Trades (≤ 15 s)", (Now - tick).TotalSeconds <= 15 && latest > 0, "Keine frischen Trades", soft: true);
        bool orders = TradingManager?.Orders != null;
        A("orders", "Orderliste verfügbar", orders, "Orderliste fehlt");
        A("foreign", "Keine fremden Orders im Konto", orders && !TradingManager!.Orders.Any(o => o.State == OrderStates.Active && o.Portfolio?.AccountID == Portfolio?.AccountID && !Mine(o)), "Fremde Order im Konto");
        A("flat", "Position flach oder eigene", !((_ctl == null || _ctl.Phase == DemoPhase.Flat) && ReportedNet() != 0), "Position nicht flach");
        A("halt", "Ordercontroller nicht gesperrt", _ctl?.Phase != DemoPhase.Halted, "Ordercontroller gesperrt: " + _ctl?.HaltReason);
        return l;
    }
    /// <summary>Erste harte Sperre, sonst erste weiche; null = frei.</summary>
    string? Gate(out bool soft)
    {
        var c = Checks();
        var hard = c.FirstOrDefault(x => !x.Ok && !x.Soft);
        var s = c.FirstOrDefault(x => !x.Ok && x.Soft);
        soft = hard == null && s != null;
        return (hard ?? s)?.Why;
    }
    string? Gate() => Gate(out _);

    void Arm()
    {
        if ((DateTime.UtcNow - _createdUtc).TotalSeconds < 5 || armed) return;
        // 1.1.0: Sperre/Fehler nur nach Abgleich aufheben – bewusste Freigabe, flach, keine eigenen offenen Orders.
        if (_ctl?.Phase == DemoPhase.Halted && !_ctl.TryClearHalt(ReportedNet(), Now)) { Off("Sperre bleibt: Position oder eigene Orders in ATAS prüfen"); return; }
        if (fault != "" && (_ctl == null || _ctl.Phase == DemoPhase.Flat) && ReportedNet() == 0) { Observe("fault-cleared", "Fehler nach Abgleich quittiert: " + fault); fault = ""; }
        var why = Gate(); if (why != null) { Off(why); return; }
        if (_ctl != null && _ctl.Phase != DemoPhase.Flat) { Off("Order offen"); return; }
        pinned = Portfolio!.AccountID!; contract = Security!.Code!;
        string id = Hash(pinned);
        _lock ??= DemoOrderLock.TryAcquire(DemoJournal.DefaultRoot, id, run);
        if (_lock == null) { Off("Sim-Portfolio belegt (B/R0 oder zweite PULSE-Instanz?)"); return; }
        Directory.CreateDirectory(AccountRoot);
        book = File.Exists(FileRisk) ? JsonSerializer.Deserialize<Risk>(File.ReadAllText(FileRisk)) ?? throw new InvalidDataException("risk.json") : new();
        _journal ??= new DemoJournal(AccountRoot, new DemoRunInfo { RunId = run, StrategyId = PulseTelemetry.StrategyId, StrategyVersion = "R5-Guard-125", AdapterVersion = AdapterVersion, Contract = contract, SimulatorId = id, TickSize = .25m, DataSource = "ATAS M1 + Footprint", SessionPlan = "London 08:00–10:55 UK · NY 09:30–11:55 ET", StartedUtc = DemoJson.Iso(Now) });
        string openFile = Path.Combine(AccountRoot, "open-position.json");
        if (book.Busy || book.Open != 0 || File.Exists(openFile))
        {
            // 1.1.0: Unklarer Vorlauf. Nur wenn das Konto jetzt flach ist und keine Order mit PULSE-Kennung aktiv ist: quittieren und den Tag sperren.
            bool ownActive = TradingManager?.Orders?.Any(o => o.State == OrderStates.Active && o.Portfolio?.AccountID == pinned && (o.Comment?.StartsWith(DemoOrderController.TagPrefix) ?? false)) ?? true;
            if (ReportedNet() != 0 || ownActive) throw new InvalidOperationException("Ungeklärter vorheriger Lauf: Position oder PULSE-Orders in ATAS prüfen und selbst schließen");
            string day = Engine.Day(Now).ToString("O");
            if (book.Day == day) { book.Busy = false; book.Open = 0; book.Locked = "Ausgang eines abgebrochenen Laufs unbekannt (Konto jetzt flach)"; }
            else book = new Risk { Day = day };
            if (File.Exists(openFile)) File.Move(openFile, Path.Combine(AccountRoot, "open-position.unresolved-" + Now.UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".json"));
            SaveBook();
            Write(new DemoEvent { T = DemoJson.Iso(Now), Type = "reconcile", Text = "Vorlauf unklar, Konto flach – " + (book.Locked ?? "neuer Handelstag") });
        }
        _ctl ??= new DemoOrderController(.25m, 1, id, contract, run, _journal.TryClaim, Write, r => { try { _journal.SaveOpenPosition(r); } catch (Exception e) { Fail(e); } });
        armedAt = Now; pending = null; armed = true; reason = "Freigegeben"; Log("arm", reason); Observe("arm", "Einstiege erlaubt (bewusst in ATAS)");
    }

    void SaveBook() { File.WriteAllText(FileRisk + ".tmp", JsonSerializer.Serialize(book)); File.Move(FileRisk + ".tmp", FileRisk, true); }

    void Write(DemoEvent e)
    {
        try
        {
            if (e.Type is "order-reject" or "overfill" or "halt" or "cancel-failed" or "modify-failed") Off(e.Type);
            if (e.Type is "entry-send" or "fill" or "exit" or "no-trade") { book.Apply(e); SaveBook(); }
            _journal?.Write(e);
            if (e.Type == "fill" && e.Tag?.EndsWith(":E") == true && _ctl?.Position is { } pos && plan is { } pl)
            {
                decimal actual = Math.Abs(pos.Avg - pos.Stop) * 2m * pos.Qty + Risk.FeePerRoundturn * pos.Qty;
                _journal?.Write(new DemoEvent { T = DemoJson.Iso(Now), Type = "risk-actual", Sig = e.Sig, Qty = pos.Qty, Px = pos.Avg, Stop = pos.Stop,
                    Text = $"Risiko nach Fill {actual:0.00} USD (geplant {pl.planned:0.00} USD inkl. 6 Ticks Reserve)",
                    Info = new() { ["planned"] = pl.planned.ToString(CultureInfo.InvariantCulture), ["actual"] = actual.ToString(CultureInfo.InvariantCulture), ["perContract"] = pl.perContract.ToString(CultureInfo.InvariantCulture) } });
            }
        }
        catch (Exception ex) { Fail(ex); }
    }
    void Log(string type, string msg) => Write(new DemoEvent { T = DemoJson.Iso(Now), Type = type, Text = msg });

    /// <summary>Beobachtungsjournal – unabhängig von der Freigabe. Gleiche Entscheidung nicht mehrfach hintereinander (kein Tick-Spam).</summary>
    void Observe(string type, string text, AnchorSignal? a = null, Dictionary<string, string>? info = null)
    {
        try
        {
            _observe ??= new DemoJournal(Path.Combine(Root, "observe"), new DemoRunInfo { RunId = run, StrategyId = PulseTelemetry.StrategyId, StrategyVersion = "R5-Guard-125", AdapterVersion = AdapterVersion, Contract = Security?.Code ?? "", TickSize = .25m, DataSource = "ATAS M1 + Footprint", SessionPlan = "London 08:00–10:55 UK · NY 09:30–11:55 ET", StartedUtc = DemoJson.Iso(Now) });
            string k = type + "|" + text + "|" + a?.T;
            if (k == lastDecision && (Now - lastDecisionAt).TotalSeconds < 60) return;
            lastDecision = k; lastDecisionAt = Now;
            _observe.Write(new DemoEvent { T = DemoJson.Iso(Now), Type = type, Text = text, Mt = a is null ? null : DemoJson.Iso(DateTimeOffset.FromUnixTimeSeconds(a.T)),
                Side = a is null ? null : a.Side > 0 ? "Long" : "Short", Kind = a is null ? null : "V" + a.Setup, Stop = a is null ? null : a.Stop / 4m,
                Session = engine.WindowSession, Day = engine.WindowDay?.ToString("O"), Info = info });
        }
        catch { /* Beobachtung darf den Handel nie beeinflussen */ }
    }

    bool Mine(AtasOrder o) => o.Comment != null && _orders.ContainsKey(o.Comment) && o.Portfolio?.AccountID == pinned && o.Security?.Code == contract;
    int ReportedNet() { try { return (int)(TradingManager?.Position?.Volume ?? 0m); } catch { return int.MinValue; } }

    protected override void OnRecalculate()
    {
        lock (_lk) { engine = new(); history = ""; last = -1; pending = null; tick = default; barsSeen = 0; fpMismatch = 0; }
    }

    protected override void OnCalculate(int bar, decimal value)
    {
        ActionOnce(() =>
        {
            stopped = false; timer ??= new System.Threading.Timer(_ => Beat(), null, 1000, 1000);
            if (last < 0) history = InstrumentInfo?.Instrument ?? "";
            if (history != InstrumentInfo?.Instrument) { Off("Chart gewechselt"); return; }
            while (last < CurrentBar - 2)
            {
                var c = GetCandle(++last); var t = Utc(c.Time);
                if (ChartInfo?.TimeFrame != "M1" || t.Second != 0 || (c.LastTime - c.Time).TotalSeconds >= 60) throw new InvalidDataException("M1-Zeiten prüfen");
                var (b, levels) = BuildBar(c, t);
                barsSeen++;
                var before = engine.WindowDay?.ToString("O") + engine.WindowSession;
                pending = engine.Add(b, Engine.Window(t).session == "NewYork" ? levels : new List<(int, long)>());
                var after = engine.WindowDay?.ToString("O") + engine.WindowSession;
                bool live = t >= Utc(_createdUtc).AddMinutes(-2);
                if (after != before && engine.WindowIndex == 0)
                    Observe("window", $"{engine.WindowSession} {engine.WindowDay:dd.MM.yyyy}: POC {(engine.Poc > 0 ? (engine.Poc / 4m).ToString("0.00", CultureInfo.InvariantCulture) : "fehlt")} – {engine.PocReason}",
                        info: new() { ["poc"] = (engine.Poc / 4m).ToString(CultureInfo.InvariantCulture), ["live"] = live ? "1" : "0" });
                if (pending is { } a)
                    Observe("signal", (live ? "Signal" : "Signal (Historie – nie gehandelt)") + $" {a.Setup} · {a.Votes}/3 Orderflow-Zeichen (Info)", a,
                        new() { ["poc"] = (a.Poc / 4m).ToString(CultureInfo.InvariantCulture), ["live"] = live ? "1" : "0", ["abs"] = a.Abs ? "1" : "0", ["flip"] = a.Flip ? "1" : "0", ["div"] = a.Div ? "1" : "0" });
            }
            Enter();
        });
    }

    /// <summary>1.1.0: Kerze aus dem Footprint wie in der R5-Studie (Minute.Add je Preis: Bid = Verkäufer, Ask = Käufer, Rest = unbekannt).
    /// Weicht der Footprint von der Kerze ab, bleibt die Kerze maßgeblich und das Profil wird ungültig (fail-closed).</summary>
    (Bar, List<(int, long)>) BuildBar(IndicatorCandle c, DateTimeOffset t)
    {
        long ts = t.ToUnixTimeSeconds();
        int O = (int)(c.Open * 4), H = (int)(c.High * 4), L = (int)(c.Low * 4), C = (int)(c.Close * 4); long V = (long)c.Volume;
        var levels = new List<(int, long)>();
        try
        {
            var m = new Minute(ts, O);
            foreach (var p in c.GetAllPriceLevels())
            {
                long bid = (long)p.Bid, ask = (long)p.Ask, unk = Math.Max(0, (long)p.Volume - bid - ask);
                if (bid + ask + unk <= 0) continue;
                int px = (int)(p.Price * 4);
                m.Add(px, bid, ask, unk); levels.Add((px, bid + ask + unk));
            }
            if (levels.Count > 0)
            {
                var b = m.Done(C);
                if (b.H == H && b.L == L && b.V == V) return (b, levels);
            }
        }
        catch { levels.Clear(); }
        fpMismatch++;
        return (new Bar(ts, O, H, L, C, V, null, 0, 0, 0, 0), levels);
    }

    protected override void OnNewTrade(MarketDataArg trade)
    {
        if (trade.DataType != MarketDataType.Trade) return;
        ActionOnce(() =>
        {
            var at = Utc(trade.Time); skewMs = (Now - at).TotalMilliseconds;
            if (at < tick || Math.Abs((Now - at).TotalSeconds) > 3) return;
            tick = at; latest = trade.Price; trades++; Enter();
        });
    }

    void Enter()
    {
        if (pending is not { } a || tick.ToUnixTimeSeconds() < a.T) return;
        pending = null; var at = DateTimeOffset.FromUnixTimeSeconds(a.T);
        var now = Now; var (s, i, end) = Engine.Window(at);
        if ((now - at).TotalSeconds > 5) { Observe("decision", $"verworfen: Signal {(now - at).TotalSeconds:0} s alt (max. 5 s) – nie nachträglich", a); return; }
        if (last != CurrentBar - 2 || i < 0 || i >= end) { Observe("decision", "verworfen: Kerzenfolge oder Fenster passt nicht", a); return; }
        var candle = GetCandle(CurrentBar - 1); if (Utc(candle.Time) != at || candle.Open <= 0) { Observe("decision", "verworfen: neue Minute fehlt", a); return; }
        var day = Engine.Day(at).ToString("O");
        var sig = new Br0Signal("G" + a.T, "V" + a.Setup, s, day, a.Side > 0, at, candle.Open, a.Stop / 4m, "NY-POC " + a.Poc / 4m);
        if (!armed || at <= armedAt)
        {
            var hyp = book.Day == day ? book : new Risk { Day = day };
            int q = Math.Min(hyp.Size(sig), hyp.Size(sig with { RefPrice = latest }));
            Observe("decision", (armed ? "nicht gehandelt: Signal vor der Freigabe" : "nicht scharf – keine Order") + (q > 0 ? $" (Größe wäre {q} MNQ)" : $" ({hyp.Why(sig) ?? hyp.Why(sig with { RefPrice = latest })})"), a,
                new() { ["ref"] = candle.Open.ToString(CultureInfo.InvariantCulture), ["qty"] = q.ToString(CultureInfo.InvariantCulture) });
            return;
        }
        var why = Gate(out bool soft); if (why != null) { if (!soft) Off(why); Observe("decision", "gesperrt: " + why, a); return; }
        if (_ctl!.Phase != DemoPhase.Flat) { Observe("decision", "verworfen: Position oder Order offen", a); return; }
        if (book.Day != day && !book.Busy && book.Open == 0) book = new Risk { Day = day };
        var qty = Math.Min(book.Size(sig), book.Size(sig with { RefPrice = latest }));
        if (qty == 0) { var w = book.Why(sig) ?? book.Why(sig with { RefPrice = latest }) ?? "Budget"; Log("risk-block", w); Observe("decision", "Risiko sperrt: " + w, a); return; }
        decimal per = Math.Max(Risk.PerContract(sig), Risk.PerContract(sig with { RefPrice = latest }));
        plan = (per * qty, qty, per);
        Observe("decision", $"Einstieg {qty} MNQ – geplant {per * qty:0.00} USD Risiko", a, new() { ["ref"] = candle.Open.ToString(CultureInfo.InvariantCulture), ["qty"] = qty.ToString(CultureInfo.InvariantCulture) });
        Exec(_ctl.OnSignal(sig, now, at.AddMinutes(end - i), new(true, Array.Empty<string>(), Hash(pinned)), latest, latest, qty));
    }

    void Beat()
    {
        lock (_lk)
        {
            try
            {
                if (stopped) return;
                if (_ctl != null && Identity()) { _ctl.OnReportedPosition(ReportedNet(), Now); Exec(_ctl.OnClock(Now)); }
                var checks = Checks();
                var why = Gate(out bool soft);
                if (armed && why != null && !soft) Off(why);
                if (!armed && _lock != null && _ctl?.Phase == DemoPhase.Flat && !book.Busy && ReportedNet() == 0)
                { _lock.Dispose(); _lock = null; _ctl = null; _journal?.Dispose(); _journal = null; }
                Directory.CreateDirectory(Root);
                var now = Now;
                var det = engine.Detector;
                var pos = _ctl?.Position;
                string Prot(string? tag) => tag == null ? "-" : _acked.Contains(tag) ? "bestätigt" : (_ctl?.ActiveOwnTags.Contains(tag) ?? false) ? "gesendet" : "-";
                string? sTag = _ctl?.CurrentSignalId is { } sid ? _ctl.ActiveOwnTags.FirstOrDefault(t => t.StartsWith(DemoOrderController.TagPrefix + sid + ":S")) : null;
                string? tTag = _ctl?.CurrentSignalId is { } sid2 ? _ctl.ActiveOwnTags.FirstOrDefault(t => t.StartsWith(DemoOrderController.TagPrefix + sid2 + ":T")) : null;
                var status = new
                {
                    schema = "pulse-guard-status/1", strategyId = PulseTelemetry.StrategyId, adapterVersion = AdapterVersion, utc = DemoJson.Iso(now), run,
                    started = Started, atasState = State.ToString(), armed, armedAtUtc = armed ? DemoJson.Iso(armedAt) : null, reason, blocker = why, blockerSoft = why != null && soft, fault = fault == "" ? null : fault,
                    simulatorId = pinned == "" ? null : Hash(pinned), contract = Security?.Code, instrument = InstrumentInfo?.Instrument,
                    chart = new { type = ChartInfo?.ChartType, timeFrame = ChartInfo?.TimeFrame, tick = Security?.TickSize, tickCost = Security?.TickCost },
                    lastTick = tick == default ? null : DemoJson.Iso(tick), tickAgeMs = tick == default ? (double?)null : (now - tick).TotalMilliseconds, clockSkewMs = skewMs, latest, ticksReceived = trades, barsSeen, fpMismatch,
                    phase = _ctl?.Phase.ToString(), haltReason = _ctl?.HaltReason,
                    setup = engine.Note, poc = engine.Poc / 4m, pocReason = engine.PocReason, pocDay = engine.PocDay?.ToString("O"), profileBars = engine.ProfileCount, profileDay = engine.ProfileDay.ToString("O"),
                    window = new { session = engine.WindowSession, day = engine.WindowDay?.ToString("O"), index = engine.WindowIndex, end = engine.WindowEnd },
                    sides = new[] { PulseTelemetry.Side(det, 1), PulseTelemetry.Side(det, -1) },
                    lastSignal = engine.LastSignal is { } ls ? new { t = DemoJson.Iso(DateTimeOffset.FromUnixTimeSeconds(ls.T)), side = ls.Side > 0 ? "Long" : "Short", setup = ls.Setup, stop = ls.Stop / 4m, votes = ls.Votes } : null,
                    checks = checks.Select(c => new { c.Id, c.Name, ok = c.Ok, soft = c.Soft, why = c.Ok ? null : c.Why }),
                    conditions = PulseTelemetry.Conditions(engine, book, latest, now, tick == default ? null : tick, armed, why),
                    net = book.Open == 0 ? (decimal?)book.Net : null, day = book.Day, trades = book.Trades, london = book.London, locked = book.Locked,
                    lastExitUtc = book.LastExit > 0 ? DemoJson.Iso(DateTimeOffset.FromUnixTimeSeconds(book.LastExit)) : null,
                    limits = new { planRisk = Risk.PlanRisk, maxQty = Risk.MaxQty, dayTarget = Risk.DayTarget, dayLoss = Risk.DayLoss, maxTrades = Risk.MaxTrades, maxLondon = Risk.MaxLondon, reserveTicks = Risk.ReserveTicks, feePerRoundturn = Risk.FeePerRoundturn },
                    position = pos is { } p ? new { side = p.Long ? "Long" : "Short", qty = p.Qty, avg = p.Avg, stop = p.Stop, target = p.Target, stopOrder = Prot(sTag), targetOrder = Prot(tTag), oco = "P5-" + _ctl!.CurrentSignalId } : null,
                    plan = plan is { } pl ? new { planned = pl.planned, qty = pl.qty, perContract = pl.perContract } : null,
                };
                var json = JsonSerializer.Serialize(status, DemoJson.Opt);
                string file = Path.Combine(Root, run + ".json");
                File.WriteAllText(file + ".tmp", json); File.Move(file + ".tmp", file, true);
                string latestFile = Path.Combine(Root, "status.json");
                File.WriteAllText(latestFile + ".tmp", json); File.Move(latestFile + ".tmp", latestFile, true);
            }
            catch (Exception e) { Fail(e); }
        }
    }

    protected override void OnStopping()
    {
        lock (_lk) { Off("Gestoppt"); stopped = true; Log("stop", "ATAS gestoppt"); Observe("stop", "ATAS gestoppt"); if (_ctl?.Phase == DemoPhase.Flat || _ctl == null) { _lock?.Dispose(); _lock = null; _ctl = null; _journal?.Dispose(); _journal = null; } }
        base.OnStopping();
    }
    protected override void OnDispose()
    {
        lock (_lk) { Off("Entfernt"); stopped = true; timer?.Dispose(); _journal?.Dispose(); _observe?.Dispose(); _lock?.Dispose(); _lock = null; }
        base.OnDispose();
    }

    private void Exec(IReadOnlyList<DemoCmd> cmds)
    {
        if (cmds.Count > 0 && _lock is null)
        {
            foreach (var c in cmds) Log("cmd-dropped", $"{c.GetType().Name} {c.Tag} verworfen – Instanz nicht orderfähig");
            foreach (var c in cmds) if (c is PlaceMarket or PlaceStop or PlaceLimit) _ctl?.OnRejected(c.Tag, Now, "Instanz nicht orderfähig");
            return;
        }
        foreach (var c in cmds)
        {
            try
            {
                if (!Identity()) { Off("Sim-Verbindung fehlt"); return; }
                if (c is PlaceStop or PlaceLimit && !_ctl!.ActiveOwnTags.Contains(c.Tag)) continue;
                switch (c)
                {
                    case PlaceMarket m: Send(new AtasOrder { Type = OrderTypes.Market, Direction = m.Buy ? OrderDirections.Buy : OrderDirections.Sell, QuantityToFill = m.Qty }, m.Tag, null); break;
                    case PlaceStop s: Send(new AtasOrder { Type = OrderTypes.Stop, Direction = s.Buy ? OrderDirections.Buy : OrderDirections.Sell, QuantityToFill = s.Qty, TriggerPrice = s.Trigger }, s.Tag, s.Oco); break;
                    case PlaceLimit l: Send(new AtasOrder { Type = OrderTypes.Limit, Direction = l.Buy ? OrderDirections.Buy : OrderDirections.Sell, QuantityToFill = l.Qty, Price = l.Price }, l.Tag, l.Oco); break;
                    case PulseSim.ModifyOrder md when _orders.TryGetValue(md.Tag, out var o) && o.State == OrderStates.Active:
                        var n = o.Clone(); n.QuantityToFill = md.Qty;
                        if (o.Type == OrderTypes.Stop) n.TriggerPrice = md.Price; else n.Price = md.Price;
                        ModifyOrder(o, n); break;
                    case PulseSim.CancelOrder cc when _orders.TryGetValue(cc.Tag, out var o2) && o2.State == OrderStates.Active:
                        CancelOrder(o2); break;
                    case PulseSim.ModifyOrder update:
                        if (!cancels.ContainsKey(update.Tag)) changes[update.Tag] = update;
                        break;
                    case PulseSim.CancelOrder cancel:
                        changes.Remove(cancel.Tag); cancels[cancel.Tag] = cancel;
                        break;
                }
            }
            catch (Exception ex)
            {
                Log("error", $"{c.GetType().Name} {c.Tag}: {ex.Message}");
                Off("Orderfehler");
                if (c is PlaceMarket or PlaceStop or PlaceLimit) Exec(_ctl!.OnRejected(c.Tag, Now, "ATAS-Ausnahme: " + ex.Message));
            }
        }
    }

    private void Send(AtasOrder o, string tag, string? oco)
    {
        // Letzte, harte Prüfung direkt vor jeder neuen Order – unabhängig vom Controller.
        if (_lock is null) throw new InvalidOperationException("diese Instanz ist nicht die orderfähige (keine Order-Sperre)");
        if (!Identity() || (tag.EndsWith(":E") && (!armed || Gate() != null))) throw new InvalidOperationException("Sim-Gate gesperrt");
        o.Portfolio = Portfolio; o.Security = Security; o.Comment = tag;
        if (oco is not null) o.OCOGroup = oco;
        _orders[tag] = o;
        Write(new DemoEvent { T = DemoJson.Iso(Now), Type = "order-send", Sig = _ctl!.CurrentSignalId, Tag = tag, Qty = (int)o.QuantityToFill, Px = o.Type == OrderTypes.Stop ? o.TriggerPrice : o.Type == OrderTypes.Limit ? o.Price : null, Text = $"{o.Type} {o.Direction}" + (oco is null ? "" : " OCO") });
        if (tag.EndsWith(":E") && !armed) throw new InvalidOperationException("Journal");
        OpenOrder(o);
    }

    // ---------- ATAS-Rückmeldungen (unverändert aus 1.0.0) ----------
    protected override void OnOrderChanged(AtasOrder order)
    {
        base.OnOrderChanged(order);
        lock (_lk)
        {
            if (_ctl is null || !Mine(order)) return;
            var tag = order.Comment!;
            _orders[tag] = order;
            if (order.State == OrderStates.Active && _acked.Add(tag)) _ctl.OnAccepted(tag, Now);
            if (order.State == OrderStates.Active)
            {
                if (cancels.Remove(tag, out var cancel)) Exec([cancel]);
                else if (changes.Remove(tag, out var change)) Exec([change]);
            }
            if (order.State == OrderStates.Done && order.Canceled) Exec(_ctl.OnCanceled(tag, Now));
            else if (order.State == OrderStates.Failed) Exec(_ctl.OnRejected(tag, Now, order.BrokerCancellationReason ?? "Failed"));
            if (order.State == OrderStates.Done && !order.Canceled && order.Unfilled > 0 && order.Unfilled < order.QuantityToFill)
                Exec(_ctl.OnCanceled(tag, Now));   // Rest verfallen nach Teilfill
        }
    }

    protected override void OnOrderRegisterFailed(AtasOrder order, string message)
    {
        base.OnOrderRegisterFailed(order, message);
        lock (_lk) { if (_ctl is not null && Mine(order)) Exec(_ctl.OnRejected(order.Comment!, Now, message)); }
    }

    protected override void OnOrderCancelFailed(AtasOrder order, string message)
    {
        base.OnOrderCancelFailed(order, message);
        lock (_lk) { if (_ctl is not null && Mine(order)) Log("cancel-failed", order.Comment + ": " + message); }
    }

    protected override void OnOrderModifyFailed(AtasOrder order, AtasOrder newOrder, string error)
    {
        base.OnOrderModifyFailed(order, newOrder, error);
        lock (_lk)
        {
            if (_ctl is null || !Mine(order)) return;
            Log("modify-failed", order.Comment + ": " + error);
            Exec(_ctl.FlattenOwn(Now, ReportedNet()));   // Schutz passt nicht zur Menge → eigene Position schließen
        }
    }

    protected override void OnNewMyTrade(MyTrade myTrade)
    {
        base.OnNewMyTrade(myTrade);
        lock (_lk)
        {
            var tag = myTrade.Order?.Comment;
            if (_ctl is null || myTrade.Order == null || !Mine(myTrade.Order) || !_seenMyTrades.Add(myTrade.Id ?? (tag + myTrade.Time.Ticks))) return;
            if (Utc(myTrade.Time) < Utc(_createdUtc).AddMinutes(-1) && !_orders.ContainsKey(tag!)) return;   // alte Ausführungen aus der Historie
            bool done = myTrade.Order is { } o && (o.Unfilled <= 0 || o.State == OrderStates.Done);
            decimal? fee = myTrade.Commission;
            Exec(_ctl.OnFill(tag!, (int)myTrade.Volume, myTrade.Price, Utc(myTrade.Time), Now, fee, fee is null ? "nicht gemeldet" : "ATAS (MyTrade.Commission)", done));
        }
    }

    protected override void OnCurrentPositionChanged()
    {
        base.OnCurrentPositionChanged();
        lock (_lk) { int n = ReportedNet(); if (_ctl is not null && n != int.MinValue && Identity()) _ctl.OnReportedPosition(n, Now); }
    }
}
