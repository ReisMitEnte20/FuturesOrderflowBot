using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TradingBot.DevDashboard.Services.Research.Nexus;

public sealed record NexusDecisionEvent(long T, string Level, string Key, string Label, JsonNode? Value, string? Unit, string? Threshold,
    bool? Met, long Updated, string Source);

public sealed record NexusBotTrade(long TDec, int Side, long EntryT, decimal EntryPx, decimal StopPx, decimal? TargetPx, long ExitT, decimal ExitPx,
    string Reason, int Contracts, decimal FeesUsd, decimal SlippageTicks, decimal GrossUsd, decimal NetUsd);

/// <summary>
/// Entscheidungsprotokoll des Strategiekerns (Schema nexus-decisions-1, Datei &lt;NEXUS&gt;/decisions/&lt;id oder Tag&gt;.json).
/// Wird streng geprüft und bei jedem Formfehler vollständig abgelehnt – nie teilweise angezeigt, nie ergänzt oder erfunden.
/// Kausalität des Protokolls selbst: „updated“ darf nicht nach „t“ liegen, alle Zeiten liegen in der Sitzung.
/// </summary>
public sealed partial record NexusDecisionLog(string Day, string Strategy, string Version, string GeneratedUtc,
    IReadOnlyList<NexusDecisionEvent> Events, IReadOnlyList<NexusBotTrade> Trades, bool DayFilter, string? SkipReason)
{
    public const string Schema = "nexus-decisions-1";
    public const int MaxEvents = 200_000;
    public static readonly string[] Levels = ["context", "direction", "setup", "timing", "veto", "risk", "execution"];
    public static readonly string[] Reasons = ["stop", "target", "time", "flat", "session_end"];

    [GeneratedRegex("^\\d{4}-\\d{2}-\\d{2}$")] private static partial Regex DayRx();

    private sealed class Ctx(List<string> errors)
    {
        public bool Fail(string msg) { if (errors.Count < 25) errors.Add(msg); return false; }
    }

    private static string? Str(JsonObject o, string k, Ctx c, string where, bool nullable = false, int max = 200, bool nonEmpty = true)
    {
        if (!o.TryGetPropertyValue(k, out var n)) { c.Fail($"{where}: Feld „{k}“ fehlt"); return null; }
        if (n is null) { if (!nullable) c.Fail($"{where}: „{k}“ darf nicht null sein"); return null; }
        if (n is not JsonValue v || !v.TryGetValue<string>(out var s)) { c.Fail($"{where}: „{k}“ muss Text sein"); return null; }
        if (nonEmpty && s.Length == 0) { c.Fail($"{where}: „{k}“ ist leer"); return null; }
        if (s.Length > max) { c.Fail($"{where}: „{k}“ ist zu lang"); return null; }
        return s;
    }

    private static long? Int(JsonObject o, string k, Ctx c, string where)
    {
        if (o[k] is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<long>(out var l)) return l;
        c.Fail($"{where}: „{k}“ muss eine ganze Zahl sein"); return null;
    }

    private static decimal? Num(JsonObject o, string k, Ctx c, string where, bool nullable = false)
    {
        if (!o.TryGetPropertyValue(k, out var n)) { c.Fail($"{where}: Feld „{k}“ fehlt"); return null; }
        if (n is null) { if (!nullable) c.Fail($"{where}: „{k}“ darf nicht null sein"); return null; }
        if (n is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<decimal>(out var d)) return d;
        c.Fail($"{where}: „{k}“ muss eine Zahl sein"); return null;
    }

    private static bool? Bool(JsonObject o, string k, Ctx c, string where, bool nullable)
    {
        if (!o.TryGetPropertyValue(k, out var n)) { c.Fail($"{where}: Feld „{k}“ fehlt"); return null; }
        if (n is null) { if (!nullable) c.Fail($"{where}: „{k}“ darf nicht null sein"); return null; }
        if (n is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False) return v.GetValue<bool>();
        c.Fail($"{where}: „{k}“ muss true/false sein"); return null;
    }

    private static bool OnGrid(decimal px, decimal tick) => tick > 0 && px > 0 && decimal.Remainder(px, tick) == 0m;

    /// <summary>Prüft und liest ein Protokoll. Fehlerliste nicht leer → Log ist null (Datei wird abgelehnt).</summary>
    public static (NexusDecisionLog? Log, List<string> Errors) Parse(string json, string expectedDay, long sessionStartNs, long sessionEndNs, decimal tickSize)
    {
        var errors = new List<string>();
        var c = new Ctx(errors);
        JsonNode? root;
        try { root = JsonNode.Parse(json); }
        catch (JsonException ex) { errors.Add("kein gültiges JSON: " + ex.Message); return (null, errors); }
        if (root is not JsonObject o) { errors.Add("Wurzel muss ein Objekt sein"); return (null, errors); }
        if (Str(o, "schema", c, "Kopf") is { } sc && sc != Schema) c.Fail($"Kopf: Schema „{sc}“ statt „{Schema}“");
        var day = Str(o, "day", c, "Kopf");
        if (day is not null && (!DayRx().IsMatch(day) || day != expectedDay)) c.Fail($"Kopf: Tag „{day}“ passt nicht zur Sitzung");
        var strategy = Str(o, "strategy", c, "Kopf");
        var version = Str(o, "version", c, "Kopf");
        var gen = Str(o, "generatedUtc", c, "Kopf");

        var events = new List<NexusDecisionEvent>();
        if (o["events"] is not JsonArray ev) c.Fail("Kopf: „events“ muss eine Liste sein");
        else if (ev.Count > MaxEvents) c.Fail($"Kopf: mehr als {MaxEvents} Ereignisse");
        else
            for (var i = 0; i < ev.Count && errors.Count < 25; i++)
            {
                var w = $"events[{i}]";
                if (ev[i] is not JsonObject e) { c.Fail(w + ": kein Objekt"); continue; }
                var t = Int(e, "t", c, w);
                var level = Str(e, "level", c, w, max: 20);
                if (level is not null && !Levels.Contains(level)) c.Fail($"{w}: unbekannte Ebene „{level}“");
                var key = Str(e, "key", c, w, max: 80);
                var label = Str(e, "label", c, w, max: 200);
                if (!e.TryGetPropertyValue("value", out var val)) c.Fail(w + ": Feld „value“ fehlt");
                else if (val is not null && (val is not JsonValue vv || vv.GetValueKind() is not (JsonValueKind.Number or JsonValueKind.String or JsonValueKind.True or JsonValueKind.False)))
                    c.Fail(w + ": „value“ muss Zahl, Text, true/false oder null sein");
                var unit = Str(e, "unit", c, w, nullable: true, max: 40, nonEmpty: false);
                var thr = Str(e, "threshold", c, w, nullable: true, max: 200, nonEmpty: false);
                var met = Bool(e, "met", c, w, nullable: true);
                var upd = Int(e, "updated", c, w);
                var src = Str(e, "source", c, w, max: 80);
                if (t is { } tv && (tv < sessionStartNs || tv > sessionEndNs)) c.Fail($"{w}: t liegt außerhalb der Sitzung");
                if (t is { } t2 && upd is { } u2 && u2 > t2) c.Fail($"{w}: „updated“ liegt nach „t“ (Zukunftswert)");
                if (t is null || level is null || key is null || label is null || upd is null || src is null) continue;
                events.Add(new NexusDecisionEvent(t.Value, level, key, label, val?.DeepClone(), unit, thr, met, upd.Value, src));
            }

        var trades = new List<NexusBotTrade>();
        if (o["trades"] is not JsonArray tr) c.Fail("Kopf: „trades“ muss eine Liste sein");
        else
            for (var i = 0; i < tr.Count && errors.Count < 25; i++)
            {
                var w = $"trades[{i}]";
                if (tr[i] is not JsonObject x) { c.Fail(w + ": kein Objekt"); continue; }
                var tDec = Int(x, "tDec", c, w); var entryT = Int(x, "entryT", c, w); var exitT = Int(x, "exitT", c, w);
                var side = Int(x, "side", c, w);
                var entry = Num(x, "entryPx", c, w); var stop = Num(x, "stopPx", c, w); var target = Num(x, "targetPx", c, w, nullable: true);
                var exit = Num(x, "exitPx", c, w);
                var reason = Str(x, "reason", c, w, max: 20);
                var contracts = Int(x, "contracts", c, w);
                var fees = Num(x, "feesUsd", c, w); var slip = Num(x, "slippageTicks", c, w);
                var gross = Num(x, "grossUsd", c, w); var net = Num(x, "netUsd", c, w);
                if (side is not (1 or -1)) { c.Fail($"{w}: „side“ muss 1 oder -1 sein"); continue; }
                if (reason is not null && !Reasons.Contains(reason)) c.Fail($"{w}: unbekannter Ausstiegsgrund „{reason}“");
                if (contracts is < 1) c.Fail($"{w}: „contracts“ muss ≥ 1 sein");
                if (tDec is { } a && entryT is { } b && exitT is { } d)
                {
                    if (!(a <= b && b <= d)) c.Fail($"{w}: Zeitfolge tDec ≤ entryT ≤ exitT verletzt");
                    if (a < sessionStartNs || d > sessionEndNs) c.Fail($"{w}: Zeiten außerhalb der Sitzung");
                }
                foreach (var (nm, px) in new[] { ("entryPx", entry), ("stopPx", stop), ("exitPx", exit), ("targetPx", target) })
                    if (px is { } p && !OnGrid(p, tickSize)) c.Fail($"{w}: „{nm}“ liegt nicht auf dem Tickraster");
                if (entry is { } en && stop is { } st && (side == 1 ? st >= en : st <= en)) c.Fail($"{w}: Stopp auf der falschen Seite des Einstiegs");
                if (entry is { } en2 && target is { } tg && (side == 1 ? tg <= en2 : tg >= en2)) c.Fail($"{w}: Ziel auf der falschen Seite des Einstiegs");
                if (tDec is null || entryT is null || exitT is null || entry is null || stop is null || exit is null || reason is null || contracts is null
                    || fees is null || slip is null || gross is null || net is null) continue;
                trades.Add(new NexusBotTrade(tDec.Value, (int)side, entryT.Value, entry.Value, stop.Value, target, exitT.Value, exit.Value, reason,
                    (int)contracts.Value, fees.Value, slip.Value, gross.Value, net.Value));
            }

        bool dayFilter = false; string? skipReason = null;
        if (o["skipped"] is not JsonObject sk) c.Fail("Kopf: „skipped“ muss ein Objekt sein");
        else { dayFilter = Bool(sk, "dayFilter", c, "skipped", nullable: false) ?? false; skipReason = Str(sk, "reason", c, "skipped", nullable: true, max: 300, nonEmpty: false); }

        if (errors.Count > 0) return (null, errors);
        var ordered = events.Select((e, i) => (e, i)).OrderBy(x => x.e.T).ThenBy(x => x.i).Select(x => x.e).ToList();
        return (new NexusDecisionLog(day!, strategy!, version!, gen!, ordered, trades.OrderBy(t => t.TDec).ToList(), dayFilter, skipReason), errors);
    }

    /// <summary>ns → ms relativ zum Sitzungsbeginn, aufgerundet: ein Ereignis ist erst sichtbar, wenn es vollständig vorbei ist.</summary>
    public static long RelMs(long ns, long anchorNs)
    {
        var a = ns - anchorNs;
        return a >= 0 ? (a + 999_999) / 1_000_000 : a / 1_000_000;
    }

    /// <summary>Für den Browser: Zeiten relativ (ms, aufgerundet), Preise optional mit Versatz (Ticks).</summary>
    public JsonObject ToClient(long anchorNs, int priceOffsetTicks, decimal tickSize, bool includeDay)
    {
        decimal Px(decimal p) => p + priceOffsetTicks * tickSize;
        var ev = new JsonArray();
        foreach (var e in Events)
            ev.Add(new JsonObject
            {
                ["t"] = RelMs(e.T, anchorNs), ["level"] = e.Level, ["key"] = e.Key, ["label"] = e.Label, ["value"] = e.Value?.DeepClone(),
                ["unit"] = e.Unit, ["threshold"] = e.Threshold, ["met"] = e.Met, ["updated"] = RelMs(e.Updated, anchorNs), ["source"] = e.Source,
            });
        var tr = new JsonArray();
        foreach (var t in Trades)
            tr.Add(new JsonObject
            {
                ["tDec"] = RelMs(t.TDec, anchorNs), ["side"] = t.Side, ["entryT"] = RelMs(t.EntryT, anchorNs), ["entryPx"] = Px(t.EntryPx),
                ["stopPx"] = Px(t.StopPx), ["targetPx"] = t.TargetPx is { } tg ? Px(tg) : null, ["exitT"] = RelMs(t.ExitT, anchorNs),
                ["exitPx"] = Px(t.ExitPx), ["reason"] = t.Reason, ["contracts"] = t.Contracts, ["feesUsd"] = t.FeesUsd,
                ["slippageTicks"] = t.SlippageTicks, ["grossUsd"] = t.GrossUsd, ["netUsd"] = t.NetUsd,
            });
        var o = new JsonObject
        {
            ["available"] = true, ["schema"] = Schema, ["strategy"] = Strategy, ["version"] = Version, ["generatedUtc"] = GeneratedUtc,
            ["events"] = ev, ["trades"] = tr, ["skipped"] = new JsonObject { ["dayFilter"] = DayFilter, ["reason"] = SkipReason },
        };
        if (includeDay) o["day"] = Day;
        return o;
    }

    public static string DayText(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
