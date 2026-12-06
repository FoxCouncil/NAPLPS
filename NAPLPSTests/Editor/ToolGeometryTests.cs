// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Numerics;
using Telidraw.Editor;
using Telidraw.Editor.Tools;
using static NAPLPSTests.Editor.EditorTestKit;

namespace NAPLPSTests.Editor;

/// <summary>
/// Each drawing tool, driven the way the view drives it, then decoded by the library after a
/// save and a load. The decoded geometry must be what the user pointed at.
/// </summary>
[TestClass]
public class ToolGeometryTests
{
    private static void AssertPoint(float expectedX, float expectedY, Vector3 actual, float tolerance, string what)
    {
        Assert.IsTrue(MathF.Abs(actual.X - expectedX) <= tolerance && MathF.Abs(actual.Y - expectedY) <= tolerance, $"{what}: expected ({expectedX:F4},{expectedY:F4}), decoded ({actual.X:F4},{actual.Y:F4}), tolerance {tolerance:F4}");
    }

    private static List<(byte opcode, NaplpsOperands operands)> ClickArc(ArcTool tool, (float X, float Y) start, (float X, float Y) through, (float X, float Y) end)
    {
        tool.OnPointerPressed(start.X, start.Y, false);
        tool.OnPointerReleased(start.X, start.Y);
        tool.OnPointerPressed(through.X, through.Y, false);
        tool.OnPointerReleased(through.X, through.Y);
        tool.OnPointerPressed(end.X, end.Y, false);
        return tool.OnPointerReleased(end.X, end.Y);
    }

    private static List<(byte opcode, NaplpsOperands operands)> ClickPolygon(PolygonTool tool, IEnumerable<(float X, float Y)> vertices)
    {
        foreach (var (x, y) in vertices)
        {
            tool.ClickCount = 1;
            tool.OnPointerPressed(x, y, false);
            tool.OnPointerReleased(x, y);
        }

        return tool.FinishNow();
    }

    [TestMethod]
    public void Arc_PassesThroughTheClickedPoints()
    {
        var format = NaplpsFormat.New();
        Commit(format, ClickArc(new ArcTool().For(format), (0.2f, 0.2f), (0.3f, 0.3f), (0.4f, 0.2f)));

        var reloaded = SaveAndReload(format);
        var arc = (ArcCommand)reloaded.Commands[^1].Command;

        // X3.110: the end point is a displacement from the INTERMEDIATE point.
        AssertPoint(0.2f, 0.2f, arc.StartPoint, Step, "start");
        AssertPoint(0.3f, 0.3f, arc.IntermediatePointDisplacement, Step, "through point");
        AssertPoint(0.4f, 0.2f, arc.EndPointDisplacement, Step, "end");

        using var image = Render(reloaded);
        Assert.IsTrue(LitNear(image, 0.3f, 0.3f), "nothing drawn at the through point");
        Assert.IsTrue(LitNear(image, 0.4f, 0.2f), "nothing drawn at the clicked end");
    }

    [TestMethod]
    public void Arc_EndOnTheStartPoint_IsACircle()
    {
        var format = NaplpsFormat.New();
        Commit(format, ClickArc(new ArcTool().For(format), (0.3f, 0.3f), (0.5f, 0.3f), (0.305f, 0.3f)));

        var arc = (ArcCommand)SaveAndReload(format).Commands[^1].Command;

        Assert.HasCount(3, arc.Operands, "the circle form carries one coordinate: the far end of the diameter");
        AssertPoint(0.5f, 0.3f, arc.IntermediatePointDisplacement, Step, "far end of the diameter");
        AssertPoint(0.3f, 0.3f, arc.EndPointDisplacement, Step, "end = start");
    }

