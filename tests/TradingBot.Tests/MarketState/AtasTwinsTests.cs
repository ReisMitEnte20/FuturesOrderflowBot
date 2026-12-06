using FluentAssertions;
using TradingBot.Application.MarketState.Parity;
using TradingBot.DevDashboard.Services;
using Xunit;

namespace TradingBot.Tests.MarketState;

/// <summary>Test braucht die Rechenregeln von Heavy Absorption/HVN (privates Modul). Ohne Modul: übersprungen, nicht rot.</summary>
public sealed class TwinFactAttribute : FactAttribute
{
    public TwinFactAttribute() { if (!AtasTwins.Available) Skip = AtasTwins.MissingReason; }
}

/// <inheritdoc cref="TwinFactAttribute"/>
public sealed class TwinTheoryAttribute : TheoryAttribute
{
    public TwinTheoryAttribute() { if (!AtasTwins.Available) Skip = AtasTwins.MissingReason; }
}

public class AtasTwinsTests
{
    private static string Root => RepoLocator.FindRoot(AppContext.BaseDirectory) ?? throw new InvalidOperationException("Repo-Wurzel nicht gefunden.");

    /// <summary>Lizenz-Wächter: Die Regel-Implementierungen (Lizenzlage ungeklärt) dürfen nicht ins Repository zurückkehren.</summary>
    [Fact]
    public void Rule_implementations_are_not_part_of_the_repository()
    {
        var offenders = new[] { "src", "tests", "research", "dashboard/src" }
            .Select(d => Path.Combine(Root, d)).Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f) is var t && (t.Contains(": I" + "HeavyAbsorptionImpl") || t.Contains(": I" + "HvnProfileImpl")))   // zusammengesetzt, damit dieser Test sich nicht selbst findet
            .Select(f => Path.GetRelativePath(Root, f))
            .ToList();

        offenders.Should().BeEmpty("die Nachbauten liegen im privaten Modul außerhalb des Repositorys (FOB-private)");
        File.Exists(Path.Combine(Root, "research", "atas-live-bridge", "OrderFlowLiveBridge.Inventory.cs"))
            .Should().BeFalse("der undokumentierte Bridge-Teil (private Felder) gehört ins private Modul");
    }

    [Fact]
    public void Without_module_rules_report_missing_instead_of_a_value()
    {
        if (AtasTwins.Available) return;   // im lokalen Build mit Modul nicht prüfbar – der öffentliche Build deckt es ab
        var bar = new ParityBar(0, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, true, 1, 2, 0, 1, 10, 0, 0, 0,
            new Dictionary<decimal, ParityLevel> { [1m] = new(5, 5, 10, 2) });
        var (thr, markers, missing) = new HeavyAbsorptionRule { Lookback = 1 }.Evaluate(new[] { bar }, 0);
        thr.Should().BeNull();
        markers.Should().BeEmpty();
        missing.Should().Be(AtasTwins.MissingReason);
        var hvn = new HvnProfileModel(0.25m);
        hvn.Available.Should().BeFalse();
        hvn.OnBarClosed(bar);
        hvn.ZonesNow(null).Should().BeEmpty();
    }
}
