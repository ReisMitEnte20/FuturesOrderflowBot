using TradingBot.Alpha;

namespace TradingBot.AlphaLab;

/// <summary>Ein Versuch einer Studie (Gruppe = Auswertungseinheit, z. B. „br0|short“).</summary>
public sealed record StudyArm(string Group, string Cell, AlphaSpec Spec);

/// <summary>
/// Vorab registrierte Studie. Hypothese, Suchraum, Maximalzahl, Budget, Abbruch, Auswahlregel und Validierungsplan werden VOR dem ersten Lauf
/// in runs/&lt;ID&gt;/prereg.json festgeschrieben; ändert sich die Registrierung danach, verweigert der Runner den Lauf (Auswahlregeln nie nachträglich ändern).
/// </summary>
public sealed record StudyDef(string Id, string Title, string Hypothesis, string SearchSpace, int MaxTrials, string Budget, string Abort, string Selection, string Validation,
    Func<AlphaRunner, List<StudyArm>> Arms, Func<StudyContext, StudyAnalysis> Analyze);

public static class Studies
{
    /// <summary>Trennung für Auswahl (Training) und Prüfung. Beide Hälften sind bekannte Forschungshistorie (V1/OIP-P wurden auf allen 448 Sessions entworfen).</summary>
    public const string TestFrom = "2026-09-01";
    public static readonly decimal[] FixedStops = { 12, 16, 20, 24, 28, 32, 36, 40, 45, 50, 60, 70, 80, 90, 100, 120, 150, 200 };
    public static readonly decimal[] AtrStops = { 0.5m, 0.75m, 1m, 1.5m, 2m, 3m };
    public static readonly decimal[] RTargets = { 0.5m, 0.75m, 1m, 1.25m, 1.5m, 1.75m, 2m, 2.5m, 3m, 4m, 5m };
    public static readonly decimal[] FixedTargets = { 20, 30, 40, 50, 60, 70, 80, 100, 120, 150, 200, 300 };
    public static readonly string[] Families = { "v1", "oipp", "br0" };
    public static readonly string[] Directions = { "both", "long", "short" };

    public static AlphaSpec Base(AlphaRunner r, string fam) => new() { Strategy = fam, FeePerSide = r.Instrument.LucidFeePerSide, SlipTicks = 1, Contracts = 1 };

    public static IReadOnlyList<StudyDef> All => new[] { Alpha001, Alpha002, Alpha003, Funded.Alpha006, Optimizer.Alpha008 };

    public static readonly StudyDef Alpha001 = new(
        "ALPHA-001", "Richtungsasymmetrie (Long vs. Short) bei NY POC V1, OIP-P und B/R0",
        "H1: Der Erwartungswert je Trade unterscheidet sich zwischen Long und Short. H0: kein Unterschied. Richtungsfilter werden VOR der Positionslogik gesetzt und " +
        "vollständig neu simuliert (eine weggelassene Position gibt spätere Signale frei).",
        "Familie {NY POC V1, OIP-P, B/R0} × Richtung {beide, nur Long, nur Short} × Session {beide, London, New York} × Slippage {1, 2 Ticks}; Originalregeln " +
        "(struktureller Stop, Ziel 2R), 1 MNQ, 0,50 USD je Seite, keine weiteren Filter. 54 Versuche.",
        54, "< 1 min CPU, keine Lucid-Konten", "keiner (vollständiger, kleiner Raum)",
        "Ein richtungsspezifischer Versuch (nur Long / nur Short) ist Forschungskandidat nur, wenn ALLE gelten: ≥ 30 Trades; Netto > 0 bei 1 und bei 2 Ticks; " +
        "PF ≥ 1,30; Netto ohne die 5 besten Trades > 0; Netto > 0 in beiden Hälften (bis 31.08. und ab 01.09.); Netto höher als die beidseitige Variante derselben " +
        "Familie und Session; Long-/Short-Differenz signifikant (Permutationstest, 10.000 Permutationen, Holm-korrigiert über 9 Tests, p < 0,05).",
        "Permutationstest je Familie × Session auf dem beidseitigen Lauf, Holm über alle 9; Hälftenvergleich; Slippage-Stress 2 Ticks; Ergebnis ohne beste 5 Trades. " +
        "Kein echter Holdout: beide Hälften sind Forschungshistorie.",
        r =>
        {
            var l = new List<StudyArm>();
            foreach (var f in Families) foreach (var s in new[] { "both", "London", "NewYork" }) foreach (var d in Directions) foreach (var slip in new[] { 1, 2 })
                l.Add(new StudyArm($"{f}|{s}", $"{d}|{slip}", Base(r, f) with { Sessions = s, Direction = d, SlipTicks = slip }));
            return l;
        },
        StudyAnalyses.Alpha001);

