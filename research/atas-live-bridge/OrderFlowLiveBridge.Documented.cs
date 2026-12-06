using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using ATAS.Indicators;
using ATAS.Indicators.Technical;

namespace OrderFlowTools
{
    /// <summary>
    /// Bridge 4 – nur DOKUMENTIERTE Wege (Standard-Build für die Replay-Abnahme):
    ///  • Original:        Kerzen-/Footprint-Daten der Chartinstanz (GetCandle, GetAllPriceLevels, MaxVolumePriceInfo, MaxTickPriceInfo).
    ///  • Zweite Instanz:  öffentliche Indikatorklassen, über Add() eingebettet und wie im Workspace konfiguriert; gelesen werden
    ///                     ausschließlich ihre öffentlichen DataSeries. ATAS rechnet sie selbst – es sind NICHT die Originalinstanzen.
    ///  • Nachbau:         aus denselben Kerzen-/Footprint-Daten selbst berechnet (Volumenprofil POC/VAH/VAL, Vortageslinien).
    /// Keine privaten Felder, keine Reflexion in ATAS-Interna, keine Order-/Konto-API.
    /// Heavy Absorption und HVN (FuturesFlow) haben keine öffentliche Ausgabe – sie werden hier NICHT gelesen.
    /// </summary>
    public partial class OrderFlowLiveBridge
    {
        // Einstellungen laut Trading321.ws (gespeichert 27.11.2026 06:13), je Instanz wörtlich.
        internal static readonly (string Key, string Value)[] DeltaWorkspaceSettings =
        {
            ("Mode", "candles"), ("MinimizedMode", "false"), ("ShowCurrentValues", "true"), ("BarsDirection", "any"), ("DeltaTypes", "any"),
            ("Filter", "300"), ("ShowDivergence", "false"), ("ShowAbsorptionDots", "true"), ("AbsorptionDeltaThreshold", "250"), ("ShowVolume", "false"),
        };
        internal static readonly (string Key, string Value)[] SuperTrendWorkspaceSettings = { ("Period", "14"), ("Multiplier", "1.7") };
        internal static readonly (string Key, string Value)[] ImbalanceWorkspaceSettings =
        {
            ("Ratio", "1"), ("VolumeFilter", "0"), ("MinimumDifference", "0"), ("IgnoreZeroValues", "false"), ("ShowTop", "true"), ("ShowBot", "true"),
        };
        internal static readonly (string Key, string Value)[] OfkWorkspaceSettings =
        {
            ("JsonPath", @"C:\OFK_Atas_GEX\OFK_GEX_Pipeline\data\full_levels_NQ.json"), ("RefreshMinutes", "5"), ("EnableBlockingFilters", "true"),
            ("ShowScoreText", "false"),   // nur Anzeige; die zweite Instanz zeichnet keinen Text in deinen Chart
        };

        private string _twinErrors = "";

        /// <summary>Zweite Instanzen anlegen. Charts = wo die ORIGINALinstanz laut Workspace liegt; Series = gelesene DataSeries-Indizes.</summary>
        private void AddDocumentedTwins()
        {
            _twins.Add(MakeTwin("VWAP#2", new VWAP(), VwapWorkspaceSettings, "VWAP/TWAP (Close, Daily)", "1m,5m,4RXV", new[] { 0 }));
            _twins.Add(MakeTwin("CVD#2", new CumulativeDelta(), CvdWorkspaceSettings, "CVD - Cumulative Volume Delta (candles, defaultSession)", "5m", new[] { 1 }));
            _twins.Add(MakeTwin("Delta#2", new Delta(), DeltaWorkspaceSettings, "Delta (Bars, 300, Absorptionspunkte ab 250)", "4RXV", new[] { 2, 10 }));
            _twins.Add(MakeTwin("SuperTrend#2", new SuperTrend(), SuperTrendWorkspaceSettings, "Super Trend (14, 1.7)", "5m", new[] { 0, 1, 2 }));
            _twins.Add(MakeTwin("ImbalanceRatio#2", new ImbalanceRatio(), ImbalanceWorkspaceSettings, "Imbalance Ratio (1, 0, 0) – im Chart ausgeblendet", "1m,5m,4RXV", new[] { 0 }));
            try { _twins.Add(MakeTwin("OFKContext#2", NewOfk(), OfkWorkspaceSettings, "OFK NQ Context Score (öffentliche DataSeries)", "1m", new[] { 0, 1, 2, 3, 4 })); }
            catch (Exception e) { _twinErrors += "OFKContext#2: " + e.GetType().Name + " (DLL nicht ladbar) "; }
        }

