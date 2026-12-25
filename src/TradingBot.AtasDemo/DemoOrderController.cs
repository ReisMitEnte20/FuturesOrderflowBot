using System.Globalization;
using TradingBot.Application.Strategies.Research;

namespace TradingBot.AtasDemo;

public enum DemoPhase { Flat, EntryPending, Open, Closing, Halted }

/// <summary>Kommando an den ATAS-Adapter. Tag = eigene Kennung (wird als Order-Kommentar gesetzt: „FOB:&lt;signal&gt;:E|S|T|X“).</summary>
public abstract record DemoCmd(string Tag, string Why);
public sealed record PlaceMarket(string Tag, bool Buy, int Qty, string Why) : DemoCmd(Tag, Why);
public sealed record PlaceStop(string Tag, bool Buy, int Qty, decimal Trigger, string Oco, string Why) : DemoCmd(Tag, Why);
public sealed record PlaceLimit(string Tag, bool Buy, int Qty, decimal Price, string Oco, string Why) : DemoCmd(Tag, Why);
public sealed record ModifyOrder(string Tag, int Qty, decimal Price, string Why) : DemoCmd(Tag, Why);
public sealed record CancelOrder(string Tag, string Why) : DemoCmd(Tag, Why);

/// <summary>
/// Order-Zustandsmaschine für GENAU EINE orderfähige Instanz. Rein (keine ATAS-Typen, Zeit wird übergeben) und damit testbar.
/// Trennt Signal (Br0Signal), Ausführungsabsicht (Kommandos) und Fill (ATAS-Demo-Fill aus OnFill). Ein schlechterer Demo-Fill wird nie durch den Modellpreis ersetzt:
/// Ziel und Journal rechnen ab dem TATSÄCHLICHEN Durchschnittsfill. Schutz (Stop + Ziel, OCO) immer in Höhe der gefüllten Menge.
/// </summary>
public sealed class DemoOrderController
{
    public const string TagPrefix = "FOB:";
    public static readonly TimeSpan MaxSignalAge = TimeSpan.FromSeconds(90);
    public static readonly TimeSpan PositionMismatchGrace = TimeSpan.FromSeconds(5);

    private sealed class Trade
    {
        public required Br0Signal S;
        public required DateTimeOffset CloseOut;
        public string ETag => TagPrefix + S.Id + ":E";
        public string? StopTagOverride, TargetTagOverride;
        public string STag => StopTagOverride ?? TagPrefix + S.Id + ":S";
        public string TTag => TargetTagOverride ?? TagPrefix + S.Id + ":T";
        public string XTag => TagPrefix + S.Id + ":X";
        /// <summary>Korrektur einer Überfüllung (Stop UND Ziel gefüllt, z. B. ohne serverseitiges OCO): Order in Einstiegsrichtung.</summary>
        public string RTag => TagPrefix + S.Id + ":R";
        public string? HaltAfter;
        public string Oco => "FOB-" + S.Id;
        public int Filled; public decimal Notional; public int Exited;
        public bool EntryDone; public bool ProtPlaced; public int ProtQty; public decimal Target;
        public string? CloseReason;
        public readonly HashSet<string> Active = new(StringComparer.Ordinal);
        public readonly HashSet<string> CancelRequested = new(StringComparer.Ordinal);
        public decimal Avg => Filled == 0 ? 0 : Notional / Filled;
        public int Remaining => Filled - Exited;
        public int Sign => S.Long ? 1 : -1;
    }

    private readonly decimal _tick;
    private readonly int _qty;
    private readonly Func<string, string, bool> _claim;
    private readonly Action<DemoEvent> _log;
    private readonly Action<OpenPositionRecord?> _persist;
    private readonly string _simId, _contract, _runId;
    private readonly Br0DayGate _day = new();
    private Trade? _t;
    private DateTimeOffset? _mismatchSince;

    public DemoOrderController(decimal tick, int qty, string simulatorId, string contract, string runId,
        Func<string, string, bool> claim, Action<DemoEvent> log, Action<OpenPositionRecord?> persist)
    {
        _tick = tick; _qty = qty; _simId = simulatorId; _contract = contract; _runId = runId; _claim = claim; _log = log; _persist = persist;
    }

