using TradingBot.Application.Strategies.Research;
using System.Security.Cryptography;
using System.Text;

namespace TradingBot.AtasDemo;

/// <summary>
/// Was der ATAS-Adapter über Konto und Verbindung WIRKLICH aus der Plattform liest – keine Namensheuristik („Demo“/„Sim“ im Kontonamen zählt nie).
/// AccountKind = Portfolio.AccountKind als Text (ATAS-Enum Unknown|Live|Demo|Prop|Simulator, null = nicht gemeldet).
/// </summary>
public sealed record SimulatorFacts(
    string? AccountKind,
    bool IsRealAccount,
    bool IsReplay,
    string? PortfolioId,
    bool Connected,
    bool SupportsStopOrders,
    bool SupportsServerOco);

/// <summary>Ergebnis des Gates. SimulatorId = gehashte Portfolio-Kennung (Journal enthält keine Kontonummer).</summary>
public sealed record DemoGateResult(bool OrdersAllowed, IReadOnlyList<string> Blockers, string SimulatorId);

/// <summary>
/// Zwei-Faktor-Freigabe für Orders: (1) ATAS meldet positiv ein Simulator-Konto (AccountKind == Simulator, kein Echtgeldkonto, keine Wiedergabe) UND
/// (2) genau dieses Portfolio wurde vom Nutzer als Sim-Portfolio freigegeben (exakte Kennung). Dazu: scharf geschaltet, Echtzeit, verbunden, Stop-Orders möglich,
/// Position eindeutig, keine fremden aktiven Orders. Alles andere blockiert – fail-closed.
/// </summary>
public static class DemoGate
{
    public const string SimulatorKind = "Simulator";

    public static string SimulatorId(string? portfolioId) =>
        string.IsNullOrEmpty(portfolioId) ? "unbekannt" : "sim-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(portfolioId)))[..10].ToLowerInvariant();

    /// <summary>Nur die Konto-/Anbieterprüfung (Voraussetzung für das Scharfschalten).</summary>
    public static List<string> AccountBlockers(SimulatorFacts f, string? approvedPortfolioId)
    {
        var b = new List<string>();
        if (f.AccountKind != SimulatorKind)
            b.Add($"ATAS meldet für dieses Portfolio kein Simulator-Konto (Kontoart: {f.AccountKind ?? "nicht gemeldet"}) – keine Orders");
        if (f.IsRealAccount) b.Add("ATAS kennzeichnet das Portfolio als Echtgeldkonto – keine Orders");
        if (f.IsReplay) b.Add("Market Replay / Wiedergabe – aus Wiedergabe werden nie Orders gesendet");
        if (string.IsNullOrWhiteSpace(approvedPortfolioId)) b.Add("Kein Sim-Portfolio freigegeben (Einstellung „Freigegebenes Sim-Portfolio“ leer)");
        else if (!string.Equals(f.PortfolioId, approvedPortfolioId, StringComparison.Ordinal)) b.Add("Gewähltes Portfolio ist nicht das freigegebene Sim-Portfolio");
        return b;
    }

    public static DemoGateResult Evaluate(SimulatorFacts f, string? approvedPortfolioId, bool armed, bool realtime, bool positionClear, int foreignActiveOrders,
        IReadOnlyList<string>? chartBlockers = null)
    {
        var b = new List<string>();
        if (chartBlockers is not null) b.AddRange(chartBlockers);
        if (!armed) b.Add("Nicht scharf geschaltet (Standard nach Installation, Neustart und Kontowechsel)");
        b.AddRange(AccountBlockers(f, approvedPortfolioId));
        if (!f.Connected) b.Add("Verbindung getrennt – keine neuen Einstiege bis zum Abgleich nach Wiederverbindung");
        if (!realtime) b.Add("Keine Echtzeitdaten (Historie, Warm-up oder Feed steht) – aus Historie werden nie Orders gesendet");
        if (!f.SupportsStopOrders) b.Add("Connector meldet keine Stop-Orders – ohne Schutzstop kein Einstieg");
        if (!positionClear) b.Add("Position oder eigene Orders unklar – erst Abgleich, keine neuen Einstiege");
        if (foreignActiveOrders > 0) b.Add($"{foreignActiveOrders} fremde aktive Order(s) auf diesem Instrument/Portfolio – Bot fasst sie nicht an und steigt nicht ein");
        return new DemoGateResult(b.Count == 0, b, SimulatorId(f.PortfolioId));
    }
}

