using System.Globalization;

namespace TradingBot.Application.Strategies.Research.PoiPullback;

// POI-Pullback mit Absorption und Momentum V1 (docs/POI_PULLBACK_V1_RULES.md). EIN Kern für echte Ticks (4RxV) und den Minutenpfad (1m).
// Entscheidet nur über bereits bekannte Werte: Kontakt am 1m-Schluss, Gegenkerzen am Schluss der Ausführungskerze, Bruch am Rohtrade
// (Ticks) bzw. am Kerzenschluss (Minuten). Erzeugt Kandidaten/Signale – nie Orders.

/// <summary>Zone, bekannt ab <see cref="KnownAt"/>.</summary>
public sealed record PpZone(string Id, string Type, string Label, decimal Lower, decimal Upper, DateTimeOffset KnownAt);

/// <summary>Abgeschlossene Kerze (Ausführungs- oder 1m-Locationchart). Raw = tatsächlich gehandelte Extreme (nicht gruppiert).</summary>
public sealed record PpBar(int Index, DateTimeOffset Start, DateTimeOffset End, decimal Open, decimal High, decimal Low, decimal Close,
    decimal RawHigh, decimal RawLow, decimal Delta, long? ClosedEvent)
{
    public bool Up => Close > Open;
    public bool Down => Close < Open;
}

/// <summary>Heavy-Absorption-Marker einer ABGESCHLOSSENEN 1m-Kerze.</summary>
public sealed record PpAbsorption(DateTimeOffset BarStart, DateTimeOffset KnownAt, long? KnownEvent, string Side, decimal Price, decimal Volume, decimal Threshold, decimal? Top = null)
{
    /// <summary>Oberkante der Preiszeile (Zeile des 1m-Charts = Preis … Preis + Zeilenhöhe − 1 Tick).</summary>
    public decimal RowTop => Top ?? Price;
}

public sealed record PpStep(string Kind, DateTimeOffset Time, long? Event, string Text, decimal? Price = null);

public sealed record PpCounter(int No, int BarIndex, DateTimeOffset Start, DateTimeOffset End, decimal RawHigh, decimal RawLow, decimal Delta, long? Event);

/// <summary>Ein Kandidat (= eine gelbe Box): vom POI-Kontakt bis Bruch oder Verfall.</summary>
public sealed class PpCase
{
    public int Id { get; set; }
    public string Session { get; set; } = "";
    public string Direction { get; set; } = "";
    /// <summary>A = Umkehr am POI, B = Fortsetzung eines bestehenden Impulses.</summary>
    public string Situation { get; set; } = "A";
    public List<string> ZoneIds { get; set; } = new();
    public List<string> ZoneLabels { get; set; } = new();
    public decimal ZoneLower { get; set; }
    public decimal ZoneUpper { get; set; }
    public DateTimeOffset ContactBarStart { get; set; }
    public DateTimeOffset ContactKnownAt { get; set; }
    public long? ContactEvent { get; set; }
    /// <summary>läuft | ausgelöst | verfallen</summary>
    public string Status { get; set; } = "läuft";
    public string Phase { get; set; } = "Reaktion";
    public decimal Extreme { get; set; }
    public DateTimeOffset? ImpulseAt { get; set; }
    public List<PpCounter> Counters { get; set; } = new();
    public decimal? TriggerLine { get; set; }
    public decimal? LastCounterHigh { get; set; }
    // Bruch
    public DateTimeOffset? BreakTime { get; set; }
    public long? BreakEvent { get; set; }
    public decimal? BreakPrice { get; set; }
    public decimal? DeltaAtBreak { get; set; }
    public decimal? DeltaRef { get; set; }
    public decimal? DeltaRequired { get; set; }
    public decimal? LastCounterDelta { get; set; }
    /// <summary>erfüllt | nicht erfüllt | nicht auswertbar</summary>
    public string DeltaResult { get; set; } = "";
    public string AbsorptionResult { get; set; } = "";
    public PpAbsorption? Absorption { get; set; }
    public bool? Divergence { get; set; }
    public string DivergenceText { get; set; } = "";
    public bool BaseSignal { get; set; }
    public bool FullSignal { get; set; }
    /// <summary>Hauptmodell auswertbar (Absorption und Delta beide entscheidbar).</summary>
    public bool FullEvaluable { get; set; }
    public decimal? Stop { get; set; }
    public string? EndReason { get; set; }
    public DateTimeOffset? EndTime { get; set; }
    public long? EndEvent { get; set; }
    /// <summary>Kurzer Satz für die gelbe Box.</summary>
    public string Sentence { get; set; } = "";
    public List<PpStep> Steps { get; set; } = new();
    // Box-Grenzen bis zum Ende (Rohpreise) – im Replay wächst die Box nur aus den bis zum Cursor sichtbaren Kerzen.
    public decimal BoxLow { get; set; }
    public decimal BoxHigh { get; set; }
    /// <summary>Tick-Pfad: Einstiegsprotokoll des Hauptlaufs (Signal → Fill → Ausstieg bzw. Grund, warum nicht eingestiegen).</summary>
    public TradingBot.Application.MarketState.Setups.SetupTradeRecord? Trade { get; set; }
    public bool Long => Direction == "Long";
}