    public DemoPhase Phase { get; private set; } = DemoPhase.Flat;
    public string? HaltReason { get; private set; }
    /// <summary>Eigene erwartete Nettoposition (Summe eigener ATAS-Demo-Fills, Long positiv).</summary>
    public int ExpectedNet { get; private set; }
    public string? CurrentSignalId => _t?.S.Id;
    public bool IsOwnTag(string? tag) => tag is not null && tag.StartsWith(TagPrefix, StringComparison.Ordinal);
    public IReadOnlyCollection<string> ActiveOwnTags => _t?.Active ?? (IReadOnlyCollection<string>)Array.Empty<string>();
    public (bool Long, int Qty, decimal Avg, decimal Stop, decimal Target)? Position =>
        _t is { Remaining: > 0 } t ? (t.S.Long, t.Remaining, t.Avg, Br0Core.RoundToTick(t.S.Stop, _tick), t.Target) : null;

    private static string Iso(DateTimeOffset t) => DemoJson.Iso(t);
    private static string Px(decimal d) => d.ToString("0.00", CultureInfo.InvariantCulture);
    private DemoEvent Ev(string type, DateTimeOffset now, Br0Signal? s = null) =>
        new() { T = Iso(now), Type = type, Sig = s?.Id, Kind = s?.Kind, Session = s?.Session, Day = s?.Day, Side = s is null ? null : s.Long ? "Long" : "Short" };

    /// <summary>Neues Signal (genau am Kerzenschluss entschieden). Liefert Kommandos (leer = nicht gehandelt; Grund steht im Journal).</summary>
    public IReadOnlyList<DemoCmd> OnSignal(Br0Signal s, DateTimeOffset now, DateTimeOffset closeOut, DemoGateResult gate, decimal? bid, decimal? ask)
    {
        _log(Ev("signal", now, s) with { Mt = Iso(s.DecidedAt), Ref = s.RefPrice, Stop = s.Stop, Text = s.Reason });
        var why = new List<string>();
        if (Phase == DemoPhase.Halted) why.Add("Bot gesperrt: " + HaltReason);
        else if (Phase != DemoPhase.Flat) why.Add("Position oder Order offen – Signal verfällt (nicht nachgeholt)");
        why.AddRange(gate.Blockers);
        var age = now - s.DecidedAt;
        if (age > MaxSignalAge) why.Add($"Signal zu alt ({age.TotalSeconds:0} s nach Kerzenschluss) – nie nachträglich senden");
        if (age < TimeSpan.Zero) why.Add("Signalzeit liegt in der Zukunft – Uhr/Datenquelle prüfen");
        var dayBlock = _day.Block(s, now, closeOut);
        if (dayBlock is not null) why.Add(dayBlock);
        decimal expected = (s.Long ? ask : bid) ?? s.RefPrice;
        if (!Br0Core.StopOnLossSide(s.Long, expected, s.Stop, _tick)) why.Add($"Stop {Px(s.Stop)} liegt nicht auf der Verlustseite des erwarteten Einstiegs {Px(expected)}");
        if (why.Count == 0 && !_claim(s.Id, $"{Iso(now)} {_runId} {_simId}")) why.Add("Signal-Id bereits beansprucht (anderer Chart oder früherer Lauf) – nie doppelt senden");
        if (why.Count > 0)
        {
            _log(Ev("signal-blocked", now, s) with { Blockers = why.ToArray(), Reason = why[0] });
            return Array.Empty<DemoCmd>();
        }
        _t = new Trade { S = s, CloseOut = closeOut };
        _t.Active.Add(_t.ETag);
        Phase = DemoPhase.EntryPending;
        _log(Ev("entry-send", now, s) with { Tag = _t.ETag, Qty = _qty, Ref = s.RefPrice, Stop = s.Stop, Text = $"Market {(s.Long ? "Kauf" : "Verkauf")} {_qty} – erwartet um {Px(expected)}" });
        return new DemoCmd[] { new PlaceMarket(_t.ETag, s.Long, _qty, "Einstieg " + s.Kind) };
    }