        // Eigene Methode: fehlt OFK_Atas_GEX.dll, scheitert nur dieser Aufruf (beim JIT), nicht die Bridge.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Indicator NewOfk() => new OFK_GEX.OFK_NQ_ContextScore();

        private static void HideTwinSeries(Indicator ind)
        {
            try { foreach (var ds in ind.DataSeries) ds.IsHidden = true; } catch { }
        }

        internal string ChartKey()
        {
            string inst = "UNKNOWN", ct = "", tf = "";
            try { inst = InstrumentInfo?.Instrument ?? inst; } catch { }
            try { ct = ChartInfo?.ChartType ?? ""; tf = ChartInfo?.TimeFrame ?? ""; } catch { }
            return inst + "|" + ct + "|" + tf;
        }

        /// <summary>Value-Area-Prozent der Plattform (PlatformSettings.ValueAreaPercent, öffentliche API); 70, falls nicht gesetzt.</summary>
        private decimal VaPercent()
        {
            try { var v = Convert.ToDecimal(PlatformSettings.ValueAreaPercent, CultureInfo.InvariantCulture); if (v > 0 && v <= 100) return v; } catch { }
            return 70m;
        }

        // ================================================================== Nachbau-Zustand
        private sealed class Profile
        {
            public string Name;
            public DateTime Start = DateTime.MinValue;
            public int LastBar = -1;
            public readonly Dictionary<decimal, decimal> Closed = new();
        }
        private readonly Profile _vp15 = new() { Name = "VP m15" }, _vpWeek = new() { Name = "VP Woche" };
        private int _prevDayFor = -1;
        private string _prevDayJson = "null";

        private void ResetDerived()
        {
            foreach (var p in new[] { _vp15, _vpWeek }) { p.Start = DateTime.MinValue; p.LastBar = -1; p.Closed.Clear(); }
            _prevDayFor = -1; _prevDayJson = "null";
        }

        private static DateTime Utc(DateTime t) => t.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(t, DateTimeKind.Utc) : t.ToUniversalTime();
        private static DateTime Key15(DateTime t) { var u = Utc(t); return new DateTime(u.Year, u.Month, u.Day, u.Hour, u.Minute / 15 * 15, 0, DateTimeKind.Utc); }
        // CME-Woche: öffnet So 22/23 Uhr UTC. +2 h verschiebt den Wochenbeginn auf Montag 00–01 Uhr → Montag-Woche.
        private static DateTime KeyWeek(DateTime t) { var d = Utc(t).AddHours(2).Date; return d.AddDays(-(((int)d.DayOfWeek + 6) % 7)); }

        private void AddBar(Profile p, Func<DateTime, DateTime> key, int i)
        {
            IndicatorCandle c;
            try { c = GetCandle(i); } catch { return; }
            if (c == null) return;
            var k = key(c.Time);
            if (k != p.Start) { p.Start = k; p.Closed.Clear(); }
            try { foreach (var l in c.GetAllPriceLevels()) p.Closed[l.Price] = (p.Closed.TryGetValue(l.Price, out var v) ? v : 0) + l.Volume; } catch { }
            p.LastBar = i;
        }

        /// <summary>Geschlossene Kerzen bis lastClosed ins Profil übernehmen (beim ersten Mal ab Periodenbeginn rückwärts gesucht).</summary>
        private void CatchUp(Profile p, Func<DateTime, DateTime> key, int lastClosed)
        {
            if (lastClosed < 0) return;
            if (p.LastBar < 0)
            {
                int start = lastClosed;
                try
                {
                    var k = key(GetCandle(lastClosed).Time);
                    while (start > 0 && lastClosed - start < 30000 && key(GetCandle(start - 1).Time) == k) start--;
                }
                catch { }
                p.LastBar = start - 1;
            }
            for (int i = p.LastBar + 1; i <= lastClosed; i++) AddBar(p, key, i);
        }

