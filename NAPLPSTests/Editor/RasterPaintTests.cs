// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using SixLabors.ImageSharp.PixelFormats;
using Telidraw.Editor;
using Telidraw.Editor.Tools;
using static NAPLPSTests.Editor.EditorTestKit;

namespace NAPLPSTests.Editor;

/// <summary>
/// Raster Paint, driven the way the view drives it, then decoded and rendered by the library.
/// The cells the pointer crossed must come out in the drawing color, the rest of their
/// bounding box in the background color, and nothing else may change.
/// </summary>
[TestClass]
public class RasterPaintTests
{
    private const byte Ink = 7;
    private const byte Paper = 4;

    private static Rgba32 MapColor(NaplpsFormat format, byte address)
    {
        var color = format.State.ColorMap[address];
        return new Rgba32(color.Red, color.Green, color.Blue, 255);
    }

    /// <summary>Paint along a path given in cells; each point is the middle of a cell.</summary>
    private static HashSet<(int Col, int Row)> Paint(NaplpsFormat format, params (int Col, int Row)[] corners)
    {
        var tool = new IncrementalPointTool().For(format);
        float cell = tool.PixelSize;
        var path = new List<(float X, float Y)>();
        var painted = new HashSet<(int Col, int Row)>();

        for (int i = 0; i < corners.Length; i++)
        {
            path.Add(((corners[i].Col + 0.5f) * cell, (corners[i].Row + 0.5f) * cell));

            if (i == 0)
            {
                painted.Add(corners[0]);
                continue;
            }

            // The test paths are axis-aligned: every cell between two corners is crossed.
            var (fromCol, fromRow) = corners[i - 1];
            var (toCol, toRow) = corners[i];
            Assert.IsTrue(fromCol == toCol || fromRow == toRow, "test path must be axis-aligned");

            for (int col = Math.Min(fromCol, toCol); col <= Math.Max(fromCol, toCol); col++)
            {
                for (int row = Math.Min(fromRow, toRow); row <= Math.Max(fromRow, toRow); row++)
                {
                    painted.Add((col, row));
                }
            }
        }

        Commit(format, Trace(tool, path), foreground: Ink, background: Paper);
        return painted;
    }

    /// <summary>Every cell of the box, and a ring of cells around it, against the render.</summary>
    private static void AssertPicture(NaplpsFormat format, HashSet<(int Col, int Row)> painted, float cell, string what)
    {
        using var image = Render(format);
        var ink = MapColor(format, Ink);
        var paper = MapColor(format, Paper);
        var blank = new Rgba32(0, 0, 0, 255);

        Assert.AreNotEqual(ink, paper, "the test needs two colors that differ");
        Assert.AreNotEqual(blank, paper, "the test needs a background color that shows");
        Assert.AreNotEqual(blank, ink, "the test needs a drawing color that shows");

        int minCol = painted.Min(c => c.Col), maxCol = painted.Max(c => c.Col);
        int minRow = painted.Min(c => c.Row), maxRow = painted.Max(c => c.Row);
        var wrong = new List<string>();

        for (int col = minCol - 1; col <= maxCol + 1; col++)
        {
            for (int row = minRow - 1; row <= maxRow + 1; row++)
            {
                if (col < 0 || row < 0 || (col + 1) * cell > 1f)
                {
                    continue;
                }

                bool inBox = col >= minCol && col <= maxCol && row >= minRow && row <= maxRow;
                var expected = painted.Contains((col, row)) ? ink : inBox ? paper : blank;
                var actual = ColorAt(image, (col + 0.5f) * cell, (row + 0.5f) * cell);

                if (actual != expected)
                {
                    wrong.Add($"cell ({col},{row}) is {actual}, expected {expected}");
                }
            }
        }

        Assert.AreEqual(0, wrong.Count, $"{what}: {wrong.Count} cell(s) wrong. First: {wrong.FirstOrDefault()}");
    }

    private static IncrementalPointCommand Raster(NaplpsFormat format) => format.Commands.Select(s => s.Command).OfType<IncrementalPointCommand>().Last();

