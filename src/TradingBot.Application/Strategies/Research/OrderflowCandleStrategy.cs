using System.Globalization;
using TradingBot.Application.MarketState.Parity;
using TradingBot.Application.Sessions;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.Application.Strategies.Research;

/// <summary>Footprint einer geschlossenen 1m-Kerze (Bid/Ask je ROHpreis, Auflösung 1 Tick). Herkunft: siehe docs/SESSION_DATA_INVENTORY.md.</summary>
public sealed record MinuteFootprint(decimal Ask, decimal Bid, IReadOnlyList<(decimal Price, decimal Bid, decimal Ask, int Trades)> Levels)
{
    public decimal Delta => Ask - Bid;
}

public enum CandleLevelMode { LastFiveMinute, OpeningRange15 }

[Flags]
public enum CandleOrderflowFilter { None = 0, Delta = 1, Hvn = 2, HeavyAbsorption = 4, All = Delta | Hvn | HeavyAbsorption }

/// <summary>Ein Schritt der Entscheidungskette (Marktzeit, Chart, Schwelle, Messwert). Spätere Schritte entstehen erst zu ihrer Marktzeit.</summary>
public sealed record CandleDecisionStep(string Kind, DateTimeOffset Time, string View, string Text, decimal? Threshold = null, decimal? Value = null, string? Result = null);

/// <summary>Kandidat am 1m-Schluss mit allen Filterurteilen (auch nicht verwendeten – für den Vergleich gegen dieselbe Basis).</summary>
public sealed class CandleOrderflowCandidate
{
    public int Id { get; init; }
    public string SessionId { get; init; } = "";
    public string Session { get; init; } = "";
    public string Day { get; init; } = "";
    public string Direction { get; init; } = "";
    public string LevelKind { get; init; } = "";
    public decimal Level { get; init; }
    public DateTimeOffset LevelFrom { get; init; }
    public DateTimeOffset LevelKnownAt { get; init; }
    public DateTimeOffset SignalBarOpen { get; init; }
    public DateTimeOffset DecidedAt { get; init; }
    public decimal BarOpen { get; init; }
    public decimal BarHigh { get; init; }
    public decimal BarLow { get; init; }
    public decimal BarClose { get; init; }
    public decimal Stop { get; init; }
    public int SessionBars { get; init; }
    public string DeltaResult { get; set; } = SetupVerdictText.NotEvaluable;
    public decimal? Delta { get; set; }
    public string HvnResult { get; set; } = SetupVerdictText.NotEvaluable;
    public decimal? HvnPriceRow { get; set; }
    public decimal? HvnZoneLow { get; set; }
    public decimal? HvnZoneHigh { get; set; }
    public string HaResult { get; set; } = SetupVerdictText.NotEvaluable;
    public decimal? HaThreshold { get; set; }
    public decimal? HaPrice { get; set; }
    public decimal? HaValue { get; set; }
    /// <summary>bestätigt | verworfen | daten-fehlen | position-offen | close-out (ausgeführt setzt der Lauf nach dem Engine-Abgleich).</summary>
    public string Outcome { get; set; } = "";
    public string OutcomeText { get; set; } = "";
    public List<CandleDecisionStep> Steps { get; init; } = new();
}

public static class SetupVerdictText
{
    public const string Met = "erfüllt", NotMet = "nicht erfüllt", NotEvaluable = "nicht auswertbar";
}

/// <summary>
/// Fehlausbruch – „Orderflow am 1m-Schluss“ (docs/ORDERFLOW_1M_VARIANTS.md). Gleiche Kandidaten wie <see cref="FailedBreakoutCandleStrategy"/>
/// (5m-Level) bzw. mit der 15-min-Opening-Range als Level (V3-Vergleich). Filter am Schluss der Signalkerze aus dem Original-1m-Footprint:
/// Schlussdelta, HVN (<see cref="HvnProfileModel"/>, Zonen vor der Signalkerze) und Heavy Absorption (<see cref="HeavyAbsorptionRule"/>).
/// Keine Orders – nur Signale; Einstieg am Open der nächsten 1m-Kerze durch die Engine.
/// </summary>
public sealed class OrderflowFailedBreakoutCandleStrategy : SessionCandleSetupStrategy
{
    public const int HvnHistoryBars = 2500 + 30;
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private readonly Func<DateTimeOffset, MinuteFootprint?> _footprint;
    private readonly decimal _grid;
    private readonly HeavyAbsorptionRule _ha = new();

