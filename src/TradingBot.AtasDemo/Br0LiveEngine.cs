using System.Globalization;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Domain.Models;

namespace TradingBot.AtasDemo;

/// <summary>
/// B/R0 im laufenden Betrieb: nimmt geschlossene 1-Minuten-Kerzen (Historie und Echtzeit, streng aufsteigend) entgegen und liefert die Signale,
/// die GENAU am Schluss dieser Kerze entschieden werden – über denselben Kern wie Forschung und Vorwärtstest (<see cref="Br0Core.Signals"/>).
/// Sessionfenster [Start, Ende) und Vortagsprofil (NY-Session des vorherigen Wochentags) wie im Referenzpfad. Kein Ersatzlevel, keine Orders.
/// </summary>
public sealed class Br0LiveEngine
{
    private sealed class SessBuf
    {
        public required PlannedSessionWindow W;
        public readonly List<Candle> Bars = new();
        public readonly List<MinuteFootprint?> Fps = new();
    }

    private readonly TradingSessionSchedule _plan;
    private readonly decimal _tick;
    private readonly Dictionary<string, SessBuf> _sess = new();
    private readonly Dictionary<string, (PoiLevel? Level, string? Missing)> _levels = new();
    private readonly HashSet<string> _emitted = new(StringComparer.Ordinal);

    /// <param name="contract">Monatskontrakt, aus dem ALLE Kerzen dieser Engine stammen (z. B. „MNQH7“). Wechselt der Kontrakt des Charts,
    /// wird eine neue Engine angelegt – ein Vortagsprofil wird nie in einen anderen Kontrakt übertragen.</param>
    public Br0LiveEngine(TradingSessionSchedule plan, decimal tick, string? contract = null)
    {
        if (tick <= 0) throw new ArgumentOutOfRangeException(nameof(tick));
        _plan = plan; _tick = tick; Contract = contract;
    }

    public string? Contract { get; }

    /// <summary>true, wenn Kerzen dieses Kontrakts in diese Engine gehören. Anderer oder unbekannter Kontrakt → false (Engine neu anlegen).</summary>
    public bool Accepts(string? contract) => Contract is not null && string.Equals(Contract, contract, StringComparison.OrdinalIgnoreCase);

    public decimal Tick => _tick;
    public TradingSessionSchedule Plan => _plan;
    public DateTimeOffset? LastBarClose { get; private set; }
    public int IgnoredOutOfOrder { get; private set; }

    /// <summary>Fenster, in dem die Kerze (Öffnungszeit) liegt, oder null (Pause).</summary>
    public PlannedSessionWindow? WindowOf(DateTimeOffset openUtc)
    {
        var d = DateOnly.FromDateTime(openUtc.UtcDateTime);
        foreach (var day in new[] { d.AddDays(-1), d })
            foreach (var w in _plan.WindowsFor(day))
                if (openUtc >= w.StartUtc && openUtc < w.EndUtc) return w;
        return null;
    }

    /// <summary>Geschlossene Kerze verarbeiten. Doppelte/ältere Kerzen werden ignoriert (Neuberechnung im Chart → neue Engine anlegen).</summary>
    public IReadOnlyList<Br0Signal> OnClosedBar(Candle bar, MinuteFootprint? fp)
    {
        if (LastBarClose is { } lc && bar.CloseTime <= lc) { IgnoredOutOfOrder++; return Array.Empty<Br0Signal>(); }
        LastBarClose = bar.CloseTime;
        var w = WindowOf(bar.OpenTime);
        if (w is null) return Array.Empty<Br0Signal>();
        if (!_sess.TryGetValue(w.Id, out var s)) { s = new SessBuf { W = w }; _sess[w.Id] = s; Prune(w.Day); }
        s.Bars.Add(bar); s.Fps.Add(fp);
        var (lvl, _) = LevelFor(w);
        var res = new List<Br0Signal>();
        foreach (var sig in Br0Core.Signals(w, s.Bars, s.Fps, lvl, _tick))
            if (sig.DecidedAt == bar.CloseTime && _emitted.Add(sig.Id)) res.Add(sig);
        return res;
    }

