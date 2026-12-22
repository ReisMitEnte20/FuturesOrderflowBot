using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using ATAS.Indicators;
using MarketDataType = ATAS.Indicators.MarketDataType;
using TradeDirection = ATAS.Indicators.TradeDirection;

namespace FobApiProbe
{
    /// <summary>
    /// „FOB API-Probe (nur lesend)“ – misst, was die öffentliche ATAS-Historien-API des aktiven Datenfeeds wirklich liefert.
    ///
    /// NUR LESEND: ein <see cref="Indicator"/> ohne Order-/Konto-API und ohne Netzwerkaufruf. Genutzt werden ausschließlich:
    ///  - <c>DataProvider.OnlineDataProvider.GetCumulativeTradesMaxDepth/SessionLimit</c> je <see cref="CumulativeTradesMode"/>;
    ///  - <c>RequestForCumulativeTrades</c> → <c>OnCumulativeTradesResponse</c> (Einzelticks aus <c>CumulativeTrade.Ticks</c>).
    /// Ablauf: nacheinander (immer nur EINE offene Anfrage) die Stufen aus <see cref="Plan"/> (relativ zu jetzt) und die Referenzfenster
    /// aus <see cref="RefWindows"/>. Je Stufe: Antwortzeit, kumulierte Trades, Einzelticks, Volumen, Käufer/Verkäufer, erster/letzter Tick,
    /// ob die Antwort vor dem angefragten Beginn abbricht. Referenzfenster werden zusätzlich als Einzelticks gespeichert (Vergleich mit
    /// Live-Mitschnitt und Replay). Ist eine Stufe abgeschnitten (Feed-Tiefe erreicht), werden größere Stufen NICHT mehr angefragt.
    /// Läuft nur im Live-Modus (nicht in der ATAS-Wiedergabe). Der ATAS-Cache wird nicht gelesen.
    /// </summary>
    [DisplayName("FOB API-Probe (nur lesend)")]
    public class FobApiProbe : Indicator
    {
        public const string ProbeVersion = "1.1.0";

        [Display(Name = "Ausgabeordner (leer = ticksRoot aus %APPDATA%\\FOB\\fob-local.json + \\_api_probe)")]
        public string OutDir { get; set; } = "";

        [Display(Name = "Stufen relativ zu jetzt (z. B. 5m,1h,8d)")]
        public string Plan { get; set; } = "5m,1h,8d";

        [Display(Name = "Referenzfenster UTC (start/ende; mehrere mit ';')")]
        public string RefWindows { get; set; } = "";

        [Display(Name = "Kurzfenster weit zurück: Tage (10 min um 15:00 UTC, Wochenende -> Freitag)")]
        public string OldWindowDays { get; set; } = "8,10,14,30,60,120,240,365,730";

        [Display(Name = "Zeitlimit je Anfrage (Sekunden)")]
        public int TimeoutSeconds { get; set; } = 300;

        private readonly object _gate = new();
        private readonly List<Dictionary<string, object?>> _steps = new();
        private readonly Dictionary<string, object?> _report = new();
        private bool _started;
        private string _out = "", _file = "", _instrument = "";
        private Thread? _worker;
        private volatile bool _stop;
        private int _pendingId = -1;
        private Step? _cur;
        private readonly ManualResetEventSlim _done = new(false);

        private sealed class Step
        {
            public string Name = "", Kind = "";
            public DateTime From, To;
            public bool SaveTicks;
            public Stopwatch Sw = new();
            public long Cum, Ticks, NoTicks, NonTrade, Outside;
            public decimal Vol, Buy, Sell;
            public DateTime? First, Last;
            public bool Unordered; public DateTime PrevT = DateTime.MinValue;
            public StreamWriter? TickOut; public string? TickFile;
            public string? Mode;
            public List<string> Errors = new();
        }

        public FobApiProbe() : base(true) { DenyToChangePanel = true; }

        protected override void OnCalculate(int bar, decimal value)
        {
            if (_started || bar < CurrentBar - 1) return;   // erst nach dem historischen Rechenlauf
            _started = true;
            try { Start(); } catch (Exception ex) { _report["startError"] = ex.Message; Save(); }
        }

        private static string? ResolveOut(string configured)
        {
            if (!string.IsNullOrWhiteSpace(configured)) return configured.Trim();
            try
            {
                var f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FOB", "fob-local.json");
                if (!File.Exists(f)) return null;
                using var doc = JsonDocument.Parse(File.ReadAllText(f));
                return doc.RootElement.TryGetProperty("ticksRoot", out var t) && t.GetString() is { Length: > 0 } r ? Path.Combine(r, "_api_probe") : null;
            }
            catch { return null; }
        }

