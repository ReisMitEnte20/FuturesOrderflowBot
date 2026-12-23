using System;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using ATAS.Indicators;

namespace OrderFlowTools
{
    /// <summary>
    /// NUR-LESENDER Referenzexport fuer die 4RxV-Paritaet Stufe 2 (docs/genesis/RANGEXV_SPEC.md §8.3).
    /// Schreibt nach dem Laden der Chart-Historie EINMAL alle geschlossenen Kerzen des Charts als JSON Lines in eine Datei
    /// (Format wie die Bar-Zeilen der Live-Bridge, damit rangexv_parity.py sie direkt liest). Kein Netzwerk, keine Order-,
    /// Konto- oder Portfolio-API, kein Zugriff auf andere Indikatoren, keine Zeichnung.
    /// </summary>
    [DisplayName("FOB RangeXV Export (read-only)")]
    public class RangeXvExport : Indicator
    {
        public const string Version = "FOB RangeXV Export 1";

        [Display(Name = "Ausgabeordner (leer = Dokumente\\FOB-RangeXvExport)")]
        public string OutDir { get; set; } = "";

        [Display(Name = "Footprint je Kerze exportieren")]
        public bool WithFootprint { get; set; } = true;

        private bool _done;
        private string _lastFile = "";

        public RangeXvExport() : base(true)
        {
            DenyToChangePanel = true;
            DataSeries[0].IsHidden = true;
        }

        protected override void OnRecalculate() { _done = false; }

        protected override void OnCalculate(int bar, decimal value)
        {
            if (_done || bar < CurrentBar - 1) return;          // erst wenn die geladene Historie vollstaendig berechnet ist
            _done = true;
            try { Export(); } catch (Exception e) { _lastFile = "FEHLER: " + e.Message; }
        }

        private void Export()
        {
            string dir = string.IsNullOrWhiteSpace(OutDir)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "FOB-RangeXvExport") : OutDir;
            Directory.CreateDirectory(dir);
            decimal tick = 0m; string inst = "UNKNOWN", chartType = "", tf = "", ver = "";
            try { if (InstrumentInfo != null) { tick = InstrumentInfo.TickSize; inst = InstrumentInfo.Instrument ?? inst; } } catch { }
            try { chartType = ChartInfo?.ChartType ?? ""; tf = ChartInfo?.TimeFrame ?? ""; } catch { }
            try { ver = FileVersionInfo.GetVersionInfo(typeof(Indicator).Assembly.Location).FileVersion ?? ""; } catch { }
            int last = CurrentBar - 2;                            // CurrentBar - 1 ist die laufende Kerze
            string safe = string.Concat(inst.Split(Path.GetInvalidFileNameChars()));
            string file = Path.Combine(dir, $"rangexv-{safe}-{tf}-tick{N(tick)}-{DateTime.UtcNow:yyyyMMdd-HHmmss}.ndjson");
            string tmp = file + ".tmp";
            using (var w = new StreamWriter(tmp, false, new UTF8Encoding(false), 1 << 20))
            {
                var first = last >= 0 ? GetCandle(0) : null;
                w.Write("{\"type\":\"hello\",\"schema\":\"rangexv-export-1\",\"exporter\":\"" + Version + "\",\"instrument\":\"" + Esc(inst) +
                        "\",\"tickSize\":" + N(tick) + ",\"chartType\":\"" + Esc(chartType) + "\",\"timeFrame\":\"" + Esc(tf) +
                        "\",\"atasVersion\":\"" + Esc(ver) + "\",\"bars\":" + (last + 1) + ",\"loadedFromUtc\":\"" +
                        (first != null ? Iso(first.Time) : "") + "\",\"exportedUtc\":\"" + Iso(DateTime.UtcNow) + "\"}\n");
                var sb = new StringBuilder(512);
                for (int i = 0; i <= last; i++)
                {
                    IndicatorCandle c;
                    try { c = GetCandle(i); } catch { continue; }
                    if (c == null) continue;
                    bool ns = false;
                    try { ns = IsNewSession(i); } catch { }
                    sb.Clear();
                    sb.Append("{\"type\":\"bar\",\"seq\":").Append(i).Append(",\"bar\":").Append(i).Append(",\"closed\":true,\"ns\":")
                      .Append(ns ? "true" : "false").Append(",\"hist\":true,\"t\":\"").Append(Iso(c.Time)).Append("\",\"tLast\":\"")
                      .Append(Iso(c.LastTime)).Append('"');
                    Num(sb, "o", c.Open); Num(sb, "h", c.High); Num(sb, "l", c.Low); Num(sb, "c", c.Close); Num(sb, "v", c.Volume);
                    Num(sb, "bid", c.Bid); Num(sb, "ask", c.Ask); Num(sb, "delta", c.Delta); Num(sb, "ticks", c.Ticks);
                    Num(sb, "maxDelta", c.MaxDelta); Num(sb, "minDelta", c.MinDelta);
                    if (WithFootprint)
                    {
                        sb.Append(",\"fp\":[");
                        bool f = true;
                        try
                        {
                            foreach (var p in c.GetAllPriceLevels())
                            {
                                if (!f) sb.Append(',');
                                f = false;
                                sb.Append("{\"p\":").Append(N(p.Price)).Append(",\"b\":").Append(N(p.Bid)).Append(",\"a\":").Append(N(p.Ask)).Append('}');
                            }
                        }
                        catch { }
                        sb.Append(']');
                    }
                    sb.Append("}\n");
                    w.Write(sb.ToString());
                }
            }
            File.Move(tmp, file, true);
            _lastFile = file;
        }

        private static string Iso(DateTime t) =>
            (t.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(t, DateTimeKind.Utc) : t.ToUniversalTime())
            .ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ", CultureInfo.InvariantCulture);

        private static string N(decimal d) => d.ToString(CultureInfo.InvariantCulture);
        private static void Num(StringBuilder sb, string k, decimal v) => sb.Append(",\"").Append(k).Append("\":").Append(N(v));
        private static string Esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