    /// <summary>NY-POC für ein Fenster aus der NY- (und London-)Session des vorherigen Wochentags; einmal bestimmt, dann fest.</summary>
    public (PoiLevel? Level, string? Missing) LevelFor(PlannedSessionWindow w, bool fix = true)
    {
        if (_levels.TryGetValue(w.Id, out var hit)) return hit;
        var pd = NyPocReactionV1.PreviousWeekday(w.Day);
        PoiSessionData? Prof(string key)
        {
            var b = _sess.Values.FirstOrDefault(x => x.W.Key == key && x.W.Day == pd);
            return b is null ? null : Br0Core.Profile(b.W, b.Bars, b.Fps);
        }
        var r = Br0Core.NyPoc(Prof("London"), Prof("NewYork"), _tick);
        if (r.Level is null && _sess.Values.All(x => !(x.W.Key == "NewYork" && x.W.Day == pd)))
            r = (null, $"NY-Session vom {pd:dd.MM.yyyy} fehlt im Chart (Feiertag oder zu wenig Historie geladen) – heute kein V1, kein Ersatzlevel");
        if (fix) _levels[w.Id] = r;   // erst ab der ersten Kerze des Fensters fest (Historie liegt dann vollständig davor)
        return r;
    }

    /// <summary>Kurzer Klartext, worauf der Bot gerade wartet (ohne Order-/Kontozustand).</summary>
    public string WaitingText(DateTimeOffset now)
    {
        var st = _plan.StateAt(now);
        if (st.Phase == SessionPhase.Pause)
            return st.Next is { } n ? $"Pause – nächste Session {n.Label} ab {Hm(n.StartUtc)} UTC" : "Keine Session geplant";
        var w = st.Current!;
        if (st.Phase == SessionPhase.CloseOut) return $"{w.Label}: Close-out seit {Hm(w.CloseOutUtc)} UTC – keine neuen Einstiege";
        var (lvl, missing) = LevelFor(w, fix: _sess.ContainsKey(w.Id));
        string v1 = lvl is null ? $"V1 aus: {missing}" : $"V1 wartet auf bestätigte Reaktion am NY-POC {lvl.Lower.ToString("0.##", CultureInfo.InvariantCulture)}–{lvl.Upper.ToString("0.##", CultureInfo.InvariantCulture)}";
        return $"{w.Label} läuft bis Close-out {Hm(w.CloseOutUtc)} UTC · {v1} · OIP-P wartet auf Rücksetzer nach dem Eröffnungsimpuls";
    }

    /// <summary>Strukturierter Zustand für Status/Dashboard: aktuelle und nächste Session sowie das NY-Vortagsprofil
    /// (für die laufende Session, sonst als Vorschau für die nächste). Legt kein Level fest, ändert nichts.</summary>
    public EngineFacts Facts(DateTimeOffset now)
    {
        var st = _plan.StateAt(now);
        var cur = st.Phase == SessionPhase.Pause ? null : st.Current;
        var next = st.Next;
        if (next is null || (cur is not null && next.Id == cur.Id))
            next = Enumerable.Range(0, 5).SelectMany(i => _plan.WindowsFor(DateOnly.FromDateTime(now.UtcDateTime).AddDays(i)))
                .Where(w => w.StartUtc > now).OrderBy(w => w.StartUtc).FirstOrDefault();   // über Wochenende/Feiertage hinweg
        var target = cur ?? next;
        PoiLevel? lvl = null; string? missing = null;
        if (target is not null) (lvl, missing) = LevelFor(target, fix: cur is not null && _sess.ContainsKey(target.Id));
        return new EngineFacts(st.Phase.ToString(), cur?.Label, cur?.EndUtc, cur?.CloseOutUtc, next?.Label, next?.StartUtc,
            target is null ? null : lvl is not null, lvl?.Lower, lvl?.Upper, missing,
            target is null ? null : NyPocReactionV1.PreviousWeekday(target.Day).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), target?.Label, Contract);
    }

    public IReadOnlyList<Candle> BarsOf(string windowId) => _sess.TryGetValue(windowId, out var s) ? s.Bars : Array.Empty<Candle>();

    private void Prune(DateOnly today)
    {
        foreach (var k in _sess.Where(kv => kv.Value.W.Day < today.AddDays(-10)).Select(kv => kv.Key).ToList()) { _sess.Remove(k); _levels.Remove(k); }
    }

    private static string Hm(DateTimeOffset t) => t.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture);
}

/// <summary>Zustand der Engine für den Status (nur lesend). ProfileOk null = keine Session geplant.</summary>
public sealed record EngineFacts(string Phase, string? Current, DateTimeOffset? CurrentEndUtc, DateTimeOffset? CloseOutUtc, string? Next, DateTimeOffset? NextStartUtc,
    bool? ProfileOk, decimal? PocLower, decimal? PocUpper, string? ProfileMissing, string? ProfileDay, string? ProfileFor, string? ProfileContract = null);
