using System.Globalization;

namespace TradingBot.Backtesting.PropFirm;

// Gemeinsame Tagessteuerung für LucidFlex 21 Tage (docs/LUCID_21D_FREEZE.md, Abschnitt 4): eine Position, max. Einstiege je Kontotag,
// D9 (Tagesnetto ≤ −2 R_Tag × Kontrakte), Ergänzung nur ohne vorherigen V1-Einstieg. Entscheidet nur mit dem Stand bis zum Entscheidungszeitpunkt;
// ein später eintreffendes Signal ändert nie eine frühere Entscheidung. Konto-Veto und Gap-Überschreitung prüft die Kontoengine.

/// <summary>Regeln der Tagessteuerung. DayR = R_Tag je Tag (USD, 1 Kontrakt, vor dem Tag bekannt; null = D9 an dem Tag inaktiv).</summary>
/// V3 (docs/LUCID_V3_FREEZE.md): ProfitStopR = Gewinnstopp (Tagesnetto ≥ Faktor × R_Tag × Kontrakte, nur realisiert) ab ProfitStopMinTrades
/// abgeschlossenen Trades; SupplementOnlyBeforeV1 = Ergänzung nur ohne vorherigen V1-Einstieg (21-Tage-Studie: an).
public sealed record LtControlRules(int MaxEntriesPerDay, decimal? DayLossR, IReadOnlyDictionary<string, decimal?> DayR, bool Veto, decimal CostPerContract,
    decimal? ProfitStopR = null, int ProfitStopMinTrades = 0, bool SupplementOnlyBeforeV1 = true, string SupplementScope = "day");
// SupplementScope (nur Forschung, Standard "day" = Referenz B/R0): "day" = jede Ergänzung nach dem ersten ausgeführten V1 des Kontotags gesperrt ·
// "session" = nur in derselben Session wie der V1-Einstieg · "side" = nur Ergänzungen in derselben Richtung wie ein V1-Einstieg des Tages.

public sealed class LtDayControl
{
    public LtControlRules Rules { get; }
    private DateTimeOffset _busy = DateTimeOffset.MinValue;
    private int _entries; private bool _v1; private string? _day;
    private int _busyId = -1, _v1Id = -1;
    private readonly Dictionary<string, int> _v1Session = new();
    private readonly Dictionary<bool, int> _v1Side = new();
    /// <summary>Signal-ID, die die letzte Sperre ausgelöst hat (offene Position bzw. sperrender V1-Einstieg), sonst -1.</summary>
    public int LastBlockingId { get; private set; } = -1;
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public LtDayControl(LtControlRules rules) => Rules = rules;

    public void NewDay(string day)
    {
        if (day != _day) { _day = day; _entries = 0; _v1 = false; _busy = DateTimeOffset.MinValue; _busyId = -1; _v1Id = -1; _v1Session.Clear(); _v1Side.Clear(); }
    }

    /// <summary>Sperrgrund für einen Kandidaten oder null (Reihenfolge fest: Position offen, max. Einstiege, D9, Gewinnstopp, Ergänzung nach V1).</summary>
    public (string Code, string Reason)? Block(LtTrade t, decimal dayNet, int qty)
    {
        LastBlockingId = -1;
        if (t.EntryUtc < _busy) { LastBlockingId = _busyId; return ("POSITION_OPEN", $"Position offen bis {_busy.UtcDateTime:HH:mm} UTC – Signal verfällt (nicht nachgeholt)"); }
        if (_entries >= Rules.MaxEntriesPerDay) return ("MAX_ENTRIES", $"max. {Rules.MaxEntriesPerDay} Einstiege je Kontotag erreicht");
        if (Rules.DayLossR is { } lr && _day is not null && Rules.DayR.GetValueOrDefault(_day) is { } r && dayNet <= -lr * r * qty)
            return ("D9_STOP", $"D9: Tagesnetto {dayNet.ToString("N2", De)} ≤ −{lr.ToString("0.#", De)}R ({(-lr * r * qty).ToString("N2", De)}) – Schluss für heute");
        if (Rules.ProfitStopR is { } pr && _entries >= Rules.ProfitStopMinTrades && _day is not null && Rules.DayR.GetValueOrDefault(_day) is { } rp && dayNet >= pr * rp * qty)
            return ("PROFIT_STOP", $"Gewinnstopp: Tagesnetto {dayNet.ToString("N2", De)} ≥ +{pr.ToString("0.##", De)}R ({(pr * rp * qty).ToString("N2", De)})"
                + (Rules.ProfitStopMinTrades > 0 ? $" nach {_entries} Trades" : "") + " – Schluss für heute");
        if (Rules.SupplementOnlyBeforeV1 && t.Kind != "V1" && _v1)
        {
            switch (Rules.SupplementScope)
            {
                case "session" when _v1Session.TryGetValue(t.Session, out var sid):
                    LastBlockingId = sid; return ("SUPPLEMENT_AFTER_V1_SESSION", "Ergänzung nach V1-Einstieg in derselben Session gesperrt");
                case "side" when _v1Side.TryGetValue(t.Long, out var did):
                    LastBlockingId = did; return ("SUPPLEMENT_AFTER_V1_SIDE", "Ergänzung in Richtung eines heutigen V1-Einstiegs gesperrt");
                case "session" or "side": break;
                default:
                    LastBlockingId = _v1Id; return ("SUPPLEMENT_AFTER_V1", "Ergänzung nur, solange heute kein V1-Einstieg ausgeführt wurde");
            }
        }
        return null;
    }

    public void Taken(LtTrade t)
    {
        _entries++; _busy = t.ExitUtc; _busyId = t.Id;
        if (t.Kind == "V1")
        {
            if (!_v1) _v1Id = t.Id;
            _v1 = true; _v1Session.TryAdd(t.Session, t.Id); _v1Side.TryAdd(t.Long, t.Id);
        }
    }

    /// <summary>Fortlaufende Strategie ohne Kontoregeln: dieselbe Tagessteuerung, feste Kontraktzahl.</summary>
    public static (List<LtTrade> Taken, List<(LtTrade T, string Code, string Reason)> Skips) Continuous(IReadOnlyList<string> days,
        IReadOnlyDictionary<string, List<LtTrade>> byDay, LtControlRules rules, int qty = 1)
    {
        var ctl = new LtDayControl(rules);
        var taken = new List<LtTrade>(); var skips = new List<(LtTrade, string, string)>();
        foreach (var d in days)
        {
            ctl.NewDay(d);
            if (!byDay.TryGetValue(d, out var l)) continue;
            decimal net = 0m;
            foreach (var t in l)
            {
                if (ctl.Block(t, net, qty) is { } b) { skips.Add((t, b.Code, b.Reason)); continue; }
                ctl.Taken(t); taken.Add(t); net += t.Net1 * qty;
            }
        }
        return (taken, skips);
    }

    /// <summary>Tagesreihenfolge: Entscheidungszeit, bei Gleichstand V1 zuerst, dann Id.</summary>
    public static List<LtTrade> Order(IEnumerable<LtTrade> l) =>
        l.OrderBy(t => t.EntryUtc).ThenBy(t => t.Kind == "V1" ? 0 : 1).ThenBy(t => t.Id).ToList();
}
