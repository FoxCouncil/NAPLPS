// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using NAPLPS.Drawing;
using Telidraw.Editor;
using Telidraw.Editor.Tools;

namespace NAPLPSTests.Editor;

/// <summary>
/// Rendering must not change a command's stored state. Scribble drawables used to write
/// the end point back into their own state snapshot, so every redraw (e.g. after adding
/// another stroke) started each existing scribble from where it ended last time.
/// </summary>
[TestClass]
public class ScribbleRerenderTests
{
    private static List<(byte, NaplpsOperands)> Commands(EditorToolBase tool, float x0, float y0, float x1, float y1)
    {
        tool.OnPointerPressed(x0, y0, false);
        for (int k = 1; k <= 20; k++)
        {
            float t = k / 20f;
            tool.OnPointerMoved(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t * t);
        }
        return tool.OnPointerReleased(x1, y1);
    }

    private static void AssertStableAcrossRenders(EditorToolBase tool)
    {
        var format = NaplpsFormat.New();
        new AddCommandsAction(Commands(tool, 0.2f, 0.5f, 0.6f, 0.3f)).Execute(format);

        var scribble = format.Commands[^1];
        var penBefore = scribble.State.Pen;

        using var first = new DrawContext(format, new SixLabors.ImageSharp.Size(256, 192));
        first.Render();
        using var firstImage = first.Image.Clone();

        using var second = new DrawContext(format, new SixLabors.ImageSharp.Size(256, 192));
        second.Render();

        Assert.AreEqual(penBefore, scribble.State.Pen, "render mutated the command's state snapshot");

        int differing = 0;
        for (int y = 0; y < 192; y++)
        {
            for (int x = 0; x < 256; x++)
            {
                if (firstImage[x, y] != second.Image[x, y])
                {
                    differing++;
                }
            }
        }

        Assert.AreEqual(0, differing, "second render drew the scribble somewhere else");
    }

    [TestMethod]
    public void IncrementalLine_RendersIdenticallyTwice()
    {
        AssertStableAcrossRenders(new IncrementalLineTool());
    }

    [TestMethod]
    public void IncrementalPolygonFilled_RendersIdenticallyTwice()
    {
        AssertStableAcrossRenders(new IncrementalPolygonTool());
    }
}
