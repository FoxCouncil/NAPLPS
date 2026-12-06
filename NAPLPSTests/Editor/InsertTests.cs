// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using NAPLPS.Drawing;
using SixLabors.ImageSharp.PixelFormats;
using Telidraw.Editor;
using Telidraw.Editor.Tools;
using static NAPLPSTests.Editor.EditorTestKit;

namespace NAPLPSTests.Editor;

/// <summary>
/// Drawing while the editor shows an earlier frame: the stroke goes into the stream at that
/// frame, is drawn at that point of the build-up, and every shape after it stays as it was.
/// </summary>
[TestClass]
public class InsertTests
{
    private static string ExamplesDir => Path.Combine(AppContext.BaseDirectory, "examples");

    private static Rgba32 MapColor(NaplpsFormat format, byte address)
    {
        var color = format.State.ColorMap[address];
        return new Rgba32(color.Red, color.Green, color.Blue, 255);
    }

    /// <summary>A line as the view model hands it over for an insertion: built for the
    /// coordinate width in force at that point, with its SELECT COLOR in front.</summary>
    private static List<(byte opcode, NaplpsOperands operands)> Line(NaplpsFormat format, int index, float x0, float y0, float x1, float y1, byte color)
    {
        var tool = new LineTool { MultiByteValue = Math.Max(1, (int)format.Commands[index].State.MultiByteValue) };
        var commands = Drag(tool, x0, y0, x1, y1);
        commands.Insert(0, NaplpsCommandBuilder.BuildSelectColor(color, 0));
        return commands;
    }