/// <summary>
/// Was der Adapter über Chart und Kontrakt liest. PhysicalTick = Security.TickSize (Kontrakt), ChartTick = InstrumentInfo.TickSize
/// (in ATAS die GRUPPIERTE Chart-Tickgröße: MNQ Scale 1 = 0,25, Scale 2 = 0,50, Scale 4 = 1,00). ChartType/TimeFrame = IChart.ChartType/TimeFrame
/// (beobachtet: „TimeFrame“ / „M1“).
/// </summary>
public sealed record ChartFacts(string? Instrument, string? SecurityCode, decimal PhysicalTick, decimal PhysicalTickCost, decimal ChartTick, string? ChartType, string? TimeFrame);

/// <summary>Erwarteter Kontrakt aus config/instruments (Symbol-Wurzel, Tickgröße, Tickwert) und der CME-Rollkalender (cme-equity-rolls.json).
/// Ohne Kalender: Sperre (fail-closed).</summary>
public sealed record InstrumentSpec(string Symbol, decimal TickSize, decimal TickValue, TradingBot.TickStore.RollCalendar? Rolls = null);

/// <summary>
/// Chart-Sperre (fail-closed): B/R0 rechnet POC, Footprint, Stop und Ziel in der PHYSISCHEN Tickgröße (Forschung: Rohauflösung 0,25).
/// Ein gruppierter Chart (Scale ≠ 1) liefert zusammengefasste Preiszeilen und abgerundete Kerzenpreise → anderes POC-Raster, andere Stops.
/// Deshalb: nur das konfigurierte Instrument, nur 1-Minuten-Zeitchart, nur Chart-Tick = physischer Tick.
/// </summary>
public static class ChartGate
{
    /// <param name="now">Für die Kontraktprüfung (Front-Monat am CME-Handelstag). null = jetzt.</param>
    public static List<string> Blockers(ChartFacts f, InstrumentSpec? spec, DateTimeOffset? now = null)
    {
        var b = new List<string>();
        if (spec is null) { b.Add("Instrument-Konfiguration fehlt (FOB-Demo-lib\\config\\instrument.json) – neu installieren"); return b; }
        string code = f.SecurityCode ?? f.Instrument ?? "";
        string inst = f.Instrument ?? f.SecurityCode ?? "";
        bool rootOk = code.StartsWith(spec.Symbol, StringComparison.OrdinalIgnoreCase) || inst.StartsWith(spec.Symbol, StringComparison.OrdinalIgnoreCase);
        if (!rootOk) b.Add($"Falsches Instrument: Chart zeigt „{(code.Length > 0 ? code : "unbekannt")}“, erlaubt ist nur {spec.Symbol}");
        else if (ContractProblem(f, spec, now ?? DateTimeOffset.UtcNow) is { } cp) b.Add(cp);
        if (f.PhysicalTick <= 0) b.Add("Physische Tickgröße des Kontrakts nicht lesbar – keine Orders");
        else if (f.PhysicalTick != spec.TickSize) b.Add($"Kontrakt-Tickgröße {f.PhysicalTick.ToString(System.Globalization.CultureInfo.InvariantCulture)} ≠ {spec.TickSize.ToString(System.Globalization.CultureInfo.InvariantCulture)} laut Konfiguration – falsches Instrument");
        if (f.PhysicalTickCost > 0 && f.PhysicalTickCost != spec.TickValue)
            b.Add($"Tickwert {f.PhysicalTickCost.ToString(System.Globalization.CultureInfo.InvariantCulture)} USD ≠ {spec.TickValue.ToString(System.Globalization.CultureInfo.InvariantCulture)} USD laut Konfiguration – falsches Instrument (z. B. NQ statt MNQ)");
        if (f.ChartTick <= 0) b.Add("Chart-Tickgröße nicht lesbar – keine Signale");
        else if (f.PhysicalTick > 0 && f.ChartTick != f.PhysicalTick)
        {
            decimal scale = f.ChartTick / f.PhysicalTick;
            b.Add($"Chart-Scale {scale.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} (Chart-Tick {f.ChartTick.ToString(System.Globalization.CultureInfo.InvariantCulture)} statt {f.PhysicalTick.ToString(System.Globalization.CultureInfo.InvariantCulture)}) – bitte Scale 1 einstellen; gruppierte Preise verfälschen POC, Stop und Ziel");
        }
        if (!string.Equals(f.ChartType, "TimeFrame", StringComparison.OrdinalIgnoreCase) || !string.Equals(f.TimeFrame, "M1", StringComparison.OrdinalIgnoreCase))
            b.Add($"Falscher Zeitrahmen: Chart „{(string.IsNullOrEmpty(f.ChartType) ? "?" : f.ChartType)} {(string.IsNullOrEmpty(f.TimeFrame) ? "?" : f.TimeFrame)}“ – B/R0 braucht einen 1-Minuten-Zeitchart (TimeFrame M1)");
        return b;
    }