public sealed class PpConfig
{
    public int MaxCounterBars { get; init; } = 3;
    public int DeltaRefBars { get; init; } = 10;
    public decimal DeltaFactor { get; init; } = 1.5m;
    public TimeSpan MaxDuration { get; init; } = TimeSpan.FromMinutes(15);
    public TimeSpan AbsorptionLead { get; init; } = TimeSpan.FromMinutes(1);
}

public sealed class PoiPullbackEngine
{
    public const string RuleName = "POI-Pullback mit Absorption und Momentum";
    public const string RuleVersion = "V1";
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    public static string N(decimal d) => d.ToString("0.##", De);
    public static string S(decimal d) => (d > 0 ? "+" : "") + d.ToString("0.##", De);
    public static string T(DateTimeOffset t) => t.UtcDateTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    private readonly decimal _tick;
    private readonly PpConfig _cfg;
    private readonly bool _barTrigger;
    private readonly List<PpBar> _exec = new();
    private readonly List<PpAbsorption> _abs = new();
    private PpCase? _long, _short;
    private int _id;
    private string _session = "";

    /// <param name="barTrigger">true = Minutenpfad (Bruch am Kerzenschluss mit Rohhoch/-tief und Schlussdelta); false = echte Ticks (Bruch am Rohtrade).</param>
    public PoiPullbackEngine(decimal tick, bool barTrigger, PpConfig? cfg = null) { _tick = tick; _barTrigger = barTrigger; _cfg = cfg ?? new PpConfig(); }

    public List<PpCase> Cases { get; } = new();
    /// <summary>Erste Kandidatennummer − 1 (Minutenpfad: eindeutige Nummern über alle Sessions).</summary>
    public int IdStart { set => _id = value; }
    /// <summary>Kandidaten, die beim letzten Aufruf gebrochen haben (Signal der Baseline; Hauptmodell siehe FullSignal).</summary>
    public List<PpCase> BrokeNow { get; } = new();
    /// <summary>Vom Aufrufer gesetzt: Heavy Absorption auswertbar (≥ 100 1m-Kerzen Chartverlauf)?</summary>
    public Func<bool> AbsorptionEvaluable { get; set; } = () => true;
    public string? AbsorptionMissing { get; set; }

    public PpCase? Active(bool isLong) => isLong ? _long : _short;

    /// <summary>Neue Session oder Datenlücke: laufende Kandidaten verfallen, Kerzenhistorie des Ausführungscharts beginnt neu.</summary>
    public void OnSessionStart(string session, DateTimeOffset at, long? ev, string why = "Sessionwechsel/Datenlücke")
    {
        Expire(_long, at, ev, why); Expire(_short, at, ev, why); _long = _short = null;
        _exec.Clear(); _session = session;
    }