    public OrderflowFailedBreakoutCandleStrategy(TradingSessionSchedule schedule, decimal rMultiple, CandleLevelMode level, CandleOrderflowFilter filters,
        Func<DateTimeOffset, MinuteFootprint?> footprint, decimal chartGrid)
        : base(schedule, rMultiple, timeStopMinutes: null)
    {
        LevelMode = level; Filters = filters; _footprint = footprint ?? throw new ArgumentNullException(nameof(footprint));
        if (chartGrid <= 0) throw new ArgumentOutOfRangeException(nameof(chartGrid));
        _grid = chartGrid;
    }

    public CandleLevelMode LevelMode { get; }
    public CandleOrderflowFilter Filters { get; }
    public override string Name => $"Fehlausbruch {LevelLabel(LevelMode)} · {FilterLabel(Filters)} · {RewardMultiple:0.#}R";
    public List<CandleOrderflowCandidate> Candidates { get; } = new();
    public int OpeningRangeIncomplete { get; private set; }

    public static string LevelLabel(CandleLevelMode m) => m == CandleLevelMode.LastFiveMinute ? "5m-Level" : "15-min-Opening-Range";
    public static string FilterLabel(CandleOrderflowFilter f) => f switch
    {
        CandleOrderflowFilter.None => "Preisregel allein",
        CandleOrderflowFilter.Delta => "+ Delta",
        CandleOrderflowFilter.Hvn => "+ HVN",
        CandleOrderflowFilter.HeavyAbsorption => "+ Heavy Absorption",
        CandleOrderflowFilter.All => "Kombination Delta + HVN + Heavy Absorption",
        _ => f.ToString()
    };

    // ---- Zustand je Session ----
    private (decimal Low, decimal High, DateTimeOffset From, DateTimeOffset KnownAt)? _level;
    private bool _longUsed, _shortUsed;
    private readonly List<ParityBar> _bars = new();
    private HvnProfileModel? _hvn;
    private DateTimeOffset? _seg;

    protected override void ResetSession()
    {
        _level = null; _longUsed = _shortUsed = false; _bars.Clear(); _hvn = null; _seg = null;
    }

    protected override void OnFiveMinuteClosed(FiveMinuteBar bar)
    {
        if (LevelMode == CandleLevelMode.LastFiveMinute)
        {
            _level = (bar.Low, bar.High, bar.OpenTime, bar.CloseTime); _longUsed = _shortUsed = false;
            return;
        }
        if (_level is not null || SessionWindow is not { } w) return;
        var first = FiveMinuteBars.Where(x => x.OpenTime < w.StartUtc.AddMinutes(15)).ToList();
        if (bar.CloseTime < w.StartUtc.AddMinutes(15)) return;
        if (first.Count == 3 && first[0].OpenTime == w.StartUtc)
            _level = (first.Min(x => x.Low), first.Max(x => x.High), w.StartUtc, w.StartUtc.AddMinutes(15));
        else OpeningRangeIncomplete++;
    }

    private decimal G(decimal p) => Math.Floor(p / _grid) * _grid;

    private ParityBar? ToParity(Candle c, MinuteFootprint fp)
    {
        var lv = new SortedDictionary<decimal, ParityLevel>();
        foreach (var (p, bid, ask, n) in fp.Levels)
        {
            var g = G(p);
            var o = lv.GetValueOrDefault(g);
            lv[g] = o is null ? new ParityLevel(bid, ask, bid + ask, n) : new ParityLevel(o.Bid + bid, o.Ask + ask, o.Volume + bid + ask, o.Trades + n);
        }
        // MaxDelta/MinDelta: im Datenbestand nicht original (fehlt) – HVN/HA lesen sie nicht; hier bewusst das Schlussdelta, nie angezeigt.
        return new ParityBar(_bars.Count, c.OpenTime, c.CloseTime.AddTicks(-1), true, G(c.Open), G(c.High), G(c.Low), G(c.Close), fp.Ask + fp.Bid, fp.Delta, fp.Delta, fp.Delta, lv);
    }

