using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace AtasReplayProbe;

// Nur lesend: listet oeffentliche Typen/Mitglieder der ATAS-Assemblies, deren Name auf ein Muster passt
// (z. B. 'Cumulative'), ueber MetadataLoadContext. Kein Laden in den Prozess, keine ATAS-Aktion.
internal static partial class Program
{
    private static int TypeDump(string pattern, string? outFile)
    {
        var sb = new StringBuilder();
        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Directory.GetFiles(AtasDir, "*.dll")) byName.TryAdd(Path.GetFileName(p), p);
        if (FindCoreAssemblyDir() is { } core) foreach (var p in Directory.GetFiles(core, "*.dll")) byName.TryAdd(Path.GetFileName(p), p);
        using var mlc = new MetadataLoadContext(new PathAssemblyResolver(byName.Values));
        var rx = new Regex(pattern, RegexOptions.IgnoreCase);
        const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        foreach (var dll in new[] { "ATAS.Indicators.dll", "ATAS.DataFeedsCore.dll", "ATAS.Types.dll", "OFT.Platform.Core.dll" })
        {
            var full = Path.Combine(AtasDir, dll); if (!File.Exists(full)) continue;
            Type[] types;
            try { var a = mlc.LoadFromAssemblyPath(full); try { types = a.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray()!; } }
            catch (Exception ex) { sb.AppendLine($"## {dll}: {ex.GetType().Name}"); continue; }
            foreach (var t in types)
            {
                bool typeHit = rx.IsMatch(t.Name);
                var lines = new List<string>();
                try
                {
                    if (typeHit && t.IsEnum) lines.Add("  enum: " + string.Join(", ", t.GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => f.Name)));
                    foreach (var c in typeHit ? t.GetConstructors(F) : Array.Empty<ConstructorInfo>())
                        lines.Add($"  {(c.IsPublic ? "public" : c.IsFamily ? "protected" : "internal")} ctor({string.Join(", ", c.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name))})");
                    foreach (var m in t.GetMembers(F))
                    {
                        if (!typeHit && !rx.IsMatch(m.Name)) continue;
                        string s = m switch
                        {
                            MethodInfo mi when !mi.IsSpecialName => $"  {(mi.IsPublic ? "public" : mi.IsFamily || mi.IsFamilyOrAssembly ? "protected" : "internal")}{(mi.IsVirtual ? " virtual" : "")} {mi.ReturnType.Name} {mi.Name}({string.Join(", ", mi.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name))})",
                            PropertyInfo pi => $"  prop {pi.PropertyType.Name} {pi.Name}",
                            FieldInfo fi when typeHit && !t.IsEnum => $"  field {fi.FieldType.Name} {fi.Name}",
                            _ => ""
                        };
                        if (s != "") lines.Add(s);
                    }
                }
                catch (Exception ex) { lines.Add("  (" + ex.GetType().Name + ")"); }
                if (typeHit || lines.Count > 0) { sb.AppendLine($"## {dll} :: {t.FullName}{(t.BaseType != null ? " : " + t.BaseType.Name : "")}"); foreach (var l in lines) sb.AppendLine(l); }
            }
        }
        Console.Write(sb.ToString());
        if (outFile != null) File.WriteAllText(outFile, sb.ToString());
        return 0;
    }
}