    public void OnAbsorption(PpAbsorption a) => _abs.Add(a);
    /// <summary>Alle bisher bekannten Heavy-Absorption-Marker (nur geschlossene 1m-Kerzen).</summary>
    public IReadOnlyList<PpAbsorption> Absorptions => _abs;

    /// <summary>Kontaktprüfung am Schluss der 1m-Kerze k (Zonen bekannt vor Beginn von k). momentum5: +1 aufwärts, −1 abwärts, 0 unbekannt.</summary>
    public void OnLocationBar(PpBar k, PpBar? prev, IReadOnlyList<PpZone> zones, int momentum5, DateTimeOffset knownAt, long? ev)
    {
        if (prev is null) return;
        foreach (var isLong in new[] { true, false })
        {
            if (Active(isLong) is not null) continue;
            var hit = zones.Where(z => z.KnownAt <= k.Start && k.Low <= z.Upper && k.High >= z.Lower && (isLong ? prev.Close > z.Upper : prev.Close < z.Lower)).ToList();
            if (hit.Count == 0) continue;
            var c = new PpCase
            {
                Id = ++_id, Session = _session, Direction = isLong ? "Long" : "Short", Situation = momentum5 == (isLong ? 1 : -1) ? "B" : "A",
                ZoneIds = hit.Select(z => z.Id).ToList(), ZoneLabels = hit.Select(z => z.Label).Distinct().ToList(),
                ZoneLower = hit.Min(z => z.Lower), ZoneUpper = hit.Max(z => z.Upper), ContactBarStart = k.Start, ContactKnownAt = knownAt, ContactEvent = ev,
                Extreme = isLong ? k.RawLow : k.RawHigh, BoxLow = k.RawLow, BoxHigh = k.RawHigh,
            };
            c.Steps.Add(new("poi", knownAt, ev, $"{(isLong ? "Long" : "Short")}-Kandidat {c.Situation}: 1m {T(k.Start)} berührt {string.Join(", ", c.ZoneLabels)} ({N(c.ZoneLower)}–{N(c.ZoneUpper)})",
                isLong ? c.ZoneUpper : c.ZoneLower));
            Cases.Add(c);
            if (isLong) _long = c; else _short = c;
            // Bereits bekannte Ausführungskerzen ab Beginn von k nachholen (B: Rücklauf in die Zone = Rücksetzer).
            var since = _exec.Where(b => b.End > k.Start).ToList();
            if (c.Situation == "B")
            {
                var seed = new List<PpBar>();
                for (int i = _exec.Count - 1; i >= 0 && seed.Count < _cfg.MaxCounterBars + 1; i--)
                {
                    var b = _exec[i];
                    if (isLong ? b.Down : b.Up) seed.Insert(0, b); else if (b.End > k.Start) continue; else break;
                }
                c.Phase = "Rücksetzer";
                c.ImpulseAt = seed.Count > 0 ? null : knownAt;
                foreach (var b in seed) if (!AddCounter(c, b, isLong)) break;
                if (c.Status == "läuft")
                {
                    foreach (var b in _exec.Where(b => b.End > k.Start)) c.Extreme = isLong ? Math.Min(c.Extreme, b.RawLow) : Math.Max(c.Extreme, b.RawHigh);
                    foreach (var b in seed) c.Extreme = isLong ? Math.Min(c.Extreme, b.RawLow) : Math.Max(c.Extreme, b.RawHigh);
                    Grow(c, seed); Grow(c, since);
                }
            }
            else
                foreach (var b in since) { if (c.Status != "läuft") break; Advance(c, b, isLong, catchUp: true); }
        }
    }

