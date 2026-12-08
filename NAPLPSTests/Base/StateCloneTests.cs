// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Collections;
using System.Reflection;

namespace NAPLPSTests.Base;

/// <summary>
/// <see cref="NaplpsState.Clone"/> copies the state directly. It must give exactly the object
/// that the round trip through JSON gave (<see cref="NaplpsState.CloneThroughJson"/>): the same
/// serialized content, and the defaults in every member that JSON did not carry. These tests
/// compare the two, field by field, on the states of the example corpus.
/// </summary>
[TestClass]
public class StateCloneTests
{
    private static readonly BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>Compares two object graphs by content. Returns the first difference, or null.</summary>
    private static string? Difference(object? a, object? b, string path, int depth = 0)
    {
        if (ReferenceEquals(a, b))
        {
            return null;
        }

        if (a == null || b == null)
        {
            return $"{path}: {(a == null ? "null" : "set")} against {(b == null ? "null" : "set")}";
        }

        var type = a.GetType();

        if (type != b.GetType())
        {
            return $"{path}: {type.Name} against {b.GetType().Name}";
        }

        // The entries of the in-use table are shared objects: a copy must point at the same ones.
        if (a is NaplpsCommandReference)
        {
            return $"{path}: another command reference";
        }

        if (type.IsPrimitive || type.IsEnum || a is string || a is decimal)
        {
            return a.Equals(b) ? null : $"{path}: {a} against {b}";
        }

        if (depth > 12)
        {
            return $"{path}: too deep";
        }

        if (a is Array arrayA)
        {
            var arrayB = (Array)b;

            if (arrayA.Rank != arrayB.Rank)
            {
                return $"{path}: rank {arrayA.Rank} against {arrayB.Rank}";
            }

            for (int dimension = 0; dimension < arrayA.Rank; dimension++)
            {
                if (arrayA.GetLength(dimension) != arrayB.GetLength(dimension))
                {
                    return $"{path}: length {arrayA.GetLength(dimension)} against {arrayB.GetLength(dimension)} in dimension {dimension}";
                }
            }

            var enumeratorA = arrayA.GetEnumerator();
            var enumeratorB = arrayB.GetEnumerator();
            int index = 0;

            while (enumeratorA.MoveNext() && enumeratorB.MoveNext())
            {
                var difference = Difference(enumeratorA.Current, enumeratorB.Current, $"{path}[{index}]", depth + 1);

                if (difference != null)
                {
                    return difference;
                }

                index++;
            }

            return null;
        }

        // Collections are compared in the order they give their items: the copy must keep it.
        if (a is IDictionary dictionaryA)
        {
            var dictionaryB = (IDictionary)b;

            if (dictionaryA.Count != dictionaryB.Count)
            {
                return $"{path}: {dictionaryA.Count} entries against {dictionaryB.Count}";
            }

            var enumeratorA = dictionaryA.GetEnumerator();
            var enumeratorB = dictionaryB.GetEnumerator();

            while (enumeratorA.MoveNext() && enumeratorB.MoveNext())
            {
                var difference = Difference(enumeratorA.Key, enumeratorB.Key, $"{path}.key", depth + 1) ?? Difference(enumeratorA.Value, enumeratorB.Value, $"{path}[{enumeratorA.Key}]", depth + 1);

                if (difference != null)
                {
                    return difference;
                }
            }

            return null;
        }

        if (a is IEnumerable enumerableA)
        {
            var listA = enumerableA.Cast<object?>().ToList();
            var listB = ((IEnumerable)b).Cast<object?>().ToList();

            if (listA.Count != listB.Count)
            {
                return $"{path}: {listA.Count} items against {listB.Count}";
            }

            for (int i = 0; i < listA.Count; i++)
            {
                var difference = Difference(listA[i], listB[i], $"{path}[{i}]", depth + 1);

                if (difference != null)
                {
                    return difference;
                }
            }

            return null;
        }

        for (var current = type; current != null && current != typeof(object); current = current.BaseType)
        {
            foreach (var field in current.GetFields(Fields | BindingFlags.DeclaredOnly))
            {
                var difference = Difference(field.GetValue(a), field.GetValue(b), $"{path}.{field.Name}", depth + 1);

                if (difference != null)
                {
                    return difference;
                }
            }
        }

        return null;
    }

    /// <summary>The direct copy against the copy through JSON, or the error both give.</summary>
    private static string? CompareClones(NaplpsState state)
    {
        NaplpsState? direct = null;
        NaplpsState? reference = null;
        Exception? directError = null;
        Exception? referenceError = null;

        try
        {
            reference = state.CloneThroughJson();
        }
        catch (Exception ex)
        {
            referenceError = ex;
        }

        try
        {
            direct = state.Clone();
        }
        catch (Exception ex)
        {
            directError = ex;
        }

        if (referenceError != null || directError != null)
        {
            if (referenceError == null || directError == null)
            {
                return $"only one copy failed: direct {directError?.Message ?? "ok"}, through JSON {referenceError?.Message ?? "ok"}";
            }

            return referenceError.GetType() == directError.GetType() && referenceError.Message == directError.Message ? null : $"errors differ: direct {directError.GetType().Name} '{directError.Message}', through JSON {referenceError.GetType().Name} '{referenceError.Message}'";
        }

        if (ReferenceEquals(direct, state))
        {
            return "the copy is the state itself";
        }

        return Difference(direct, reference, "state");
    }

