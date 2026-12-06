// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using Telidraw.Editor.Tools;
using static NAPLPSTests.Editor.EditorTestKit;

namespace NAPLPSTests.Editor;

/// <summary>
/// The Scribble tools, end to end: what the user drags must be what the renderer draws after
/// a save and a load. X3.110 5.3.3.6.4 (INCREMENTAL LINE) and 5.3.3.6.5 (INCREMENTAL POLYGON).
/// </summary>
[TestClass]
public class ScribbleRenderTests
{
    private const float Pixel = 1f / 1024f;

    [TestMethod]
    public void Scribble_IsDrawnFromThePenPosition()
    {
        var format = NaplpsFormat.New();
        Commit(format, Drag(new IncrementalLineTool().For(format), 0.25f, 0.25f, 0.5f, 0.25f, 60));

        using var image = Render(SaveAndReload(format));
        var box = LitBounds(image);

        Assert.IsGreaterThan(0, box.Pixels, "nothing was drawn");

        // The first multi-value operand is the STEP SIZE, not an offset: the line starts at
        // the drawing point itself.
        Assert.AreEqual(0.25f, box.Left, 2 * Pixel, "left end of a horizontal stroke");
        Assert.AreEqual(0.5f, box.Right, 3 * Pixel, "right end of a horizontal stroke");
        Assert.IsTrue(box.Bottom <= 0.25f + 2 * Pixel && box.Top >= 0.25f - 2 * Pixel, $"a horizontal stroke at y=0.25 was drawn at y {box.Bottom:F4}..{box.Top:F4}");
    }

    [TestMethod]
    public void Scribble_VerticalStrokeIsNotStretched()
    {
        var format = NaplpsFormat.New();
        Commit(format, Drag(new IncrementalLineTool().For(format), 0.3f, 0.2f, 0.3f, 0.6f, 100));

        using var image = Render(SaveAndReload(format));
        var box = LitBounds(image);

        // 102 steps of 1/256. Rounding each step to whole pixels on its own (3.75 px -> 4 px
        // on a 768-line canvas) would draw it 7% too tall.
        Assert.AreEqual(0.2f, box.Bottom, 1.5f * Step, "bottom end");
        Assert.AreEqual(0.6f, box.Top, 1.5f * Step, "top end");
    }

    [TestMethod]
    public void ScribbleFilled_FillsTheTracedArea()
    {
        var format = NaplpsFormat.New();
        Commit(format, Trace(new IncrementalPolygonTool().For(format), Circle(0.5f, 0.4f, 0.2f)), filled: true);

        using var image = Render(SaveAndReload(format));
        var box = LitBounds(image);

        Assert.IsTrue(LitNear(image, 0.5f, 0.4f, 1), "the middle of the traced circle is not filled");
        Assert.IsFalse(LitNear(image, 0.31f, 0.21f, 1), "the corner of the bounding box, outside the circle, is filled");

        Assert.AreEqual(0.3f, box.Left, 2 * Step, "left");
        Assert.AreEqual(0.7f, box.Right, 2 * Step, "right");
        Assert.AreEqual(0.2f, box.Bottom, 2 * Step, "bottom");
        Assert.AreEqual(0.6f, box.Top, 2 * Step, "top");
    }

    [TestMethod]
    public void IncrementalLine_LeavesTheDrawingPointAtTheEnd()
    {
        var format = NaplpsFormat.New();
        Commit(format, Drag(new IncrementalLineTool().For(format), 0.25f, 0.25f, 0.5f, 0.4f, 60));

        var pen = SaveAndReload(format).State.Pen;

        Assert.AreEqual(0.5f, pen.X, 1.5f * Step);
        Assert.AreEqual(0.4f, pen.Y, 1.5f * Step);
    }

    [TestMethod]
    public void IncrementalPolygon_LeavesTheDrawingPointAtTheStart()
    {
        var format = NaplpsFormat.New();
        Commit(format, Trace(new IncrementalPolygonTool().For(format), Circle(0.5f, 0.4f, 0.2f)), filled: true);

        var pen = SaveAndReload(format).State.Pen;

        Assert.AreEqual(0.7f, pen.X, 1.5f * Step);
        Assert.AreEqual(0.4f, pen.Y, 1.5f * Step);
    }
}
