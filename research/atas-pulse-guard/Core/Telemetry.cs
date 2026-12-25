using System.Globalization;

namespace PulseSim;

/// <summary>Eine geprüfte Bedingung (Schema strategy-telemetry/1, siehe docs/STRATEGY_TELEMETRY.md).
/// State: PASSED | FAILED | WAITING | UNKNOWN | NOT_APPLICABLE | EXPIRED | BLOCKED. Keine Wahrscheinlichkeiten, keine Scores.</summary>
public sealed record Cond(string Id, string Name, string State, string? Actual, string? Expected, string? Op, string? Unit,
    string Source, string? Reason, string? Next, bool Required, decimal? Price = null);

/// <summary>Zustand eines Setups je Richtung (aus dem Detektor, nur lesend).</summary>
public sealed record SideState(string Side, int Phase, string Label, string Next, decimal? Trigger, decimal? Invalidation);

/// <summary>
/// 1.1.0: Entscheidungs-Telemetrie für PULSE R5 Guard 125 – reine Funktion über Engine, Detektor und Tagesbuch.
/// Gleicher Code im ATAS-Adapter und in der Shadow-Rechnung des Backends. Beschreibt NUR die Regeln aus Anchor.cs / Guard.cs.
/// Orderflow-Zeichen (Absorption, Delta-Flip, Divergenz) sind KEINE Einstiegsbedingung und werden nur als Information geführt.
/// </summary>
static class PulseTelemetry
{
    public const string StrategyId = "pulse-r5-guard-125";
    public const string Source = "ATAS-Chart M1 (Footprint)";
    static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    static string P(decimal x) => x.ToString("#,0.00", De);

    internal static SideState Side(Detector? det, int side)
    {
        string name = side > 0 ? "Long" : "Short";
        if (det is null || det.Poc == 0) return new(name, -1, "nicht aktiv", "kein gültiger NY-POC oder M1-Lücke", null, null);
        var (phase, touch, reclaim, brk, test) = det.TrackOf(side);
        decimal poc = det.Poc / 4m;
        decimal zoneNear = side > 0 ? poc + .25m : poc - .25m;      // „upper“ der Studie (1 Tick über/unter dem POC)
        decimal lost = side > 0 ? poc - .25m : poc + .25m;          // Schluss jenseits = Setup verworfen
        Bar? B(int i) => i >= 0 && i < det.Bars.Count ? det.Bars[i] : null;
        decimal? Hi(int i) => B(i) is { } b ? (side > 0 ? b.H : b.L) / 4m : null;
        int n = det.Bars.Count - 1;
        return phase switch
        {
            0 => new(name, 0, "wartet auf Reaktion am POC",
                side > 0 ? $"A: Tief ≤ {P(zoneNear)} nach 3 Schlusskursen darüber (30 Min. kein Schluss unter {P(lost)}) · B: Schluss über {P(zoneNear)} nach Schluss unter {P(lost)} in den letzten 15 Min."
                         : $"A: Hoch ≥ {P(zoneNear)} nach 3 Schlusskursen darunter (30 Min. kein Schluss über {P(lost)}) · B: Schluss unter {P(zoneNear)} nach Schluss über {P(lost)} in den letzten 15 Min.", zoneNear, null),
            1 => new(name, 1, $"Kontakt in Minute {touch}",
                $"Schlusskurs {(side > 0 ? "über" : "unter")} {P(zoneNear)} bis Minute {touch + 2} (jetzt {n})", zoneNear, lost),
            2 => new(name, 2, $"zurückerobert in Minute {reclaim}",
                $"Schlusskurs {(side > 0 ? "über" : "unter")} {P(Hi(reclaim) ?? 0)} (Extrem der Rückeroberungskerze) bis Minute {reclaim + 5}", Hi(reclaim), lost),
            3 => new(name, 3, $"Durchbruch in Minute {brk}",
                $"Rücktest: {(side > 0 ? "Tief ≤" : "Hoch ≥")} {P(zoneNear)} bis Minute {brk + 10}", zoneNear, lost),
            4 => new(name, 4, $"Rücktest in Minute {test}",
                $"Schlusskurs {(side > 0 ? "über" : "unter")} {P(Hi(test) ?? 0)} (Extrem der Rücktestkerze) bis Minute {touch + 5}", Hi(test), lost),
            _ => new(name, phase, "unbekannt", "", null, null),
        };
    }

