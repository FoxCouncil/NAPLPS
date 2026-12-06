// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using Telidraw.Editor;
using Telidraw.Editor.Tools;
using static NAPLPSTests.Editor.EditorTestKit;

namespace NAPLPSTests.Editor;

/// <summary>
/// What the tools write must be coded for the file it goes into. A file made for a 7-bit
/// channel has no byte above 0x7F and must not get one; text must land where the text set
/// is in force. Checked on files from the examples, against the same strokes written in
/// the 8-bit form, which the library draws the same way.
/// </summary>
[TestClass]
public class StreamCodingTests
{
    private static string ExamplesDir => Path.Combine(AppContext.BaseDirectory, "examples");

    private static NaplpsFormat Load(string name)
    {
        var path = Directory.GetFiles(ExamplesDir, name, SearchOption.AllDirectories).Single();
        return NaplpsFormat.FromFile(path);
    }

    /// <summary>The strokes as the tools build them, uncoded: 8-bit PDI commands, with only
    /// the SI that text needs when the PDI set is in GL.</summary>
    private static void CommitEightBit(NaplpsFormat format, List<(byte opcode, NaplpsOperands operands)> commands, bool filled = false)
    {
        var all = new List<(byte opcode, NaplpsOperands operands)>(commands);
        all.Insert(0, NaplpsCommandBuilder.BuildSelectColor(7, 0));

        if (filled)
        {
            all.Insert(0, NaplpsCommandBuilder.BuildTexture(0, false, 0, new System.Numerics.Vector3(1 / 40f, 1 / 40f, 0), format.State.MultiByteValue));
        }

        int firstCharacter = all.FindIndex(command => command.opcode is >= 0x20 and <= 0x7F);

        if (firstCharacter >= 0 && !StreamCoding.LeftIsText(format.State))
        {
            all.Insert(firstCharacter, (StreamCoding.ShiftIn, []));
        }

        new AddCommandsAction(all).Execute(format);
    }

    /// <summary>One stroke with every tool that draws.</summary>
    private static void DrawWithEveryTool(NaplpsFormat format, Action<NaplpsFormat, List<(byte opcode, NaplpsOperands operands)>, bool> commit)
    {
        commit(format, Drag(new LineTool().For(format), 0.125f, 0.125f, 0.5f, 0.25f), false);
        commit(format, Drag(new RectangleTool { IsFilled = true }.For(format), 0.5f, 0.5f, 0.625f, 0.625f), true);
        commit(format, Drag(new RectangleTool { IsFilled = false }.For(format), 0.125f, 0.5f, 0.25f, 0.625f), false);
        commit(format, Trace(new IncrementalLineTool().For(format), Circle(0.75f, 0.25f, 0.0625f)), false);
        commit(format, Trace(new IncrementalPointTool().For(format), [(0.3f, 0.3f), (0.3f, 0.35f), (0.36f, 0.35f)]), false);

        var text = new TextTool().For(format);
        text.OnPointerPressed(0.125f, 0.375f, false);
        foreach (char c in "7 BIT") { text.OnKeyDown(c); }
        commit(format, text.CommitText(), false);

        // And a stroke after the text: GL is back on the text set by then.
        commit(format, Drag(new LineTool().For(format), 0.5f, 0.125f, 0.875f, 0.125f), false);
    }

