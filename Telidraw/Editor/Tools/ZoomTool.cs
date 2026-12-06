// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor.Tools;

/// <summary>
/// Zoom: tap to zoom in on that point; with Alt or Shift held, zoom out. Draws nothing. The
/// view does the zooming, in screen space, when this tool is active.
/// </summary>
public class ZoomTool : EditorToolBase
{
    public override string Name => "Zoom";

    public override string? ToolHint => "Zoom: tap to zoom in. Alt or Shift + tap zooms out.";

    public override void OnPointerPressed(float normX, float normY, bool isRightButton) { }

    public override void OnPointerMoved(float normX, float normY) { }

    public override List<(byte opcode, NaplpsOperands operands)> OnPointerReleased(float normX, float normY) => [];
}
