using System.Globalization;
using System.Text.Json;

namespace TradingBot.DevDashboard.Services.Live;

// Mehrere ATAS-Charts gleichzeitig (nur lesend). Jede Bridge-Verbindung ist eine Quelle; Nachrichten bleiben ihrer Chartinstanz
// zugeordnet (chartKey = Instrument|Charttyp|Zeitrahmen, Bridge-Sitzung, Sequenz). Marktdaten (trade/bbo/dom/cum) kommen von
// allen Bridges desselben Instruments identisch an – verbucht werden sie NUR aus genau einer gewählten Quelle je Instrument
// (die erste mit hello). Die übrigen werden gezählt (DuplicateMarketLines), nie zusätzlich verbucht. Fällt die Marktquelle weg,
// übernimmt eine andere verbundene Quelle desselben Instruments; das ist eine Abdeckungslücke und wird so gemeldet.
//
// „Bekannt zur Marktzeit T“: jede Wert-Nachricht trägt tm = Marktzeit des zuletzt bekannten Trades beim Senden. Ein Schnappschuss
// zu T verwendet nur Nachrichten mit tm ≤ T – ein späterer Kerzenschluss oder ein später gezeichneter Marker erscheint nicht vorzeitig.

public sealed record ChartSourceInfo(int SourceId, string? SourceKind, string? SessionId, string? ChartKey, string? Instrument, string? ChartType, string? TimeFrame,
    string? Bridge, bool Connected, bool IsMarketSource, string? ConnectedUtc, string? DisconnectedUtc, string? DisconnectReason, long Lines, long LastSeq,
    long SeqMissing, long ParseErrors, long DuplicateMarketLines, long MarketLinesUsed, string? LastKnownMarketTime, int Bars, int ValueMessages, bool HasInventory);
public sealed record ChartBar(int Bar, long Seq, string TStart, string TLast, string Tm, bool Closed, bool History, bool NewSession, decimal? Open, decimal? High,
    decimal? Low, decimal? Close, decimal? Volume, decimal? Delta, decimal? MaxDelta, decimal? MinDelta, decimal? Bid, decimal? Ask, decimal? Ticks,
    decimal? CandleVwap, int FootprintLevels, IReadOnlyList<LiveFootprintLevel> Footprint);
public sealed record ChartValues(int Bar, long Seq, string TStart, string TLast, string Tm, bool Closed, bool History, JsonElement Instances);
public sealed record MarkerSighting(string Instance, string Field, int MarkerBar, long FirstSeq, string FirstTm, int CurrentBarAtFirstSight, bool AfterItsBar,
    string FirstValue, string LastValue, int Changes);
public sealed record ChartAtTime(ChartSourceInfo Source, JsonElement? Inventory, ChartBar? Bar, ChartValues? Values, IReadOnlyList<MarkerSighting> Markers,
    TwinCompareReport Twins, string Note);
public sealed record ChartsSnapshot(string At, string AtBasis, IReadOnlyList<ChartAtTime> Charts, IReadOnlyList<string> Notes);
public sealed record ChartBarRef(int Bar, string TStart, string TLast, bool Closed, decimal? Delta, decimal? Volume);
/// <summary>Eine bestimmte Kerze eines Charts, wie sie zur Marktzeit bekannt war (jüngste Nachricht dieser Kerze mit tm ≤ Zeitpunkt).</summary>
public sealed record ChartBarDetail(ChartSourceInfo Source, string At, ChartBar? Bar, ChartValues? Values, string Note);

/// <summary>Thread-sicher (ein Lock). Wird vom <see cref="AtasLiveListener"/> in Empfangsreihenfolge je Quelle gefüttert.</summary>
public sealed class ChartSourceRegistry
{
    private const int MaxBars = 3000, MaxValues = 20_000;
    private readonly object _lock = new();
    private readonly AtasLiveFeed _feed;
    private readonly Func<DateTimeOffset> _now;
    private readonly Dictionary<int, Src> _src = new();
    private readonly Dictionary<string, int> _marketSourceByInstrument = new(StringComparer.Ordinal);
    private readonly List<string> _marketSwitches = new();