    [TestMethod]
    public void Polygon_ManyVertices_DoNotDrift()
    {
        var wanted = new List<(float X, float Y)>();

        for (int i = 0; i < 30; i++)
        {
            double angle = i / 30.0 * Math.PI * 2;
            wanted.Add((0.5f + 0.2f * (float)Math.Cos(angle), 0.4f + 0.2f * (float)Math.Sin(angle)));
        }

        var format = NaplpsFormat.New();
        Commit(format, ClickPolygon(new PolygonTool { IsFilled = false }.For(format), wanted));

        var polygon = (GeometricDrawingCommandBase)SaveAndReload(format).Commands[^1].Command;

        // Points: the 30 vertices, then the start again.
        Assert.HasCount(31, polygon.Points);

        for (int i = 0; i < wanted.Count; i++)
        {
            // Each vertex is rounded to the nearest step on its own: half a step at most.
            AssertPoint(wanted[i].X, wanted[i].Y, polygon.Points[i], 0.51f * Step, $"vertex {i}");
        }
    }

    [TestMethod]
    public void Line_And_Rectangle_LandOnTheReleasePoint()
    {
        var format = NaplpsFormat.New();
        Commit(format, Drag(new LineTool().For(format), 0.2f, 0.2f, 0.6f, 0.5f));
        var line = (GeometricDrawingCommandBase)SaveAndReload(format).Commands[^1].Command;
        AssertPoint(0.2f, 0.2f, line.Points[0], 0.51f * Step, "line start");
        AssertPoint(0.6f, 0.5f, line.Points[1], 0.51f * Step, "line end");

        // Dragged up-left: negative width and height.
        format = NaplpsFormat.New();
        Commit(format, Drag(new RectangleTool { IsFilled = true }.For(format), 0.4f, 0.4f, 0.2f, 0.2f), filled: true);
        var rectangle = (RectangleCommand)SaveAndReload(format).Commands[^1].Command;
        AssertPoint(0.4f, 0.4f, rectangle.Points[0], 0.51f * Step, "rectangle anchor");
        AssertPoint(0.2f, 0.2f, new Vector3(rectangle.Points[0].X + rectangle.Dimensions.X, rectangle.Points[0].Y + rectangle.Dimensions.Y, 0), 0.51f * Step, "rectangle far corner");
    }

    [TestMethod]
    public void Tap_DrawsNothing()
    {
        var format = NaplpsFormat.New();

        Assert.IsEmpty(Drag(new LineTool().For(format), 0.3f, 0.3f, 0.3f, 0.3f, 0), "Line tool on a tap");
        Assert.IsEmpty(Drag(new RectangleTool().For(format), 0.3f, 0.3f, 0.3f, 0.3f, 0), "Rectangle tool on a tap");
        Assert.IsEmpty(Drag(new IncrementalLineTool().For(format), 0.3f, 0.3f, 0.3005f, 0.3f, 2), "Scribble tool on a tap");

        // A movement of one step is a real stroke.
        Assert.IsNotEmpty(Drag(new LineTool().For(format), 0.3f, 0.3f, 0.3f + Step, 0.3f, 1));
    }

