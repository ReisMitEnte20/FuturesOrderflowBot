using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;

namespace TradingBot.DevDashboard.Services.Live;

/// <summary>
/// Lokaler Empfang der ATAS-Bridges: TCP nur auf 127.0.0.1. MEHRERE Charts gleichzeitig – jede Verbindung ist eine eigene Quelle
/// (keine ersetzt eine andere). Verbinden, Zeilen und Trennen laufen in Empfangsreihenfolge über eine begrenzte Warteschlange in die
/// <see cref="ChartSourceRegistry"/> (Zuordnung je Chart; Marktdaten je Instrument nur aus einer Quelle). Ist die Warteschlange voll,
/// wird die Zeile verworfen und GEZÄHLT (BackendDropped) – nie still. Nur lesend: es wird nichts an ATAS zurückgesendet.
/// </summary>
public sealed class AtasLiveListener : BackgroundService
{
    private readonly AtasLiveFeed _feed;
    private readonly ChartSourceRegistry _registry;
    private readonly int _port;
    private readonly Channel<Item> _queue = Channel.CreateBounded<Item>(new BoundedChannelOptions(200_000) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
    private int _nextId;
    public int Port => _port;
    public string? ListenError { get; private set; }

    private readonly record struct Item(int Source, string? Line, string? Event, string? Info);

    public AtasLiveListener(AtasLiveFeed feed, ChartSourceRegistry registry, int port)
    {
        _feed = feed;
        _registry = registry;
        _port = port;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var consumer = Task.Run(() => ConsumeAsync(ct), ct);
        TcpListener listener;
        try
        {
            listener = new TcpListener(IPAddress.Loopback, _port);
            listener.Start();
        }
        catch (SocketException ex)
        {
            ListenError = $"Port {_port} nicht verfügbar: {ex.Message}";
            await consumer;
            return;
        }
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(ct);
                int id = Interlocked.Increment(ref _nextId);
                _ = Task.Run(() => ReadClientAsync(id, client, ct), ct);
            }
        }
        catch (OperationCanceledException) { }
        finally { listener.Stop(); }
    }

    private async Task ReadClientAsync(int id, TcpClient client, CancellationToken ct)
    {
        await _queue.Writer.WriteAsync(new Item(id, null, "connect", client.Client.RemoteEndPoint?.ToString() ?? "?"), ct);
        string reason = "Bridge hat die Verbindung beendet";
        try
        {
            using var reader = new StreamReader(client.GetStream(), Encoding.UTF8);
            while (!ct.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(ct);
                if (line is null) break;
                if (line.Length == 0) continue;
                if (!_queue.Writer.TryWrite(new Item(id, line, null, null))) _feed.NoteBackendDrop(1);
            }
        }
        catch (OperationCanceledException) { reason = "Backend beendet"; }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException) { reason = $"Verbindung abgebrochen ({ex.GetType().Name})"; }
        finally
        {
            try { await _queue.Writer.WriteAsync(new Item(id, null, "disconnect", reason), CancellationToken.None); } catch { }
            try { client.Close(); } catch { }
        }
    }

    private async Task ConsumeAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var it in _queue.Reader.ReadAllAsync(ct))
            {
                if (it.Event == "connect") _registry.OnConnected(it.Source, it.Info ?? "?");
                else if (it.Event == "disconnect") _registry.OnDisconnected(it.Source, it.Info ?? "getrennt");
                else if (it.Line is not null) _registry.Ingest(it.Source, it.Line);
            }
        }
        catch (OperationCanceledException) { }
    }
}