    public ChartSourceRegistry(AtasLiveFeed feed, Func<DateTimeOffset>? now = null) { _feed = feed; _now = now ?? (() => DateTimeOffset.UtcNow); }

    /// <summary>Optional: Referenzmitschnitt (jede Rohzeile je Quelle, unverändert).</summary>
    public AtasCaptureWriter? Capture { get; init; }

    private sealed class Src
    {
        public int Id; public bool Connected; public string? Remote; public DateTimeOffset? ConnectedAt, DisconnectedAt; public string? Reason;
        public string? HelloRaw, SourceKind, SessionId, ChartKey, Instrument, ChartType, TimeFrame, Bridge;
        public long Lines, LastSeq = -1, Missing, ParseErrors, DupMarket, MarketUsed;
        public DateTimeOffset? LastKnown;
        public JsonElement? Inventory;
        public readonly List<ChartBar> Bars = new();
        public readonly List<ChartValues> Values = new();
        public readonly Dictionary<(string Inst, string Field, int Bar), MarkerSighting> Markers = new();
        public IndicatorTwinCompare Twins = new();
    }

    // ------------------------------------------------------------------------------------------------- Verbindung

    public void OnConnected(int id, string remote)
    {
        lock (_lock) { _src[id] = new Src { Id = id, Connected = true, Remote = remote, ConnectedAt = _now() }; }
    }

    public void OnDisconnected(int id, string reason)
    {
        lock (_lock)
        {
            if (!_src.TryGetValue(id, out var s) || !s.Connected) return;
            s.Connected = false; s.DisconnectedAt = _now(); s.Reason = reason;
            var inst = s.Instrument;
            if (inst is null || !_marketSourceByInstrument.TryGetValue(inst, out var m) || m != id) return;
            _marketSourceByInstrument.Remove(inst);
            // Nachfolger: andere verbundene Quelle desselben Instruments (Lücke wird im Feed als Trennung sichtbar).
            var next = _src.Values.Where(x => x.Connected && x.Instrument == inst && x.HelloRaw is not null).OrderBy(x => x.Id).FirstOrDefault();
            if (next is null) { _feed.OnDisconnected(reason); return; }
            _feed.OnDisconnected($"{reason} – Marktdaten übernimmt Quelle {next.Id} ({next.ChartKey}); Lücke möglich");
            _marketSwitches.Add($"{Iso(_now())}: Marktquelle {inst} wechselt von Quelle {id} ({s.ChartKey}, {reason}) zu Quelle {next.Id} ({next.ChartKey}) – Trades zwischen Trennung und erstem Trade der neuen Quelle können fehlen; Feed neu aufgebaut.");
            _marketSourceByInstrument[inst] = next.Id;
            _feed.OnConnected(next.Remote ?? "?");
            _feed.Ingest(next.HelloRaw!);
        }
    }

    // ------------------------------------------------------------------------------------------------- Eingang

    private static readonly HashSet<string> MarketTypes = new() { "trade", "bbo", "dom", "domSnapshot", "cum" };