    public void OnAccepted(string tag, DateTimeOffset now)
    {
        if (_t is null || !_t.Active.Contains(tag)) return;
        _log(Ev("order-ack", now, _t.S) with { Tag = tag, Text = "ATAS hat die Order angenommen" });
    }

    public IReadOnlyList<DemoCmd> OnRejected(string tag, DateTimeOffset now, string? message)
    {
        if (_t is null || !_t.Active.Remove(tag)) return Array.Empty<DemoCmd>();
        var t = _t;
        _log(Ev("order-reject", now, t.S) with { Tag = tag, Reason = message ?? "ohne Begründung" });
        if (tag == t.ETag)
        {
            t.EntryDone = true;
            if (t.Filled == 0) { Finish(now, "Einstieg abgelehnt – kein Trade"); return Array.Empty<DemoCmd>(); }
            return Array.Empty<DemoCmd>();
        }
        if (tag == t.XTag) { Halt(now, "Glattstellen abgelehnt – bitte in ATAS manuell prüfen"); return Array.Empty<DemoCmd>(); }
        // Schutzorder abgelehnt → ohne Schutz kein offenes Risiko: eigene Position glattstellen und sperren.
        // Sperre VOR CloseAll vormerken: HaltReason allein hielt nicht – Finish() setzte danach wieder Flat und der nächste Einstieg wäre erlaubt gewesen.
        t.HaltAfter ??= "Schutzorder abgelehnt – erst nach Abgleich in ATAS wieder freigeben";
        var cmds = CloseAll(now, "Schutzorder abgelehnt – eigene Position glattgestellt");
        return cmds;
    }

    public IReadOnlyList<DemoCmd> OnCanceled(string tag, DateTimeOffset now)
    {
        if (_t is null || !_t.Active.Remove(tag)) return Array.Empty<DemoCmd>();
        var t = _t;
        bool ours = t.CancelRequested.Remove(tag);
        _log(Ev("order-cancel", now, t.S) with { Tag = tag, Text = ours ? "vom Bot storniert" : "außerhalb des Bots storniert" });
        if (tag == t.ETag)
        {
            t.EntryDone = true;
            if (t.Filled == 0) Finish(now, "Einstieg storniert ohne Fill – kein Trade");
            return Array.Empty<DemoCmd>();
        }
        if (!ours && (tag == t.STag || tag == t.TTag) && t.Remaining > 0 && Phase != DemoPhase.Closing)
        {
            t.HaltAfter ??= "Schutz wurde außerhalb des Bots entfernt – erst nach Abgleich in ATAS wieder freigeben";   // wie oben
            var cmds = CloseAll(now, "Schutzorder außerhalb des Bots entfernt – eigene Position glattgestellt");
            return cmds;
        }
        if (Phase == DemoPhase.Closing && t.Remaining == 0 && t.Active.Count == 0) Finish(now, t.CloseReason ?? "geschlossen");
        return Array.Empty<DemoCmd>();
    }

