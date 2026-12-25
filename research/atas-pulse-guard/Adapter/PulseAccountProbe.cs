// PULSE 1.1.1: Besitzer-Connector des gewählten Portfolios – unverändert übernommen aus dem B/R0-Adapter (AtasAccountProbe, live mit ATAS 8.0.16
// bestätigt, Ladeprüfung 21/21). Grund: ATAS 8.0.16 setzt ChartStrategy.Connector nie; PULSE 1.0.0/1.1.0 prüfte genau diese Eigenschaft und meldete
// deshalb immer „nicht verbunden / keine Stop-Orders“ – Scharfschalten war unmöglich (fail closed). Nur lesend (Reflexion), keine Kontokennungen.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ATAS.DataFeedsCore;

namespace PulseSim;

internal static class PulseAccountProbe
{
    internal const string AtasEmulationConnector = "OFT.Sbe.SbeConnector";
    internal const string KindFromAtas = "ATAS (Portfolio.AccountKind)";
    internal const string KindFromEmulation = "ATAS Sim: Portfolio gehört dem ATAS-Emulations-Connector (OFT.Sbe.SbeConnector), keine Broker-FCM/IB";
    private const int MaxVisited = 400;

    /// <summary>Kontoart fürs Gate + Herkunft. Reine Entscheidung (ohne ATAS-Objekte) – in der Ladeprüfung direkt getestet.</summary>
    internal static (string? Kind, string Source) Kind(string? atasKind, string? ownerType, bool hasBrokerInfo)
    {
        if (atasKind is not null) return (atasKind, KindFromAtas);
        if (ownerType == AtasEmulationConnector && !hasBrokerInfo) return ("Simulator", KindFromEmulation);
        if (ownerType is null) return (null, "kein Besitzer-Connector des Portfolios gefunden");
        return (null, hasBrokerInfo ? $"Portfolio trägt Broker-Angaben (FCM/IB) – Connector {ownerType}" : $"Connector {ownerType} meldet keine Kontoart");
    }

    internal static bool HasBrokerInfo(Portfolio p) => !string.IsNullOrEmpty(p.FcmId) || !string.IsNullOrEmpty(p.IbId) || p.BrokerInfo is not null;

    /// <summary>Connector, dem <paramref name="p"/> gehört, oder null (siehe <see cref="Resolve"/>).</summary>
    internal static IDataFeedConnector? Owner(object? tradingManager, IDataFeedConnector? direct, Portfolio? p) => Resolve(tradingManager, direct, p).Owner;

    /// <summary>
    /// Besitzer-Connector + Diagnose (nur Typnamen und Portfolio-Anzahlen, nie Kontokennungen). Halter = Connector, dessen Portfolio-Liste exakt dieses
    /// Portfolio-Objekt enthält (sonst dieselbe Kennung). ATAS 8 reicht der Chart-Strategie nur die Sammel-Fassade (PlatformTradingCore), die ALLE Konten führt;
    /// der eigentliche Connector (z. B. ATAS Sim) steckt dahinter im Connector-Verwalter. Unter mehreren Haltern zählt der spezifischste (<see cref="Pick"/>).
    /// </summary>
    internal static (IDataFeedConnector? Owner, string Detail) Resolve(object? tradingManager, IDataFeedConnector? direct, Portfolio? p)
    {
        if (p is null) return (null, "kein Portfolio");
        var (cands, container) = Scan(tradingManager, direct);
        var holders = cands.Where(c => Holds(c, p, sameObject: true)).ToList();
        bool byId = holders.Count == 0;
        if (byId) holders = cands.Where(c => Holds(c, p, sameObject: false)).ToList();
        var counts = holders.Select(PortfolioCount).ToArray();
        var isContainer = holders.Select(h => holders.Any(o => !ReferenceEquals(o, h) && Contains(h, o, container))).ToArray();
        int i = Pick(counts, isContainer);
        var owner = i < 0 ? null : holders[i];
        string Describe(IDataFeedConnector c)
        {
            int k = holders.FindIndex(h => ReferenceEquals(h, c));
            return k < 0 ? $"{c.GetType().Name}" : $"{c.GetType().Name}[{counts[k]} Portfolios{(isContainer[k] ? ", Sammel" : "")}{(ReferenceEquals(c, owner) ? ", gewählt" : "")}]";
        }
        string detail = $"{cands.Count} Connectoren, {holders.Count} führen das Portfolio{(byId ? " (nur gleiche Kennung)" : "")}: " +
                        (holders.Count == 0 ? "–" : string.Join(" · ", holders.Select(Describe))) +
                        (owner is null && holders.Count > 1 ? " → mehrdeutig, kein Besitzer" : "");
        return (owner, detail);
    }