    [TestMethod]
    public void PaintedCells_AreDrawnWhereTheyWerePainted()
    {
        var format = NaplpsFormat.New();
        float cell = IncrementalPointTool.PreferredPixelSize;

        // An "L": down the left side, then along the bottom.
        var painted = Paint(format, (20, 30), (20, 26), (24, 26));

        var raster = Raster(format);
        Assert.AreEqual(25, raster.Deposits.Count, "one deposit per cell of the 5 by 5 box");
        Assert.AreEqual(0, raster.ScrollBreaks.Count, "every row must fit the field: a scroll moves what is already drawn");
        Assert.AreEqual(painted.Count, raster.Deposits.Count(d => d.ColorValue == 1), "set bits");

        AssertPicture(format, painted, cell, "in memory");
        AssertPicture(SaveAndReload(format), painted, cell, "after save and load");
    }

    [TestMethod]
    public void Raster_LeavesTheFieldAndTheLogicalPelAsTheyWere()
    {
        var format = NaplpsFormat.New();
        var before = format.State.LogicalPel;

        Paint(format, (10, 10), (14, 10));

        Assert.IsFalse(format.State.Field.IsSet, "the active field must be the full screen again");
        Assert.AreEqual(before, format.State.LogicalPel, "logical pel");

        // The next stroke is an ordinary one.
        Commit(format, Drag(new LineTool().For(format), 0.5f, 0.5f, 0.7f, 0.5f));

        using var image = Render(SaveAndReload(format));
        Assert.IsTrue(LitNear(image, 0.6f, 0.5f), "the line after the raster is not drawn");
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(12)]
    [DataRow(13)]
    public void Rows_StayAlignedAtEveryWidth(int width)
    {
        // The decoder drops the rest of a byte at each row end: six cells to a byte.
        var format = NaplpsFormat.New();
        float cell = IncrementalPointTool.PreferredPixelSize;

        // A staircase: the rows differ, so a row that slips shows.
        var painted = Paint(format, (8, 20), (8 + width - 1, 20), (8 + width - 1, 23), (8, 23), (8, 22));

        Assert.AreEqual(width * 4, Raster(format).Deposits.Count, "deposits");
        AssertPicture(SaveAndReload(format), painted, cell, $"width {width}");
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(4)]
    [DataRow(5)]
    public void Raster_FollowsTheCoordinateWidthOfTheFile(int multiByteValue)
    {
        var format = NaplpsFormat.New();
        var domain = NaplpsCommandBuilder.BuildDomain(1, (byte)multiByteValue, 2);
        format.AddCommand(domain.opcode, domain.operands);

        float cell = new IncrementalPointTool().For(format).PixelSize;
        var painted = Paint(format, (5, 9), (5, 6), (9, 6));

        Assert.AreEqual(multiByteValue, format.State.MultiByteValue, "the raster must not change the coordinate width");
        AssertPicture(SaveAndReload(format), painted, cell, $"{multiByteValue}-byte coordinates");
    }

    [TestMethod]
    public void Raster_IsDrawnTheSameInAProdigyFile()
    {
        // A file the library reads as Prodigy: there FIELD leaves the drawing point on the
        // field's origin (X3.110 5.3.3.6.2), not on its top edge.
        var format = NaplpsFormat.FromBytes(NaplpsFormat.New(NaplpsSystemType.Prodigy).ToBytes());
        Assert.AreEqual(NaplpsSystemType.Prodigy, format.State.SystemType);

        float cell = IncrementalPointTool.PreferredPixelSize;
        var painted = Paint(format, (20, 30), (20, 26), (24, 26));

        Assert.AreEqual(0, Raster(format).ScrollBreaks.Count, "scrolls");
        AssertPicture(format, painted, cell, "in memory");
        AssertPicture(SaveAndReload(format), painted, cell, "after save and load");
    }

    [TestMethod]
    public void Stroke_AcrossTheWholeScreen_KeepsEveryCell()
    {
        var format = NaplpsFormat.New();
        float cell = IncrementalPointTool.PreferredPixelSize;

        var painted = Paint(format, (0, 12), (63, 12));

        Assert.AreEqual(64, Raster(format).Deposits.Count, "deposits");
        AssertPicture(SaveAndReload(format), painted, cell, "full width");
    }

    [TestMethod]
    public void Tap_PaintsOneCell()
    {
        var format = NaplpsFormat.New();
        float cell = IncrementalPointTool.PreferredPixelSize;

        var painted = Paint(format, (30, 30));

        Assert.AreEqual(1, Raster(format).Deposits.Count, "deposits");
        AssertPicture(SaveAndReload(format), painted, cell, "one cell");
    }

