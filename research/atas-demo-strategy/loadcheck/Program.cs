// Stellt nach, wie ATAS eine eigene Strategie lädt: DLL als Byte-Array (Assembly.Location ist dann LEER), danach der parameterlose
// Konstruktor (ATAS ruft ihn schon beim Auswählen im Dialog „Chart strategien“ auf). Wirft er, bleibt „Hinzufügen“ in ATAS grau.
// Aufruf: LoadCheck <Strategie-DLL> <Typname> [ATAS-Ordner]   ·   Exit 0 = Instanz erzeugt, 1 = Fehler, 2 = Aufruf/Datei falsch.
// Nur lesen: keine Orders, keine Verbindung, kein Chart, kein Journal.
using System.IO;
using System.Reflection;
using System.Runtime.Loader;

if (args.Length < 2 || !File.Exists(args[0])) { Console.WriteLine("Aufruf: LoadCheck <Strategie-DLL> <Typname> [ATAS-Ordner]"); return 2; }
string atasDir = args.Length > 2 ? args[2] : @"C:\Program Files (x86)\ATAS Platform";
AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
{
    string? n = new AssemblyName(e.Name).Name;
    if (n is null || n.StartsWith("TradingBot.", StringComparison.Ordinal)) return null;   // TradingBot.* muss der Adapter selbst finden – genau das wird geprüft
    string p = Path.Combine(atasDir, n + ".dll");
    return File.Exists(p) ? Assembly.LoadFrom(p) : null;
};
Console.WriteLine($"Laufzeit .NET {Environment.Version}");
var asm = Assembly.Load(File.ReadAllBytes(args[0]));
Console.WriteLine($"Geladen wie ATAS: {asm.GetName().Name} {asm.GetName().Version} · Location=\"{asm.Location}\" · {AssemblyLoadContext.GetLoadContext(asm)?.Name}");
Type? t;
try { t = asm.GetTypes().FirstOrDefault(x => x.Name == args[1]); }
catch (ReflectionTypeLoadException ex) { Console.WriteLine($"FEHLER beim Lesen der Typen: {ex.LoaderExceptions.FirstOrDefault()?.Message}"); return 1; }
if (t is null) { Console.WriteLine($"FEHLER: Typ {args[1]} nicht gefunden"); return 1; }
try
{
    object o = Activator.CreateInstance(t)!;
    Console.WriteLine("OK: Instanz erzeugt – ATAS kann die Strategie hinzufügen");
    const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static, I = BindingFlags.NonPublic | BindingFlags.Instance;
    if (asm.GetType("FOB.AtasDemo.LibResolver")?.GetProperty("Source", S) is { } src)
        Console.WriteLine($"  Bibliotheken: {src.GetValue(null)}");
    if (t.GetField("_cfg", I) is { } cf)
    {
        bool cfgOk = cf.GetValue(o) is not null;
        Console.WriteLine($"  Konfiguration: {(cfgOk ? "geladen" : "FEHLT – " + t.GetField("_cfgError", I)?.GetValue(o))}");
        if (!cfgOk) return 1;   // ohne Konfiguration rechnet der Adapter nicht (fail-closed) – zählt als Fehler
    }
    foreach (var a in AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetName()).Where(n => n.Name!.StartsWith("TradingBot.", StringComparison.Ordinal)).OrderBy(n => n.Name))
        Console.WriteLine($"  geladen: {a.Name} {a.Version}");
    if (asm.GetType("FOB.AtasDemo.AtasAccountProbe") is { } probe && !ProbeSelfTest.Run(probe)) return 1;
    return 0;
}
catch (Exception ex)
{
    var x = ex is TargetInvocationException { InnerException: { } inner } ? inner : ex;
    Console.WriteLine($"FEHLER im Konstruktor: {x.GetType().Name}: {x.Message.Split('\n')[0]}");
    return 1;
}