    /// <summary>The color of the ink nearest to a point: a hairline is one pixel thick and
    /// does not always lie on the pixel the point maps to.</summary>
    private static Rgba32 InkNear(SixLabors.ImageSharp.Image<Rgba32> image, float x, float y)
    {
        var (fx, fy) = NaplpsUtils.ConvertNormalizedToScreenF(new SixLabors.ImageSharp.Size(image.Width, image.Height), x, y);

        for (int radius = 0; radius <= 3; radius++)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int px = Math.Clamp((int)fx + dx, 0, image.Width - 1), py = Math.Clamp((int)fy + dy, 0, image.Height - 1);
                    var pixel = image[px, py];

                    if (pixel.R > 0 || pixel.G > 0 || pixel.B > 0)
                    {
                        return pixel;
                    }
                }
            }
        }

        return new Rgba32(0, 0, 0, 255);
    }

    private static List<string> Drawn(NaplpsFormat stream, int skipFrom = -1, int skipTo = -1)
    {
        var shapes = new List<string>();

        for (int i = 0; i < stream.Commands.Count; i++)
        {
            if ((i < skipFrom || i >= skipTo) && SelectionEditor.IsDrawn(stream.Commands[i].Command))
            {
                shapes.Add(stream.Commands[i].Command.GetType().Name + ":" + string.Join(' ', SelectionEditor.Shape(stream.Commands[i])));
            }
        }

        return shapes;
    }

    private static SixLabors.ImageSharp.Image<Rgba32> RenderUpTo(NaplpsFormat format, int count)
    {
        using var context = new DrawContext(format, Canvas);
        context.Render((uint)(count - 1));
        return context.Image.Clone();
    }

    [TestMethod]
    public void Insert_BetweenToolShapes_DrawsThereAndLeavesTheRest()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        Commit(format, Drag(new LineTool().For(format), 0.125f, 0.125f, 0.375f, 0.125f));
        int afterFirst = format.Commands.Count;
        Commit(format, Drag(new RectangleTool { IsFilled = true }.For(format), 0.5f, 0.25f, 0.75f, 0.5f), filled: true);
        Commit(format, Drag(new LineTool().For(format), 0.125f, 0.625f, 0.875f, 0.625f));
        var before = format.ToBytes();
        var shapes = Drawn(format);

        var stroke = Line(format, afterFirst, 0.25f, 0.375f, 0.375f, 0.375f, color: 3);
        var edit = SelectionEditor.PlanInsert(format, afterFirst, stroke);

        Assert.IsNotNull(edit, "the insertion could not be planned");
        undo.Execute(edit.Action, format);

        // The stroke sits where it was put, and nothing had to be added for the shapes after it.
        Assert.AreEqual(afterFirst + stroke.Count, edit.After, "index just past the inserted stroke");
        Assert.IsInstanceOfType<LineCommand>(format.Commands[edit.After - 1].Command);
        CollectionAssert.AreEqual(shapes, Drawn(format, afterFirst, edit.After), "the other shapes changed");
        CollectionAssert.AreEqual(Drawn(format), Drawn(SaveAndReload(format)), "the saved file holds other shapes than the editor");

        // Colors: the inserted line in its own, the rectangle and the last line still in theirs.
        using (var image = Render(SaveAndReload(format)))
        {
            Assert.AreEqual(MapColor(format, 3), InkNear(image, 0.3125f, 0.375f), "the inserted line");
            Assert.AreEqual(MapColor(format, 7), InkNear(image, 0.625f, 0.375f), "the rectangle drawn after it");
            Assert.AreEqual(MapColor(format, 7), InkNear(image, 0.5f, 0.625f), "the line drawn after it");
        }

        // At that frame the picture is the first line and the new one; what comes later is not drawn yet.
        using (var frame = RenderUpTo(format, edit.After))
        {
            Assert.IsTrue(LitNear(frame, 0.25f, 0.125f), "the first line is missing at the insertion frame");
            Assert.IsTrue(LitNear(frame, 0.3125f, 0.375f), "the inserted line is missing at the insertion frame");
            Assert.IsFalse(LitNear(frame, 0.625f, 0.375f), "the rectangle is drawn before its frame");
        }

        undo.Undo(format);
        CollectionAssert.AreEqual(before, format.ToBytes(), "undo did not restore the exact bytes");
    }

    [TestMethod]
    public void Insert_BetweenChainedLines_KeepsTheirStartAndTheirColor()
    {
        // One color and one start for three lines: each later line draws from where the one
        // before it ended, in the color selected at the top.
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        new AddCommandsAction(
        [
            NaplpsCommandBuilder.BuildSelectColor(2, 0),
            NaplpsCommandBuilder.BuildPointSetAbsolute(0.25f, 0.25f),
            NaplpsCommandBuilder.BuildLineRelative(0.25f, 0f),
            NaplpsCommandBuilder.BuildLineRelative(0f, 0.25f),
            NaplpsCommandBuilder.BuildLineRelative(-0.25f, 0f),
        ]).Execute(format);

        int second = format.Commands.Count - 2;
        var shapes = Drawn(format);

        var stroke = Line(format, second, 0.625f, 0.125f, 0.875f, 0.125f, color: 5);
        var edit = SelectionEditor.PlanInsert(format, second, stroke);

        Assert.IsNotNull(edit, "the insertion could not be planned");
        undo.Execute(edit.Action, format);

        CollectionAssert.AreEqual(shapes, Drawn(format, second, edit.After), "the chained lines moved");

        using var image = Render(SaveAndReload(format));
        Assert.AreEqual(MapColor(format, 5), InkNear(image, 0.75f, 0.125f), "the inserted line");
        Assert.AreEqual(MapColor(format, 2), InkNear(image, 0.5f, 0.375f), "the second chained line lost its color");
        Assert.AreEqual(MapColor(format, 2), InkNear(image, 0.375f, 0.5f), "the third chained line lost its color");
    }

    [TestMethod]
    public void Insert_InTheMiddleOfEveryExample_LeavesEveryOtherShapeAlone()
    {
        var failures = new List<string>();
        int planned = 0, refused = 0, sevenBit = 0;

        foreach (var path in Directory.GetFiles(ExamplesDir, "*", SearchOption.AllDirectories).Where(f => Path.GetExtension(f).Equals(".nap", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.Ordinal))
        {
            string name = Path.GetRelativePath(ExamplesDir, path);
            var format = NaplpsFormat.FromFile(path);

            if (format.Commands.Count < 4)
            {
                continue;
            }

            int index = format.Commands.Count / 2;
            bool wasSevenBit = StreamCoding.IsSevenBit(format);
            var shapes = Drawn(format);
            var stroke = Line(format, index, 0.25f, 0.375f, 0.375f, 0.375f, color: 3);

            SelectionEditor.InsertEdit? edit;

            try
            {
                edit = SelectionEditor.PlanInsert(format, index, stroke);
            }
            catch (Exception error)
            {
                failures.Add($"{name}: {error.GetType().Name}: {error.Message}");
                continue;
            }

            if (edit == null)
            {
                refused++;
                continue;
            }

            planned++;
            new UndoManager().Execute(edit.Action, format);

            var after = Drawn(format, index, edit.After);
            var bytes = format.ToBytes();

            if (!shapes.SequenceEqual(after))
            {
                failures.Add($"{name}: shapes after the insertion point changed");
            }
            else if (!Drawn(format).SequenceEqual(Drawn(NaplpsFormat.FromBytes(bytes, format.SystemType))))
            {
                failures.Add($"{name}: the saved file holds other shapes than the editor");
            }
            else if (format.Commands[edit.After - 1].Command is not LineCommand)
            {
                failures.Add($"{name}: the command in front of the returned index is {format.Commands[edit.After - 1].Command.GetType().Name}, not the inserted line");
            }

            if (wasSevenBit)
            {
                sevenBit++;

                if (Array.FindIndex(bytes, b => b >= 0x80) is var high and >= 0)
                {
                    failures.Add($"{name}: 7-bit file, byte {high} has the high bit set after the insertion");
                }
            }
        }

        Console.WriteLine($"insertions planned in {planned} files ({sevenBit} of them 7-bit), refused in {refused}, {failures.Count} failures");
        foreach (var failure in failures.Take(12)) { Console.WriteLine("  " + failure); }

        Assert.IsGreaterThan(200, planned, "insertions planned");
        Assert.IsEmpty(failures, $"{failures.Count} failures, first: {failures.FirstOrDefault()}");
    }

    // ---- Import into a document that has content -------------------------------------------

    /// <summary>What the importers write: a color, filled rectangles, lines.</summary>
    private const string Imported = """
        // Imported
        #coord fractions

        color 5
        rect-set 0.125 0.375 0.125 0.125
        color 3
        move 0.375 0.375
        line 0.5 0.5
        """;

    [TestMethod]
    public void Import_AtAnEarlierPlace_GoesInThereAndLeavesTheRest()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        Commit(format, Drag(new LineTool().For(format), 0.125f, 0.125f, 0.375f, 0.125f));
        int afterFirst = format.Commands.Count;
        Commit(format, Drag(new RectangleTool { IsFilled = true }.For(format), 0.625f, 0.25f, 0.875f, 0.5f), filled: true);
        Commit(format, Drag(new LineTool().For(format), 0.125f, 0.625f, 0.875f, 0.625f));
        var before = format.ToBytes();
        var shapes = Drawn(format);

        var fragment = DocumentImport.Fragment(Imported, format.Commands[afterFirst].State);
        var edit = SelectionEditor.PlanInsert(format, afterFirst, fragment);

        Assert.IsNotNull(edit, "the import could not be planned");
        undo.Execute(edit.Action, format);

        CollectionAssert.AreEqual(shapes, Drawn(format, afterFirst, edit.After), "the shapes of the document changed");
        Assert.HasCount(shapes.Count + 2, Drawn(format), "the import adds a rectangle and a line");
        CollectionAssert.AreEqual(Drawn(format), Drawn(SaveAndReload(format)), "the saved file holds other shapes than the editor");

        using (var image = Render(SaveAndReload(format)))
        {
            Assert.AreEqual(MapColor(format, 5), ColorAt(image, 0.1875f, 0.4375f), "the imported rectangle");
            Assert.AreEqual(MapColor(format, 3), InkNear(image, 0.4375f, 0.4375f), "the imported line");
            Assert.AreEqual(MapColor(format, 7), ColorAt(image, 0.75f, 0.375f), "the document's rectangle, drawn after the import");
        }

        // At that frame: the first line and the import, not what the document draws later.
        using (var frame = RenderUpTo(format, edit.After))
        {
            Assert.AreEqual(MapColor(format, 5), ColorAt(frame, 0.1875f, 0.4375f), "the imported rectangle is missing at its frame");
            Assert.IsFalse(LitNear(frame, 0.75f, 0.375f), "the document's rectangle is drawn before its frame");
        }

        undo.Undo(format);
        CollectionAssert.AreEqual(before, format.ToBytes(), "undo did not restore the exact bytes");
    }

    [TestMethod]
    public void Import_WhereAThickPenAndAFillPatternAreInForce_IsDrawnThinAndSolid_AndLeavesThemInForce()
    {
        // The document selects a thick pen and a hatched fill at its top and never again.
        var format = NaplpsFormat.New();
        new AddCommandsAction(
        [
            NaplpsCommandBuilder.BuildSelectColor(7, 0),
            NaplpsCommandBuilder.BuildDomain(1, 3, 2, new System.Numerics.Vector3(8 / 256f, 8 / 256f, 0)),
            NaplpsCommandBuilder.BuildTexture(0, false, 1, new System.Numerics.Vector3(1 / 40f, 1 / 40f, 0)),
            NaplpsCommandBuilder.BuildPointSetAbsolute(0.125f, 0.125f),
            NaplpsCommandBuilder.BuildLineRelative(0.25f, 0f),
            NaplpsCommandBuilder.BuildPointSetAbsolute(0.625f, 0.25f),
            NaplpsCommandBuilder.BuildRectangleFilled(0.25f, 0.25f),
        ]).Execute(format);

        int beforeRectangle = format.Commands.Count - 2;
        var pen = format.State.LogicalPel;
        var texture = format.State.Texture;
        using var original = Render(format);

        var fragment = DocumentImport.Fragment(Imported, format.Commands[beforeRectangle].State);
        var edit = SelectionEditor.PlanInsert(format, beforeRectangle, fragment);

        Assert.IsNotNull(edit, "the import could not be planned");
        new UndoManager().Execute(edit.Action, format);

        using var image = Render(SaveAndReload(format));

        // Solid: every sample inside the imported rectangle has its color.
        for (int i = 1; i <= 4; i++)
        {
            for (int j = 1; j <= 4; j++)
            {
                Assert.AreEqual(MapColor(format, 5), ColorAt(image, 0.125f + 0.125f * i / 5, 0.375f + 0.125f * j / 5), $"the imported rectangle is not solid at sample {i},{j}");
            }
        }

        // Thin: a cut across the imported line meets a few pixels of it, not a 32-pixel band.
        var (x, y) = NaplpsUtils.ConvertNormalizedToScreenF(new SixLabors.ImageSharp.Size(image.Width, image.Height), 0.4375f, 0.4375f);
        int lit = Enumerable.Range(-30, 61).Count(d => image[(int)x, Math.Clamp((int)y + d, 0, image.Height - 1)] == MapColor(format, 3));
        Assert.IsTrue(lit is >= 1 and <= 4, $"the imported line is {lit} pixels thick");

        // The document's own rectangle is hatched as before, and the pen and pattern still stand.
        var size = new SixLabors.ImageSharp.Size(image.Width, image.Height);
        var (left, top) = NaplpsUtils.ConvertNormalizedToScreenF(size, 0.63f, 0.49f);
        var (right, bottom) = NaplpsUtils.ConvertNormalizedToScreenF(size, 0.87f, 0.26f);
        int differing = 0;

        for (int py = (int)top; py < (int)bottom; py++)
        {
            for (int px = (int)left; px < (int)right; px++)
            {
                if (image[px, py] != original[px, py]) { differing++; }
            }
        }

        Assert.AreEqual(0, differing, "the document's hatched rectangle changed");
        Assert.AreEqual(pen, format.State.LogicalPel, "the pen size at the end of the stream");
        Assert.IsTrue(texture.Equals(format.State.Texture), "the fill pattern at the end of the stream");
    }

    [TestMethod]
    public void Import_AtTheEnd_IsAppended_AndLeavesThePenAndThePatternAsTheyWere()
    {
        // SELECT COLOR first: a file that starts with DOMAIN A1 C8 is read as a Prodigy file.
        var format = NaplpsFormat.New();
        new AddCommandsAction(
        [
            NaplpsCommandBuilder.BuildSelectColor(7, 0),
            NaplpsCommandBuilder.BuildDomain(1, 3, 2, new System.Numerics.Vector3(8 / 256f, 8 / 256f, 0)),
            NaplpsCommandBuilder.BuildTexture(0, false, 1, new System.Numerics.Vector3(1 / 40f, 1 / 40f, 0)),
        ]).Execute(format);

        var pen = format.State.LogicalPel;
        var texture = format.State.Texture;
        int count = format.Commands.Count;

        new AddCommandsAction(StreamCoding.ForAppend(format, DocumentImport.Fragment(Imported, format.State))).Execute(format);

        Assert.IsGreaterThan(count, format.Commands.Count);
        Assert.AreEqual(pen, format.State.LogicalPel, "the pen size after the import");
        Assert.IsTrue(texture.Equals(format.State.Texture), "the fill pattern after the import");

        using var image = Render(SaveAndReload(format));
        Assert.AreEqual(MapColor(format, 5), ColorAt(image, 0.1875f, 0.4375f), "the imported rectangle");
    }
}