    [TestMethod]
    [DataRow("encyclopaedia-brittanica-ad.nap")]
    [DataRow("amerwest.nap")]
    public void SevenBitFile_StaysSevenBit_AndIsDrawnAsThe8BitFormIs(string name)
    {
        var format = Load(name);
        Assert.IsTrue(StreamCoding.IsSevenBit(format), "the example is expected to be a 7-bit file");
        int original = format.Commands.Count;

        DrawWithEveryTool(format, (target, commands, filled) => Commit(target, commands, filled));

        var bytes = format.ToBytes();
        int high = Array.FindIndex(bytes, b => b >= 0x80);
        Assert.AreEqual(-1, high, $"byte {high} of the edited file has the high bit set");

        var reloaded = NaplpsFormat.FromBytes(bytes);
        Assert.IsTrue(reloaded.Is7Bit, "the saved file is no longer 7-bit");
        Assert.HasCount(format.Commands.Count, reloaded.Commands);

        for (int i = original; i < format.Commands.Count; i++)
        {
            Assert.AreEqual(reloaded.Commands[i].Command.GetType(), format.Commands[i].Command.GetType(), $"command {i} is another command in the editor than in the saved file");
        }

        // The picture: the same strokes written the 8-bit way.
        var reference = Load(name);
        DrawWithEveryTool(reference, CommitEightBit);

        using var editor = Render(format);
        using var saved = Render(reloaded);
        using var eightBit = Render(NaplpsFormat.FromBytes(reference.ToBytes()));

        Assert.AreEqual(0, Differences(editor, saved), "the editor's picture differs from the saved file's");
        Assert.AreEqual(0, Differences(saved, eightBit), "the 7-bit coding draws another picture than the 8-bit coding");
    }

    [TestMethod]
    [DataRow("amerwest.nap")]
    [DataRow("SAIL.NAP")]
    [DataRow("neiman-marcus-full.nap")]
    public void Text_TypedWhereThePdiSetIsInGL_IsStillText(string name)
    {
        var format = Load(name);
        Assert.IsTrue(StreamCoding.LeftIsPdi(format.State), "the example is expected to end with the PDI set in GL");

        var text = new TextTool().For(format);
        text.OnPointerPressed(0.25f, 0.25f, false);
        foreach (char c in "HI") { text.OnKeyDown(c); }
        Commit(format, text.CommitText());

        foreach (var (label, stream) in new[] { ("editor", format), ("saved file", SaveAndReload(format)) })
        {
            Assert.IsInstanceOfType<AsciiCharCommand>(stream.Commands[^2].Command, $"{label}: 'H'");
            Assert.IsInstanceOfType<AsciiCharCommand>(stream.Commands[^1].Command, $"{label}: 'I'");
        }
    }

    [TestMethod]
    public void StrokeAppendedToAFileThatEndsInsideADefinition_IsStillAStroke()
    {
        // LEADER.AD.nap ends with a trailer that holds a DEF MACRO byte and no END. Every
        // byte after it is macro body, so a stroke appended as it is never gets drawn.
        var format = Load("LEADER.AD.nap");
        Assert.IsTrue(format.EndsInsideDefinition, "the example is expected to end inside a definition");

        using var before = Render(format);

        Commit(format, Drag(new LineTool().For(format), 0.125f, 0.125f, 0.5f, 0.25f));

        var text = new TextTool().For(format);
        text.OnPointerPressed(0.25f, 0.5f, false);
        foreach (char c in "HI") { text.OnKeyDown(c); }
        Commit(format, text.CommitText());

        foreach (var (label, stream) in new[] { ("editor", format), ("saved file", SaveAndReload(format)) })
        {
            Assert.IsFalse(stream.EndsInsideDefinition, $"{label}: the definition is still open");
            Assert.IsTrue(stream.Commands.Any(s => s.Command is LineCommand line && MathF.Abs(line.Points[^1].X - 0.5f) < 2 * Step), $"{label}: the line is not a line");
            Assert.IsInstanceOfType<AsciiCharCommand>(stream.Commands[^2].Command, $"{label}: 'H'");
            Assert.IsInstanceOfType<AsciiCharCommand>(stream.Commands[^1].Command, $"{label}: 'I'");
        }

        using var after = Render(SaveAndReload(format));
        Assert.IsTrue(LitNear(after, 0.3f, 0.19f, 6), "the appended line is not drawn in the saved file");
        Assert.IsGreaterThan(0, Differences(before, after), "the picture did not change");
    }

