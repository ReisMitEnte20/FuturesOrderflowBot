using System.Text.Json;
using TradingBot.Application.Strategies.Research;
using TradingBot.Domain.Models;

namespace TradingBot.Alpha;

/// <summary>
/// Roher Setup-Kandidat – unabhängig von Positionen, Konto und Ausstieg. Kontext nur bis zur Entscheidung (Schluss der Signalkerze):
/// Atr14 = mittlere True Range der letzten 14 Minuten bis einschließlich Signalkerze (bei Bedarf aus der vorherigen Session desselben Schlüssels).
/// </summary>
public sealed record AlphaSignal(int Id, string Kind, string Session, string Day, bool Long, DateTimeOffset DecidedAt, decimal RefPrice, decimal StructStop,
    int SessionIndex, decimal? Atr14, string Reason);

/// <summary>Signalquellen. Signale kommen ausschließlich aus den bestehenden, per Paritätstest geprüften Kernen – keine Neuimplementierung.</summary>
public static class AlphaSignals
{
    /// <summary>Version der Signalerzeugung (geht in den Cache-Schlüssel und den Versuchs-Hash ein).</summary>
    public const string Version = "sig-1 (Br0Core " + Br0Core.Version + ")";

    /// <summary>Signalfamilien und die Arten, die sie handeln.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Families = new Dictionary<string, string[]>
    {
        ["v1"] = new[] { "V1" },                 // NY POC Reaction V1
        ["oipp"] = new[] { "OIP-P" },            // Opening Impulse Pullback ohne Deltafilter
        ["br0"] = new[] { "V1", "OIP-P" },       // B/R0: V1 + OIP-P (OIP-P nur vor einem V1-Einstieg am Tag)
    };

    public static string FamilyName(string f) => f switch
    {
        "v1" => "NY POC Reaction V1", "oipp" => "Opening Impulse Pullback (OIP-P)", "br0" => "B/R0 · NY-POC + Eröffnungs-Pullback", _ => f,
    };

    /// <summary>Alle B/R0-Signalkandidaten (V1 + OIP-P) aller Sessions über <see cref="Br0Core"/> – identische Profil- und Detektorlogik wie der Paritätstest.</summary>
    public static List<AlphaSignal> Br0(AlphaDataSet data, decimal tick)
    {
        var all = data.Sessions;
        var byKey = new Dictionary<(string, DateOnly), int>();
        for (int i = 0; i < all.Count; i++) byKey[(all[i].Key, all[i].W.Day)] = i;
        var prof = new Dictionary<int, PoiSessionData?>();
        PoiSessionData? Profile(int? i)
        {
            if (i is not { } ix) return null;
            if (prof.TryGetValue(ix, out var p)) return p;
            var s = all[ix];
            var map = data.Footprint(s);
            return prof[ix] = Br0Core.Profile(s.W, s.Bars, s.Bars.Select(b => map.TryGetValue(b.OpenTime, out var m) ? m : null));
        }
        int? Find(string key, DateOnly d) => byKey.TryGetValue((key, d), out var ix) ? ix : null;

        var res = new List<AlphaSignal>();
        int id = 1;
        for (int i = 0; i < all.Count; i++)
        {
            var s = all[i];
            var pd = NyPocReactionV1.PreviousWeekday(s.W.Day);
            var (lvl, _) = Br0Core.NyPoc(Profile(Find("London", pd)), Profile(Find("NewYork", pd)), tick);
            var map = data.Footprint(s);
            var fps = s.Bars.Select(b => map.TryGetValue(b.OpenTime, out var m) ? m : null).ToList();
            foreach (var x in Br0Core.Signals(s.W, s.Bars, fps, lvl, tick))
                res.Add(new AlphaSignal(id++, x.Kind, x.Session, x.Day, x.Long, x.DecidedAt, x.RefPrice, x.Stop, i, Atr(all, i, x.DecidedAt), x.Reason));
        }
        return res;
    }

    /// <summary>ATR(14) aus 1m-Kerzen bis einschließlich der Kerze, die zu <paramref name="decidedAt"/> schließt; ältere Minuten aus der vorigen Session desselben Schlüssels.</summary>
    public static decimal? Atr(IReadOnlyList<AlphaSession> all, int si, DateTimeOffset decidedAt, int n = 14)
    {
        var bars = new List<Candle>();
        var s = all[si];
        for (int j = si - 1; j >= 0; j--) if (all[j].Key == s.Key) { bars.AddRange(all[j].Bars); break; }
        bars.AddRange(s.Bars.Where(b => b.CloseTime <= decidedAt));
        if (bars.Count < n + 1) return null;
        decimal sum = 0m;
        for (int k = bars.Count - n; k < bars.Count; k++)
        {
            var b = bars[k]; var pc = bars[k - 1].Close;
            sum += Math.Max(b.High - b.Low, Math.Max(Math.Abs(b.High - pc), Math.Abs(b.Low - pc)));
        }
        return Math.Round(sum / n, 4);
    }

    /// <summary>Signale aus dem Cache (je Datenversion und Signalversion) oder neu berechnet und gespeichert.</summary>
    public static List<AlphaSignal> Cached(AlphaDataSet data, decimal tick, string cacheDir)
    {
        Directory.CreateDirectory(cacheDir);
        string key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Version + "|" + tick)))[..8];
        var path = Path.Combine(cacheDir, $"signals-{data.Version}-{key}.json");
        if (File.Exists(path)) return JsonSerializer.Deserialize<List<AlphaSignal>>(File.ReadAllText(path))!;
        var res = Br0(data, tick);
        File.WriteAllText(path, JsonSerializer.Serialize(res));
        return res;
    }
}