    [TestMethod]
    public void PointerOffTheScreen_PaintsNothingThere()
    {
        var format = NaplpsFormat.New();
        var tool = new IncrementalPointTool().For(format);
        float cell = tool.PixelSize;

        // Starts on the screen, runs off its left edge.
        var commands = Trace(tool, [(2.5f * cell, 10.5f * cell), (-0.2f, 10.5f * cell)]);
        Commit(format, commands, foreground: Ink, background: Paper);

        Assert.AreEqual(3, Raster(format).Deposits.Count, "cells 0 to 2 of the row");
        Assert.IsTrue(Raster(format).Deposits.All(d => d.X >= 0f), "no deposit left of the screen");
    }

    // ---- A raster as a thing that is selected, moved, deleted and copied ------------------

    private static int RasterIndex(NaplpsFormat format) => format.Commands.FindLastIndex(s => s.Command is IncrementalPointCommand);

    private static IReadOnlyList<int> Run(NaplpsFormat format, UndoManager undo, SelectionEdit? edit)
    {
        Assert.IsNotNull(edit, "the edit could not be planned");
        undo.Execute(edit.Action, format);

        using var editor = Render(format);
        using var saved = Render(SaveAndReload(format));
        Assert.AreEqual(0, Differences(editor, saved), "the editor's picture differs from the saved file's");

        return edit.Selection;
    }

    private static void AssertBlank(NaplpsFormat format, IEnumerable<(int Col, int Row)> cells, float cell, string what)
    {
        using var image = Render(format);

        foreach (var (col, row) in cells)
        {
            Assert.AreEqual(new Rgba32(0, 0, 0, 255), ColorAt(image, (col + 0.5f) * cell, (row + 0.5f) * cell), $"{what}: cell ({col},{row}) is still drawn");
        }
    }

    private static IEnumerable<(int Col, int Row)> Box(HashSet<(int Col, int Row)> painted)
    {
        for (int col = painted.Min(c => c.Col); col <= painted.Max(c => c.Col); col++)
        {
            for (int row = painted.Min(c => c.Row); row <= painted.Max(c => c.Row); row++)
            {
                yield return (col, row);
            }
        }
    }

    [TestMethod]
    [DataRow(NaplpsSystemType.NAPLPS)]
    [DataRow(NaplpsSystemType.Prodigy)]
    public void Move_Raster_MovesItsCellsAndNothingElse(NaplpsSystemType systemType)
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.FromBytes(NaplpsFormat.New(systemType).ToBytes());
        Assert.AreEqual(systemType, format.State.SystemType);
        float cell = IncrementalPointTool.PreferredPixelSize;

        var painted = Paint(format, (20, 30), (20, 26), (24, 26));
        int raster = RasterIndex(format);
        Commit(format, Drag(new LineTool().For(format), 0.125f, 0.625f, 0.875f, 0.625f));
        int count = format.Commands.Count;
        var before = format.ToBytes();

        var selection = Run(format, undo, SelectionEditor.PlanMove(format, [raster], 8 * cell, -6 * cell));

        Assert.HasCount(count, format.Commands);
        Assert.IsInstanceOfType<IncrementalPointCommand>(format.Commands[selection.Single()].Command, "the raster stays selected");

        var moved = painted.Select(c => (c.Col + 8, c.Row - 6)).ToHashSet();
        AssertPicture(format, moved, cell, "moved raster");
        AssertBlank(format, Box(painted), cell, "where the raster was");

        using (var image = Render(format))
        {
            Assert.IsTrue(LitNear(image, 0.5f, 0.625f), "the line drawn after the raster is gone");
        }

        Assert.IsFalse(format.State.Field.IsSet, "active field after the move");