    public static readonly StudyDef Alpha002 = new(
        "ALPHA-002", "Stop-/Ziel-Fläche für NY POC V1, OIP-P und B/R0 (je Richtung)",
        "H2: Es gibt eine stabile Region aus Stop und Ziel, deren Erwartungswert im Training positiv ist und in der Prüfhälfte positiv bleibt. " +
        "H0: Verbesserungen gegenüber struktureller Stop/2R sind Einzelspitzen (Überanpassung).",
        "Je Familie {V1, OIP-P, B/R0} × Richtung {beide, Long, Short}: Stop {strukturell, fest 12…200 Roh-Ticks (18), ATR14 × {0,5…3} (6)} × Ziel {0,5R…5R (11), " +
        "fest 20…300 Ticks (12), ohne Ziel} = 25 × 24 = 600 Zellen; 9 Gruppen = 5.400 Versuche; 1 MNQ, 0,50 USD/Seite, 1 Tick, Session-Close-out.",
        5400, "< 10 min CPU, keine Lucid-Konten", "Abbruch bei Datenfehlern; sonst vollständiger Raum",
        "Auswahl NUR auf der Trainingshälfte (bis 31.08.): Teilflächen (fester Stop × R-Ziel, fester Stop × festes Ziel, ATR × R-Ziel). Eine Zelle ist wählbar, wenn sie " +
        "und alle Nachbarn (8er-Nachbarschaft in der Teilfläche) im Training ≥ 20 Trades und Netto > 0 haben. Gewählt wird je Gruppe die Zelle mit dem höchsten " +
        "Median-Netto ihrer Nachbarschaft im Training. Gibt es keine solche Zelle: „keine stabile Region“. Danach unverändert: Prüfhälfte ab 01.09., Slippage 2/3 Ticks, Gebühr +50 %.",
        "PBO (CSCV über 10 Monatsblöcke) und White Reality Check (stationärer Block-Bootstrap, Tagesreihen) je Gruppe über ALLE 600 Zellen; Deflated Sharpe der " +
        "besten Zelle; Prüfhälfte nur berichtet, nie zur Auswahl benutzt. Forschungskandidat nur, wenn die gewählte Zelle: Prüfhälfte Netto > 0 und > struktureller " +
        "Stop/2R derselben Gruppe in der Prüfhälfte; Gesamtnetto > 0 bei 2 Ticks und bei +50 % Gebühr; PBO der Gruppe < 0,5. „Statistisch belastbar“ zusätzlich nur bei " +
        "Reality-Check p < 0,05 – sonst höchstens Forschungskandidat.",
        r =>
        {
            var l = new List<StudyArm>();
            var stops = new List<AlphaStop> { new("structural") };
            stops.AddRange(FixedStops.Select(v => new AlphaStop("fixed", v)));
            stops.AddRange(AtrStops.Select(v => new AlphaStop("atr", v)));
            var targets = RTargets.Select(v => new AlphaTarget("r", v)).Concat(FixedTargets.Select(v => new AlphaTarget("fixed", v))).Append(new AlphaTarget("none", 0)).ToList();
            foreach (var f in Families) foreach (var d in Directions) foreach (var st in stops) foreach (var tg in targets)
                l.Add(new StudyArm($"{f}|{d}", $"{st.Kind}:{st.Value}|{tg.Kind}:{tg.Value}", Base(r, f) with { Direction = d, Stop = st, Target = tg }));
            return l;
        },
        StudyAnalyses.Alpha002);

