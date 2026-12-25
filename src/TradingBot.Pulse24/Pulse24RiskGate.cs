using System.Text.Json;

namespace TradingBot.Pulse24;

/// <summary>
/// Tageszähler je CME-Handelstag. Persistierbar (JSON), damit Einstiegslimit, Verlustgrenze und Pause nach Verlust einen Neustart überleben.
/// </summary>
public sealed class Pulse24DailyLedger
{
    public DateOnly TradingDay { get; set; }
    public int Entries { get; set; }
    public double RealizedNetUsd { get; set; }
    public DateTime? PauseUntilUtc { get; set; }
    public Dictionary<string, DateTime> LastExitByFamilyDirection { get; set; } = new();

    public string ToJson() => JsonSerializer.Serialize(this);
    public static Pulse24DailyLedger FromJson(string json) => JsonSerializer.Deserialize<Pulse24DailyLedger>(json) ?? new Pulse24DailyLedger();

    public void Save(string path)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, ToJson());
        File.Move(tmp, path, overwrite: true);
    }

    public static Pulse24DailyLedger LoadOrNew(string path) => File.Exists(path) ? FromJson(File.ReadAllText(path)) : new Pulse24DailyLedger();
}

public sealed record GateDecision(bool Approved, string Reason);

/// <summary>
/// Fail-closed Risiko-Gate für PULSE 24 (entscheidet nur, keine Execution-Referenz). Prüft Kalender, Handelsschluss, Tageslimit,
/// Tagesverlustgrenze, Pause nach Verlust, Wiedereinstieg in dieselbe Familie/Richtung und „max. 1 Position“.
/// </summary>
public sealed class Pulse24RiskGate
{
    private readonly CmeEquityCalendar _cal;
    private readonly Pulse24Risk _risk;
    private readonly Pulse24Costs _costs;
    public Pulse24DailyLedger Ledger { get; private set; }

    public Pulse24RiskGate(CmeEquityCalendar cal, Pulse24Risk risk, Pulse24Costs costs, Pulse24DailyLedger? ledger = null)
    {
        _cal = cal; _risk = risk; _costs = costs; Ledger = ledger ?? new Pulse24DailyLedger();
    }

    private void Roll(DateOnly day)
    {
        if (Ledger.TradingDay == day) return;
        Ledger = new Pulse24DailyLedger { TradingDay = day };
    }

    public GateDecision Check(Pulse24Family family, int direction, DateTime fillUtc, bool positionOpen)
    {
        if (positionOpen) return new(false, "max. 1 Position: Position offen");
        if (!_cal.IsOpen(fillUtc)) return new(false, "Markt geschlossen (CME-Kalender)");
        var minutesToClose = (_cal.NextCloseUtc(fillUtc) - fillUtc).TotalMinutes;
        if (minutesToClose < _risk.NoNewEntriesBeforeCloseMinutes) return new(false, $"keine neuen Einstiege {_risk.NoNewEntriesBeforeCloseMinutes} min vor Handelsschluss");
        Roll(_cal.TradingDay(fillUtc));
        if (Ledger.Entries >= _risk.MaxEntriesPerTradingDay) return new(false, $"Tageslimit {_risk.MaxEntriesPerTradingDay} Einstiege erreicht");
        if (Ledger.RealizedNetUsd <= -_risk.DailyLossLimitTicks * _costs.TickValue) return new(false, "Tagesverlustgrenze erreicht");
        if (Ledger.PauseUntilUtc is { } p && fillUtc < p) return new(false, $"Pause nach Verlust bis {p:HH:mm} UTC");
        if (Ledger.LastExitByFamilyDirection.TryGetValue(Key(family, direction), out var last)
            && (fillUtc - last).TotalMinutes < _risk.ReentrySameFamilyDirectionBars)
            return new(false, "Wiedereinstieg in dieselbe Familie/Richtung zu früh (verbrauchte Formation)");
        return new(true, "freigegeben");
    }

    public void OnEntry(DateTime fillUtc) { Roll(_cal.TradingDay(fillUtc)); Ledger.Entries++; }

    public void OnExit(Pulse24Family family, int direction, DateTime entryUtc, DateTime exitUtc, double netUsd)
    {
        Roll(_cal.TradingDay(entryUtc));
        Ledger.RealizedNetUsd += netUsd;
        if (netUsd < 0) Ledger.PauseUntilUtc = exitUtc.AddMinutes(_risk.PauseAfterLossMinutes);
        Ledger.LastExitByFamilyDirection[Key(family, direction)] = exitUtc;
    }

    private static string Key(Pulse24Family f, int d) => $"{f.Code()}:{(d > 0 ? "L" : "S")}";
}
