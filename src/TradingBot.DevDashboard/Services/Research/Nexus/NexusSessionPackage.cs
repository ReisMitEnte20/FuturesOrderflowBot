using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TradingBot.DevDashboard.Services.Research.Nexus;

/// <summary>Gleich lange, absolut dekodierte int-Spalten einer Gruppe (sec, cell, rx, rxl).</summary>
public sealed class NexusCols
{
    public string[] Names { get; }
    public int[][] Data { get; }
    public int Count { get; }
    private readonly HashSet<string> _price;

    public NexusCols(string[] names, int[][] data, IEnumerable<string> priceCols)
    {
        if (names.Length != data.Length) throw new InvalidDataException("Spaltenzahl");
        Names = names; Data = data; _price = new HashSet<string>(priceCols, StringComparer.Ordinal);
        Count = data.Length == 0 ? 0 : data[0].Length;
        if (data.Any(c => c.Length != Count)) throw new InvalidDataException("Spalten ungleich lang");
    }

    public int[] this[string name] => Data[Array.IndexOf(Names, name) is var i and >= 0 ? i : throw new KeyNotFoundException(name)];
    public bool IsPrice(string name) => _price.Contains(name);
}

/// <summary>Ein Instrument eines Sitzungspakets (Preise in Ticks, Zeiten relativ zum Sitzungsbeginn).</summary>
public sealed class NexusInstrument
{
    public required string Name { get; init; }
    public required decimal TickSize { get; init; }
    public required NexusCols Sec { get; init; }
    public required NexusCols Cell { get; init; }
    public required int[] CellStart { get; init; }                  // CellStart[i] = Zellen vor Mikrobalken i (Länge Sec.Count + 1)
    public required IReadOnlyDictionary<int, NexusCols> Rx { get; init; }
    public required IReadOnlyDictionary<int, NexusCols> RxLive { get; init; }

    /// <summary>Erster Index mit a[i] ≥ x (a aufsteigend).</summary>
    public static int LowerBound(int[] a, long x)
    {
        int lo = 0, hi = a.Length;
        while (lo < hi) { var m = (lo + hi) >>> 1; if (a[m] < x) lo = m + 1; else hi = m; }
        return lo;
    }

    /// <summary>Bei Cursor <paramref name="cursorMs"/> (volle Sekunden) bekannte Mikrobalken: Sekunde s mit s + 1 ≤ Cursor.</summary>
    public int SecKnown(int cursorMs) => LowerBound(Sec["s"], cursorMs / 1000);
    /// <summary>Bekannt abgeschlossene 4RxV-Kerzen: Bruchtrade t1 vor dem Cursor (die Sitzungsende-Kerze nie – sie bleibt laufend).</summary>
    public int RxKnown(int scale, int cursorMs) => LowerBound(Rx[scale]["t1"], cursorMs);
    /// <summary>Bekannte Zustände der laufenden Kerze: Zeile s mit s + 1 ≤ Cursor.</summary>
    public int RxLiveKnown(int scale, int cursorMs) => LowerBound(RxLive[scale]["s"], cursorMs / 1000);

    /// <summary>Daten, die zwischen zwei Cursorständen bekannt werden ([fromMs, toMs) im Sinne von „bekannt bei“), delta-kodiert:
    /// jede Spalte = [Basis, d1, d2, …] (Basis = absoluter Vorwert, bei Preisspalten zuzüglich Versatz in Ticks).</summary>
    public void WriteWindow(Utf8JsonWriter w, int fromMs, int toMs, int priceOffsetTicks)
    {
        w.WriteStartObject();
        w.WriteNumber("tickSize", TickSize);
        int s0 = SecKnown(fromMs), s1 = SecKnown(toMs);
        WriteCols(w, "sec", Sec, s0, s1, priceOffsetTicks);
        WriteCols(w, "cell", Cell, CellStart[s0], CellStart[s1], 0);
        w.WriteStartObject("rx");
        foreach (var (sc, c) in Rx.OrderBy(k => k.Key)) WriteCols(w, sc.ToString(System.Globalization.CultureInfo.InvariantCulture), c, RxKnown(sc, fromMs), RxKnown(sc, toMs), priceOffsetTicks);
        w.WriteEndObject();
        w.WriteStartObject("rxl");
        foreach (var (sc, c) in RxLive.OrderBy(k => k.Key)) WriteCols(w, sc.ToString(System.Globalization.CultureInfo.InvariantCulture), c, RxLiveKnown(sc, fromMs), RxLiveKnown(sc, toMs), priceOffsetTicks);
        w.WriteEndObject();
        w.WriteEndObject();
    }