    /// <summary>Abschluss einer Ausführungskerze. Im Minutenpfad zuerst Bruchprüfung mit dieser Kerze (Linie aus früheren Gegenkerzen).</summary>
    public void OnExecBarClosed(PpBar b)
    {
        BrokeNow.Clear();
        foreach (var isLong in new[] { true, false })
        {
            var c = Active(isLong);
            if (c is null) continue;
            if (c.ContactBarStart >= b.End) continue;   // Kerze vor dem Kontakt (bereits nachgeholt)
            if (_barTrigger) { if (StructureBroken(c, isLong ? b.RawLow : b.RawHigh, b.End, b.ClosedEvent)) continue; if (TryBreak(c, isLong ? b.RawHigh : b.RawLow, b.Delta, b.End, b.ClosedEvent, b)) continue; }
            Advance(c, b, isLong, catchUp: false);
        }
        _exec.Add(b);
    }

    /// <summary>Echte Ticks: jeder Rohtrade. legDelta = Delta seit Schluss der letzten Gegenkerze bis einschließlich dieses Trades.</summary>
    public void OnPrice(DateTimeOffset t, long ev, decimal raw, Func<PpCase, decimal> legDelta)
    {
        BrokeNow.Clear();
        if (_barTrigger) return;
        foreach (var isLong in new[] { true, false })
        {
            var c = Active(isLong);
            if (c is null || c.Phase != "Rücksetzer") continue;
            if (StructureBroken(c, raw, t, ev)) continue;
            if (c.Counters.Count > 0 && (isLong ? raw >= c.TriggerLine + _tick : raw <= c.TriggerLine - _tick)) TryBreak(c, raw, legDelta(c), t, ev, null);
            else if (t - c.ContactBarStart > _cfg.MaxDuration) End(c, "verfallen", t, ev, "Zeitfenster 15 min ohne Bruch abgelaufen");
        }
    }

    public void Finish(DateTimeOffset at, long? ev) { Expire(_long, at, ev, "Datenende"); Expire(_short, at, ev, "Datenende"); _long = _short = null; }

    // ------------------------------------------------------------------------------------------------------------------------------

    private void Advance(PpCase c, PpBar b, bool isLong, bool catchUp)
    {
        if (c.Status != "läuft") return;
        Grow(c, new[] { b });
        if (b.End - c.ContactBarStart > _cfg.MaxDuration) { End(c, "verfallen", b.End, b.ClosedEvent, "Zeitfenster 15 min ohne Bruch abgelaufen"); return; }
        if (c.Phase == "Reaktion")
        {
            c.Extreme = isLong ? Math.Min(c.Extreme, b.RawLow) : Math.Max(c.Extreme, b.RawHigh);
            if (isLong ? b.Close < c.ZoneLower - _tick : b.Close > c.ZoneUpper + _tick)
            { End(c, "verfallen", b.End, b.ClosedEvent, $"Zone durchbrochen: Schluss {N(b.Close)} {(isLong ? "unter" : "über")} {N(isLong ? c.ZoneLower : c.ZoneUpper)} vor dem Gegenimpuls"); return; }
            if (isLong ? b.Up : b.Down)
            {
                c.Phase = "Rücksetzer"; c.ImpulseAt = b.End;
                c.Steps.Add(new("impuls", b.End, b.ClosedEvent, $"Gegenimpuls: Kerze {T(b.Start)} schließt {(isLong ? "über" : "unter")} Open ({N(b.Open)} → {N(b.Close)}); Reaktionsextrem {N(c.Extreme)}", b.Close));
            }
            return;
        }
        if (StructureBroken(c, isLong ? b.RawLow : b.RawHigh, b.End, b.ClosedEvent)) return;
        if (isLong ? b.Down : b.Up) AddCounter(c, b, isLong);
    }

    private bool AddCounter(PpCase c, PpBar b, bool isLong)
    {
        int no = c.Counters.Count + 1;
        if (no > _cfg.MaxCounterBars)
        { End(c, "verfallen", b.End, b.ClosedEvent, $"vierte Gegenkerze ({T(b.Start)}) – Rücksetzer zu lang"); return false; }
        c.Counters.Add(new PpCounter(no, b.Index, b.Start, b.End, b.RawHigh, b.RawLow, b.Delta, b.ClosedEvent));
        c.TriggerLine = isLong ? c.Counters.Max(x => x.RawHigh) : c.Counters.Min(x => x.RawLow);
        c.LastCounterHigh = isLong ? b.RawHigh : b.RawLow;
        c.LastCounterDelta = b.Delta;
        c.Steps.Add(new($"gegen{no}", b.End, b.ClosedEvent,
            $"Gegenkerze {no} ({T(b.Start)}): {(isLong ? "Hoch" : "Tief")} {N(c.LastCounterHigh.Value)}, Delta {S(b.Delta)} · Triggerlinie {N(c.TriggerLine.Value)}", c.TriggerLine));
        return true;
    }