    /// <summary>Eigene Ausführung (ATAS-Demo-Fill). fee/feeSource so, wie ATAS sie meldet (null = nicht gemeldet).</summary>
    public IReadOnlyList<DemoCmd> OnFill(string tag, int qty, decimal price, DateTimeOffset at, DateTimeOffset now, decimal? fee, string feeSource, bool orderDone)
    {
        if (_t is null || qty <= 0) return Array.Empty<DemoCmd>();
        var t = _t;
        var cmds = new List<DemoCmd>();
        if (tag == t.ETag)
        {
            bool first = t.Filled == 0;
            t.Filled += qty; t.Notional += qty * price; ExpectedNet += t.Sign * qty;
            if (orderDone || t.Filled >= _qty) { t.EntryDone = true; t.Active.Remove(tag); }
            if (first) _day.Entered(t.S);
            _log(Ev("fill", now, t.S) with { Mt = Iso(at), Tag = tag, FillKind = FillKinds.AtasDemo, Qty = qty, Px = price, Fee = fee, FeeSource = feeSource, Text = $"Einstieg gefüllt {t.Filled}/{_qty}, Durchschnitt {Px(t.Avg)}" });
            if (Phase == DemoPhase.Closing) { cmds.AddRange(FlattenRemaining(now)); return cmds; }
            if (!Br0Core.StopOnLossSide(t.S.Long, t.Avg, t.S.Stop, _tick))
                return CloseAll(now, $"Stop {Px(t.S.Stop)} nach dem Fill {Px(t.Avg)} nicht auf der Verlustseite – sofort glattgestellt");
            cmds.AddRange(EnsureProtection(now));
            if (t.EntryDone) Phase = DemoPhase.Open;
            Persist();
            return cmds;
        }
        if (tag == t.RTag)
        {
            t.Exited -= qty; ExpectedNet += t.Sign * qty;
            if (orderDone || t.Remaining >= 0) t.Active.Remove(tag);
            _log(Ev("fill", now, t.S) with { Mt = Iso(at), Tag = tag, FillKind = FillKinds.AtasDemo, Qty = qty, Px = price, Fee = fee, FeeSource = feeSource, Text = $"Überfüllung korrigiert ({qty})" });
            if (t.Remaining == 0 && t.Active.Count == 0) Finish(now, t.CloseReason ?? "geschlossen");
            return cmds;
        }
        if (tag != t.STag && tag != t.TTag && tag != t.XTag) return cmds;
        t.Exited += qty; ExpectedNet -= t.Sign * qty;
        if (orderDone) t.Active.Remove(tag);
        string what = tag == t.STag ? "Stop" : tag == t.TTag ? "Ziel" : t.CloseReason ?? "Glattstellung";
        _log(Ev("fill", now, t.S) with { Mt = Iso(at), Tag = tag, FillKind = FillKinds.AtasDemo, Qty = qty, Px = price, Fee = fee, FeeSource = feeSource, Text = $"Ausstieg ({what}) {t.Exited}/{t.Filled}" });
        if (t.Remaining < 0)
        {
            // Mehr ausgestiegen als gefüllt (Stop UND Ziel gefüllt): eigene Gegenposition sofort schließen, danach sperren.
            int excess = -t.Remaining;
            t.CloseReason ??= what;
            t.HaltAfter = $"Überfüllung: Stop und Ziel beide ausgeführt ({excess} Kontrakt(e) zu viel) – korrigiert, bitte OCO in ATAS prüfen";
            Phase = DemoPhase.Closing;
            foreach (var other in new[] { t.STag, t.TTag, t.XTag }) if (t.Active.Contains(other) && t.CancelRequested.Add(other)) cmds.Add(new CancelOrder(other, "Überfüllung"));
            if (!t.Active.Contains(t.RTag)) { t.Active.Add(t.RTag); cmds.Add(new PlaceMarket(t.RTag, t.S.Long, excess, "Überfüllung korrigieren")); }
            _log(Ev("overfill", now, t.S) with { Qty = excess, Reason = t.HaltAfter });
            return cmds;
        }
        if (t.Remaining == 0)
        {
            t.CloseReason ??= what;
            foreach (var other in new[] { t.STag, t.TTag }) if (t.Active.Contains(other) && t.CancelRequested.Add(other)) cmds.Add(new CancelOrder(other, "Gegenseite nach Ausstieg"));
            if (t.Active.Count == 0 || cmds.Count > 0) { Phase = DemoPhase.Closing; if (t.Active.Count == 0) Finish(now, t.CloseReason); }
            return cmds;
        }
        // Teil-Ausstieg: Gegenseite auf Restmenge
        string? rest = tag == t.STag ? t.TTag : tag == t.TTag ? t.STag : null;
        if (rest is not null && t.Active.Contains(rest))
        {
            cmds.Add(new ModifyOrder(rest, t.Remaining, rest == t.STag ? Br0Core.RoundToTick(t.S.Stop, _tick) : t.Target, "Restmenge nach Teil-Ausstieg"));
            t.ProtQty = t.Remaining;
            _log(Ev("protect-change", now, t.S) with { Tag = rest, Qty = t.Remaining, Text = "Schutz auf Restmenge angepasst" });
        }
        Persist();
        return cmds;
    }