    private static string N(decimal d) => d.ToString("0.##", De);
    private static string T(DateTimeOffset t) => t.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture);

    protected override CandleSetup? Detect(Candle c, bool entriesAllowed)
    {
        _seg ??= c.OpenTime;
        var fp = _footprint(c.OpenTime);
        CandleSetup? result = null;
        if (_level is { } lv && c.OpenTime >= lv.KnownAt)
        {
            bool brkLow = !_longUsed && c.Low < lv.Low, brkHigh = !_shortUsed && c.High > lv.High;
            if (brkLow) _longUsed = true;
            if (brkHigh) _shortUsed = true;
            bool longOk = brkLow && c.Close > lv.Low, shortOk = brkHigh && c.Close < lv.High;
            if (longOk && shortOk) SkippedBothDirections++;
            else if (longOk || shortOk) result = Evaluate(c, fp, lv, longOk, entriesAllowed);
        }
        // Modelle erst NACH der Bewertung mit dieser Kerze fortschreiben (HVN: Zonenstand vor der Signalkerze).
        if (fp is not null && ToParity(c, fp) is { } pb)
        {
            _hvn ??= new HvnProfileModel(_grid);
            _hvn.OnBarClosed(pb);
            _hvn.Touch(pb, c.CloseTime);
            _bars.Add(pb);
        }
        return result;
    }

    private CandleSetup? Evaluate(Candle c, MinuteFootprint? fp, (decimal Low, decimal High, DateTimeOffset From, DateTimeOffset KnownAt) lv, bool isLong, bool entriesAllowed)
    {
        decimal level = isLong ? lv.Low : lv.High;
        var w = SessionWindow!;
        var k = new CandleOrderflowCandidate
        {
            Id = Candidates.Count + 1, SessionId = w.Id, Session = w.Key, Day = w.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Direction = isLong ? "Long" : "Short", LevelKind = LevelLabel(LevelMode), Level = level, LevelFrom = lv.From, LevelKnownAt = lv.KnownAt,
            SignalBarOpen = c.OpenTime, DecidedAt = c.CloseTime, BarOpen = c.Open, BarHigh = c.High, BarLow = c.Low, BarClose = c.Close,
            Stop = isLong ? c.Low - TickSize : c.High + TickSize, SessionBars = _bars.Count + 1,
        };
        Candidates.Add(k);
        string levelSrc = LevelMode == CandleLevelMode.LastFiveMinute ? $"5m-Kerze {T(lv.From)}" : $"Opening-Range {T(lv.From)}–{T(lv.KnownAt)}";
        k.Steps.Add(new("Level", lv.KnownAt, "5m", $"{levelSrc} geschlossen: {(isLong ? "Tief" : "Hoch")} {N(level)} ist das Level.", null, level));
        k.Steps.Add(new("1m-Bestätigung", c.CloseTime, "1m",
            isLong ? $"1m {T(c.OpenTime)} handelte bis {N(c.Low)} unter {N(level)} und schloss bei {N(c.Close)} wieder darüber."
                   : $"1m {T(c.OpenTime)} handelte bis {N(c.High)} über {N(level)} und schloss bei {N(c.Close)} wieder darunter.",
            level, c.Close, SetupVerdictText.Met));

        // ---- Delta (Schlussdelta der Signalkerze) ----
        if (fp is null) k.DeltaResult = SetupVerdictText.NotEvaluable;
        else
        {
            k.Delta = fp.Delta;
            k.DeltaResult = (isLong ? fp.Delta > 0 : fp.Delta < 0) ? SetupVerdictText.Met : SetupVerdictText.NotMet;
        }
        // ---- HVN (Zonen vor der Signalkerze, nur Sessiondaten) ----
        decimal row = G(isLong ? level - TickSize : level + TickSize);
        k.HvnPriceRow = row;
        if (_hvn is not null)
        {
            var zones = _hvn.ZonesNow(null);
            int cur = _bars.Count > 0 ? _bars[^1].Index : 0;
            var hit = zones.Where(z => !z.Touched && (z.ProfileOpen || z.EndBar >= cur - 2500) && z.ProfileStart >= _seg!.Value && z.Low <= row && row <= z.High)
                .OrderBy(z => z.ProfileOpen).FirstOrDefault();
            if (hit is not null) { k.HvnResult = SetupVerdictText.Met; k.HvnZoneLow = hit.Low; k.HvnZoneHigh = hit.High; }
            else k.HvnResult = _bars.Count >= HvnHistoryBars ? SetupVerdictText.NotMet : SetupVerdictText.NotEvaluable;
        }
        // ---- Heavy Absorption (Zustand am 1m-Schluss) ----
        if (fp is not null && ToParity(c, fp) is { } pb)
        {
            var window = _bars.Skip(Math.Max(0, _bars.Count - (_ha.Lookback - 1))).Append(pb).ToList();
            if (window.Count < _ha.Lookback) k.HaResult = SetupVerdictText.NotEvaluable;
            else
            {
                var (thr, markers, _) = _ha.Evaluate(window, window.Count - 1);
                k.HaThreshold = thr is { } t0 ? Math.Round(t0, 2) : null;
                var m = markers.FirstOrDefault(x => isLong ? x.Price < Math.Min(pb.Open, pb.Close) : x.Price > Math.Max(pb.Open, pb.Close));
                if (thr is null) k.HaResult = SetupVerdictText.NotEvaluable;
                else if (m is not null) { k.HaResult = SetupVerdictText.Met; k.HaPrice = m.Price; k.HaValue = m.Volume; }
                else k.HaResult = SetupVerdictText.NotMet;
            }
        }

        k.Steps.Add(new("Delta", c.CloseTime, "1m", k.Delta is { } d
                ? $"Schlussdelta der 1m-Kerze {N(d)} – nötig {(isLong ? "> 0" : "< 0")}: {k.DeltaResult}."
                : "Delta nicht auswertbar: Footprint der Minute fehlt.", 0, k.Delta, k.DeltaResult));
        k.Steps.Add(new("HVN", c.OpenTime, "1m", k.HvnResult == SetupVerdictText.Met
                ? $"Preisstufe {N(row)} liegt in der HVN-Zone {N(k.HvnZoneLow!.Value)}–{N(k.HvnZoneHigh!.Value)} (Stand vor der Signalkerze): erfüllt."
                : $"Preisstufe {N(row)} in keiner bekannten Zone; „nicht erfüllt“ braucht {HvnHistoryBars} 1m-Kerzen Profilverlauf, vorhanden {_bars.Count}: nicht auswertbar.",
                null, row, k.HvnResult));
        k.Steps.Add(new("Heavy Absorption", c.CloseTime, "1m", k.HaResult switch
            {
                SetupVerdictText.Met => $"Marker im {(isLong ? "unteren" : "oberen")} Docht bei {N(k.HaPrice!.Value)} (Wert {N(k.HaValue!.Value)} ≥ Schwelle {N(k.HaThreshold!.Value)}) am 1m-Schluss: erfüllt.",
                SetupVerdictText.NotMet => $"Kein Marker im {(isLong ? "unteren" : "oberen")} Docht (Schwelle {N(k.HaThreshold ?? 0)}): nicht erfüllt.",
                _ => $"Heavy Absorption nicht auswertbar: {k.SessionBars} von {_ha.Lookback} 1m-Kerzen der Session vorhanden."
            }, k.HaThreshold, k.HaValue, k.HaResult));

        var used = new List<string>();
        if (Filters.HasFlag(CandleOrderflowFilter.Delta)) used.Add(k.DeltaResult);
        if (Filters.HasFlag(CandleOrderflowFilter.Hvn)) used.Add(k.HvnResult);
        if (Filters.HasFlag(CandleOrderflowFilter.HeavyAbsorption)) used.Add(k.HaResult);

        // Schritte aller drei Filter stehen immer im Kandidaten (für den Vergleich); die Anzeige zeigt nur die der Variante.
        if (!entriesAllowed)
        {
            bool open = IsPositionOpen;
            k.Outcome = open ? "position-offen" : "close-out";
            k.OutcomeText = open ? "Position bereits offen – kein neues Signal." : $"Close-Out-Fenster ab {T(w.CloseOutUtc)} – keine Einstiege.";
            k.Steps.Add(new("Kein Einstieg", c.CloseTime, "1m", k.OutcomeText));
            return null;
        }
        if (used.Contains(SetupVerdictText.NotMet))
        {
            k.Outcome = "verworfen"; k.OutcomeText = "Fachlich verworfen: ein verwendeter Filter ist nicht erfüllt.";
            k.Steps.Add(new("Verworfen", c.CloseTime, "1m", k.OutcomeText));
            return null;
        }
        if (used.Contains(SetupVerdictText.NotEvaluable))
        {
            k.Outcome = "daten-fehlen"; k.OutcomeText = "Kein Einstieg: ein verwendeter Filter ist mit diesen Daten nicht auswertbar.";
            k.Steps.Add(new("Daten fehlen", c.CloseTime, "1m", k.OutcomeText));
            return null;
        }
        k.Outcome = "bestätigt"; k.OutcomeText = "Signal bestätigt – Einstieg zum Open der nächsten 1m-Kerze.";
        k.Steps.Add(new("Signal", c.CloseTime, "1m", $"{k.Direction}-Signal am 1m-Schluss {T(c.CloseTime)}; Stop {N(k.Stop)} (Kerzenextrem ∓ 1 Tick), Ziel {RewardMultiple:0.#}R ab Fill.", null, null, SetupVerdictText.Met));
        return new CandleSetup(isLong ? SignalDirection.Long : SignalDirection.Short, k.Stop,
            $"{LevelLabel(LevelMode)} {k.Direction}: 1m {T(c.OpenTime)} {(isLong ? "Tief" : "Hoch")} {N(isLong ? c.Low : c.High)} jenseits {N(level)}, Schluss {N(c.Close)} zurück; {FilterLabel(Filters)}");
    }
}
