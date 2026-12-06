// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor.Tools;

/// <summary>
/// Hand: drag to pan the canvas. Draws nothing. Panning happens in screen space, so the view
/// does it when this tool is active (or while Space is held); the tool only has to exist so
/// it can be picked like any other.
/// </summary>
public class HandTool : EditorToolBase
{
    public override string Name => "Hand";

    public override string? ToolHint => "Hand: drag to pan the canvas. Holding Space does the same from any tool.";

    public override void OnPointerPressed(float normX, float normY, bool isRightButton) { }

    public override void OnPointerMoved(float normX, float normY) { }

    public override List<(byte opcode, NaplpsOperands operands)> OnPointerReleased(float normX, float normY) => [];
}