    public void Ingest(int id, string line)
    {
        lock (_lock)
        {
            if (!_src.TryGetValue(id, out var s)) { s = new Src { Id = id, Connected = true, ConnectedAt = _now() }; _src[id] = s; }
            s.Lines++;
            Capture?.Write(id, line);
            JsonElement e;
            try { using var doc = JsonDocument.Parse(line); e = doc.RootElement.Clone(); }
            catch (JsonException) { s.ParseErrors++; return; }
            string type = Str(e, "type") ?? "";
            if (type != "hello" && e.TryGetProperty("seq", out var sq) && sq.TryGetInt64(out var seq))
            {
                if (s.LastSeq >= 0 && seq > s.LastSeq + 1) s.Missing += seq - s.LastSeq - 1;
                if (seq > s.LastSeq) s.LastSeq = seq;
            }
            if (Str(e, "tm") is { } tm) s.LastKnown = Max(s.LastKnown, AtasLiveFeed.ParseTime(tm));
            else if (type == "trade" && Str(e, "t") is { } tt) s.LastKnown = Max(s.LastKnown, AtasLiveFeed.ParseTime(tt));

            bool isMarket = s.Instrument is not null && _marketSourceByInstrument.TryGetValue(s.Instrument, out var ms) && ms == id;
            switch (type)
            {
                case "hello":
                    s.HelloRaw = line; s.SourceKind = Str(e, "source"); s.SessionId = Str(e, "sessionId"); s.Instrument = Str(e, "instrument"); s.ChartType = Str(e, "chartType");
                    s.TimeFrame = Str(e, "timeFrame"); s.Bridge = Str(e, "bridge"); s.LastSeq = -1;
                    s.ChartKey = Str(e, "chartKey") ?? $"{s.Instrument}|{s.ChartType}|{s.TimeFrame}";
                    s.Twins.Reset(s.ChartKey, Str(e, "source") == "test");
                    if (s.Instrument is not null && !_marketSourceByInstrument.ContainsKey(s.Instrument))
                    {
                        _marketSourceByInstrument[s.Instrument] = id;
                        _feed.OnConnected(s.Remote ?? "?");
                    }
                    isMarket = s.Instrument is not null && _marketSourceByInstrument[s.Instrument] == id;
                    break;
                case "bar": OnBar(s, e); break;
                case "chartvals": OnValues(s, e); break;
                case "chartinv": s.Inventory = e; break;
                case "ind": s.Twins.OnInd(e, Long(e, "seq")); break;
                case "inst": s.Twins.OnInst(e); break;
                case "reset": s.Twins.OnReset(); break;
            }
            if (MarketTypes.Contains(type))
            {
                if (isMarket) s.MarketUsed++;
                else { s.DupMarket++; return; }   // dieselben Markttrades nie mehrfach verbuchen
            }
            // Der bestehende Einzelquellen-Feed (Marktdaten, Kerzenvergleich) sieht ausschließlich die Marktquelle.
            if (isMarket) _feed.Ingest(line);
        }
    }

    private static void OnBar(Src s, JsonElement e)
    {
        var fp = new List<LiveFootprintLevel>();
        if (e.TryGetProperty("fp", out var f) && f.ValueKind == JsonValueKind.Array)
            foreach (var l in f.EnumerateArray()) fp.Add(new LiveFootprintLevel(Dec(l, "p") ?? 0, Dec(l, "b") ?? 0, Dec(l, "a") ?? 0));
        s.Bars.Add(new ChartBar((int)Long(e, "bar"), Long(e, "seq"), Str(e, "t") ?? "", Str(e, "tLast") ?? "", Str(e, "tm") ?? Str(e, "tLast") ?? "",
            Bool(e, "closed"), Bool(e, "hist"), Bool(e, "ns"), Dec(e, "o"), Dec(e, "h"), Dec(e, "l"), Dec(e, "c"), Dec(e, "v"), Dec(e, "delta"), Dec(e, "maxDelta"),
            Dec(e, "minDelta"), Dec(e, "bid"), Dec(e, "ask"), Dec(e, "ticks"), Dec(e, "vwap"), fp.Count, fp.OrderByDescending(x => x.Price).ToList()));
        if (s.Bars.Count > MaxBars) s.Bars.RemoveRange(0, s.Bars.Count - MaxBars);
        s.Twins.OnBar((int)Long(e, "bar"), Str(e, "t") ?? "", Bool(e, "ns"), Dec(e, "v") ?? 0, Dec(e, "vwap"), Dec(e, "delta") ?? 0, Bool(e, "closed"));
    }

