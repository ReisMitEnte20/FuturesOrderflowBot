using FluentAssertions;
using Xunit;

namespace TradingBot.Tests.AtasDemo;

/// <summary>
/// Wächter für die Konto-Erkennung des ATAS-Adapters (ab 1.3.3). In ATAS 8.0.16 setzt die Plattform <c>ChartStrategy.Connector</c> nie, und
/// „ATAS Sim“ (OFT.Sbe.SbeConnector) meldet keine <c>Portfolio.AccountKind</c> – bis 1.3.2 waren Verbindung, Stop-Orders und Simulator deshalb nie
/// bestätigt (Testtrade/Scharfschalten unmöglich). Laufzeit-Selbsttest mit echten ATAS-Portfolios: research/atas-demo-strategy/loadcheck.
/// </summary>
public class AtasAccountProbeTests
{
    private static readonly string Src = File.ReadAllText(Path.Combine(TestRolls.RepoRoot(), "research", "atas-demo-strategy", "FobBr0DemoStrategy.cs")).Replace("\r\n", "\n");   // Zeilenenden egal (Checkout mit CRLF)

    private static string Section(string from, string to)
    {
        int i = Src.IndexOf(from, StringComparison.Ordinal);
        i.Should().BeGreaterThan(0, $"„{from}“ muss im Adapter stehen");
        int j = Src.IndexOf(to, i, StringComparison.Ordinal);
        j.Should().BeGreaterThan(i, $"„{to}“ muss nach „{from}“ stehen");
        return Src[i..j];
    }

    [Fact]
    public void Gate_facts_come_from_the_connector_that_owns_the_portfolio_not_from_the_never_set_strategy_connector()
    {
        var facts = Section("private (SimulatorFacts Facts, string KindSource", "private sealed record OwnerCache");
        facts.Should().Contain("OwnerConnector(p)");
        facts.Should().NotContain("var con = Connector", "ATAS 8 setzt ChartStrategy.Connector nie – Verbindung wäre immer „getrennt“");
        facts.Should().Contain("owner?.IsConnected").And.Contain("owner?.IsSupportedStopOrders");
        Src.Should().NotContain("connected = Connector?.IsConnected", "auch der Feed-Status nimmt den Besitzer-Connector");
    }

    [Fact]
    public void Ownership_is_proven_by_the_connectors_portfolio_list()
    {
        var probe = Section("internal static class AtasAccountProbe", "public class FobBr0DemoStrategy");
        probe.Should().Contain("c.Portfolios", "nur der Connector, der genau dieses Portfolio führt, zählt");
        probe.Should().Contain("ReferenceEquals(x, p)");
        var pick = Section("internal static int Pick(", "internal static List<IDataFeedConnector> Candidates");
        pick.Should().Contain("if (isContainer[i]) continue;", "die Sammel-Fassade (führt alle Konten) ist nie der Besitzer, wenn sie einen anderen Halter enthält");
        pick.Should().Contain("return tie ? -1 : best;", "Gleichstand mehrerer Halter ist mehrdeutig → kein Besitzer → Sperre");
    }

    [Fact]
    public void The_real_connector_behind_the_platform_facade_is_reachable()
    {
        // 1.3.3 fand nur die Fassade PlatformTradingCore (führt ALLE Konten) → Konto nie als Simulator erkannt. Ab 1.3.4: in Connectoren hinein suchen
        // und Connector-Listen von ATAS-Schnittstellen (IConnectorsManager.Connectors) lesen – nach Typ, nicht nach Namen.
        var probe = Section("internal static class AtasAccountProbe", "public class FobBr0DemoStrategy");
        probe.Should().Contain("ExposedConnectors(v)").And.Contain("IsConnectorSequence(prop.PropertyType)");
        probe.Should().Contain("typeof(IDataFeedConnector).IsAssignableFrom(t.GetGenericArguments()[0])");
        probe.Should().Contain("if (IsPlatformObject(v)) next.Add((v, v as IDataFeedConnector ?? anc));", "auch Connectoren (die Fassade) werden durchsucht");
        probe.Should().NotContain("if (o is IDataFeedConnector c0) { if (!found.Contains(c0)) found.Add(c0); continue; }", "1.3.3 stieg nicht in Connectoren ab");
        probe.Should().Contain("MaxVisited", "die Suche bleibt begrenzt");
    }

    [Fact]
    public void Ownership_diagnostics_name_types_and_counts_only_never_account_ids()
    {
        var resolve = Section("internal static (IDataFeedConnector? Owner, string Detail) Resolve(", "internal static int Pick(");
        resolve.Should().NotContain("AccountID", "Kontokennungen erscheinen nie in Status/Journal");
        resolve.Should().Contain("GetType().Name").And.Contain("Portfolios");
        Src.Should().Contain("owners = OwnerLookup(Portfolio).Detail");
    }

    [Fact]
    public void Simulator_is_derived_only_from_platform_facts_never_from_account_names()
    {
        var kind = Section("internal static (string? Kind, string Source) Kind(", "internal static bool HasBrokerInfo");
        kind.Should().Contain("if (atasKind is not null) return (atasKind", "meldet ATAS eine Kontoart, gilt nur sie");
        kind.Should().Contain("ownerType == AtasEmulationConnector && !hasBrokerInfo");
        Src.Should().Contain("internal const string AtasEmulationConnector = \"OFT.Sbe.SbeConnector\";");
        var broker = Section("internal static bool HasBrokerInfo", "\n");
        broker.Should().Contain("FcmId").And.Contain("IbId").And.Contain("BrokerInfo");
        var probe = Section("internal static class AtasAccountProbe", "public class FobBr0DemoStrategy");
        foreach (var bad in new[] { "AccountID.Contains", "AccountID.StartsWith", "\"DEMO", "\"Sim\"", "\"LF" })
            probe.Should().NotContain(bad, "Kontonamen sind nie ein Simulator-Nachweis");
    }
}