    [TestMethod]
    public void CloneGivesTheStateOfTheJsonRoundTripOnTheCorpus()
    {
        var files = Directory.GetFiles(NAPLPSTests.Visual.VisualTestContext.ExamplesDir, "*", SearchOption.AllDirectories).Where(f => f.EndsWith(".nap", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f).ToList();
        var problems = new System.Collections.Concurrent.ConcurrentBag<string>();
        int compared = 0;

        Assert.IsTrue(files.Count > 300, "the corpus is present");

        Parallel.ForEach(files, file =>
        {
            NaplpsFormat format;

            try
            {
                format = NaplpsFormat.FromFile(file);
            }
            catch
            {
                return;
            }

            // The live state of the decoder at the end of the file: its private fields and its
            // ignored members are not at their defaults, so it shows that the copy drops them.
            var states = new List<NaplpsState> { format.State };

            // Snapshots: every one in a small file, a spread of them in a large one.
            int step = Math.Max(1, format.Commands.Count / 60);

            for (int i = 0; i < format.Commands.Count; i += step)
            {
                states.Add(format.Commands[i].State);
            }

            if (format.Commands.Count > 0)
            {
                states.Add(format.Commands[^1].State);
            }

            foreach (var state in states)
            {
                var problem = CompareClones(state);
                Interlocked.Increment(ref compared);

                if (problem != null)
                {
                    problems.Add($"{Path.GetFileName(file)}: {problem}");
                    break;
                }
            }
        });

        Assert.IsTrue(compared > 5000, $"{compared} states compared");
        Assert.AreEqual(0, problems.Count, string.Join("\n", problems.OrderBy(p => p).Take(10)));
    }

    [TestMethod]
    public void CloneCopiesEveryContainerAndSharesNone()
    {
        var state = new NaplpsState
        {
            TextureMaskA = new bool[2, 3],
            TextureMaskB = new bool[0, 4],
            MacroBeingDefined = 'q',
            DrcsStartCode = 0x41,
        };

        state.TextureMaskA[1, 2] = true;
        state.Macros['a'] = [1, 2, 3];
        state.MacroBuffer.Add(9);
        state.DrcsCharacters[0x41] = new bool[1, 1] { { true } };
        state.DrcsBuffer.Add(8);
        state.TextureBuffer.Add(7);
        state.BlinkProcesses.Add(new BlinkProcess { PaletteEntry = 3, OnInterval = 5, IsOn = false });
        state.UsedPaletteEntries.Add(4);
        state.ColorMap[2] = new NaplpsColor(1, 2, 3);

        Assert.IsNull(CompareClones(state), CompareClones(state));

        var copy = state.Clone();

        Assert.AreNotSame(state.InUseTable, copy.InUseTable);
        Assert.AreNotSame(state.TextureMaskA, copy.TextureMaskA);
        Assert.AreNotSame(state.Macros, copy.Macros);
        Assert.AreNotSame(state.Macros['a'], copy.Macros['a']);
        Assert.AreNotSame(state.MacroBuffer, copy.MacroBuffer);
        Assert.AreNotSame(state.DrcsCharacters, copy.DrcsCharacters);
        Assert.AreNotSame(state.DrcsCharacters[0x41], copy.DrcsCharacters[0x41]);
        Assert.AreNotSame(state.DrcsBuffer, copy.DrcsBuffer);
        Assert.AreNotSame(state.TextureBuffer, copy.TextureBuffer);
        Assert.AreNotSame(state.BlinkProcesses, copy.BlinkProcesses);
        Assert.AreNotSame(state.BlinkProcesses[0], copy.BlinkProcesses[0]);
        Assert.AreNotSame(state.ColorMap, copy.ColorMap);
        Assert.AreNotSame(state.UsedPaletteEntries, copy.UsedPaletteEntries);

        // A grid with no rows comes back with no columns, as it did through JSON.
        Assert.AreEqual(0, copy.TextureMaskB!.GetLength(1));
    }

    [TestMethod]
    public void CloneCopiesEverySerializedProperty()
    {
        // Give every serialized property of the state a value that is not its default, by way
        // of the JSON text, and compare the two copies. A property added to the state later and
        // left out of Clone shows here, as long as JSON carries it.
        var state = new NaplpsState();
        var json = System.Text.Json.Nodes.JsonNode.Parse(state.ToJson())!.AsObject();
        int changed = 0;

        foreach (var (name, node) in json.ToList())
        {
            if (node is System.Text.Json.Nodes.JsonValue value)
            {
                if (value.TryGetValue<bool>(out bool flag))
                {
                    json[name] = !flag;
                    changed++;
                }
                else if (value.TryGetValue<int>(out int number))
                {
                    json[name] = number == 1 ? 2 : 1;
                    changed++;
                }
            }
        }

        var varied = NaplpsState.FromJson(json.ToJsonString());

        Assert.IsTrue(changed > 20, $"{changed} properties changed");
        Assert.IsNull(CompareClones(varied), CompareClones(varied));
    }
}
