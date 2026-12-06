// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using Telidraw.Editor;
using Telidraw.Editor.Tools;

namespace NAPLPSTests.Editor;

/// <summary>
/// The Polygon and Arc tools under touch and pen input: a point lands where the finger lifts,
/// and a press can be given up (a second finger starts a pan, the system takes the touch).
/// The preview must then show the shape as it was before that press.
/// </summary>
[TestClass]
public class TouchPlacementTests
{
    private static void Tap(EditorToolBase tool, float x, float y)
    {
        tool.OnPointerPressed(x, y, false);
        tool.OnPointerReleased(x, y);
    }

    [TestMethod]
    public void Polygon_FirstVertex_IsMarkedAfterOneTap()
    {
        var tool = new PolygonTool { PlaceOnRelease = true };

        Tap(tool, 0.3f, 0.3f);

        var preview = tool.GetPreview();

        Assert.IsNotNull(preview);
        Assert.AreEqual(1, tool.VertexCount);
        CollectionAssert.AreEqual(new[] { (0.3f, 0.3f) }, preview.Handles);
    }

    [TestMethod]
    public void Polygon_PressGivenUp_LeavesTheRubberBandOnTheLastVertex()
    {
        var tool = new PolygonTool { PlaceOnRelease = true };

        Tap(tool, 0.3f, 0.3f);
        Tap(tool, 0.6f, 0.3f);

        // A finger lands and moves, then a second finger starts a pan: the press is given up.
        tool.OnPointerPressed(0.41f, 0.5f, false);
        tool.OnPointerMoved(0.42f, 0.51f);
        tool.AbortGesture();

        var preview = tool.GetPreview();

        Assert.IsNotNull(preview);
        Assert.AreEqual(2, tool.VertexCount, "the press that was given up placed no vertex");
        Assert.AreEqual((0.6f, 0.3f), preview.Points[^1], "the free end is back on the last vertex");
        Assert.IsFalse(tool.IsDragging);
    }

    [TestMethod]
    public void Polygon_DoubleTapGivenUp_DoesNotCloseOnTheNextLift()
    {
        var tool = new PolygonTool { PlaceOnRelease = true };

        Tap(tool, 0.3f, 0.3f);
        Tap(tool, 0.6f, 0.3f);
        Tap(tool, 0.45f, 0.55f);

        // The second tap of a double tap is given up before it lifts.
        tool.ClickCount = 2;
        tool.OnPointerPressed(0.45f, 0.55f, false);
        tool.AbortGesture();

        tool.ClickCount = 1;
        tool.OnPointerPressed(0.2f, 0.6f, false);
        var commands = tool.OnPointerReleased(0.2f, 0.6f);

        Assert.AreEqual(0, commands.Count, "the polygon stays open");
        Assert.AreEqual(4, tool.VertexCount);
    }

    [TestMethod]
    public void Arc_PlacedPoints_AreMarkedAfterEachTap()
    {
        var tool = new ArcTool { PlaceOnRelease = true };

        Tap(tool, 0.3f, 0.3f);

        var one = tool.GetPreview();

        Assert.IsNotNull(one);
        CollectionAssert.AreEqual(new[] { (0.3f, 0.3f) }, one.Handles);

        Tap(tool, 0.5f, 0.5f);

        var two = tool.GetPreview();

        Assert.IsNotNull(two);
        CollectionAssert.AreEqual(new[] { (0.3f, 0.3f), (0.5f, 0.5f) }, two.Handles);
    }

    [TestMethod]
    public void Arc_PressGivenUp_LeavesTheFreeEndOnTheLastPoint()
    {
        var tool = new ArcTool { PlaceOnRelease = true };

        Tap(tool, 0.3f, 0.3f);

        tool.OnPointerPressed(0.7f, 0.2f, false);
        tool.OnPointerMoved(0.72f, 0.22f);
        tool.AbortGesture();

        var preview = tool.GetPreview();

        Assert.IsNotNull(preview);
        Assert.AreEqual(1, tool.PointCount, "the press that was given up placed no point");
        Assert.AreEqual((0.3f, 0.3f), preview.Points[^1], "the free end is back on the last point");

        // The arc still takes its next two points.
        Tap(tool, 0.5f, 0.5f);
        var commands = tool.OnPointerReleasedAfterPress(0.7f, 0.3f);

        Assert.AreEqual(2, commands.Count, "POINT SET and ARC");
        Assert.AreEqual(0, tool.PointCount);
    }
}

internal static class TouchPlacementTestExtensions
{
    /// <summary>One tap that returns what the lift returned.</summary>
    public static List<(byte opcode, NaplpsOperands operands)> OnPointerReleasedAfterPress(this EditorToolBase tool, float x, float y)
    {
        tool.OnPointerPressed(x, y, false);
        return tool.OnPointerReleased(x, y);
    }
}