    /// <summary>Uhr: Close-out prüfen (Wanduhr ≥ Close-out der Session → stornieren und glattstellen).</summary>
    public IReadOnlyList<DemoCmd> OnClock(DateTimeOffset now)
    {
        if (_t is null || Phase is DemoPhase.Closing or DemoPhase.Flat) return Array.Empty<DemoCmd>();
        if (now >= _t.CloseOut && (_t.Remaining > 0 || _t.Active.Count > 0)) return CloseAll(now, "Close-out");
        return Array.Empty<DemoCmd>();
    }

    /// <summary>Gemeldete Nettoposition (Instrument + Portfolio). Weicht sie länger als die Karenz von den eigenen Fills ab → Sperre, nichts anfassen.</summary>
    public void OnReportedPosition(int net, DateTimeOffset now)
    {
        if (net == ExpectedNet) { _mismatchSince = null; return; }
        _mismatchSince ??= now;
        if (now - _mismatchSince.Value >= PositionMismatchGrace && Phase != DemoPhase.Halted)
            Halt(now, $"Gemeldete Position {net} weicht von eigenen Demo-Fills {ExpectedNet} ab – fremde Position? Keine neuen Einstiege, fremde Position wird nicht angefasst");
    }

    /// <summary>Aktion „Eigene Demo-Orders stornieren und eigene Demo-Position glattstellen“. Glattgestellt wird nur, wenn die gemeldete Position genau der eigenen entspricht.</summary>
    public IReadOnlyList<DemoCmd> FlattenOwn(DateTimeOffset now, int reportedNet)
    {
        _log(new DemoEvent { T = Iso(now), Type = "action", Text = "Eigene Demo-Orders stornieren und eigene Demo-Position glattstellen", Sig = _t?.S.Id });
        if (_t is null) return Array.Empty<DemoCmd>();
        var t = _t;
        if (t.Remaining > 0 && reportedNet != ExpectedNet)
        {
            var c = new List<DemoCmd>();
            foreach (var tag in t.Active) if (t.CancelRequested.Add(tag)) c.Add(new CancelOrder(tag, "Nutzeraktion"));
            Halt(now, $"Gemeldete Position {reportedNet} ≠ eigene {ExpectedNet}: nur eigene Orders storniert, Position NICHT angefasst – bitte in ATAS prüfen");
            return c;
        }
        return CloseAll(now, "Nutzeraktion: eigene Demo-Position glattgestellt");
    }

