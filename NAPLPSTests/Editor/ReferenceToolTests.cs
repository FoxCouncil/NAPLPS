// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using Telidraw.Editor;
using Telidraw.Editor.Tools;

namespace NAPLPSTests.Editor;

/// <summary>
/// The reference image lives in its own space (fractions from the top-left, full height
/// 0.75); the pointer arrives in NAPLPS coordinates (Y up, full height = the display ratio).
/// The tool has to grab the image where it is shown and move it the way the pointer goes.
/// </summary>
[TestClass]
public class ReferenceToolTests
{
    private const float ScreenHeight = NaplpsUtils.DefaultDisplayRatio;

    [TestMethod]
    public void DragDown_MovesTheImageDown()
    {
        NaplpsUtils.DisplayRatio = NaplpsUtils.DefaultDisplayRatio;

        // A quarter-size image in the top-left quarter of the canvas.
        var image = new ReferenceImage { X = 0f, Y = 0f, Width = 0.5f, Height = 0.375f };
        var tool = new ReferenceTool { Image = image };

        // Its middle on screen: a quarter in from the left, a quarter down from the top.
        tool.OnPointerPressed(0.25f, ScreenHeight * 0.75f, false);
        Assert.IsTrue(tool.IsDragging, "a press on the image did not grab it");

        // The bottom-left quarter is empty.
        var miss = new ReferenceTool { Image = image };
        miss.OnPointerPressed(0.25f, ScreenHeight * 0.25f, false);
        Assert.IsFalse(miss.IsDragging, "a press below the image grabbed it");

        // Down by a tenth of the canvas height on screen (NAPLPS Y decreases).
        tool.OnPointerMoved(0.25f, ScreenHeight * 0.65f);
        Assert.AreEqual(0.075f, image.Y, 1e-4f, "the image did not follow the pointer down");
        Assert.AreEqual(0f, image.X, 1e-4f);
    }

    [TestMethod]
    public void Handle_IsAtTheBottomRightCornerShown()
    {
        NaplpsUtils.DisplayRatio = NaplpsUtils.DefaultDisplayRatio;

        var image = new ReferenceImage { X = 0f, Y = 0f, Width = 0.5f, Height = 0.375f };
        var tool = new ReferenceTool { Image = image };

        var preview = tool.GetPreview();
        Assert.IsNotNull(preview);

        // Bottom-right corner on screen: half way across, half way down.
        Assert.AreEqual(0.5f, preview.Handles[0].X, 1e-4f);
        Assert.AreEqual(ScreenHeight * 0.5f, preview.Handles[0].Y, 1e-4f);

        // Dragging that corner to the canvas's bottom-right makes the image fill the canvas.
        tool.OnPointerPressed(0.5f, ScreenHeight * 0.5f, false);
        tool.OnPointerMoved(1f, 0f);
        Assert.AreEqual(1f, image.Width, 1e-4f);
        Assert.AreEqual(0.75f, image.Height, 1e-4f);
    }
}