        private string ProfileJson(Profile p, Func<DateTime, DateTime> key, IndicatorCandle current, bool currentIsClosed)
        {
            var lv = new Dictionary<decimal, decimal>(p.Closed);
            var k = key(current.Time);
            if (k != p.Start) lv.Clear();
            if (!currentIsClosed || k != p.Start)
                try { foreach (var l in current.GetAllPriceLevels()) lv[l.Price] = (lv.TryGetValue(l.Price, out var v) ? v : 0) + l.Volume; } catch { }
            if (lv.Count == 0) return "null";
            var prices = lv.Keys.OrderBy(x => x).ToArray();
            decimal total = 0, maxV = -1; int poc = 0;
            for (int n = 0; n < prices.Length; n++) { var v = lv[prices[n]]; total += v; if (v > maxV) { maxV = v; poc = n; } }
            // Value Area: ab POC jeweils die größere benachbarte Preisstufe hinzunehmen, bis ValueAreaPercent erreicht ist.
            decimal vaPct = VaPercent();
            int lo = poc, hi = poc; decimal inVa = maxV, target = total * vaPct / 100m;
            while (inVa < target && (lo > 0 || hi < prices.Length - 1))
            {
                decimal up = hi < prices.Length - 1 ? lv[prices[hi + 1]] : -1, dn = lo > 0 ? lv[prices[lo - 1]] : -1;
                if (up >= dn) { hi++; inVa += up; } else { lo--; inVa += dn; }
            }
            return "{\"start\":\"" + Iso(k) + "\",\"poc\":" + N(prices[poc]) + ",\"vah\":" + N(prices[hi]) + ",\"val\":" + N(prices[lo]) + ",\"vol\":" + N(total)
                 + ",\"levels\":" + prices.Length + ",\"vaPct\":" + N(vaPct) + "}";
        }

        /// <summary>Vortageslinien (Nachbau): OHLC der letzten abgeschlossenen ATAS-Session (Grenzen laut IsNewSession).</summary>
        private string PrevDayJson(int bar)
        {
            int s2 = -1;
            for (int i = bar; i >= 0 && bar - i < 60000; i--) { bool ns = false; try { ns = IsNewSession(i); } catch { } if (ns) { s2 = i; break; } }
            if (s2 <= 0) return "null";
            if (s2 == _prevDayFor) return _prevDayJson;
            int s1 = -1;
            for (int i = s2 - 1; i >= 0 && s2 - i < 60000; i--) { bool ns = false; try { ns = IsNewSession(i); } catch { } if (ns) { s1 = i; break; } }
            if (s1 < 0) { _prevDayFor = s2; _prevDayJson = "null"; return _prevDayJson; }
            decimal h = decimal.MinValue, l = decimal.MaxValue;
            for (int i = s1; i < s2; i++) { var c = GetCandle(i); if (c.High > h) h = c.High; if (c.Low < l) l = c.Low; }
            var a = GetCandle(s1); var z = GetCandle(s2 - 1);
            _prevDayFor = s2;
            _prevDayJson = "{\"from\":\"" + Iso(a.Time) + "\",\"to\":\"" + Iso(z.LastTime) + "\",\"o\":" + N(a.Open) + ",\"h\":" + N(h) + ",\"l\":" + N(l) + ",\"c\":" + N(z.Close) + "}";
            return _prevDayJson;
        }