    /// <summary>Nach Neustart: gespeicherte eigene Position gegen gemeldete Position und aktive eigene Orders abgleichen.</summary>
    public IReadOnlyList<DemoCmd> Restore(OpenPositionRecord? rec, int reportedNet, IReadOnlyCollection<string> activeOwnTags, int foreignActive, DateTimeOffset now)
    {
        if (rec is null)
        {
            if (reportedNet != 0) Halt(now, $"Beim Start liegt eine Position {reportedNet} ohne eigenes Journal vor – nicht raten, wem sie gehört. Bot steigt nicht ein.");
            else if (activeOwnTags.Count > 0) Halt(now, $"Beim Start sind {activeOwnTags.Count} Order(s) mit Bot-Kennung aktiv, aber keine eigene Position gespeichert – bitte in ATAS prüfen.");
            else _log(new DemoEvent { T = Iso(now), Type = "reconcile", Text = foreignActive > 0 ? $"Flach, {foreignActive} fremde Order(s) aktiv (werden nicht angefasst)" : "Flach, keine eigenen Orders – sauber" });
            return Array.Empty<DemoCmd>();
        }
        if (!string.Equals(rec.Contract, _contract, StringComparison.OrdinalIgnoreCase))
        {
            // Kontraktwechsel: die gespeicherte Bot-Position gehört zu einem anderen Kontrakt (z. B. MNQZ6, Chart jetzt MNQH7). Nie übernehmen, nie raten.
            Halt(now, $"Gespeicherte Bot-Position gehört zu {rec.Contract}, der Chart handelt {_contract} – nicht übernommen. In ATAS einen {rec.Contract}-Chart mit der Strategie öffnen " +
                      $"oder die {rec.Contract}-Position selbst prüfen/schließen; danach „Sperre nach Abgleich aufheben“.");
            return Array.Empty<DemoCmd>();
        }
        int expected = (rec.Long ? 1 : -1) * rec.Qty;
        var s = new Br0Signal(rec.SignalId, rec.Kind, rec.Session, rec.Day, rec.Long, DateTimeOffset.MinValue, rec.AvgFill, rec.Stop, "aus Journal wiederhergestellt");
        if (reportedNet == 0)
        {
            _log(Ev("exit", now, s) with { Reason = "Während der Abwesenheit geschlossen (Grund aus ATAS-Fills prüfen)", Text = "Abgleich nach Neustart: Position ist flach" });
            _persist(null);
            return activeOwnTags.Select(tag => (DemoCmd)new CancelOrder(tag, "Rest-Order nach Neustart ohne Position")).ToList();
        }
        if (reportedNet != expected)
        {
            Halt(now, $"Neustart: gespeicherte eigene Position {expected}, gemeldet {reportedNet} – nicht raten. Keine Einstiege, nichts angefasst.");
            return Array.Empty<DemoCmd>();
        }
        _t = new Trade { S = s, CloseOut = DateTimeOffset.Parse(rec.CloseOutUtc, CultureInfo.InvariantCulture), Filled = rec.Qty, Notional = rec.Qty * rec.AvgFill, EntryDone = true, Target = rec.Target };
        ExpectedNet = expected;
        _day.Entered(s);
        foreach (var tag in activeOwnTags) _t.Active.Add(tag);
        Phase = DemoPhase.Open;
        _log(Ev("reconcile", now, s) with { Qty = rec.Qty, Px = rec.AvgFill, Stop = rec.Stop, Target = rec.Target, Text = "Eigene Position nach Neustart übernommen" });
        if (!string.IsNullOrEmpty(rec.StopTag)) _t.StopTagOverride = rec.StopTag;
        if (!string.IsNullOrEmpty(rec.TargetTag)) _t.TargetTagOverride = rec.TargetTag;
        _t.ProtPlaced = _t.Active.Contains(_t.STag) && _t.Active.Contains(_t.TTag);
        _t.ProtQty = _t.ProtPlaced ? rec.Qty : 0;
        if (_t.ProtPlaced) return Array.Empty<DemoCmd>();
        // Schutz unvollständig: verbliebenen eigenen Schutz stornieren und vollständig neu setzen
        var cmds = new List<DemoCmd>();
        foreach (var tag in _t.Active.ToList()) if (_t.CancelRequested.Add(tag)) cmds.Add(new CancelOrder(tag, "unvollständiger Schutz nach Neustart"));
        _t.ProtPlaced = false;
        cmds.AddRange(EnsureProtection(now, fresh: true));
        return cmds;
    }

    /// <summary>Sperre aufheben (nur nach Abgleich: gemeldete Position = eigene, keine offenen eigenen Orders).</summary>
    public bool TryClearHalt(int reportedNet, DateTimeOffset now)
    {
        if (Phase != DemoPhase.Halted) return true;
        if (reportedNet != ExpectedNet || (_t?.Active.Count ?? 0) > 0) return false;
        Phase = _t is { Remaining: > 0 } ? DemoPhase.Open : DemoPhase.Flat;
        if (Phase == DemoPhase.Flat) _t = null;
        _log(new DemoEvent { T = Iso(now), Type = "unhalt", Text = "Sperre nach Abgleich aufgehoben (war: " + HaltReason + ")" });
        HaltReason = null;
        return true;
    }