    [TestMethod]
    public void UndoOfAStrokeThatClosedADefinition_RestoresTheFile()
    {
        var format = Load("LEADER.AD.nap");
        var bytes = format.ToBytes();
        var undo = new UndoManager();

        var commands = Drag(new LineTool().For(format), 0.125f, 0.125f, 0.5f, 0.25f);
        commands.Insert(0, NaplpsCommandBuilder.BuildSelectColor(7, 0));
        undo.Execute(new AddCommandsAction(StreamCoding.ForAppend(format, commands)), format);

        Assert.IsFalse(format.EndsInsideDefinition);

        undo.Undo(format);

        CollectionAssert.AreEqual(bytes, format.ToBytes(), "undo did not restore the exact bytes");
        Assert.IsTrue(format.EndsInsideDefinition, "the definition is open again after the undo");
    }

    [TestMethod]
    public void NewFile_Stays8Bit()
    {
        var format = NaplpsFormat.New();

        // A decode of the empty file sees no byte above 0x7F. That does not make it 7-bit.
        format.Reparse();
        Assert.IsFalse(StreamCoding.IsSevenBit(format));

        Commit(format, Drag(new LineTool().For(format), 0.125f, 0.125f, 0.5f, 0.25f));
        format.Reparse();
        Commit(format, Drag(new RectangleTool { IsFilled = false }.For(format), 0.125f, 0.5f, 0.25f, 0.625f));

        Assert.IsFalse(format.Commands.Any(StreamCoding.IsSevenBitPdi), "a 7-bit PDI command in a new file");
        Assert.IsInstanceOfType<RectangleCommand>(SaveAndReload(format).Commands[^1].Command);
        Assert.IsGreaterThanOrEqualTo((byte)0xA0, format.Commands[^1].Command.OpCode);
    }