        // ================================================================== Nachricht je Kerze
        /// <summary>Alle dokumentiert zugänglichen Werte zur selben Kerze und Marktzeit (tm) – Typ „chartvals“, access = dokumentiert.</summary>
        private void SendDocumentedValues(int i, bool closed, IndicatorCandle c, bool history)
        {
            if (history) return;   // nachgesendete Kerzen: nur OHLC/Delta (Twins via „ind“); Profile holen sie beim ersten Live-Wert nach
            int lastClosed = closed ? i : i - 1;
            CatchUp(_vp15, Key15, lastClosed);
            CatchUp(_vpWeek, KeyWeek, lastClosed);
            var sb = new StringBuilder(2000);
            sb.Append("{\"type\":\"chartvals\",\"seq\":").Append(NextSeq()).Append(",\"chartKey\":\"").Append(Escape(ChartKey())).Append("\",\"access\":\"dokumentiert\",\"bar\":").Append(i)
              .Append(",\"closed\":").Append(closed ? "true" : "false").Append(",\"hist\":false")
              .Append(",\"t\":\"").Append(Iso(c.Time)).Append("\",\"tLast\":\"").Append(Iso(c.LastTime)).Append("\",\"tm\":\"").Append(Iso(KnownAt(c))).Append("\",\"inst\":[");
            // Original: Kerze (Max-Level = gelbe Zelle im Footprint)
            sb.Append("{\"id\":\"Kerze\",\"k\":\"Original\",\"label\":\"Kerzen-/Footprint-Daten (GetCandle)\",\"charts\":\"1m,5m,4RXV\",\"v\":{");
            sb.Append("\"delta\":").Append(N(c.Delta)).Append(",\"maxDelta\":").Append(N(c.MaxDelta)).Append(",\"minDelta\":").Append(N(c.MinDelta))
              .Append(",\"volume\":").Append(N(c.Volume)).Append(",\"close\":").Append(N(c.Close));
            try { var m = c.MaxVolumePriceInfo; if (m != null) sb.Append(",\"maxVolPrice\":").Append(N(m.Price)).Append(",\"maxVol\":").Append(N(m.Volume)); } catch { }
            try { var m = c.MaxTickPriceInfo; if (m != null) sb.Append(",\"maxTickPrice\":").Append(N(m.Price)).Append(",\"maxTicks\":").Append(m.Ticks.ToString(CultureInfo.InvariantCulture)); } catch { }
            sb.Append("}}");
            // Zweite Instanzen: öffentliche DataSeries
            foreach (var t in _twins)
            {
                sb.Append(",{\"id\":\"").Append(Escape(t.Id)).Append("\",\"k\":\"zweite Instanz\",\"label\":\"").Append(Escape(t.Label)).Append("\",\"charts\":\"").Append(t.Charts)
                  .Append("\",\"failed\":").Append(t.Failed.Count).Append(",\"v\":{");
                var list = t.Ind.DataSeries.ToList();
                bool first = true;
                foreach (var idx in t.Series)
                {
                    if (idx >= list.Count) continue;
                    var ds = list[idx];
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append('"').Append(Escape(ds.Name ?? ("#" + idx))).Append("\":").Append(SeriesJson(ds, i));
                }
                sb.Append('}');
                if (t.Id == "Delta#2" && list.Count > 10) sb.Append(",\"markers\":{\"Absorption Dots\":{\"window\":").Append(CandleWindow(list[10], i, 30)).Append("}}");
                sb.Append('}');
            }
            // Nachbau
            sb.Append(",{\"id\":\"VP m15\",\"k\":\"Nachbau\",\"label\":\"Volumenprofil je 15 min aus Footprint (wie Volume Profile & TPO m15)\",\"charts\":\"1m,4RXV\",\"v\":")
              .Append(ProfileJson(_vp15, Key15, c, closed)).Append('}');
            sb.Append(",{\"id\":\"VP Woche\",\"k\":\"Nachbau\",\"label\":\"Wochenprofil aus Footprint (wie Volume Profile & TPO weekly)\",\"charts\":\"5m\",\"v\":")
              .Append(ProfileJson(_vpWeek, KeyWeek, c, closed)).Append('}');
            string pd = "null";
            try { pd = PrevDayJson(i); } catch { }
            sb.Append(",{\"id\":\"Vortag\",\"k\":\"Nachbau\",\"label\":\"Vortageslinien aus Kerzen (wie Daily Lines previousDay)\",\"charts\":\"1m,5m,4RXV\",\"v\":").Append(pd).Append('}');
            sb.Append("]}");
            Enqueue("chartvals", sb.ToString());
        }

        private static string SeriesJson(IDataSeries ds, int i)
        {
            try
            {
                switch (ds)
                {
                    case ValueDataSeries v: return N(v[i]);
                    case CandleDataSeries cs: { var x = cs[i]; return x == null ? "null" : "[" + N(x.Open) + "," + N(x.High) + "," + N(x.Low) + "," + N(x.Close) + "]"; }
                    case PriceSelectionDataSeries ps:
                        {
                            var l = ps[i];
                            if (l == null) return "[]";
                            var sb = new StringBuilder("[");
                            int n = 0;
                            foreach (var s in l.ToList())
                            {
                                if (n++ > 0) sb.Append(',');
                                sb.Append("{\"lo\":").Append(N(s.MinimumPrice)).Append(",\"hi\":").Append(N(s.MaximumPrice)).Append(",\"side\":\"").Append(s.SelectionSide).Append("\"}");
                                if (n >= 40) break;
                            }
                            return sb.Append(']').ToString();
                        }
                }
            }
            catch { }
            return "null";
        }

        /// <summary>Fenster der letzten n Kerzen einer Kerzen-Datenreihe: nur Kerzen mit Wert ≠ 0 (z. B. Absorptionspunkte).</summary>
        private static string CandleWindow(IDataSeries ds, int bar, int n)
        {
            var sb = new StringBuilder("{");
            int k = 0;
            try
            {
                if (ds is CandleDataSeries cs)
                    for (int i = Math.Max(0, bar - n); i <= bar; i++)
                    {
                        var x = cs[i];
                        if (x == null || (x.Open == 0 && x.High == 0 && x.Low == 0 && x.Close == 0)) continue;
                        if (k++ > 0) sb.Append(',');
                        sb.Append('"').Append(i).Append("\":[").Append(N(x.Open)).Append(',').Append(N(x.High)).Append(',').Append(N(x.Low)).Append(',').Append(N(x.Close)).Append(']');
                    }
            }
            catch { }
            return sb.Append('}').ToString();
        }
    }
}