    /// <summary>
    /// Kontraktwechsel (fail-closed): gehandelt wird Security.Code. Er muss ein Monatskontrakt sein (kein Endloskontrakt – dessen Verlauf ist über Rolls
    /// verkettet, das NY-Vortagsprofil könnte aus dem alten Kontrakt stammen) und am CME-Handelstag der Front-Kontrakt. Meldet ATAS zusätzlich einen
    /// Monatskontrakt als Instrument, muss er gleich sein.
    /// </summary>
    public static string? ContractProblem(ChartFacts f, InstrumentSpec spec, DateTimeOffset now)
    {
        var day = new TradingBot.TickStore.CmeCalendar().TradingDay(now.UtcDateTime);
        string? traded = !string.IsNullOrWhiteSpace(f.SecurityCode) ? f.SecurityCode : f.Instrument;
        if (TradingBot.TickStore.FuturesContract.Problem(traded, spec.Symbol, day, spec.Rolls) is { } p) return p;
        if (TradingBot.TickStore.FuturesContract.TryParse(f.Instrument, spec.Symbol, day, out var i) && TradingBot.TickStore.FuturesContract.TryParse(traded, spec.Symbol, day, out var t) && i.Code != t.Code)
            return $"Chart-Instrument {i.Code} ≠ Order-Kontrakt {t.Code} – Chart neu öffnen";
        return null;
    }

    /// <summary>Front-Kontrakt laut CME-Rollkalender am aktuellen CME-Handelstag, oder null (kein Kalender / Kalender zu Ende).</summary>
    public static string? FrontContract(InstrumentSpec? spec, DateTimeOffset now) =>
        spec?.Rolls?.Front(spec.Symbol, new TradingBot.TickStore.CmeCalendar().TradingDay(now.UtcDateTime))?.Code;

    /// <summary>Gehandelter Monatskontrakt (z. B. „MNQH7“) oder null.</summary>
    public static string? TradedContract(ChartFacts? f, InstrumentSpec? spec, DateTimeOffset now)
    {
        if (f is null || spec is null) return null;
        var day = new TradingBot.TickStore.CmeCalendar().TradingDay(now.UtcDateTime);
        string? traded = !string.IsNullOrWhiteSpace(f.SecurityCode) ? f.SecurityCode : f.Instrument;
        return TradingBot.TickStore.FuturesContract.TryParse(traded, spec.Symbol, day, out var c) ? c.Code : null;
    }
}

/// <summary>
/// Scharfschaltung: nach jedem Start, Neustart und Portfoliowechsel AUS. Scharf nur, wenn die Konto-/Anbieterprüfung ohne Blocker ist; wechselt das Portfolio,
/// fällt sie sofort ab. Der Nutzer schaltet in ATAS per Einstellung („Neue Einstiege erlauben“) – nie automatisch.
/// </summary>
public sealed class DemoArming
{
    private string? _armedFor;
    public bool Armed => _armedFor is not null;
    public string? LastRefusal { get; private set; }

    public bool TryArm(SimulatorFacts f, string? approvedPortfolioId)
    {
        var b = DemoGate.AccountBlockers(f, approvedPortfolioId);
        if (b.Count > 0) { _armedFor = null; LastRefusal = string.Join("; ", b); return false; }
        _armedFor = f.PortfolioId; LastRefusal = null; return true;
    }

    public void Disarm(string why) { _armedFor = null; LastRefusal = why; }

    /// <summary>Jedes Mal mit dem aktuell gewählten Portfolio aufrufen: anderes Portfolio → AUS.</summary>
    public void Observe(string? portfolioId)
    {
        if (_armedFor is not null && !string.Equals(_armedFor, portfolioId, StringComparison.Ordinal)) Disarm("Portfolio gewechselt – Scharfschaltung zurückgesetzt");
    }
}

/// <summary>Anschlüsse des technischen Tests an den Adapter (ATAS). Im Test durch Attrappen ersetzt.</summary>
public sealed class DemoTechPorts
{
    public required Func<bool> CoreReady { get; init; }
    public required Func<DemoPhase> Phase { get; init; }
    public required Func<bool> IsArmed { get; init; }
    public required Action Arm { get; init; }
    public required Func<DemoGateResult> Gate { get; init; }
    public required Func<decimal?> Ask { get; init; }
    public required Func<decimal?> Bid { get; init; }
    public required Func<decimal> Tick { get; init; }
    public required Func<string> Day { get; init; }
    public required Func<DateTimeOffset> Now { get; init; }
    /// <summary>Controller.OnSignal(Signal, jetzt, Close-out, Gate, Bid, Ask).</summary>
    public required Func<Br0Signal, DateTimeOffset, DateTimeOffset, DemoGateResult, decimal?, decimal?, IReadOnlyList<DemoCmd>> Signal { get; init; }
    public required Action<IReadOnlyList<DemoCmd>> Exec { get; init; }
    /// <summary>NUR entschärfen (keine neuen Einstiege). Storniert nichts – Schutzorders einer offenen Position bleiben.</summary>
    public required Action<string> Disarm { get; init; }
    public required Action<string, string> Log { get; init; }
}

