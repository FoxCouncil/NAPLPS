// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using Telidraw.Editor;
using Telidraw.Editor.Tools;
using static NAPLPSTests.Editor.EditorTestKit;

namespace NAPLPSTests.Editor;

/// <summary>
/// What each tool draws must be pickable where it is drawn: on the stroke of an outline,
/// anywhere inside a fill.
/// </summary>
[TestClass]
public class HitTestTests
{
    private static List<(byte opcode, NaplpsOperands operands)> Polygon(NaplpsFormat format, bool filled, params (float X, float Y)[] vertices)
    {
        var tool = new PolygonTool { IsFilled = filled }.For(format);

        foreach (var (x, y) in vertices)
        {
            tool.ClickCount = 1;
            tool.OnPointerPressed(x, y, false);
            tool.OnPointerReleased(x, y);
        }

        return tool.FinishNow();
    }

    private static List<(byte opcode, NaplpsOperands operands)> Arc(NaplpsFormat format, (float X, float Y) start, (float X, float Y) through, (float X, float Y) end)
    {
        var tool = new ArcTool().For(format);
        tool.OnPointerPressed(start.X, start.Y, false);
        tool.OnPointerReleased(start.X, start.Y);
        tool.OnPointerPressed(through.X, through.Y, false);
        tool.OnPointerReleased(through.X, through.Y);
        tool.OnPointerPressed(end.X, end.Y, false);
        return tool.OnPointerReleased(end.X, end.Y);
    }

    [TestMethod]
    public void Line_IsHitAlongItsLength()
    {
        var format = NaplpsFormat.New();
        Commit(format, Drag(new LineTool().For(format), 0.2f, 0.2f, 0.6f, 0.5f));

        Assert.AreEqual(format.Commands.Count - 1, CommandHitTester.HitTest(format, 0.4f, 0.35f));
        Assert.AreEqual(-1, CommandHitTester.HitTest(format, 0.4f, 0.6f));
    }

    [TestMethod]
    public void Rectangle_FilledIsHitInside_OutlinedOnlyOnItsEdges()
    {
        var filled = NaplpsFormat.New();
        Commit(filled, Drag(new RectangleTool { IsFilled = true }.For(filled), 0.2f, 0.2f, 0.6f, 0.5f), filled: true);
        Assert.AreEqual(filled.Commands.Count - 1, CommandHitTester.HitTest(filled, 0.4f, 0.35f), "inside a filled rectangle");

        var outlined = NaplpsFormat.New();
        Commit(outlined, Drag(new RectangleTool { IsFilled = false }.For(outlined), 0.2f, 0.2f, 0.6f, 0.5f));
        Assert.AreEqual(outlined.Commands.Count - 1, CommandHitTester.HitTest(outlined, 0.4f, 0.2f), "on the bottom edge");
        Assert.AreEqual(outlined.Commands.Count - 1, CommandHitTester.HitTest(outlined, 0.6f, 0.35f), "on the right edge");
        Assert.AreEqual(-1, CommandHitTester.HitTest(outlined, 0.4f, 0.35f), "the empty middle of an outline");

        var box = CommandHitTester.GetBoundingBox(outlined, outlined.Commands.Count - 1);
        Assert.IsNotNull(box);
        Assert.AreEqual(0.4f, box.Value.W, 2 * Step);
        Assert.AreEqual(0.3f, box.Value.H, 2 * Step);
    }

    [TestMethod]
    public void Polygon_FilledIsHitInside_OutlinedOnlyOnItsEdges()
    {
        (float X, float Y)[] triangle = [(0.2f, 0.2f), (0.6f, 0.2f), (0.4f, 0.6f)];

        var filled = NaplpsFormat.New();
        Commit(filled, Polygon(filled, true, triangle), filled: true);
        int index = filled.Commands.Count - 1;
        Assert.AreEqual(index, CommandHitTester.HitTest(filled, 0.4f, 0.3f), "inside");
        Assert.AreEqual(index, CommandHitTester.HitTest(filled, 0.4f, 0.2f), "edge");
        Assert.AreEqual(-1, CommandHitTester.HitTest(filled, 0.25f, 0.5f), "outside the triangle, inside its bounding box");

        var outlined = NaplpsFormat.New();
        Commit(outlined, Polygon(outlined, false, triangle));
        index = outlined.Commands.Count - 1;
        Assert.AreEqual(index, CommandHitTester.HitTest(outlined, 0.4f, 0.2f), "edge");
        Assert.AreEqual(index, CommandHitTester.HitTest(outlined, 0.5f, 0.4f), "closing edge");
        Assert.AreEqual(-1, CommandHitTester.HitTest(outlined, 0.4f, 0.32f), "inside an outline");
    }