    [TestMethod]
    public void EverySevenBitExample_StaysSevenBit_WithTheSameShapes()
    {
        var failures = new List<string>();
        int checkedFiles = 0;

        foreach (var path in Directory.GetFiles(ExamplesDir, "*", SearchOption.AllDirectories).Where(f => Path.GetExtension(f).Equals(".nap", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.Ordinal))
        {
            string name = Path.GetRelativePath(ExamplesDir, path);
            var format = NaplpsFormat.FromFile(path);

            if (!StreamCoding.IsSevenBit(format))
            {
                continue;
            }

            checkedFiles++;
            int original = format.Commands.Count;
            var reference = NaplpsFormat.FromFile(path);

            DrawWithEveryTool(format, (target, commands, filled) => Commit(target, commands, filled));
            DrawWithEveryTool(reference, CommitEightBit);

            var bytes = format.ToBytes();
            int high = Array.FindIndex(bytes, b => b >= 0x80);

            if (high >= 0)
            {
                failures.Add($"{name}: byte {high} has the high bit set");
                continue;
            }

            var reloaded = NaplpsFormat.FromBytes(bytes, format.SystemType);
            var eightBit = NaplpsFormat.FromBytes(reference.ToBytes(), reference.SystemType);

            // What was drawn, in the editor, in the saved 7-bit file and in the 8-bit form.
            static List<(Type Type, string Shape)> Drawn(NaplpsFormat stream, int from) =>
                [.. stream.Commands.Skip(from).Where(s => SelectionEditor.IsDrawn(s.Command)).Select(s => (s.Command.GetType(), string.Join(' ', SelectionEditor.Shape(s))))];

            var inEditor = Drawn(format, original);
            var inFile = Drawn(reloaded, original);
            var inEightBit = Drawn(eightBit, original);

            if (inEditor.Count == 0 || !inEditor.SequenceEqual(inFile))
            {
                failures.Add($"{name}: the saved file holds other shapes than the editor ({inFile.Count} against {inEditor.Count})");
            }
            else if (!inFile.SequenceEqual(inEightBit))
            {
                failures.Add($"{name}: the 7-bit coding gives other shapes than the 8-bit coding ({inFile.Count} against {inEightBit.Count})");
            }
        }

        Console.WriteLine($"{checkedFiles} 7-bit example files checked");
        Assert.IsGreaterThan(10, checkedFiles, "7-bit example files found");
        Assert.IsEmpty(failures, $"{failures.Count} of {checkedFiles} 7-bit files: {string.Join("; ", failures.Take(5))}");
    }

    private static string Shapes(NaplpsFormat stream) =>
        string.Join('|', stream.Commands.Where(s => SelectionEditor.IsDrawn(s.Command)).Select(s => s.Command.GetType().Name + ":" + string.Join(' ', SelectionEditor.Shape(s))));

    [TestMethod]
    public void MoveAndPaste_InEverySevenBitExample_LeaveItSevenBit()
    {
        var failures = new List<string>();
        int moved = 0, pasted = 0, files = 0;

        foreach (var path in Directory.GetFiles(ExamplesDir, "*", SearchOption.AllDirectories).Where(f => Path.GetExtension(f).Equals(".nap", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.Ordinal))
        {
            string name = Path.GetRelativePath(ExamplesDir, path);
            var format = NaplpsFormat.FromFile(path);

            if (!StreamCoding.IsSevenBit(format))
            {
                continue;
            }

            files++;
            var undo = new UndoManager();
            var drawn = Enumerable.Range(0, format.Commands.Count).Where(i => SelectionEditor.IsDrawn(format.Commands[i].Command)).ToList();

            // A few shapes spread over the file: the first that can be moved is moved.
            foreach (int index in new[] { 0, drawn.Count / 4, drawn.Count / 2, drawn.Count * 3 / 4, drawn.Count - 1 }.Where(k => k >= 0 && k < drawn.Count).Select(k => drawn[k]).Distinct())
            {
                float step = Resolution(format.Commands[index].State.MultiByteValue);
                var before = SelectionEditor.Shape(format.Commands[index]);
                var edit = SelectionEditor.PlanMove(format, SelectionEditor.GroupOf(format, index), 2 * step, 2 * step);

                if (edit == null)
                {
                    continue;
                }

                undo.Execute(edit.Action, format);
                moved++;

                var bytes = format.ToBytes();
                int high = Array.FindIndex(bytes, b => b >= 0x80);

                if (high >= 0)
                {
                    failures.Add($"{name}: after a move, byte {high} has the high bit set");
                }
                else if (Shapes(NaplpsFormat.FromBytes(bytes, format.SystemType)) != Shapes(format))
                {
                    failures.Add($"{name}: after a move, the saved file holds other shapes than the editor");
                }

                break;
            }

            // Copy one shape that is not text and paste it.
            int source = drawn.FindLast(i => format.Commands[i].Command is not (AsciiCharCommand or MosaicElementCommand));

            if (source >= 0 && SelectionEditor.Copy(format, [source]) is { } clipping)
            {
                float step = Resolution(format.State.MultiByteValue);
                var edit = SelectionEditor.PlanPaste(format, clipping, 4 * step, 4 * step);

                if (edit != null)
                {
                    undo.Execute(edit.Action, format);
                    pasted++;

                    var bytes = format.ToBytes();
                    int high = Array.FindIndex(bytes, b => b >= 0x80);

                    if (high >= 0)
                    {
                        failures.Add($"{name}: after a paste, byte {high} has the high bit set");
                    }
                    else if (Shapes(NaplpsFormat.FromBytes(bytes, format.SystemType)) != Shapes(format))
                    {
                        failures.Add($"{name}: after a paste, the saved file holds other shapes than the editor");
                    }
                }
            }
        }

        Console.WriteLine($"{files} 7-bit files: {moved} moves, {pasted} pastes, {failures.Count} failures");
        foreach (var failure in failures.Take(12)) { Console.WriteLine("  " + failure); }

        Assert.IsGreaterThan(10, moved, "moves planned");
        Assert.IsGreaterThan(10, pasted, "pastes planned");
        Assert.IsEmpty(failures, $"{failures.Count} failures, first: {failures.FirstOrDefault()}");
    }
}
