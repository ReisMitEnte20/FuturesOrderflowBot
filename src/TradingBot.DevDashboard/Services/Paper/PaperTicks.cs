using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;
using TradingBot.Core.Interfaces;
using TradingBot.DevDashboard.Services.Live;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.DevDashboard.Services.Mtf;

/// <summary>
/// Mitschrift der Trades, die ein Paper-Lauf verarbeitet hat (eine Zeile je Trade: Marktzeit, Preis, Volumen, Aggressor) –
/// in genau der Reihenfolge, in der die Engine sie bekam. Grundlage für „Im Replay öffnen“ (Wiederholung statt Kopie).
/// Liegt unter artifacts/paper-runs (gitignored, keine Marktdaten im Repo).
/// </summary>
public static class PaperTicks
{
    public static string Line(MarketTick t) => string.Create(CultureInfo.InvariantCulture,
        $"{{\"t\":\"{t.Timestamp.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'}\",\"p\":{t.Price},\"v\":{t.Volume},\"d\":{(t.Aggressor == AggressorSide.Buy ? 1 : t.Aggressor == AggressorSide.Sell ? -1 : 0)}}}");

    /// <summary>Streamend lesen (Zeile für Zeile), optional nur bis einschließlich <paramref name="cutAt"/>. Unvollständige letzte Zeile wird übersprungen.</summary>
    public static List<MarketTick> Load(string file, DateTimeOffset? cutAt)
    {
        var res = new List<MarketTick>();
        if (!File.Exists(file)) return res;
        using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs, Encoding.UTF8);
        while (sr.ReadLine() is { } line)
        {
            if (Parse(line) is not { } t) continue;
            if (cutAt is { } c && t.Timestamp > c) break;
            res.Add(t);
        }
        return res;
    }

    public static MarketTick? Parse(string line)
    {
        try
        {
            using var d = System.Text.Json.JsonDocument.Parse(line);
            var e = d.RootElement;
            int side = e.GetProperty("d").GetInt32();
            return new MarketTick
            {
                Symbol = "MNQ", Timestamp = AtasLiveFeed.ParseTime(e.GetProperty("t").GetString()!), Price = e.GetProperty("p").GetDecimal(), Volume = e.GetProperty("v").GetDecimal(),
                Aggressor = side > 0 ? AggressorSide.Buy : side < 0 ? AggressorSide.Sell : AggressorSide.Unknown,
            };
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }
}

/// <summary>Setzt das Engine-Symbol auf jeden Trade (die Engine verbucht Positionen je Symbol).</summary>
public sealed class SymbolMappedProvider : IMarketDataProvider
{
    private readonly IMarketDataProvider _inner;
    private readonly string _symbol;
    public SymbolMappedProvider(IMarketDataProvider inner, string symbol) { _inner = inner; _symbol = symbol; }
    public bool IsConnected => _inner.IsConnected;
    public Task ConnectAsync(CancellationToken cancellationToken = default) => _inner.ConnectAsync(cancellationToken);
    public Task DisconnectAsync(CancellationToken cancellationToken = default) => _inner.DisconnectAsync(cancellationToken);
    public async IAsyncEnumerable<MarketTick> SubscribeTicksAsync(string symbol, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var t in _inner.SubscribeTicksAsync(symbol, cancellationToken).ConfigureAwait(false)) yield return t with { Symbol = _symbol };
    }
}

/// <summary>
/// Live-Tradestrom für die Engine (Paper). Zwischen zwei Trades – also wenn die Engine den vorigen Trade vollständig verarbeitet hat
/// (Fills, Strategie, Risk, Order) – ruft er <see cref="Between"/> auf: dort darf der Zustand konsistent gelesen werden.
/// </summary>
public sealed class ChannelTickProvider : IMarketDataProvider
{
    private readonly ChannelReader<MarketTick> _reader;
    public ChannelTickProvider(ChannelReader<MarketTick> reader) { _reader = reader; }
    /// <summary>Aufruf auf dem Engine-Ablauf: true = es wartet gerade kein Trade (Ruhe), false = vor dem nächsten Trade.</summary>
    public Action<bool>? Between { get; set; }
    public bool IsConnected => true;
    public Task ConnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DisconnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public async IAsyncEnumerable<MarketTick> SubscribeTicksAsync(string symbol, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        while (true)
        {
            if (_reader.TryRead(out var t)) { Between?.Invoke(false); yield return t; continue; }
            Between?.Invoke(true);
            if (!await _reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false)) yield break;
        }
    }
}