        undo.Undo(format);
        CollectionAssert.AreEqual(before, format.ToBytes(), "undo restores the exact bytes");
    }

    [TestMethod]
    public void Delete_Raster_TakesEveryCommandItBrought()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        float cell = IncrementalPointTool.PreferredPixelSize;

        Commit(format, Drag(new LineTool().For(format), 0.125f, 0.625f, 0.875f, 0.625f));
        var before = format.ToBytes();

        var painted = Paint(format, (20, 30), (20, 26), (24, 26));

        Run(format, undo, SelectionEditor.PlanDelete(format, [RasterIndex(format)]));

        // No DOMAIN, FIELD or POINT SET left over.
        CollectionAssert.AreEqual(before, format.ToBytes(), "the stream is not what it was before the raster was painted");
        AssertBlank(format, Box(painted), cell, "deleted raster");
    }

    [TestMethod]
    public void Delete_Raster_InTheMiddle_LeavesLaterShapesAlone()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        float cell = IncrementalPointTool.PreferredPixelSize;

        var painted = Paint(format, (20, 30), (20, 26), (24, 26));
        int raster = RasterIndex(format);
        Commit(format, Drag(new LineTool().For(format), 0.125f, 0.625f, 0.875f, 0.625f));

        Run(format, undo, SelectionEditor.PlanDelete(format, [raster]));

        Assert.IsFalse(format.Commands.Any(s => s.Command is IncrementalPointCommand or IncrementalFieldCommand), "raster commands left in the stream");
        AssertBlank(format, Box(painted), cell, "deleted raster");

        using var image = Render(format);
        Assert.IsTrue(LitNear(image, 0.5f, 0.625f), "the line drawn after the raster is gone");
    }

    [TestMethod]
    public void HitTest_FindsTheRasterAnywhereInItsBox()
    {
        var format = NaplpsFormat.New();
        float cell = IncrementalPointTool.PreferredPixelSize;

        Paint(format, (20, 30), (20, 26), (24, 26));
        int raster = RasterIndex(format);

        Assert.AreEqual(raster, CommandHitTester.HitTest(format, 20.5f * cell, 28.5f * cell), "a painted cell");
        Assert.AreEqual(raster, CommandHitTester.HitTest(format, 23.5f * cell, 29.5f * cell), "a background cell of the box");
        Assert.AreEqual(-1, CommandHitTester.HitTest(format, 40.5f * cell, 28.5f * cell), "far from the box");
    }

    [TestMethod]
    public void CopyPaste_Raster_DrawsItAgain_Displaced()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        float cell = IncrementalPointTool.PreferredPixelSize;
        var pelBefore = format.State.LogicalPel;

        var painted = Paint(format, (20, 30), (20, 26), (24, 26));
        var clipping = SelectionEditor.Copy(format, [RasterIndex(format)]);
        Assert.IsNotNull(clipping);

        var selection = Run(format, undo, SelectionEditor.PlanPaste(format, clipping, 8 * cell, 8 * cell));

        Assert.IsInstanceOfType<IncrementalPointCommand>(format.Commands[selection.Single()].Command, "the pasted raster is selected");
        AssertPicture(format, painted, cell, "the original");
        AssertPicture(format, painted.Select(c => (c.Col + 8, c.Row + 8)).ToHashSet(), cell, "the copy");

        Assert.IsFalse(format.State.Field.IsSet, "active field after the paste");
        Assert.AreEqual(pelBefore, format.State.LogicalPel, "logical pel after the paste");
    }

    [TestMethod]
    public void ReorderingLayers_KeepsARasterAndTheTextAfterIt()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        float cell = IncrementalPointTool.PreferredPixelSize;

        var painted = Paint(format, (20, 30), (20, 26), (24, 26));

        var text = new TextTool().For(format);
        text.OnPointerPressed(0.5f, 0.6f, false);
        foreach (char c in "HELLO") { text.OnKeyDown(c); }
        Commit(format, text.CommitText());

        using var before = Render(format);

        // The raster's layer goes in front: it is drawn last.
        var edit = SelectionEditor.PlanLayerOrder(format, sequence => sequence.Command is IncrementalPointCommand ? 1 : 0, out bool alreadyInOrder);
        Assert.IsFalse(alreadyInOrder);
        Run(format, undo, edit);

        Assert.IsInstanceOfType<IncrementalPointCommand>(format.Commands.Last(s => SelectionEditor.IsDrawn(s.Command)).Command, "the raster is drawn last");

        using var after = Render(format);
        Assert.AreEqual(0, Differences(before, after), "nothing overlaps, so the picture must not change");
        AssertPicture(format, painted, cell, "raster after the reorder");
        Assert.IsFalse(format.State.Field.IsSet, "active field at the end of the stream");
    }
}