    private static void WriteCols(Utf8JsonWriter w, string name, NexusCols c, int i0, int i1, int off)
    {
        if (i1 < i0) i1 = i0;
        w.WriteStartObject(name);
        w.WriteNumber("i0", i0);
        w.WriteNumber("len", i1 - i0);
        for (var j = 0; j < c.Names.Length; j++)
        {
            var col = c.Data[j];
            var prev = i0 > 0 ? col[i0 - 1] : 0;
            w.WriteStartArray(c.Names[j]);
            w.WriteNumberValue((long)prev + (c.IsPrice(c.Names[j]) ? off : 0));
            for (var i = i0; i < i1; i++) { w.WriteNumberValue(col[i] - prev); prev = col[i]; }
            w.WriteEndArray();
        }
        w.WriteEndObject();
    }
}

/// <summary>
/// Sitzungspaket von research/nexus/session_export.py (Schema nexus-session-1): meta.json, &lt;INSTR&gt;.json.gz, context.json.
/// Prüfsummen werden beim Laden geprüft; das Paket enthält kein Datum und keine absolute Zeit (die stehen nur im Index).
/// </summary>
public sealed class NexusSessionPackage
{
    public const string Schema = "nexus-session-1";
    public static readonly string[] PriceCols = ["o", "h", "l", "c"];
    public required string Id { get; init; }
    public required string Pool { get; init; }
    public required int SessionLenMs { get; init; }
    public required int RthOpenMs { get; init; }
    public required int RthCloseMs { get; init; }
    public required string SessionKind { get; init; }
    public required int[] Scales { get; init; }
    public required IReadOnlyDictionary<string, NexusInstrument> Instruments { get; init; }
    public required JsonObject Context { get; init; }
    public required JsonObject Meta { get; init; }

    private static JsonObject ReadObject(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return JsonNode.Parse(fs) as JsonObject ?? throw new InvalidDataException(Path.GetFileName(path) + ": kein Objekt");
    }

    private static string Sha256(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }

