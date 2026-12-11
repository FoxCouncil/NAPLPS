// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace NAPLPSTests.File;

/// <summary>
/// Holds the C header (tools/aot/include/naplps.h) to the exports of the library. A C caller
/// builds against the header, so a function that is in one and not in the other, or that has a
/// different number of parameters, fails only at the caller's link or run time.
/// </summary>
[TestClass]
public class NativeHeaderTests
{
    private static string HeaderPath => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "tools", "aot", "include", "naplps.h"));

    // Entry point name to parameter count, from every [UnmanagedCallersOnly] method of the library.
    private static Dictionary<string, int> Exports()
    {
        var exports = new Dictionary<string, int>();

        foreach (var type in typeof(NaplpsStreamSession).Assembly.GetTypes())
        {
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                var entry = method.GetCustomAttribute<UnmanagedCallersOnlyAttribute>()?.EntryPoint;

                if (!string.IsNullOrEmpty(entry))
                {
                    exports[entry] = method.GetParameters().Length;
                }
            }
        }

        return exports;
    }

    // Function name to parameter count, from every NAPLPS_IMPORT declaration of the header.
    private static Dictionary<string, int> Declarations()
    {
        var text = System.IO.File.ReadAllText(HeaderPath);

        text = Regex.Replace(text, @"/\*.*?\*/", " ", RegexOptions.Singleline);
        text = Regex.Replace(text, @"//[^\n]*", " ");

        var declarations = new Dictionary<string, int>();

        foreach (Match match in Regex.Matches(text, @"\bNAPLPS_IMPORT\b[^;(]*?\b(naplps_\w+)\s*\(([^)]*)\)\s*;"))
        {
            var parameters = match.Groups[2].Value.Trim();
            int count = parameters.Length == 0 || parameters == "void" ? 0 : parameters.Split(',').Length;

            declarations[match.Groups[1].Value] = count;
        }

        return declarations;
    }

    [TestMethod]
    public void HeaderDeclaresEveryExport()
    {
        var exports = Exports();
        var declarations = Declarations();

        Assert.IsTrue(exports.Count > 0, "no [UnmanagedCallersOnly] exports found in the library");
        Assert.IsTrue(declarations.Count > 0, $"no NAPLPS_IMPORT declarations found in {HeaderPath}");

        var missing = exports.Keys.Except(declarations.Keys).OrderBy(n => n, StringComparer.Ordinal).ToList();

        Assert.AreEqual(0, missing.Count, "exported by the library but not declared in naplps.h: " + string.Join(", ", missing));
    }

    [TestMethod]
    public void HeaderDeclaresNothingElse()
    {
        var missing = Declarations().Keys.Except(Exports().Keys).OrderBy(n => n, StringComparer.Ordinal).ToList();

        Assert.AreEqual(0, missing.Count, "declared in naplps.h but not exported by the library: " + string.Join(", ", missing));
    }

    [TestMethod]
    public void ParameterCountsAgree()
    {
        var exports = Exports();
        var differences = new List<string>();

        foreach (var (name, count) in Declarations().OrderBy(d => d.Key, StringComparer.Ordinal))
        {
            if (exports.TryGetValue(name, out var exported) && exported != count)
            {
                differences.Add($"{name}: header {count}, library {exported}");
            }
        }

        Assert.AreEqual(0, differences.Count, "parameter counts differ: " + string.Join("; ", differences));
    }
}