    [TestMethod]
    public void Arc_IsHitAlongItsCurve()
    {
        var format = NaplpsFormat.New();
        Commit(format, Arc(format, (0.2f, 0.2f), (0.3f, 0.3f), (0.4f, 0.2f)));
        int index = format.Commands.Count - 1;

        Assert.AreEqual(index, CommandHitTester.HitTest(format, 0.3f, 0.3f), "through point");
        Assert.AreEqual(index, CommandHitTester.HitTest(format, 0.229f, 0.271f), "between start and through point");
        Assert.AreEqual(-1, CommandHitTester.HitTest(format, 0.3f, 0.22f), "under the arc");

        var box = CommandHitTester.GetBoundingBox(format, index);
        Assert.IsNotNull(box);
        Assert.AreEqual(0.2f, box.Value.W, 3 * Step, "width of the arc's box");
    }

    [TestMethod]
    public void Scribble_IsHitAlongItsStroke_AndHasBounds()
    {
        var format = NaplpsFormat.New();
        Commit(format, Drag(new IncrementalLineTool().For(format), 0.2f, 0.3f, 0.6f, 0.3f, 60));
        int index = format.Commands.Count - 1;

        Assert.AreEqual(index, CommandHitTester.HitTest(format, 0.4f, 0.3f), "middle of the stroke");
        Assert.AreEqual(index, CommandHitTester.HitTest(format, 0.6f, 0.3f), "end of the stroke");

        var box = CommandHitTester.GetBoundingBox(format, index);
        Assert.IsNotNull(box);
        Assert.AreEqual(0.4f, box.Value.W, 2 * Step);
    }

    [TestMethod]
    public void ScribbleFilled_IsHitInside()
    {
        var format = NaplpsFormat.New();
        Commit(format, Trace(new IncrementalPolygonTool().For(format), Circle(0.5f, 0.4f, 0.2f)), filled: true);

        Assert.AreEqual(format.Commands.Count - 1, CommandHitTester.HitTest(format, 0.5f, 0.4f));
        Assert.AreEqual(-1, CommandHitTester.HitTest(format, 0.31f, 0.21f));
    }

    [TestMethod]
    public void Text_PicksTheLetterUnderThePointer_AndGroupsTheRun()
    {
        var format = NaplpsFormat.New();
        var tool = new TextTool().For(format);
        tool.OnPointerPressed(0.1f, 0.6f, false);
        foreach (char c in "HELLO") { tool.OnKeyDown(c); }
        Commit(format, tool.CommitText());

        int firstLetter = format.Commands.Count - 5;

        for (int letter = 0; letter < 5; letter++)
        {
            // Left and right halves of each cell.
            Assert.AreEqual(firstLetter + letter, CommandHitTester.HitTest(format, 0.1f + (letter + 0.25f) / 40f, 0.62f), $"left half of letter {letter}");
            Assert.AreEqual(firstLetter + letter, CommandHitTester.HitTest(format, 0.1f + (letter + 0.75f) / 40f, 0.62f), $"right half of letter {letter}");
        }

        CollectionAssert.AreEqual(Enumerable.Range(firstLetter, 5).ToList(), SelectionEditor.GroupOf(format, firstLetter + 2).ToList(), "a letter is selected with its run");
    }

    [TestMethod]
    public void TopmostShapeWins_AndDrawingPointsOnlyWhereNothingIsDrawn()
    {
        var format = NaplpsFormat.New();
        Commit(format, Drag(new RectangleTool { IsFilled = true }.For(format), 0.2f, 0.2f, 0.6f, 0.5f), filled: true);
        int below = format.Commands.Count - 1;
        Commit(format, Drag(new RectangleTool { IsFilled = true }.For(format), 0.4f, 0.3f, 0.8f, 0.6f), filled: true);
        int above = format.Commands.Count - 1;

        Assert.AreEqual(above, CommandHitTester.HitTest(format, 0.5f, 0.4f), "where both rectangles overlap");
        Assert.AreEqual(below, CommandHitTester.HitTest(format, 0.25f, 0.25f));

        // The lower rectangle's own drawing-point command sits at its corner, under the fill.
        Assert.AreEqual(below, CommandHitTester.HitTest(format, 0.2f, 0.2f));

        Commit(format, new MovePenTool().For(format).OnPointerReleased(0.9f, 0.1f));
        Assert.IsInstanceOfType<PointSetAbsoluteCommand>(format.Commands[CommandHitTester.HitTest(format, 0.9f, 0.1f)].Command, "a bare drawing point can be picked");
    }

    [TestMethod]
    public void RubberBand_PicksOnlyDrawnCommands()
    {
        var format = NaplpsFormat.New();
        Commit(format, Drag(new LineTool().For(format), 0.2f, 0.2f, 0.3f, 0.3f));
        int line = format.Commands.Count - 1;
        Commit(format, Drag(new RectangleTool { IsFilled = false }.For(format), 0.6f, 0.5f, 0.7f, 0.6f));

        CollectionAssert.AreEqual(new List<int> { line }, CommandHitTester.HitTestRect(format, 0.1f, 0.1f, 0.4f, 0.4f));
    }
}