    public static readonly int[] SizeContracts = { 1, 2, 3, 4, 5, 6, 8, 10, 12, 15, 20 };
    public static readonly decimal[] SizeBudgets = { 100, 150, 200, 250, 300, 400, 500, 600, 800, 1000 };
    public static readonly string[] Products = { "Flex", "FlexNoDll", "Pro" };

    public static readonly StudyDef Alpha003 = new(
        "ALPHA-003", "Positionsgröße für Lucid-Evaluationen (NY POC V1 und B/R0) – erst nach Erwartungswertprüfung",
        "H3: Eine andere Positionsgröße als 3 MNQ fest (installierte B/R0-Einstellung) erhöht im fair60-Satz die Zahl bestandener minus verlorener Konten bis Tag 60. " +
        "H0: Mehr Größe kauft Bestehen nur mit gleich vielen zusätzlichen Verlusten. Größe wird nie wegen Verlusten erhöht (kein Martingale, kein Aufstocken, ganze Kontrakte).",
        "Familie {V1, B/R0} (Originalsignale, struktureller Stop, 2R) × Konto {LucidFlex 50K mit DLL 1.200 (Referenz), LucidFlex 50K ohne DLL, LucidPro 50K} × Größe " +
        "{R0 fest 1, 2, 3, 4, 5, 6, 8, 10, 12, 15, 20 MNQ; R1 Risikobudget 100, 150, 200, 250, 300, 400, 500, 600, 800, 1.000 USD je Trade} × Slippage {1, 2 Ticks}; " +
        "0,50 USD je Seite; Konten wie Referenzlauf E60 (165 Starts, OpenSure, C0, P0, Funded 60 Tage). 252 Versuche.",
        252, "< 5 min CPU", "keiner (kleiner, vollständiger Raum)",
        "Vorbedingung: 1-MNQ-Netto der Familie > 0 bei 1 und 2 Ticks, sonst keine Größenstudie für diese Familie. Primärkennzahl je Familie × Konto: bestanden − verloren bis " +
        "Tag 60 im fair60-Satz bei 1 Tick. Gewählt wird je Gruppe die Größe mit der höchsten Primärkennzahl (Gleichstand: weniger verlorene Konten, dann kleinere Stufe; R0 vor R1). Referenz je Gruppe: R0 3 MNQ. " +
        "Forschungskandidat nur, wenn die gewählte Größe die Referenz derselben Gruppe übertrifft bei 1 UND 2 Ticks, in der nicht überlappenden Sicht nicht schlechter ist, " +
        "in beiden chronologischen Hälften der fair60-Starts nicht schlechter ist und beide Nachbargrößen derselben Leiter nicht schlechter als die Referenz sind.",
        "Starts überlappen (keine unabhängigen Fälle) – Zählungen sind Beschreibung, keine Wahrscheinlichkeiten. Funded: Anteil der beobachtbaren Konten mit erster " +
        "Auszahlung binnen 60 Tagen, berichtet, nicht zur Auswahl. Kein Holdout.",
        r =>
        {
            var l = new List<StudyArm>();
            foreach (var f in new[] { "v1", "br0" }) foreach (var prod in Products) foreach (var slip in new[] { 1, 2 })
            {
                foreach (var c in SizeContracts) l.Add(new StudyArm($"{f}|{prod}", $"R0:{c}|{slip}", Base(r, f) with { Lucid = prod, Contracts = c, SlipTicks = slip }));
                foreach (var b in SizeBudgets) l.Add(new StudyArm($"{f}|{prod}", $"R1:{b}|{slip}", Base(r, f) with { Lucid = prod, Sizing = "R1", RiskBudget = b, SlipTicks = slip }));
            }
            return l;
        },
        StudyAnalyses.Alpha003);
}
