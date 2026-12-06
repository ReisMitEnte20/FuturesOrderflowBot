using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace TradingBot.Application.MarketState.Parity;

/// <summary>Was die Strategie zu einem Zeitpunkt in EINER Sicht lesen konnte.</summary>
public sealed record ParityObservation(long Event, DateTimeOffset Time, string Trigger, string View, ParityBar? ClosedBar,
    IReadOnlyDictionary<string, ParityValue> Values, DateTimeOffset? At = null);

/// <summary>
/// Diagnose-Strategie „ATAS-Paritätsbeobachter“: läuft über denselben Backtest-Einstieg wie jede Strategie (BacktestEngine →
/// SessionGate → MultiTimeframeHost), sendet NIE ein Signal und damit nie eine Order. Sie zeichnet am Strategieeingang auf:
///  • bei jedem Barabschluss einer Sicht: die geschlossene Bar (numerisch) und alle Ausgaben dieser Sicht in diesem Moment;
///  • an vorgegebenen Marktzeiten T: den Zustand aller drei Sichten nach dem letzten Ereignis ≤ T (nicht später).
/// </summary>
public sealed class AtasParityObserver : IMultiTimeframeStrategy
{
    public const string Id = "atas-parity-observer";
    private readonly List<DateTimeOffset> _checkpoints;
    private readonly List<ParityObservation> _obs = new();
    private int _nextCp;
    private (long Ev, DateTimeOffset T, List<ParityObservation> Obs)? _pending;
    private static readonly TimeSpan PendingWindow = TimeSpan.FromSeconds(60);

    public AtasParityObserver(IEnumerable<DateTimeOffset>? checkpoints = null)
    {
        _checkpoints = (checkpoints ?? Array.Empty<DateTimeOffset>()).OrderBy(x => x).ToList();
    }

    public string Name => "ATAS-Paritätsbeobachter (keine Orders)";
    public string Version => "1";
    public IReadOnlyDictionary<string, string> Parameters => new Dictionary<string, string>
    {
        ["Zeitpunkte"] = string.Join(", ", _checkpoints.Select(c => c.UtcDateTime.ToString("O", CultureInfo.InvariantCulture))),
        ["Orders"] = "keine (Beobachter)"
    };
    public IReadOnlyList<string> Requires => new[] { "trades", "aggressor" };
    public IReadOnlyList<ParityObservation> Observations => _obs;

    public void Reset() { _obs.Clear(); _nextCp = 0; _pending = null; }

    public StrategyEvaluation? Evaluate(MarketSnapshot s)
    {
        // Zeitpunkte T: Zustand nach dem letzten Ereignis ≤ T festschreiben, sobald ein Ereignis > T eintrifft.
        while (_nextCp < _checkpoints.Count && s.MarketTime > _checkpoints[_nextCp])
        {
            var cp = _checkpoints[_nextCp];
            if (_pending is { } p && p.T <= cp) _obs.AddRange(p.Obs.Select(o => o with { Trigger = $"Zeitpunkt {cp.UtcDateTime:HH:mm:ss.fff} UTC", At = cp }));
            _nextCp++;
            _pending = null;
        }
        if (_nextCp < _checkpoints.Count && s.MarketTime <= _checkpoints[_nextCp] && _checkpoints[_nextCp] - s.MarketTime <= PendingWindow)
            _pending = (s.EventIndex, s.MarketTime, All(s, "Zeitpunkt"));
        foreach (var v in new[] { s.M5, s.M1, s.R4 })
            if (v.ClosedOnThisEvent && v.ParityValues() is { } vals && v.LastClosed is { } lc)
                _obs.Add(new ParityObservation(s.EventIndex, s.MarketTime, "Barabschluss", v.Name, ParityBar.From(lc), vals));
        return null;
    }

    /// <summary>Am Datenende: noch offene Zeitpunkte mit dem letzten bekannten Zustand festschreiben.</summary>
    public void Finish()
    {
        while (_nextCp < _checkpoints.Count)
        {
            var cp = _checkpoints[_nextCp];
            if (_pending is { } p && p.T <= cp) _obs.AddRange(p.Obs.Select(o => o with { Trigger = $"Zeitpunkt {cp.UtcDateTime:HH:mm:ss.fff} UTC (Datenende)", At = cp }));
            _nextCp++;
        }
        _pending = null;
    }

    private static List<ParityObservation> All(MarketSnapshot s, string trigger) =>
        new[] { s.M5, s.M1, s.R4 }.Select(v => new ParityObservation(s.EventIndex, s.MarketTime, trigger, v.Name, v.LastClosed is { } lc ? ParityBar.From(lc) : null,
            v.ParityValues() ?? new Dictionary<string, ParityValue> { ["parität"] = ParityValue.Lacks("Host ohne Paritätsverfolgung") })).ToList();

    /// <summary>Fingerabdruck aller Beobachtungen bis einschließlich Marktzeit <paramref name="until"/> (Reproduzierbarkeit).</summary>
    public static string Fingerprint(IEnumerable<ParityObservation> obs, DateTimeOffset? until = null)
    {
        var sb = new StringBuilder();
        foreach (var o in obs.Where(o => until is null || o.Time <= until))
        {
            sb.Append(o.Event).Append('|').Append(o.Trigger).Append('|').Append(o.View).Append('|');
            foreach (var (k, v) in o.Values.OrderBy(x => x.Key, StringComparer.Ordinal)) sb.Append(k).Append('=').Append(v.Status).Append(':').Append(v.Value).Append(':').Append(v.Missing).Append(';');
            sb.Append('\n');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }
}