/// <summary>
/// Selbsttest der Konto-Erkennung (ab Adapter 1.3.3) mit echten ATAS-Portfolio-Objekten und Ersatz-Connectoren (DispatchProxy):
/// Simulator nur bei ATAS-Angabe „Simulator“ oder Besitzer = ATAS-Emulations-Connector ohne Broker-Angaben; Besitz nur über die Portfolio-Liste.
/// </summary>
static class ProbeSelfTest
{
    public static bool Run(Type probe)
    {
        const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
        var portfolioT = Type.GetType("ATAS.DataFeedsCore.Portfolio, ATAS.DataFeedsCore", true)!;
        var connT = Type.GetType("ATAS.DataFeedsCore.IDataFeedConnector, ATAS.DataFeedsCore", true)!;
        var kind = probe.GetMethod("Kind", S)!;
        var owner = probe.GetMethod("Owner", S)!;
        var resolve = probe.GetMethod("Resolve", S);
        var pick = probe.GetMethod("Pick", S);
        var broker = probe.GetMethod("HasBrokerInfo", S)!;
        string? K(string? atas, string? type, bool b) => (string?)((System.Runtime.CompilerServices.ITuple)kind.Invoke(null, new object?[] { atas, type, b })!)[0];
        object P(string id, string? fcm = null) { var p = Activator.CreateInstance(portfolioT)!; portfolioT.GetProperty("AccountID")!.SetValue(p, id); if (fcm is not null) portfolioT.GetProperty("FcmId")!.SetValue(p, fcm); return p; }
        var proxyCreate = typeof(DispatchProxy).GetMethods().First(m => m.Name == "Create" && m.IsGenericMethodDefinition);
        var create = proxyCreate.MakeGenericMethod(connT, typeof(FakeConnector));
        object C(params object[] ps) { var c = create.Invoke(null, null)!; var arr = Array.CreateInstance(portfolioT, ps.Length); for (int i = 0; i < ps.Length; i++) arr.SetValue(ps[i], i); ((FakeConnector)c).Portfolios = arr; return c; }
        object? O(object tm, object p) => owner.Invoke(null, new[] { tm, null, p });
        string D(object tm, object p) => resolve is null ? "" : (string)((System.Runtime.CompilerServices.ITuple)resolve.Invoke(null, new[] { tm, null, p })!)[1]!;
        int Pk(int[] counts, bool[] cont) => pick is null ? -99 : (int)pick.Invoke(null, new object[] { counts, cont })!;
        // Connector-Verwalter wie in ATAS (echte Schnittstelle IConnectorsManager, Ersatz-Implementierung) – liefert Connectoren nur über seine Liste
        var mgrT = Type.GetType("OFT.Platform.Core.Managers.Connections.IConnectorsManager, OFT.Platform.Core", false);
        object? M(params object[] cs)
        {
            if (mgrT is null) return null;
            try { var m = proxyCreate.MakeGenericMethod(mgrT, typeof(FakeManager)).Invoke(null, null)!; var arr = Array.CreateInstance(connT, cs.Length); for (int i = 0; i < cs.Length; i++) arr.SetValue(cs[i], i); ((FakeManager)m).Connectors = arr; return m; }
            catch (Exception ex) { Console.WriteLine($"  Hinweis: Ersatz-Connector-Verwalter nicht erzeugbar ({ex.GetType().Name})"); return null; }
        }
        var p1 = P("A-1"); var p2 = P("B-2"); var p1a = P("A-1"); var p1b = P("A-1");
        var cA = C(p1); var cB = C(p2); var cC = C(p1a); var cD = C(p1b);
        var agg = C(p1, p2);      // Sammel-Fassade wie PlatformTradingCore: führt alle Konten
        var cA2 = C(p1);          // zweiter spezifischer Connector mit DEMSELBEN Portfolio-Objekt
        var mgr = M(cA, cB);
        var pSecret = P("GEHEIM-KONTO-7"); var cS = C(pSecret);
        var cases = new (string Name, bool Ok)[]
        {
            ("Sammel-Fassade + spezifischer Connector → der spezifische", ReferenceEquals(O(new FakeTm { A = agg, B = cA }, p1), cA)),
            ("nur Sammel-Fassade → Besitzer ist die Fassade (kein Emulations-Typ → Sperre)", ReferenceEquals(O(new FakeTm { A = agg }, p1), agg)),
            ("zwei spezifische Connectoren mit demselben Portfolio → mehrdeutig, kein Besitzer", O(new FakeTm { A = cA, B = cA2 }, p1) is null),
            ("Connector nur über die Liste des Connector-Verwalters erreichbar → gefunden", mgr is not null && ReferenceEquals(O(new FakeTm { A = agg, B = mgr }, p1), cA)),
            ("Fassade enthält den einzigen Halter (gleich viele Konten) → der enthaltene", Pk(new[] { 1, 1 }, new[] { true, false }) == 1),
            ("ohne Enthaltensein: weniger Konten gewinnt", Pk(new[] { 4, 1 }, new[] { false, false }) == 1),
            ("Gleichstand ohne Enthaltensein → kein Besitzer", Pk(new[] { 1, 1 }, new[] { false, false }) == -1),
            ("kein Halter → kein Besitzer", Pk(Array.Empty<int>(), Array.Empty<bool>()) == -1),
            ("Diagnose nennt nie die Kontokennung", resolve is not null && D(new FakeTm { A = agg, B = cS }, pSecret) is { Length: > 0 } d && !d.Contains("GEHEIM", StringComparison.Ordinal)),
            ("Emulations-Connector ohne Broker-Angaben → Simulator", K(null, "OFT.Sbe.SbeConnector", false) == "Simulator"),
            ("Emulations-Connector MIT Broker-Angaben → keine Kontoart", K(null, "OFT.Sbe.SbeConnector", true) is null),
            ("Rithmic-Connector → keine Kontoart", K(null, "OFT.Rithmic.RithmicConnector", false) is null),
            ("kein Besitzer gefunden → keine Kontoart", K(null, null, false) is null),
            ("ATAS meldet Live → bleibt Live (Gate sperrt)", K("Live", "OFT.Sbe.SbeConnector", false) == "Live"),
            ("Besitzer = Connector mit genau diesem Portfolio", ReferenceEquals(O(new FakeTm { A = cA }, p1), cA)),
            ("fremder Connector → kein Besitzer", O(new FakeTm { A = cB }, p1) is null),
            ("zwei Connectoren → der mit dem Portfolio", ReferenceEquals(O(new FakeTm { A = cB, B = cA }, p1), cA)),
            ("gleiche Kennung bei zwei Connectoren → mehrdeutig, kein Besitzer", O(new FakeTm { A = cC, B = cD }, p1) is null),
            ("gleiche Kennung bei genau einem Connector → Besitzer", ReferenceEquals(O(new FakeTm { A = cC }, p1), cC)),
            ("Ersatz-Connector ist nie der Emulations-Connector", K(null, cA.GetType().FullName, false) is null),
            ("Broker-Angabe FCM erkannt", (bool)broker.Invoke(null, new[] { P("X", "FCM") })! && !(bool)broker.Invoke(null, new[] { p1 })!),
        };
        foreach (var c in cases) Console.WriteLine($"  [{(c.Ok ? "ok" : "FEHLER")}] Konto-Prüfung: {c.Name}");
        int bad = cases.Count(c => !c.Ok);
        Console.WriteLine(bad == 0 ? $"  Konto-Prüfung: {cases.Length}/{cases.Length} Fälle OK" : $"  Konto-Prüfung FEHLGESCHLAGEN: {bad} Fall/Fälle");
        return bad == 0;
    }
}

public class FakeConnector : DispatchProxy
{
    public object? Portfolios;
    protected override object? Invoke(MethodInfo? m, object?[]? args) => m?.Name switch
    {
        "get_Portfolios" => Portfolios,
        "get_IsConnected" => true,
        _ => m is not null && m.ReturnType.IsValueType && m.ReturnType != typeof(void) ? Activator.CreateInstance(m.ReturnType) : null,
    };
}

public class FakeManager : DispatchProxy
{
    public object? Connectors;
    protected override object? Invoke(MethodInfo? m, object?[]? args) => m?.Name switch
    {
        "get_Connectors" => Connectors,
        _ => m is not null && m.ReturnType.IsValueType && m.ReturnType != typeof(void) ? Activator.CreateInstance(m.ReturnType) : null,
    };
}

public class FakeTm { public object? A; public object? B; }