        private void Start()
        {
            _instrument = InstrumentInfo?.Instrument ?? "unbekannt";
            _out = ResolveOut(OutDir) ?? "";
            if (_out == "") return;   // kein Ziel -> nichts schreiben (kein stiller Rückfall auf C:)
            Directory.CreateDirectory(_out);
            var stamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
            _file = Path.Combine(_out, $"api_probe_{Safe(_instrument)}_{stamp}.json");
            _report["probe"] = "FobApiProbe/" + ProbeVersion;
            _report["instrument"] = _instrument;
            _report["tickSize"] = InstrumentInfo?.TickSize;
            _report["startedUtc"] = DateTime.UtcNow;
            bool? replay = null;
            try { replay = (DataProvider?.OnlineDataProvider as IMarketDataModeProvider ?? DataProvider?.GetService<IMarketDataModeProvider>())?.IsReplay; } catch { }
            _report["isReplay"] = replay;
            _report["feed"] = ReadFeed();
            _report["steps"] = _steps;
            if (replay != false)
            {
                _report["result"] = "nicht ausgeführt: ATAS-Wiedergabe oder Modus unbekannt (die Probe misst nur den echten Datenfeed)";
                Save(); return;
            }
            Save();
            _worker = new Thread(Run) { IsBackground = true, Name = "FobApiProbe" };
            _worker.Start();
        }

        private Dictionary<string, object?> ReadFeed()
        {
            var feed = new Dictionary<string, object?>();
            try
            {
                var p = DataProvider?.OnlineDataProvider;
                if (p is null) { feed["error"] = "kein OnlineDataProvider"; return feed; }
                feed["provider"] = p.GetType().Name;
                foreach (CumulativeTradesMode m in Enum.GetValues(typeof(CumulativeTradesMode)))
                {
                    try { feed[m.ToString()] = new { maxDepthHours = Math.Round(p.GetCumulativeTradesMaxDepth(m).TotalHours, 2), sessionLimit = p.GetCumulativeTradesSessionLimit(m) }; }
                    catch (Exception ex) { feed[m.ToString()] = new { error = ex.Message }; }
                }
                feed["defaultRequestMode"] = new CumulativeTradesRequest(DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow, 0, 0).Mode.ToString();
            }
            catch (Exception ex) { feed["error"] = ex.Message; }
            return feed;
        }