    /// <summary>
    /// The DOMAIN command sets how many bytes one coordinate takes (3 by default; 67 of the
    /// 370 example files use 4 or 5). The decoder cuts operand bytes into coordinates of that
    /// width, so every tool has to code at the width in force.
    /// </summary>
    [TestMethod]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    public void Tools_CodeAtTheFilesCoordinateWidth(int width)
    {
        float tolerance = 0.51f * Resolution(width);

        NaplpsFormat NewFile()
        {
            var file = NaplpsFormat.New();
            new AddCommandsAction([NaplpsCommandBuilder.BuildDomain(1, (byte)width, 2)]).Execute(file);
            Assert.AreEqual(width, file.State.MultiByteValue);
            return file;
        }

        NaplpsFormat Reload(NaplpsFormat file)
        {
            var reloaded = SaveAndReload(file);
            Assert.HasCount(file.Commands.Count, reloaded.Commands, "the operand bytes did not divide into the commands that were written");
            return reloaded;
        }

        // Line
        var format = NewFile();
        Commit(format, Drag(new LineTool().For(format), 0.25f, 0.25f, 0.5f, 0.5f));
        var line = (GeometricDrawingCommandBase)Reload(format).Commands[^1].Command;
        AssertPoint(0.25f, 0.25f, line.Points[0], tolerance, "line start");
        AssertPoint(0.5f, 0.5f, line.Points[1], tolerance, "line end");

        // Rectangle
        format = NewFile();
        Commit(format, Drag(new RectangleTool { IsFilled = false }.For(format), 0.25f, 0.25f, 0.5f, 0.375f));
        var rectangle = (RectangleCommand)Reload(format).Commands[^1].Command;
        AssertPoint(0.25f, 0.25f, rectangle.Points[0], tolerance, "rectangle anchor");
        AssertPoint(0.25f, 0.125f, rectangle.Dimensions, tolerance, "rectangle size");

        // Polygon
        format = NewFile();
        (float X, float Y)[] triangle = [(0.25f, 0.25f), (0.625f, 0.25f), (0.375f, 0.625f)];
        Commit(format, ClickPolygon(new PolygonTool { IsFilled = false }.For(format), triangle));
        var polygon = (GeometricDrawingCommandBase)Reload(format).Commands[^1].Command;
        Assert.HasCount(4, polygon.Points);
        for (int i = 0; i < triangle.Length; i++)
        {
            AssertPoint(triangle[i].X, triangle[i].Y, polygon.Points[i], tolerance, $"polygon vertex {i}");
        }

        // Arc
        format = NewFile();
        Commit(format, ClickArc(new ArcTool().For(format), (0.25f, 0.25f), (0.375f, 0.375f), (0.5f, 0.25f)));
        var arc = (ArcCommand)Reload(format).Commands[^1].Command;
        Assert.IsTrue(arc.IsValid, "the arc did not decode");
        AssertPoint(0.375f, 0.375f, arc.IntermediatePointDisplacement, tolerance, "arc through point");
        AssertPoint(0.5f, 0.25f, arc.EndPointDisplacement, tolerance, "arc end");

        // Scribble: the step is one this width carries exactly, and the stroke ends on the release point.
        format = NewFile();
        var scribbleTool = new IncrementalLineTool().For(format);
        Commit(format, Drag(scribbleTool, 0.25f, 0.25f, 0.5f, 0.25f, 80));
        var scribble = (IncrementalLineCommand)Reload(format).Commands[^1].Command;
        float step = MathF.Max(Step, Resolution(width));
        Assert.AreEqual(step, scribble.StartOffset.X, 1e-7f, "scribble step");
        AssertPoint(0.5f, 0.25f, scribble.Points[^1], 0.51f * step, "scribble end");

        // Text
        format = NewFile();
        var text = new TextTool().For(format);
        text.OnPointerPressed(0.25f, 0.5f, false);
        text.OnKeyDown('A');
        Commit(format, text.CommitText());
        var reloadedText = Reload(format);
        Assert.IsInstanceOfType<AsciiCharCommand>(reloadedText.Commands[^1].Command);
        AssertPoint(0.25f, 0.5f, reloadedText.Commands[^1].State.Pen, tolerance, "text insertion point");
    }

    [TestMethod]
    public void Fill_RecodesAShapeDrawnAtAnotherCoordinateWidth()
    {
        // An outlined polygon set coded at 3 bytes, then the file switches to 4-byte coordinates.
        var format = NaplpsFormat.New();
        var outline = NaplpsCommandBuilder.BuildPolygonSetOutlined(new Vector3(0.25f, 0.25f, 0), [new Vector3(0.25f, 0, 0), new Vector3(-0.125f, 0.25f, 0)]);
        new AddCommandsAction([outline, NaplpsCommandBuilder.BuildDomain(1, 4, 2)]).Execute(format);

        var fill = new FillTool { Format = format }.For(format);
        fill.OnPointerPressed(0.25f, 0.25f, false);
        var commands = fill.OnPointerReleased(0.25f, 0.25f);

        Assert.HasCount(1, commands);
        Commit(format, commands, filled: true);

        var filled = (GeometricDrawingCommandBase)SaveAndReload(format).Commands[^1].Command;

        Assert.IsInstanceOfType<PolygonSetFilledCommand>(filled);
        AssertPoint(0.25f, 0.25f, filled.Points[0], Step, "first vertex");
        AssertPoint(0.5f, 0.25f, filled.Points[1], Step, "second vertex");
        AssertPoint(0.375f, 0.5f, filled.Points[2], Step, "third vertex");
    }
}
