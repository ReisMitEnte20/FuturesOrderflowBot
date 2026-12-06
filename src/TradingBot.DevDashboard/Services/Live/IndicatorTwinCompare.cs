using System.Globalization;
using System.Text.Json;

namespace TradingBot.DevDashboard.Services.Live;

// Wertevergleich ATAS ↔ Dashboard für Indikatoren (nur lesend).
//
// ATAS-Seite: eine gleich konfigurierte ZWEITE Instanz eines ATAS-Indikators, die die Bridge im selben Chart als Kind-Indikator
// rechnen lässt (die Originalinstanz ist über die öffentliche API nicht lesbar). Dashboard-Seite: eigene Rechnung aus den
// Kerzen derselben Chartinstanz (GetCandle), zurückgesetzt am ATAS-Sessionbeginn (IsNewSession, Feld ns). Es wird nichts
// ergänzt: fehlt der Sessionbeginn im Empfang, gibt es keinen eigenen Wert.
//
//   VWAP#2 ↔ Σ(Kerzen-VWAP × Volumen) / Σ Volumen ab Sessionbeginn  (Annahme, die der Vergleich prüft)
//   CVD#2  ↔ Σ Kerzen-Delta ab Sessionbeginn

public sealed record TwinSetting(string Key, string Wanted, string Effective, bool Matches);
public sealed record TwinInstance(string Id, string Indicator, string Source, IReadOnlyList<TwinSetting> Settings, IReadOnlyList<string> Failed,
    string Classification, string DashboardMethod);
public sealed record TwinSeriesValue(int Index, string Series, string Kind, decimal? Value);
public sealed record TwinCompareRow(string Inst, int Bar, long Seq, string TStart, string TLast, bool Closed, bool NewSession, bool History,
    decimal? Atas, decimal? Dashboard, decimal? Difference, string Basis, IReadOnlyList<TwinSeriesValue> AtasSeries);
public sealed record TwinCheckpoint(string Label, string TakenUtc, string? LastMarketTime, long LastSeq, int Segment, IReadOnlyList<TwinCompareRow> Latest,
    string? OriginalReading, string OriginalReadingNote);
public sealed record TwinCompareReport(int Segment, string Chart, IReadOnlyList<TwinInstance> Instances, IReadOnlyList<TwinCompareRow> Rows,
    IReadOnlyList<TwinCompareRow> FirstDeviations, IReadOnlyList<TwinCheckpoint> Checkpoints, IReadOnlyList<string> Notes);

/// <summary>Zustand des Indikatorvergleichs. Nicht thread-sicher: wird ausschließlich unter dem Lock von <see cref="AtasLiveFeed"/> benutzt.</summary>
public sealed class IndicatorTwinCompare
{
    private const int MaxRows = 20_000;
    private readonly Dictionary<string, TwinInstance> _instances = new();
    private readonly SortedDictionary<int, BarState> _bars = new();
    private readonly List<TwinCompareRow> _rows = new();
    private readonly List<TwinCheckpoint> _checkpoints = new();
    private int _segment;
    private string _chart = "";
    private bool _test;

    private sealed record BarState(int Bar, string TStart, bool NewSession, decimal Volume, decimal? CandleVwap, decimal Delta, bool Closed);

    public static string Method(string inst) => inst switch
    {
        "VWAP#2" => "Σ(Kerzen-VWAP × Kerzenvolumen) / Σ Kerzenvolumen ab der letzten Kerze mit ATAS-Sessionbeginn (ns) – aus GetCandle derselben Chartinstanz",
        "CVD#2" => "Σ Kerzen-Delta ab der letzten Kerze mit ATAS-Sessionbeginn (ns) – aus GetCandle derselben Chartinstanz",
        _ => "kein eigener Rechenweg hinterlegt",
    };

    public void Reset(string chart, bool testSource = false) { _bars.Clear(); _rows.Clear(); _instances.Clear(); _segment++; _chart = chart; _test = testSource; }

    /// <summary>ATAS hat neu gerechnet (Rücksprung/Neustart): neues Segment, alte Zeilen gelten nicht weiter. Abgleichpunkte bleiben (mit Segmentnummer).</summary>
    public void OnReset() { _bars.Clear(); _rows.Clear(); _segment++; }

    public void OnInst(JsonElement e)
    {
        string id = S(e, "inst") ?? "?";
        var settings = new List<TwinSetting>();
        if (e.TryGetProperty("settings", out var st) && st.ValueKind == JsonValueKind.Array)
            foreach (var x in st.EnumerateArray())
            {
                string want = S(x, "want") ?? "", eff = S(x, "eff") ?? "";
                settings.Add(new TwinSetting(S(x, "k") ?? "", want, eff, Same(want, eff)));
            }
        var failed = new List<string>();
        if (e.TryGetProperty("failed", out var f) && f.ValueKind == JsonValueKind.Array)
            foreach (var x in f.EnumerateArray()) if (x.GetString() is { } s) failed.Add(s);
        string cls = _test ? "TESTDATEN – keine ATAS-Instanz"
            : failed.Count == 0 && settings.All(s => s.Matches) ? "gleich konfigurierte zweite Instanz" : "zweite Instanz – Konfiguration weicht ab";
        _instances[id] = new TwinInstance(id, S(e, "indicator") ?? "", S(e, "source") ?? "", settings, failed, cls, Method(id));
    }

    public void OnBar(int bar, string tStart, bool ns, decimal volume, decimal? candleVwap, decimal delta, bool closed)
    {
        _bars[bar] = new BarState(bar, tStart, ns, volume, candleVwap, delta, closed);
        while (_bars.Count > MaxRows) _bars.Remove(_bars.Keys.First());
    }