    /// <summary>
    /// Spezifischster Halter: Wer einen anderen Halter enthält (Sammel-Fassade), fällt weg; bleiben mehrere, gewinnt eindeutig der mit den wenigsten
    /// Portfolios. Gleichstand oder kein Halter → -1 (kein Besitzer → keine Kontoart → Sperre). Reine Entscheidung – in der Ladeprüfung direkt getestet.
    /// </summary>
    internal static int Pick(int[] counts, bool[] isContainer)
    {
        int best = -1; bool tie = false;
        for (int i = 0; i < counts.Length; i++)
        {
            if (isContainer[i]) continue;
            if (best < 0 || counts[i] < counts[best]) { best = i; tie = false; }
            else if (counts[i] == counts[best]) tie = true;
        }
        return tie ? -1 : best;
    }

    internal static List<IDataFeedConnector> Candidates(object? tm, IDataFeedConnector? direct) => Scan(tm, direct).Found;

    /// <summary>
    /// Breitensuche (Tiefe 3, höchstens <see cref="MaxVisited"/> Objekte) ab dem Trading-Manager über Instanzfelder von ATAS-Objekten – auch in Connectoren
    /// hinein (die Sammel-Fassade hält den Connector-Verwalter) – plus Connector-Listen, die ATAS-Schnittstellen als IEnumerable&lt;IDataFeedConnector&gt;
    /// anbieten (Connector-Verwalter). <c>Container</c>: für jeden Connector der Connector, in dessen Innerem er zuerst gefunden wurde.
    /// </summary>
    private static (List<IDataFeedConnector> Found, Dictionary<IDataFeedConnector, IDataFeedConnector> Container) Scan(object? tm, IDataFeedConnector? direct)
    {
        var found = new List<IDataFeedConnector>();
        var container = new Dictionary<IDataFeedConnector, IDataFeedConnector>(ReferenceEqualityComparer.Instance);
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        if (direct is not null && seen.Add(direct)) found.Add(direct);
        if (tm is null) return (found, container);
        var level = new List<(object O, IDataFeedConnector? Anc)> { (tm, tm as IDataFeedConnector) };
        seen.Add(tm);
        if (tm is IDataFeedConnector root) found.Add(root);
        void Add(IDataFeedConnector c, IDataFeedConnector? anc)
        {
            found.Add(c);
            if (anc is not null && !ReferenceEquals(anc, c)) container[c] = anc;
        }
        for (int depth = 0; depth < 3 && level.Count > 0 && seen.Count < MaxVisited; depth++)
        {
            var next = new List<(object, IDataFeedConnector?)>();
            foreach (var (o, anc) in level)
            {
                foreach (var v in FieldValues(o))
                {
                    if (!seen.Add(v)) continue;
                    if (v is IDataFeedConnector c) Add(c, anc);
                    foreach (var x in ExposedConnectors(v)) if (seen.Add(x)) Add(x, v as IDataFeedConnector ?? anc);
                    if (IsPlatformObject(v)) next.Add((v, v as IDataFeedConnector ?? anc));
                }
            }
            level = next;
        }
        return (found, container);
    }