    private bool StructureBroken(PpCase c, decimal raw, DateTimeOffset t, long? ev)
    {
        if (c.Status != "läuft" || c.Phase != "Rücksetzer") return false;
        if (c.Long ? raw < c.Extreme : raw > c.Extreme)
        { End(c, "verfallen", t, ev, $"Strukturbruch: {N(raw)} {(c.Long ? "unter" : "über")} Reaktionsextrem {N(c.Extreme)}"); return true; }
        return false;
    }

    private bool TryBreak(PpCase c, decimal raw, decimal legDelta, DateTimeOffset t, long? ev, PpBar? bar)
    {
        if (c.Status != "läuft" || c.Phase != "Rücksetzer" || c.Counters.Count == 0 || c.TriggerLine is not { } line) return false;
        bool lg = c.Long;
        if (lg ? raw < line + _tick : raw > line - _tick) return false;
        c.BreakTime = t; c.BreakEvent = ev; c.BreakPrice = lg ? (bar is null ? raw : line + _tick) : (bar is null ? raw : line - _tick);
        c.DeltaAtBreak = legDelta;
        // Referenz: 10 abgeschlossene Ausführungskerzen bis einschließlich der letzten Gegenkerze.
        int lastIdx = _exec.FindLastIndex(x => x.Index == c.Counters[^1].BarIndex && x.End == c.Counters[^1].End);
        var refBars = lastIdx >= 0 ? _exec.Take(lastIdx + 1).TakeLast(_cfg.DeltaRefBars).ToList() : new List<PpBar>();
        bool deltaEval = refBars.Count >= _cfg.DeltaRefBars;
        if (deltaEval)
        {
            c.DeltaRef = Math.Round(refBars.Average(x => Math.Abs(x.Delta)), 2);
            c.DeltaRequired = Math.Round(_cfg.DeltaFactor * c.DeltaRef.Value, 2) * (lg ? 1 : -1);
            bool ok = lg ? legDelta > 0 && legDelta >= c.DeltaRequired : legDelta < 0 && legDelta <= c.DeltaRequired;
            c.DeltaResult = ok ? "erfüllt" : "nicht erfüllt";
        }
        else c.DeltaResult = "nicht auswertbar";
        // Absorption: abgeschlossene 1m-Kerze, Marker der Gegenseite, zur Bewegung gehörig.
        string side = lg ? "Sell" : "Buy";
        var abs = _abs.Where(a => a.Side == side && a.BarStart >= c.ContactBarStart - _cfg.AbsorptionLead && a.KnownAt <= t
            && (lg ? a.RowTop >= c.Extreme - _tick && a.Price <= line + _tick : a.Price <= c.Extreme + _tick && a.RowTop >= line - _tick)).OrderBy(a => a.KnownAt).FirstOrDefault();
        bool absEval = abs is not null || AbsorptionEvaluable();
        c.Absorption = abs;
        c.AbsorptionResult = abs is not null ? "erfüllt" : absEval ? "nicht erfüllt" : "nicht auswertbar";
        if (abs is not null)
            c.Steps.Add(new("absorption", abs.KnownAt, abs.KnownEvent, $"Heavy Absorption {abs.Side} {N(abs.Volume)} bei {N(abs.Price)} (1m {T(abs.BarStart)}, Schwelle {N(Math.Round(abs.Threshold, 1))})", abs.Price));
        // Divergenz (nur Protokoll)
        var intoExt = _exec.Where(x => x.End > c.ContactBarStart && (c.ImpulseAt is null || x.End <= c.ImpulseAt)).Sum(x => x.Delta);
        var cd = c.Counters.Sum(x => x.Delta);
        var cl = lg ? c.Counters.Min(x => x.RawLow) : c.Counters.Max(x => x.RawHigh);
        c.Divergence = (lg ? cl > c.Extreme : cl < c.Extreme) && (lg ? cd > intoExt : cd < intoExt);
        c.DivergenceText = $"Rücksetzer-Δ {S(cd)} vs. Δ bis zum Extrem {S(intoExt)}; Rücksetzer-{(lg ? "Tief" : "Hoch")} {N(cl)} vs. Extrem {N(c.Extreme)}";
        c.Stop = lg ? cl - _tick : cl + _tick;
        c.BaseSignal = true;
        c.FullEvaluable = deltaEval && absEval;
        c.FullSignal = c.DeltaResult == "erfüllt" && c.AbsorptionResult == "erfüllt";
        string dtext = deltaEval ? $"Delta beim Bruch {S(legDelta)}, erforderlich {S(c.DeltaRequired!.Value)} (1,5 × Ø|Δ| {N(c.DeltaRef!.Value)})" : $"Delta beim Bruch {S(legDelta)}, Referenz nicht auswertbar (< {_cfg.DeltaRefBars} Kerzen)";
        c.Steps.Add(new("bruch", t, ev, $"Bruch {(lg ? "über" : "unter")} {N(line)} bei {N(c.BreakPrice.Value)} · {dtext} · letzte Gegenkerze Δ {S(c.LastCounterDelta ?? 0)}", line));
        string dir = lg ? "Long" : "Short";
        string what = $"{(lg ? "Hoch" : "Tief")} {N(line)} gebrochen";
        c.Sentence = c.FullSignal
            ? $"{dir} ausgelöst: {what}, Delta beim Bruch {S(legDelta)} {(lg ? "≥" : "≤")} {S(c.DeltaRequired!.Value)}, Absorption {N(abs!.Volume)} bei {N(abs.Price)}."
            : !c.FullEvaluable
                ? $"{dir} nicht auswertbar: {what}, {(deltaEval ? "" : "Delta-Referenz fehlt")}{(!deltaEval && !absEval ? " und " : "")}{(absEval ? "" : "Absorption nicht auswertbar")}."
                : $"{dir} verworfen: {what}, " + string.Join(", ", new[]
                    {
                        c.DeltaResult != "erfüllt" ? $"Delta beim Bruch {S(legDelta)}, erforderlich {S(c.DeltaRequired!.Value)}" : null,
                        c.AbsorptionResult != "erfüllt" ? "keine wirksame Absorption" : null,
                    }.Where(x => x is not null)) + ".";
        c.Steps.Add(new(c.FullSignal ? "signal" : "verworfen", t, ev, c.Sentence, c.BreakPrice));
        End(c, "ausgelöst", t, ev, c.FullSignal ? "Signal Hauptmodell" : "nur Preisbruch (Baseline)");
        BrokeNow.Add(c);
        return true;
    }

    private static void Grow(PpCase c, IEnumerable<PpBar> bars)
    {
        foreach (var b in bars) { c.BoxLow = Math.Min(c.BoxLow, b.RawLow); c.BoxHigh = Math.Max(c.BoxHigh, b.RawHigh); }
    }

    private void Expire(PpCase? c, DateTimeOffset at, long? ev, string why) { if (c is not null && c.Status == "läuft") End(c, "verfallen", at, ev, why); }

    private void End(PpCase c, string status, DateTimeOffset t, long? ev, string why)
    {
        c.Status = status; c.EndReason = why; c.EndTime = t; c.EndEvent = ev;
        if (status == "verfallen")
        {
            c.Sentence = $"{c.Direction} verfallen: {why}.";
            c.Steps.Add(new("verfallen", t, ev, c.Sentence));
        }
        if (_long == c) _long = null;
        if (_short == c) _short = null;
    }
}