    private static void OnValues(Src s, JsonElement e)
    {
        int bar = (int)Long(e, "bar");
        long seq = Long(e, "seq");
        string tm = Str(e, "tm") ?? Str(e, "tLast") ?? "";
        var inst = e.TryGetProperty("inst", out var i) ? i : default;
        s.Values.Add(new ChartValues(bar, seq, Str(e, "t") ?? "", Str(e, "tLast") ?? "", tm, Bool(e, "closed"), Bool(e, "hist"), inst));
        if (s.Values.Count > MaxValues) s.Values.RemoveRange(0, s.Values.Count - MaxValues);
        // Marker als Fenster je Kerze (Bridge 4: öffentliche Datenreihe, z. B. Delta-Absorptionspunkte; Bridge 3: „probe“ aus privaten
        // Feldern): erste Sichtung und spätere Änderungen protokollieren.
        if (inst.ValueKind != JsonValueKind.Array) return;
        foreach (var x in inst.EnumerateArray())
        {
            if (!(x.TryGetProperty("markers", out var pr) || x.TryGetProperty("probe", out pr)) || pr.ValueKind != JsonValueKind.Object) continue;
            string id = Str(x, "id") ?? "?";
            foreach (var fld in pr.EnumerateObject())
            {
                if (fld.Value.ValueKind != JsonValueKind.Object || !fld.Value.TryGetProperty("window", out var w) || w.ValueKind != JsonValueKind.Object) continue;
                foreach (var m in w.EnumerateObject())
                {
                    if (!int.TryParse(m.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mb)) continue;
                    string val = m.Value.GetRawText();
                    var key = (id, fld.Name, mb);
                    if (!s.Markers.TryGetValue(key, out var old))
                        s.Markers[key] = new MarkerSighting(id, fld.Name, mb, seq, tm, bar, mb < bar, val, val, 0);
                    else if (old.LastValue != val)
                        s.Markers[key] = old with { LastValue = val, Changes = old.Changes + 1 };
                }
            }
        }
    }

    // ------------------------------------------------------------------------------------------------- Sicht

    public IReadOnlyList<ChartSourceInfo> Sources() { lock (_lock) return _src.Values.OrderBy(s => s.Id).Select(Info).ToList(); }

    private ChartSourceInfo Info(Src s) => new(s.Id, s.SourceKind, s.SessionId, s.ChartKey, s.Instrument, s.ChartType, s.TimeFrame, s.Bridge, s.Connected,
        s.Instrument is not null && _marketSourceByInstrument.TryGetValue(s.Instrument, out var m) && m == s.Id,
        IsoN(s.ConnectedAt), IsoN(s.DisconnectedAt), s.Reason, s.Lines, s.LastSeq, s.Missing, s.ParseErrors, s.DupMarket, s.MarketUsed, IsoN(s.LastKnown),
        s.Bars.Count, s.Values.Count, s.Inventory is not null);