    /// <summary>Bedingungen zum Zeitpunkt <paramref name="now"/>. <paramref name="last"/> = letzter Trade-Preis (0 = unbekannt).
    /// <paramref name="armed"/>/<paramref name="gate"/> nur im ATAS-Adapter bekannt (Shadow: null).</summary>
    public static List<Cond> Conditions(Engine e, Risk book, decimal last, DateTimeOffset now, DateTimeOffset? lastTick, bool? armed, string? gate, string source = Source)
    {
        var l = new List<Cond>();
        // 1) Daten
        double age = lastTick is { } lt ? (now - lt).TotalSeconds : double.PositiveInfinity;
        l.Add(new("data.fresh", "Marktdaten aktuell", lastTick is null ? "UNKNOWN" : age <= 15 ? "PASSED" : "FAILED",
            lastTick is null ? "kein Trade" : $"{age:0.0} s", "≤ 15 s", "≤", "s", source, age <= 15 ? null : "Kein frischer Trade – keine Einstiege", null, true));
        // 2) Handelsfenster
        var (s, i, end) = Engine.Window(now);
        bool inWin = i >= 0 && i + 1 < end;
        l.Add(new("session.window", "Handelsfenster", inWin ? "PASSED" : "WAITING", i >= 0 ? $"{s} Minute {i}/{end}" : "außerhalb",
            "London 08:00–10:54 Ortszeit · NY 09:30–11:54 Ortszeit", "in", null, "Uhr (Europe/London, America/New_York)",
            inWin ? null : i >= 0 && i >= end - 1 ? "Close-out-Phase: keine neuen Einstiege" : "Kein Handelsfenster", inWin ? null : "Nächstes Fenster abwarten", true));
        // 3) NY-Vortagsprofil
        bool hasWin = e.WindowDay is not null;
        l.Add(new("profile.poc", "NY-Vortags-POC", !hasWin ? "UNKNOWN" : e.Poc > 0 ? "PASSED" : "FAILED", e.Poc > 0 ? P(e.Poc / 4m) : "fehlt",
            "150/150 NY-Minuten des Vortags", null, "Preis", source, e.PocReason, e.Poc > 0 ? null : "Ohne gültigen POC keine Einstiege in diesem Fenster", true, e.Poc > 0 ? e.Poc / 4m : null));
        // 4) Kerzenfolge
        var det = e.Detector;
        bool gap = hasWin && det is null && e.WindowIndex >= 0;
        l.Add(new("data.m1", "M1-Kerzen lückenlos", !hasWin || e.WindowIndex < 0 ? "NOT_APPLICABLE" : gap ? "FAILED" : "PASSED",
            det is null ? "-" : $"{det.Bars.Count} Kerzen", "jede Minute seit Fensterbeginn", null, "Kerzen", source,
            gap ? "Fehlende Minute – Fenster ohne Einstiege (nie nachgeholt)" : null, null, true));
        bool warm = det is not null && det.Bars.Count >= 6;
        l.Add(new("setup.warmup", "Vorlauf 5 Minuten", det is null ? "NOT_APPLICABLE" : warm ? "PASSED" : "WAITING", det is null ? "-" : $"{det.Bars.Count} Kerzen",
            "≥ 6", "≥", "Kerzen", source, null, warm ? null : "Erste Prüfung ab der 6. Minute", true));
        // 5) Abstand
        if (e.Poc > 0 && last > 0)
        {
            decimal ticks = (last - e.Poc / 4m) / .25m;
            l.Add(new("market.distance", "Abstand Markt → POC", "NOT_APPLICABLE", $"{ticks:+0;-0;0} Ticks ({P(last)})", null, null, "Ticks", "letzter Trade", null, null, false, e.Poc / 4m));
        }
        // 6) Setups je Richtung
        foreach (int side in new[] { 1, -1 })
        {
            var st = Side(det, side);
            string state = st.Phase < 0 ? "NOT_APPLICABLE" : st.Phase == 0 ? "WAITING" : "WAITING";
            l.Add(new(side > 0 ? "setup.long" : "setup.short", (side > 0 ? "Long" : "Short") + "-Setup", state, st.Label,
                "Reaktion (A) oder Durchbruch + Rücktest (B) mit Schlusskurs-Bestätigung", null, null, source, null, st.Next, true, st.Trigger));
        }
        // 7) Risiko / Tagesbuch
        var day = Engine.Day(now).ToString("O");
        var hyp = book.Day == day ? book : new Risk { Day = day };
        string? block = hyp.Locked != null ? "Tagessperre: " + hyp.Locked
            : hyp.Busy || hyp.Open != 0 ? "Position oder Order offen"
            : hyp.Trades >= Risk.MaxTrades ? $"Tageslimit {Risk.MaxTrades} Einstiege erreicht"
            : s == "London" && hyp.London >= Risk.MaxLondon ? $"London-Limit {Risk.MaxLondon} erreicht"
            : hyp.Net >= Risk.DayTarget ? $"Tagesziel +{Risk.DayTarget:0} USD erreicht"
            : hyp.Net <= Risk.DayLoss ? $"Tagesverlust {Risk.DayLoss:0} USD erreicht"
            : now.ToUnixTimeSeconds() / 60 - hyp.LastExit / 60 <= 1 ? "Pause nach Ausstieg" : null;
        l.Add(new("risk.day", "Tagesrisiko verfügbar", block is null ? "PASSED" : "BLOCKED",
            hyp.Open == 0 ? $"{hyp.Trades} Trades · {P(hyp.Net)} USD · Budget {P(hyp.Budget)} USD" : "Position offen",
            "< 10 Trades (London < 3) · −250 < Tag < +350 USD", null, "USD", "Tagesbuch (eigene Fills, Modellgebühr)", block, null, true));
        // 8) Freigabe (nur Adapter)
        if (armed is not null)
            l.Add(new("atas.armed", "Handelsfreigabe in ATAS", armed.Value && gate is null ? "PASSED" : armed.Value ? "BLOCKED" : "FAILED",
                armed.Value ? (gate is null ? "scharf" : "scharf, gesperrt") : "nicht scharf", "scharf, ohne Sperre", null, null, "ATAS-Adapter", gate,
                armed.Value ? null : "Nur bewusst in ATAS: „Einstiege erlauben“", true));
        return l;
    }
}