/// <summary>
/// Technischer Simulator-Test (Kette Signal → Order → Fill → Stop/Ziel → Ausstieg), Art „TECH-TEST“, zählt nie zu B/R0.
/// Sicherheitsregel: Nach JEDEM beendeten oder abgelehnten Test ist die Strategie entschärft – auch wenn sie vorher scharf war.
/// <list type="bullet">
/// <item><see cref="Run"/>: jeder Abbruch (Kern nicht bereit, Position offen, Scharfschalten abgelehnt, Gate gesperrt, kein Kurs, Ablehnung,
/// Ausnahme) entschärft zentral im finally.</item>
/// <item><see cref="EndNow"/>: läuft der Test, meldet es GENAU EINMAL sein Ende – flach, gesperrt oder nach <see cref="MaxDuration"/> (Zeitgrenze).</item>
/// </list>
/// Entschärfen storniert nie Orders: eine offene Test-Position behält Stop und Ziel; Close-out und Schutz übernimmt weiter der Order-Controller.
/// </summary>
public sealed class DemoTechGuard
{
    public const string Kind = "TECH-TEST";
    public static readonly TimeSpan CloseOutAfter = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan MaxDuration = TimeSpan.FromMinutes(15);   // Close-out 10 min + Reserve für Storno/Glattstellung
    public const int StopTicks = 40;

    public bool Running { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }

    public string Run(DemoTechPorts p)
    {
        string why = "abgebrochen";
        bool started = false;
        try
        {
            if (Running) return why = "läuft bereits – erneute Auslösung abgelehnt";
            if (!p.CoreReady()) return why = "Kern nicht bereit";
            if (p.Phase() != DemoPhase.Flat) return why = "Position oder Order offen";
            if (!p.IsArmed()) p.Arm();   // gleiche Konto-/Simulatorprüfung wie „scharf schalten“
            if (!p.IsArmed()) return why = "Scharfschalten für den Test abgelehnt (siehe arm-refused)";
            var g = p.Gate();
            if (!g.OrdersAllowed) return why = "Order-Gate gesperrt: " + string.Join("; ", g.Blockers);
            decimal? ask = p.Ask(), bid = p.Bid();
            if (ask is not > 0) return why = "kein Briefkurs (Ask) vom Simulator";
            var now = p.Now();
            decimal tick = p.Tick();
            var s = new Br0Signal("TECH-" + now.UtcDateTime.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture), Kind, "Technischer Test", p.Day(), true, now,
                ask.Value, Br0Core.RoundToTick(ask.Value - StopTicks * tick, tick), "Technischer Simulator-Test auf Nutzeraktion – kein B/R0-Signal, zählt nicht");
            p.Log("tech-test", $"Technischer Test gestartet: {s.Id} (wird im Dashboard getrennt geführt, nie in der Statistik)");
            p.Exec(p.Signal(s, now, now + CloseOutAfter, g, bid, ask));
            started = p.Phase() != DemoPhase.Flat;
            if (started) { Running = true; StartedAt = now; return why = "läuft"; }
            return why = "Test-Einstieg abgelehnt";
        }
        catch (Exception ex) { why = "Ausnahme: " + ex.Message; return why; }
        finally
        {
            if (!started)
            {
                if (why != "läuft bereits – erneute Auslösung abgelehnt") { Running = false; StartedAt = null; }
                p.Log("tech-test-refused", why);
                p.Disarm("Technischer Test nicht gestartet: " + why);
            }
        }
    }

    /// <summary>Grund, wenn der laufende Test JETZT endet (genau einmal), sonst null.</summary>
    public string? EndNow(DemoPhase phase, DateTimeOffset now)
    {
        if (!Running) return null;
        string? r = phase == DemoPhase.Flat ? "beendet" : phase == DemoPhase.Halted ? "beendet mit Sperre"
            : StartedAt is { } t && now - t > MaxDuration ? $"Zeitgrenze {MaxDuration.TotalMinutes:0} min überschritten (Position/Schutz bleiben unverändert beim Order-Controller)" : null;
        if (r is not null) { Running = false; StartedAt = null; }
        return r;
    }

    public void Reset() { Running = false; StartedAt = null; }
}
