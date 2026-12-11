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

    public static DemoGateResult Evaluate(SimulatorFacts f, string? approvedPortfolioId, bool armed, bool realtime, bool positionClear, int foreignActiveOrders)
    {
        var b = new List<string>();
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