    /// <summary>Connectoren aus Eigenschaften von ATAS-Schnittstellen vom Typ IEnumerable&lt;IDataFeedConnector&gt; (z. B. Connector-Verwalter). Nach TYP, nicht nach Namen.</summary>
    private static List<IDataFeedConnector> ExposedConnectors(object o)
    {
        var list = new List<IDataFeedConnector>();
        if (o is string || o is Delegate) return list;
        Type[] ifaces;
        try { ifaces = o.GetType().GetInterfaces(); } catch { return list; }
        foreach (var i in ifaces)
        {
            if (!IsPlatformType(i)) continue;
            PropertyInfo[] props;
            try { props = i.GetProperties(); } catch { continue; }
            foreach (var prop in props)
            {
                if (!prop.CanRead || prop.GetIndexParameters().Length > 0 || !IsConnectorSequence(prop.PropertyType)) continue;
                try
                {
                    if (prop.GetValue(o) is not System.Collections.IEnumerable e) continue;
                    int n = 0;
                    foreach (var x in e) { if (x is IDataFeedConnector c && !list.Contains(c)) list.Add(c); if (++n >= 64) break; }
                }
                catch { }   // Liste ändert sich gerade → diesmal ohne diese Quelle (nächster Takt sucht neu)
            }
        }
        return list;
    }

    private static bool IsConnectorSequence(Type t) =>
        t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IEnumerable<>) && typeof(IDataFeedConnector).IsAssignableFrom(t.GetGenericArguments()[0]);

    private static bool IsPlatformType(Type t)
    {
        string? an = t.Assembly.GetName().Name;
        return an is not null && (an.StartsWith("OFT.", StringComparison.Ordinal) || an.StartsWith("ATAS.", StringComparison.Ordinal));
    }

    /// <summary>Enthält <paramref name="outer"/> den Connector <paramref name="inner"/> (über die Fundkette der Suche)?</summary>
    private static bool Contains(IDataFeedConnector outer, IDataFeedConnector inner, Dictionary<IDataFeedConnector, IDataFeedConnector> container)
    {
        var x = inner;
        for (int guard = 0; guard < 32 && container.TryGetValue(x, out var up); guard++)
        {
            if (ReferenceEquals(up, outer)) return true;
            x = up;
        }
        return false;
    }

    private static int PortfolioCount(IDataFeedConnector c)
    {
        try { return (c.Portfolios ?? Enumerable.Empty<Portfolio>()).ToList().Count; } catch { return int.MaxValue; }
    }

    private static IEnumerable<object> FieldValues(object o)
    {
        var list = new List<object>();
        for (var t = o.GetType(); t is not null && t != typeof(object); t = t.BaseType)
        {
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (f.FieldType.IsValueType || f.FieldType == typeof(string) || typeof(Delegate).IsAssignableFrom(f.FieldType)) continue;
                object? v;
                try { v = f.GetValue(o); } catch { continue; }
                if (v is not null) list.Add(v);
            }
        }
        return list;
    }

    private static bool IsPlatformObject(object v)
    {
        if (v is string || v is Delegate || v is System.Collections.IEnumerable) return false;
        return IsPlatformType(v.GetType());
    }

    private static bool Holds(IDataFeedConnector c, Portfolio p, bool sameObject)
    {
        try
        {
            foreach (var x in (c.Portfolios ?? Enumerable.Empty<Portfolio>()).ToList())
            {
                if (x is null) continue;
                if (sameObject ? ReferenceEquals(x, p) : (!string.IsNullOrEmpty(p.AccountID) && string.Equals(x.AccountID, p.AccountID, StringComparison.Ordinal))) return true;
            }
        }
        catch { }   // Liste ändert sich gerade → diesmal nicht bestätigt (Sperre), nächster Takt prüft neu
        return false;
    }
}
