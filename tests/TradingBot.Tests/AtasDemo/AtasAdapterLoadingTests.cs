using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace TradingBot.Tests.AtasDemo;

/// <summary>
/// Wächter für den ATAS-Adapter (research/atas-demo-strategy, nicht Teil der Solution): ATAS lädt eigene Strategien als Byte-Array,
/// dann ist Assembly.Location LEER. Bis 1.3.1 hing die Suche nach FOB-Demo-lib allein daran → FileNotFoundException im Konstruktor →
/// „Hinzufügen“ blieb in ATAS grau. Die echte Ladeprüfung wie ATAS: research/atas-demo-strategy/loadcheck (läuft in install.ps1).
/// </summary>
public class AtasAdapterLoadingTests
{
    private static readonly string Src = File.ReadAllText(Path.Combine(TestRolls.RepoRoot(), "research", "atas-demo-strategy", "FobBr0DemoStrategy.cs")).Replace("\r\n", "\n");   // Zeilenenden egal (Checkout mit CRLF)

    private static string Block(string startsWith)
    {
        int i = Src.IndexOf(startsWith, StringComparison.Ordinal);
        i.Should().BeGreaterThan(0, $"„{startsWith}“ muss im Adapter stehen");
        int end = Src.IndexOf("\n        }\n", i, StringComparison.Ordinal);
        return Src[i..(end < 0 ? Src.Length : end)];
    }

    [Fact]
    public void Library_folder_does_not_depend_only_on_assembly_location()
    {
        var resolver = Src[Src.IndexOf("internal static class LibResolver", StringComparison.Ordinal)..Src.IndexOf("public class FobBr0DemoStrategy", StringComparison.Ordinal)];
        resolver.Should().Contain("SpecialFolder.ApplicationData", "Rückfall auf %APPDATA%\\ATAS\\Strategies, wenn Assembly.Location leer ist");
        resolver.Should().Contain("[ModuleInitializer]");
        Regex.IsMatch(resolver, @"if \(string\.IsNullOrEmpty\(dir\)\) return;").Should().BeFalse("ein leerer Pfad darf den Resolver nicht still abschalten");
    }

    [Fact]
    public void Resolver_is_registered_before_the_constructor_and_constructor_has_no_side_effects()
    {
        Src.Should().Contain("static FobBr0DemoStrategy() => LibResolver.Init();", "Feld-Initialisierer nutzen Kern-Typen aus TradingBot.AtasDemo");
        var ctor = Block("public FobBr0DemoStrategy()");
        ctor.Should().NotContain("Assembly.Location");
        ctor.Should().NotContain("new Timer(", "ATAS erzeugt schon beim Auswählen im Dialog eine Instanz");
    }
}