    /// <summary>
    /// Stand jedes Charts, wie er zur Marktzeit <paramref name="at"/> bekannt war (nur Nachrichten mit tm ≤ at). Ohne Angabe: die
    /// späteste Marktzeit, die ALLE verbundenen Charts schon erreicht haben (Minimum ihrer zuletzt bekannten Marktzeit).
    /// </summary>
    public ChartsSnapshot Snapshot(DateTimeOffset? at = null)
    {
        lock (_lock)
        {
            var live = _src.Values.Where(s => s.HelloRaw is not null).OrderBy(s => s.ChartKey).ThenBy(s => s.Id).ToList();
            string basis;
            DateTimeOffset t;
            if (at is { } a) { t = a; basis = "vorgegebene Marktzeit"; }
            else
            {
                var known = live.Where(s => s.Connected && s.LastKnown is not null).Select(s => s.LastKnown!.Value).ToList();
                t = known.Count > 0 ? known.Min() : DateTimeOffset.MinValue;
                basis = known.Count > 0 ? "gemeinsame Marktzeit = Minimum der zuletzt bekannten Marktzeit aller verbundenen Charts" : "noch keine Marktzeit bekannt";
            }
            var charts = new List<ChartAtTime>();
            foreach (var s in live)
            {
                ChartBar? bar = null; ChartValues? vals = null;
                foreach (var b in s.Bars) if (P(b.Tm) <= t && (bar is null || b.Seq > bar.Seq)) bar = b;
                foreach (var v in s.Values) if (P(v.Tm) <= t && (vals is null || v.Seq > vals.Seq)) vals = v;
                var markers = s.Markers.Values.Where(m => P(m.FirstTm) <= t).OrderByDescending(m => m.MarkerBar).Take(30).ToList();
                string note = bar is null ? "zu dieser Marktzeit noch keine Kerze bekannt" : bar.Closed ? "letzte bekannte Kerze geschlossen" : "laufende Kerze: Zwischenstand";
                charts.Add(new ChartAtTime(Info(s), s.Inventory, bar, vals, markers, s.Twins.Report(30), note));
            }
            var notes = new List<string>
            {
                "Je Chart der zuletzt bekannte Stand zur Marktzeit (tm ≤ Zeitpunkt); keine späteren Kerzen- oder Markerwerte.",
                "Marktdaten (Trades/BBO/DOM) werden je Instrument nur aus EINER Quelle verbucht; Duplikate der anderen Charts werden gezählt.",
                "Zugriffsart je Wert (Feld k): „Original“ = Kerzen-/Footprint-Daten der Chartinstanz; „zweite Instanz“ = gleich konfigurierter ATAS-Indikator, öffentliche Datenreihe (nicht die Originalinstanz); „Nachbau“ = selbst aus Footprint/Kerzen berechnet.",
            };
            notes.AddRange(_marketSwitches);
            return new ChartsSnapshot(t == DateTimeOffset.MinValue ? "" : Iso(t), basis, charts, notes);
        }
    }

    /// <summary>Letzte Kerzen eines Charts (jüngster bekannter Stand je Kerze) – zum Auswählen einer Vergleichskerze.</summary>
    public IReadOnlyList<ChartBarRef> RecentBars(int sourceId, int n)
    {
        lock (_lock)
        {
            if (!_src.TryGetValue(sourceId, out var s)) return Array.Empty<ChartBarRef>();
            return s.Bars.Where(b => !b.History).GroupBy(b => b.Bar).Select(g => g.OrderByDescending(b => b.Seq).First()).OrderByDescending(b => b.Bar).Take(n)
                .Select(b => new ChartBarRef(b.Bar, b.TStart, b.TLast, b.Closed, b.Delta, b.Volume)).ToList();
        }
    }

    /// <summary>Kerze <paramref name="bar"/> eines Charts zur Marktzeit <paramref name="at"/> (ohne Angabe: jüngster Stand).</summary>
    public ChartBarDetail? BarDetail(int sourceId, int bar, DateTimeOffset? at = null)
    {
        lock (_lock)
        {
            if (!_src.TryGetValue(sourceId, out var s)) return null;
            var t = at ?? DateTimeOffset.MaxValue;
            ChartBar? b = null; ChartValues? v = null;
            foreach (var x in s.Bars) if (x.Bar == bar && P(x.Tm) <= t && (b is null || x.Seq > b.Seq)) b = x;
            foreach (var x in s.Values) if (x.Bar == bar && P(x.Tm) <= t && (v is null || x.Seq > v.Seq)) v = x;
            string note = b is null ? "Kerze zu dieser Marktzeit nicht bekannt" : b.Closed ? "geschlossen" : "offen – Zwischenstand";
            return new ChartBarDetail(Info(s), at is null ? "jüngster Stand" : Iso(t), b, v, note);
        }
    }

    private static DateTimeOffset P(string s) => string.IsNullOrEmpty(s) ? DateTimeOffset.MaxValue : AtasLiveFeed.ParseTime(s);
    private static DateTimeOffset? Max(DateTimeOffset? a, DateTimeOffset b) => a is null || b > a ? b : a;
    private static string? Str(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static bool Bool(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
    private static long Long(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;
    private static decimal? Dec(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : null;
    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
    private static string? IsoN(DateTimeOffset? t) => t is { } v ? Iso(v) : null;
}
