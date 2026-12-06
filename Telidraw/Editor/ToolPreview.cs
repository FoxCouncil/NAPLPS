// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor;

public enum PreviewShape
{
    None,
    Line,
    Rectangle,
    Polygon,
    Text
}

/// <summary>
/// Data class for rubber-band preview of the current tool operation.
/// Coordinates are in NAPLPS normalized space.
/// </summary>
public class ToolPreview
{
    public PreviewShape Shape { get; set; } = PreviewShape.None;

    public float X1 { get; set; }
    public float Y1 { get; set; }
    public float X2 { get; set; }
    public float Y2 { get; set; }

    /// <summary>For polygon previews — list of (x,y) vertices.</summary>
    public List<(float X, float Y)> Points { get; set; } = [];

    public bool IsFilled { get; set; }

    /// <summary>Filled cells drawn under the shape, each given by its lower-left corner and
    /// its size. Raster Paint shows the cells painted so far with them.</summary>
    public List<(float X, float Y, float Width, float Height)> Cells { get; set; } = [];

    /// <summary>Whether this is a selection highlight rather than a tool preview.</summary>
    public bool IsSelection { get; set; }

    /// <summary>Vertex handles painted as small squares on top of the selection outline.
    /// Used by SelectTool to show draggable anchors on the selected command's vertices.</summary>
    public List<(float X, float Y)> Handles { get; set; } = [];

    /// <summary>Optional faint full-circle ghost the arc lies on (normalized centre + normalized
    /// radius). Null centre = no ghost. Drawn under the dashed preview + handles so the user can
    /// see which circle a click-on-start / Shift-snap will produce.</summary>
    public (float X, float Y)? GhostCenter { get; set; }
    public float GhostRadius { get; set; }

    /// <summary>For text previews: the buffered, not-yet-committed characters, drawn with
    /// their baseline-left corner at (X1, Y1) and a cell height of <see cref="TextHeight"/>.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>Character cell height in normalized Y units, for text previews.</summary>
    public float TextHeight { get; set; }

    /// <summary>Character cell width in normalized X units, for text previews.</summary>
    public float TextWidth { get; set; }

    /// <summary>Glyph rotation in counter-clockwise quarter turns (NAPLPS TEXT rotation).</summary>
    public int TextQuarterTurns { get; set; }

    /// <summary>Unit step from one character cell to the next, in cell units: (1,0) right,
    /// (-1,0) left, (0,1) up, (0,-1) down. Multiplied by <see cref="TextSpacing"/>.</summary>
    public (float X, float Y) TextStep { get; set; } = (1, 0);

    /// <summary>Inter-character spacing factor (1, 1.25, 1.5; proportional previews as 1).</summary>
    public float TextSpacing { get; set; } = 1;
}