    private IReadOnlyList<DemoCmd> EnsureProtection(DateTimeOffset now, bool fresh = false)
    {
        var t = _t!;
        decimal stop = Br0Core.RoundToTick(t.S.Stop, _tick);
        decimal target = Br0Core.Target(t.S.Long, t.Avg, t.S.Stop, _tick);
        int qty = t.Remaining;
        var cmds = new List<DemoCmd>();
        if (fresh) { t.StopTagOverride = TagPrefix + t.S.Id + ":S2"; t.TargetTagOverride = TagPrefix + t.S.Id + ":T2"; }
        string sTag = t.STag, tTag = t.TTag;
        if (!t.ProtPlaced)
        {
            cmds.Add(new PlaceStop(sTag, !t.S.Long, qty, stop, t.Oco, "Schutzstop"));
            cmds.Add(new PlaceLimit(tTag, !t.S.Long, qty, target, t.Oco, "Ziel 2 R ab tatsächlichem Fill"));
            t.Active.Add(sTag); t.Active.Add(tTag);
            t.ProtPlaced = true;
            _log(Ev("protect-send", now, t.S) with { Qty = qty, Stop = stop, Target = target, Px = t.Avg, Text = $"Stop {Px(stop)} + Ziel {Px(target)} (OCO {t.Oco}) für {qty} Kontrakt(e)" });
        }
        else if (qty != t.ProtQty || target != t.Target)
        {
            cmds.Add(new ModifyOrder(t.STag, qty, stop, "Schutz an gefüllte Menge"));
            cmds.Add(new ModifyOrder(t.TTag, qty, target, "Ziel ab neuem Durchschnittsfill"));
            _log(Ev("protect-change", now, t.S) with { Qty = qty, Stop = stop, Target = target, Px = t.Avg, Text = $"Schutz angepasst: {qty} Kontrakt(e), Ziel {Px(target)}" });
        }
        t.ProtQty = qty; t.Target = target;
        return cmds;
    }

    private IReadOnlyList<DemoCmd> CloseAll(DateTimeOffset now, string reason)
    {
        var t = _t!;
        t.CloseReason ??= reason;
        Phase = DemoPhase.Closing;
        var cmds = new List<DemoCmd>();
        foreach (var tag in t.Active.ToList()) if (t.CancelRequested.Add(tag)) cmds.Add(new CancelOrder(tag, reason));
        cmds.AddRange(FlattenRemaining(now));
        _log(Ev("closing", now, t.S) with { Reason = reason, Qty = t.Remaining });
        if (t.Remaining == 0 && cmds.Count == 0) Finish(now, reason);
        return cmds;
    }

    private IEnumerable<DemoCmd> FlattenRemaining(DateTimeOffset now)
    {
        var t = _t!;
        if (t.Remaining <= 0 || t.Active.Contains(t.XTag)) yield break;
        t.Active.Add(t.XTag);
        yield return new PlaceMarket(t.XTag, !t.S.Long, t.Remaining, "Glattstellen: " + t.CloseReason);
    }

    private void Finish(DateTimeOffset now, string reason)
    {
        var t = _t!;
        if (t.Filled > 0)
            _log(Ev("exit", now, t.S) with { Reason = reason, Qty = t.Filled, Px = t.Avg, Target = t.Target, Text = $"Trade beendet: {reason}" });
        else
            _log(Ev("no-trade", now, t.S) with { Reason = reason });
        if (t.Filled > 0) _day.Flat();
        _t = null;
        _persist(null);
        if (t.HaltAfter is not null) { Halt(now, t.HaltAfter); return; }
        if (Phase != DemoPhase.Halted) Phase = DemoPhase.Flat;
    }

    private void Halt(DateTimeOffset now, string reason)
    {
        Phase = DemoPhase.Halted;
        HaltReason = reason;
        _log(new DemoEvent { T = Iso(now), Type = "halt", Reason = reason, Sig = _t?.S.Id });
    }

    private void Persist()
    {
        var t = _t;
        if (t is null || t.Remaining <= 0) return;
        _persist(new OpenPositionRecord(t.S.Id, t.S.Kind, t.S.Session, t.S.Day, t.S.Long, t.Remaining, t.Avg, Br0Core.RoundToTick(t.S.Stop, _tick), t.Target,
            Iso(t.CloseOut), _simId, _contract, t.ETag, t.STag, t.TTag, _runId));
    }
}
