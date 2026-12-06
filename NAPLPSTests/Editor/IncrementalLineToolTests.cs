// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using Telidraw.Editor.Tools;

namespace NAPLPSTests.Editor;

/// <summary>
/// The Scribble tool's commands, decoded by the real IncrementalLineCommand parser, must
/// retrace the dragged path: end where the drag ended and pass near every sample.
/// </summary>
[TestClass]
public class IncrementalLineToolTests
{
    private static List<(float X, float Y)> Drag(params (float X, float Y)[] points)
    {
        var tool = new IncrementalLineTool();
        tool.OnPointerPressed(points[0].X, points[0].Y, false);

        // Densify each leg the way a pointer stream would arrive.
        for (int i = 1; i < points.Length; i++)
        {
            for (int k = 1; k <= 20; k++)
            {
                float t = k / 20f;
                tool.OnPointerMoved(points[i - 1].X + (points[i].X - points[i - 1].X) * t, points[i - 1].Y + (points[i].Y - points[i - 1].Y) * t);
            }
        }

        var commands = tool.OnPointerReleased(points[^1].X, points[^1].Y);
        Assert.HasCount(2, commands, "POINT SET + INCREMENTAL LINE");

        var (opcode, operands) = commands[1];
        var line = new IncrementalLineCommand(new NaplpsState(), opcode, operands);
        Assert.IsTrue(line.IsValid);

        var path = new List<(float X, float Y)> { points[0] };
        float x = points[0].X, y = points[0].Y;
        foreach (var segment in line.Segments)
        {
            x += segment.Dx;
            y += segment.Dy;
            path.Add((x, y));
        }

        return path;
    }

    private static void AssertNear((float X, float Y) expected, (float X, float Y) actual, string what)
    {
        const float tolerance = 1.5f / 256f; // 1.5 motion steps
        Assert.IsTrue(MathF.Abs(expected.X - actual.X) <= tolerance && MathF.Abs(expected.Y - actual.Y) <= tolerance, $"{what}: expected {expected}, got {actual}");
    }

    [TestMethod]
    public void HorizontalDrag_EndsAtReleasePoint()
    {
        var path = Drag((0.2f, 0.3f), (0.6f, 0.3f));
        AssertNear((0.6f, 0.3f), path[^1], "end");
    }

    [TestMethod]
    public void VerticalDrag_EndsAtReleasePoint()
    {
        // The old encoder emitted X-only steps for every sample, so a vertical drag
        // decoded as a horizontal line.
        var path = Drag((0.4f, 0.1f), (0.4f, 0.6f));
        AssertNear((0.4f, 0.6f), path[^1], "end");
    }

    [TestMethod]
    public void ZigZagDrag_PassesThroughEveryCorner()
    {
        (float X, float Y)[] corners = [(0.1f, 0.1f), (0.5f, 0.4f), (0.2f, 0.6f), (0.7f, 0.2f)];
        var path = Drag(corners);

        foreach (var corner in corners)
        {
            var nearest = path.MinBy(p => MathF.Abs(p.X - corner.X) + MathF.Abs(p.Y - corner.Y));
            AssertNear(corner, nearest, $"corner {corner}");
        }

        AssertNear(corners[^1], path[^1], "end");
    }
}