        private static TimeSpan? ParseSpan(string s)
        {
            s = s.Trim().ToLowerInvariant(); if (s.Length < 2) return null;
            if (!double.TryParse(s[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return null;
            return s[^1] switch { 'm' => TimeSpan.FromMinutes(n), 'h' => TimeSpan.FromHours(n), 'd' => TimeSpan.FromDays(n), _ => null };
        }

        private void Run()
        {
            try
            {
                var now = DateTime.UtcNow;
                // Referenzfenster zuerst (klein, mit Einzeltick-Ausgabe), dann die Stufen aufsteigend.
                foreach (var w in (RefWindows ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var parts = w.Split('/');
                    if (parts.Length != 2 || !DateTime.TryParse(parts[0], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var a)
                        || !DateTime.TryParse(parts[1], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var b) || b <= a)
                    { AddError("Referenzfenster nicht lesbar: " + w); continue; }
                    Execute(new Step { Name = $"ref {a:yyyy-MM-ddTHH:mm}Z..{b:HH:mm}Z", Kind = "ref", From = a, To = b, SaveTicks = true });
                    if (_stop) return;
                }
                // 1.1.0: kurze Fenster weit zurück. Trennt „Abfrage höchstens 7 Tage lang“ von „Historie höchstens 7 Tage tief“.
                foreach (var tok in (OldWindowDays ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (!int.TryParse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture, out var back) || back < 1) { AddError("Tage nicht lesbar: " + tok); continue; }
                    var day = now.Date.AddDays(-back);
                    while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) day = day.AddDays(-1);
                    var a = day.AddHours(15);
                    Execute(new Step { Name = $"alt -{back}d {a:yyyy-MM-ddTHH:mm}Z+10m", Kind = "old", From = a, To = a.AddMinutes(10), SaveTicks = true });
                    if (_stop) return;
                }
                foreach (var tok in (Plan ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (ParseSpan(tok) is not { } span) { AddError("Stufe nicht lesbar: " + tok); continue; }
                    var st = new Step { Name = tok, Kind = "relative", From = now - span, To = now };
                    Execute(st);
                    if (_stop) return;
                    // Abgeschnitten (erster Tick > 6 h nach dem angefragten Beginn) -> Feed-Tiefe erreicht, größere Stufen sparen.
                    if (st.First is { } f && f - st.From > TimeSpan.FromHours(6) && span > TimeSpan.FromHours(12))
                    { lock (_gate) _report["stoppedAfter"] = $"{tok}: Antwort beginnt {f:yyyy-MM-ddTHH:mm}Z statt {st.From:yyyy-MM-ddTHH:mm}Z -> Feed-Tiefe erreicht, größere Stufen nicht angefragt"; break; }
                    if (st.Ticks == 0 && st.Cum == 0 && span >= TimeSpan.FromDays(1))
                    { lock (_gate) _report["stoppedAfter"] = $"{tok}: leere Antwort -> größere Stufen nicht angefragt"; break; }
                }
                lock (_gate) _report["result"] = "fertig";
            }
            catch (Exception ex) { lock (_gate) _report["result"] = "Fehler: " + ex.Message; }
            finally { lock (_gate) _report["finishedUtc"] = DateTime.UtcNow; Save(); }
        }

        private void Execute(Step st)
        {
            var req = new CumulativeTradesRequest(st.From, st.To, 0, 0);
            st.Mode = req.Mode.ToString();
            if (st.SaveTicks)
            {
                st.TickFile = Path.Combine(_out, $"ticks_{Safe(_instrument)}_{st.From:yyyyMMddTHHmmss}Z_{st.To:yyyyMMddTHHmmss}Z_{DateTime.UtcNow:yyyyMMddTHHmmss}Z.ndjson");
                st.TickOut = new StreamWriter(st.TickFile, false, new UTF8Encoding(false));
            }
            _done.Reset();
            lock (_gate) { _cur = st; _pendingId = req.RequestId; }
            st.Sw.Start();
            try { RequestForCumulativeTrades(req); }
            catch (Exception ex) { st.Errors.Add("Anfrage: " + ex.Message); _done.Set(); }
            bool answered = _done.Wait(TimeSpan.FromSeconds(Math.Max(10, TimeoutSeconds)));
            st.Sw.Stop();
            lock (_gate) { _cur = null; _pendingId = -1; }
            try { st.TickOut?.Dispose(); } catch { }
            var row = new Dictionary<string, object?>
            {
                ["step"] = st.Name, ["kind"] = st.Kind, ["mode"] = st.Mode, ["requestedFromUtc"] = st.From, ["requestedToUtc"] = st.To,
                ["answered"] = answered, ["seconds"] = Math.Round(st.Sw.Elapsed.TotalSeconds, 2),
                ["cumulativeTrades"] = st.Cum, ["ticks"] = st.Ticks, ["cumulativeWithoutTicks"] = st.NoTicks, ["nonTradeTicks"] = st.NonTrade,
                ["ticksOutsideRequest"] = st.Outside, ["volume"] = st.Vol, ["buyVolume"] = st.Buy, ["sellVolume"] = st.Sell,
                ["unknownVolume"] = st.Vol - st.Buy - st.Sell, ["firstTickUtc"] = st.First, ["lastTickUtc"] = st.Last,
                ["ticksInTimeOrder"] = !st.Unordered, ["tickFile"] = st.TickFile == null ? null : Path.GetFileName(st.TickFile),
                ["errors"] = st.Errors,
            };
            lock (_gate) _steps.Add(row);
            Save();
        }

        protected override void OnCumulativeTradesResponse(CumulativeTradesRequest request, IEnumerable<CumulativeTrade> cumulativeTrades)
        {
            Step? st;
            lock (_gate) st = request.RequestId == _pendingId ? _cur : null;
            if (st is null) return;   // fremde/verspätete Anfrage
            try
            {
                foreach (var ct in cumulativeTrades ?? Enumerable.Empty<CumulativeTrade>())
                {
                    st.Cum++;
                    if (ct.Ticks is null || ct.Ticks.Count == 0) { st.NoTicks++; continue; }
                    foreach (var t in ct.Ticks)
                    {
                        if (t.DataType != MarketDataType.Trade) { st.NonTrade++; if (t.Volume <= 0) continue; }
                        var tu = t.Time.Kind == DateTimeKind.Local ? t.Time.ToUniversalTime() : DateTime.SpecifyKind(t.Time, DateTimeKind.Utc);
                        if (tu < st.From || tu >= st.To) st.Outside++;
                        var side = t.Direction != TradeDirection.Between ? t.Direction : ct.Direction;
                        st.Ticks++; st.Vol += t.Volume;
                        if (side == TradeDirection.Buy) st.Buy += t.Volume; else if (side == TradeDirection.Sell) st.Sell += t.Volume;
                        st.First = st.First is { } f && f <= tu ? f : tu; st.Last = st.Last is { } l && l >= tu ? l : tu;
                        if (tu < st.PrevT) st.Unordered = true; st.PrevT = tu;
                        st.TickOut?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                            $"{{\"t\":\"{tu:yyyy-MM-ddTHH:mm:ss.fffffff}Z\",\"p\":{t.Price},\"v\":{t.Volume},\"d\":\"{(side == TradeDirection.Buy ? "Buy" : side == TradeDirection.Sell ? "Sell" : "")}\",\"td\":\"{t.Direction}\",\"cd\":\"{ct.Direction}\"}}"));
                    }
                }
            }
            catch (Exception ex) { st.Errors.Add("Antwort: " + ex.Message); }
            finally { _done.Set(); }
        }

        private void AddError(string e) { lock (_gate) { if (!_report.ContainsKey("errors")) _report["errors"] = new List<string>(); ((List<string>)_report["errors"]!).Add(e); } Save(); }

        private void Save()
        {
            if (_file == "") return;
            try
            {
                string json; lock (_gate) json = JsonSerializer.Serialize(_report, new JsonSerializerOptions { WriteIndented = true });
                var tmp = _file + ".tmp"; File.WriteAllText(tmp, json); File.Move(tmp, _file, true);
            }
            catch { }
        }

        private static string Safe(string s) => new(s.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());

        protected override void OnDispose()
        {
            _stop = true; _done.Set();
            base.OnDispose();
        }
    }
}