    public void OnInd(JsonElement e, long seq)
    {
        string inst = S(e, "inst") ?? "?";
        int bar = (int)(e.TryGetProperty("bar", out var b) && b.TryGetInt64(out var bb) ? bb : -1);
        var series = new List<TwinSeriesValue>();
        if (e.TryGetProperty("vals", out var vs) && vs.ValueKind == JsonValueKind.Array)
            foreach (var v in vs.EnumerateArray())
                series.Add(new TwinSeriesValue(v.TryGetProperty("i", out var i) && i.TryGetInt32(out var ii) ? ii : 0, S(v, "s") ?? "", S(v, "k") ?? "",
                    v.TryGetProperty("v", out var x) && x.ValueKind == JsonValueKind.Number ? x.GetDecimal() : null));
        decimal? atas = series.FirstOrDefault(s => s.Index == 0)?.Value;
        var (ours, basis) = Ours(inst, bar);
        decimal? diff = atas is { } a && ours is { } o ? o - a : null;
        _rows.Add(new TwinCompareRow(inst, bar, seq, S(e, "t") ?? "", S(e, "tLast") ?? "", B(e, "closed"), B(e, "ns"), B(e, "hist"), atas, ours, diff, basis, series));
        if (_rows.Count > MaxRows) _rows.RemoveRange(0, _rows.Count - MaxRows);
    }

    /// <summary>Eigener Wert bis einschließlich <paramref name="bar"/> ab dem letzten empfangenen ATAS-Sessionbeginn.</summary>
    private (decimal? Value, string Basis) Ours(string inst, int bar)
    {
        if (!_bars.ContainsKey(bar)) return (null, "Kerze nicht empfangen");
        var span = new List<BarState>();
        bool sawStart = false;
        foreach (var kv in _bars.Where(k => k.Key <= bar).Reverse())
        {
            span.Add(kv.Value);
            if (kv.Value.NewSession) { sawStart = true; break; }
        }
        if (!sawStart) return (null, "Sessionbeginn (ns) nicht empfangen – kein eigener Wert");
        // Lückenlos? Fehlt eine Kerze zwischen Sessionbeginn und bar, ist der eigene Wert nicht belastbar.
        int first = span[^1].Bar;
        if (span.Count != bar - first + 1) return (null, $"Kerzen {first}–{bar}: {bar - first + 1 - span.Count} nicht empfangen – kein eigener Wert");
        switch (inst)
        {
            case "VWAP#2":
                decimal pv = 0, v = 0;
                foreach (var s in span) { if (s.CandleVwap is not { } cv) return (null, $"Kerze {s.Bar} ohne Kerzen-VWAP"); pv += cv * s.Volume; v += s.Volume; }
                return v == 0 ? (null, "Volumen 0") : (pv / v, $"{span.Count} Kerzen ab Bar {first}");
            case "CVD#2":
                return (span.Sum(s => s.Delta), $"{span.Count} Kerzen ab Bar {first}");
            default:
                return (null, "kein eigener Rechenweg");
        }
    }

    public TwinCheckpoint AddCheckpoint(string label, DateTimeOffset now, string? lastMarket, long lastSeq, string? originalReading)
    {
        var latest = _rows.GroupBy(r => r.Inst).Select(g => g.OrderBy(r => r.Seq).Last()).OrderBy(r => r.Inst).ToList();
        var cp = new TwinCheckpoint(label, now.UtcDateTime.ToString("O", CultureInfo.InvariantCulture), lastMarket, lastSeq, _segment, latest,
            string.IsNullOrWhiteSpace(originalReading) ? null : originalReading.Trim(),
            "Originalinstanz nur im Bild sichtbar: Wert von Hand aus dem ATAS-Chart abgelesen (falls angegeben) – keine numerische Anbindung.");
        _checkpoints.Add(cp);
        return cp;
    }

    public TwinCompareReport Report(int maxRows = 400)
    {
        var first = _rows.Where(r => r.Difference is { } d && Math.Round(d, 6) != 0).GroupBy(r => r.Inst).Select(g => g.OrderBy(r => r.Seq).First()).ToList();
        var notes = new List<string>
        {
            "ATAS-Wert = gleich konfigurierte ZWEITE Instanz im selben Chart (die Originalinstanz ist über die API nicht lesbar).",
            "Reihenfolge = Bridge-Sequenz (seq). „offen“ = Kerze lief noch; der Wert ist der damals bekannte Zwischenstand.",
            "Erste Abweichung = kleinste seq mit |Dashboard − ATAS| > 0,000001.",
        };
        if (_instances.Count == 0) notes.Add("Noch keine inst-Nachricht: Bridge-Version 2 nicht verbunden.");
        return new TwinCompareReport(_segment, _chart, _instances.Values.OrderBy(i => i.Id).ToList(),
            _rows.Skip(Math.Max(0, _rows.Count - maxRows)).ToList(), first, _checkpoints.ToList(), notes);
    }

    private static bool Same(string want, string eff)
    {
        if (string.Equals(want, eff, StringComparison.OrdinalIgnoreCase)) return true;
        if (decimal.TryParse(want, NumberStyles.Any, CultureInfo.InvariantCulture, out var a) && decimal.TryParse(eff, NumberStyles.Any, CultureInfo.InvariantCulture, out var b)) return a == b;
        if (TimeSpan.TryParse(want, CultureInfo.InvariantCulture, out var ta) && TimeSpan.TryParse(eff, CultureInfo.InvariantCulture, out var tb)) return ta == tb;
        return false;
    }

    private static string? S(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static bool B(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
}