    /// <summary>Kopf eines Pakets (meta.json) ohne Daten. Null, wenn nicht vorhanden oder falsches Schema.</summary>
    public static JsonObject? ReadMeta(string dir)
    {
        var p = Path.Combine(dir, "meta.json");
        if (!File.Exists(p)) return null;
        try { var m = ReadObject(p); return m["schema"]?.GetValue<string>() == Schema ? m : null; }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException or InvalidDataException) { return null; }
    }

    private static int[] Decode(JsonElement arr)
    {
        var r = new int[arr.GetArrayLength()];
        long acc = 0; var i = 0;
        foreach (var e in arr.EnumerateArray()) { acc += e.GetInt64(); r[i++] = checked((int)acc); }
        return r;
    }

    private static NexusCols Group(JsonElement g, string[] names, IEnumerable<string> price)
        => new(names, names.Select(n => g.TryGetProperty(n, out var a) ? Decode(a) : throw new InvalidDataException("Spalte " + n + " fehlt")).ToArray(), price);

    private static readonly string[] SecNames = ["s", "o", "h", "l", "c", "v", "d", "n"];
    private static readonly string[] CellNames = ["p", "b", "a"];
    private static readonly string[] RxNames = ["t0", "t1", "o", "h", "l", "c", "v", "d", "dn", "dx"];
    private static readonly string[] RxlNames = ["s", "k", "t0", "o", "h", "l", "c", "v", "d", "dn", "dx"];

    /// <summary>Lädt und prüft ein Paket (Prüfsummen, Spaltenlängen, Monotonie, Zellenzahl).</summary>
    public static NexusSessionPackage Load(string dir)
    {
        var meta = ReadMeta(dir) ?? throw new InvalidDataException("meta.json fehlt oder hat ein falsches Schema");
        var files = meta["files"] as JsonObject ?? throw new InvalidDataException("meta.files fehlt");
        foreach (var (_, f) in files)
        {
            var name = f!["name"]!.GetValue<string>();
            if (name.Contains('/') || name.Contains('\\') || name.Contains("..")) throw new InvalidDataException("ungültiger Dateiname");
            if (Sha256(Path.Combine(dir, name)) != f["sha256"]!.GetValue<string>()) throw new InvalidDataException(name + ": Prüfsumme stimmt nicht");
        }
        var scales = meta["scales"]!.AsArray().Select(x => x!.GetValue<int>()).ToArray();
        var lenS = meta["sessionLenS"]!.GetValue<int>();
        var ins = new Dictionary<string, NexusInstrument>(StringComparer.Ordinal);
        foreach (var n in meta["instruments"]!.AsArray().Select(x => x!.GetValue<string>()))
        {
            if (n is not ("MNQ" or "ES")) throw new InvalidDataException("unbekanntes Instrument " + n);
            using var fs = new FileStream(Path.Combine(dir, n + ".json.gz"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var gz = new GZipStream(fs, CompressionMode.Decompress);
            using var doc = JsonDocument.Parse(gz);
            var r = doc.RootElement;
            if (r.GetProperty("enc").GetString() != "delta") throw new InvalidDataException("unbekannte Kodierung");
            var sec = Group(r.GetProperty("sec"), SecNames, PriceCols);
            var cell = Group(r.GetProperty("cell"), CellNames, []);
            var ns = sec["n"];
            var cs = new int[sec.Count + 1];
            for (var i = 0; i < sec.Count; i++) cs[i + 1] = cs[i] + ns[i];
            if (cs[^1] != cell.Count) throw new InvalidDataException(n + ": Zellenzahl");
            var ss = sec["s"];
            for (var i = 0; i < ss.Length; i++)
                if (ss[i] < 0 || ss[i] >= lenS || (i > 0 && ss[i] <= ss[i - 1])) throw new InvalidDataException(n + ": Sekunden nicht aufsteigend");
            var rx = new Dictionary<int, NexusCols>(); var rxl = new Dictionary<int, NexusCols>();
            foreach (var sc in scales)
            {
                var key = sc.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var a = Group(r.GetProperty("rx").GetProperty(key), RxNames, PriceCols);
                var t1 = a["t1"];
                for (var i = 1; i < t1.Length; i++) if (t1[i] < t1[i - 1]) throw new InvalidDataException(n + ": 4RxV-Zeitkette");
                var b = Group(r.GetProperty("rxl").GetProperty(key), RxlNames, PriceCols);
                if (b.Count != sec.Count) throw new InvalidDataException(n + ": 4RxV-Laufzeilen");
                rx[sc] = a; rxl[sc] = b;
            }
            ins[n] = new NexusInstrument
            {
                Name = n, TickSize = r.GetProperty("tickSize").GetDecimal(), Sec = sec, Cell = cell, CellStart = cs, Rx = rx, RxLive = rxl,
            };
        }
        return new NexusSessionPackage
        {
            Id = meta["id"]!.GetValue<string>(), Pool = meta["pool"]!.GetValue<string>(), SessionLenMs = checked(lenS * 1000),
            RthOpenMs = checked(meta["rthOpenS"]!.GetValue<int>() * 1000), RthCloseMs = checked(meta["rthCloseS"]!.GetValue<int>() * 1000),
            SessionKind = meta["sessionKind"]?.GetValue<string>() ?? "REGULAR", Scales = scales, Instruments = ins,
            Context = ReadObject(Path.Combine(dir, "context.json")), Meta = meta,
        };
    }

    /// <summary>Kontext (Vortag, Tageskerzen) mit Preisversatz je Instrument (Ticks).</summary>
    public JsonObject ContextWithOffset(IReadOnlyDictionary<string, int>? offsets)
    {
        var c = (JsonObject)Context.DeepClone();
        foreach (var (name, node) in c)
        {
            if (node is not JsonObject o || offsets is null || !offsets.TryGetValue(name, out var off) || off == 0) continue;
            if (o["prior"] is JsonObject pr)
                foreach (var k in new[] { "rthHigh", "rthLow", "rthClose", "poc", "vah", "val" })
                    if (pr[k] is JsonValue v && v.TryGetValue<int>(out var x)) pr[k] = x + off;
            if (o["daily"] is JsonObject dl)
                foreach (var k in PriceCols)
                    if (dl[k] is JsonArray arr) dl[k] = new JsonArray(arr.Select(e => (JsonNode)JsonValue.Create(e!.GetValue<int>() + off)).ToArray());
        }
        return c;
    }

    /// <summary>Erster Handelspreis der Sitzung (Ticks) – für den Blind-Versatz.</summary>
    public int FirstPrice(string instrument) => Instruments[instrument].Sec.Count > 0 ? Instruments[instrument].Sec["o"][0] : 0;
}
