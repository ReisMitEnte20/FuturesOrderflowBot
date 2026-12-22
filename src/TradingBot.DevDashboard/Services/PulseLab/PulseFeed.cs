using System.Globalization;
using System.Text;
using System.Text.Json;
using TradingBot.TickStore;

namespace TradingBot.DevDashboard.Services.PulseLab;

// Only recorder files under the configured tick root. No connection to ATAS accounts.
// Polling is demand-driven. A disconnected browser cannot keep a background job alive.
internal sealed class PulseFeed(Func<string> root, string? repoRoot)
{
    private readonly object gate = new();
    private readonly Dictionary<string, Part> readers = new(StringComparer.Ordinal);
    private readonly CmeCalendar market = new();
    private readonly JsonSerializerOptions web = new(JsonSerializerDefaults.Web);
    private string? folder;
    private DateTime day;
    private Tape? feed;
    private string run = "";
    private Task? pending;
    private DateTimeOffset retry, profileCheck;
    private bool reset;
    private Frame frame = new("", "", "", 0, null, [], null, null);
    internal sealed record Frame(string Id, string Symbol, string Day, long Sequence,
        DateTimeOffset? Last, Print[] Prints, JsonElement? Model, string? Error);

    public static void Map(RouteGroupBuilder demo)
    {
        demo.MapGet("/pulse", (PulseFeed feed, string? id, long? after, HttpContext ctx) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            var ip = ctx.Connection.RemoteIpAddress;
            if (ip is null || !System.Net.IPAddress.IsLoopback(ip)
                || ctx.Request.Host.Host is not ("127.0.0.1" or "localhost" or "[::1]"))
                return Results.StatusCode(403);
            return Results.Ok(feed.Read(DateTimeOffset.UtcNow, id, after));
        });
    }

    public object Read(DateTimeOffset now, string? id, long? after)
    {
        lock (gate)
        {
            if (pending?.IsCompleted != false && now >= retry)
            {
                retry = now.AddMilliseconds(450);
                pending = Task.Run(() => Update(now));
            }
            var f = frame;
            long oldest = f.Sequence - f.Prints.Length;
            bool resume = f.Id == id && after is long i && i >= oldest && i <= f.Sequence;
            long start = resume ? after!.Value : oldest;
            bool staleDay = f.Day != TickPaths.Key(market.TradingDay(now.UtcDateTime));
            bool hide = staleDay || f.Error != null;
            return new
            {
                f.Id,
                f.Symbol,
                f.Day,
                f.Sequence,
                start,
                f.Error,
                loading = staleDay && f.Error == null,
                model = hide ? null : f.Model,
                age = f.Last is { } t ? (now - t).TotalSeconds : (double?)null,
                prints = hide ? Array.Empty<Print>() : f.Prints[(int)(start - oldest)..]
            };
        }
    }

    private void Update(DateTimeOffset now)
    {
        try
        {
            var date = market.TradingDay(now.UtcDateTime);
            var next = date.ToDateTime(TimeOnly.MinValue);
            string calendarFile = Path.Combine(repoRoot ?? "", "config", "calendars", "cme-equity-rolls.json");
            var front = RollCalendar.TryLoad(calendarFile, out _)?.Front("MNQ", date);
            if (front == null) { Fail("Rollkalender fehlt oder abgelaufen."); return; }
            var path = TickPaths.ContractDir(root(), front.Code);
            if (day != next || folder != path || reset || feed == null || now >= profileCheck)
            {
                var level = Profile.Load(path, next);
                profileCheck = level == 0 ? now.AddMinutes(2) : DateTimeOffset.MaxValue;
                if (day != next || folder != path || reset || feed == null || level != 0)
                {
                    folder = path;
                    day = next;
                    feed = new Tape(level);
                    run = Guid.NewGuid().ToString("N");
                    readers.Clear();
                    reset = false;
                }
            }

            var files = Profile.Parts(path, day);
            if (!files.Take(readers.Count).SequenceEqual(readers.Keys))
                throw new InvalidDataException("Teile geändert");
            foreach (var file in files)
            {
                if (!readers.TryGetValue(file, out var part))
                    readers[file] = part = new Part();
                part.Append(file, feed, day, now);
                if (feed.Fault != null) { Fail(feed.Fault); return; }
            }
            if (run == frame.Id && frame.Sequence == feed.Prints) return;
            var model = JsonSerializer.SerializeToElement(feed.View(), web);
            var current = new Frame(run, front.Code, TickPaths.Key(date), feed.Prints,
                feed.Time, feed.Recent.ToArray(), model, null);
            lock (gate) frame = current;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
            or JsonException or OverflowException or ArgumentException or FormatException or InvalidOperationException)
        {
            Fail("Recorder nicht auswertbar. Reihenfolge, Datenformat und Zugriff prüfen.");
        }
    }

    private void Fail(string reason)
    {
        reset = true;
        lock (gate)
        {
            frame = new Frame("", "", "", 0, null, [], null, reason);
            retry = retry.AddSeconds(15);
        }
    }

    internal sealed class Part
    {
        private long offset;
        private string rest = "";
        public void Append(string file, Tape tape, DateTime date, DateTimeOffset now)
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long end = stream.Length;
            if (end < offset) throw new InvalidDataException("Verkürzte Aufnahme");
            if (end == offset) return;
            stream.Position = offset;
            byte[] buf = new byte[65536];
            while (offset < end)
            {
                int n = stream.Read(buf, 0, (int)Math.Min(end - offset, buf.Length));
                if (n == 0) throw new EndOfStreamException();
                offset += n;
                string rows = rest + Encoding.UTF8.GetString(buf, 0, n);
                int pos = 0, stop;
                while ((stop = rows.IndexOf('\n', pos)) >= 0)
                {
                    var x = JsonSerializer.Deserialize<Print>(rows[pos..stop]) ?? throw new InvalidDataException();
                    if (Tape.Day(x.t) != date || x.t > now.AddSeconds(5))
                        throw new InvalidDataException("Tickzeit");
                    tape.Push(x);
                    if (tape.Fault != null) return;
                    pos = stop + 1;
                }
                rest = rows[pos..];
                if (rest.Length > 4096) throw new InvalidDataException();
            }
        }
    }
}
