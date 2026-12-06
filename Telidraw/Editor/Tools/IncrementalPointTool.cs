// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor.Tools;

/// <summary>
/// Raster paint tool — on press+drag, captures a grid of "painted" cells and emits one
/// INCREMENTAL POINT command covering their bounding box, one bit per cell.
///
/// INCREMENTAL POINT (X3.110 5.3.3.6.3) carries no position and no size. It deposits one
/// LOGICAL PEL per color specification, starting at the drawing point, and wraps at the edge
/// of the ACTIVE FIELD, discarding what is left of the current byte at each row end. A
/// raster whose first pel is not inside the field is a null operation. So the raster is
/// written as a group:
///   DOMAIN      the logical pel is one cell, with a negative height: rows run downward;
///   FIELD       the active field is the bounding box of the painted cells, with its origin
///               on the top-left corner;
///   POINT SET   the drawing point is the top-left corner of the box;
///   INCREMENTAL POINT   the rows, top row first, each padded to a whole byte;
///   FIELD       with no operands: the full screen is the active field again;
///   DOMAIN      the logical pel that was in effect before.
///
/// One bit per cell in color modes 1 and 2 paints a set bit in the drawing color and a clear
/// bit in the background color: the whole bounding box is painted, not only the cells touched.
/// </summary>
public class IncrementalPointTool : EditorToolBase
{
    public override string Name => "IncrementalPoint";

    /// <summary>Preferred cell size in normalized coords: 1/64 of the screen width, which a
    /// 3-byte coordinate carries exactly.</summary>
    public const float PreferredPixelSize = 1.0f / 64.0f;

    /// <summary>The cell size in use: the preferred size, or the coordinate resolution of the
    /// file where that is coarser. Always a value the logical pel can be set to exactly.</summary>
    public float PixelSize => MathF.Max(PreferredPixelSize, Resolution);

    /// <summary>The file's single-value operand width and dimensionality (DOMAIN). The DOMAIN
    /// commands of the group write them back unchanged; only the logical pel differs.</summary>
    public byte SingleByteValue { get; set; } = 1;

    public byte Dimensionality { get; set; } = 2;

    /// <summary>The logical pel in effect before the raster. The group ends by setting it again.</summary>
    public Vector2 RestoreLogicalPel { get; set; }

    private readonly HashSet<(int col, int row)> _paintedCells = [];

    public override string? ToolHint => IsDragging
        ? $"Raster Paint: drag to paint cells on a {PixelSize:0.####}-unit grid. {_paintedCells.Count} cell(s)."
        : "Raster Paint: press and drag to paint cells. The box around them is filled with the background color.";

    public override void OnPointerPressed(float normX, float normY, bool isRightButton)
    {
        _paintedCells.Clear();
        StartX = normX;
        StartY = normY;
        CurrentX = normX;
        CurrentY = normY;
        IsDragging = true;
        PaintCell(normX, normY);
    }

    public override void OnPointerMoved(float normX, float normY)
    {
        if (!IsDragging) { return; }

        // A fast stroke skips cells between samples: paint the ones along the way too.
        float distance = MathF.Max(MathF.Abs(normX - CurrentX), MathF.Abs(normY - CurrentY));
        int steps = Math.Max(1, (int)MathF.Ceiling(distance / (PixelSize / 2)));

        for (int i = 1; i <= steps; i++)
        {
            PaintCell(CurrentX + (normX - CurrentX) * i / steps, CurrentY + (normY - CurrentY) * i / steps);
        }

        CurrentX = normX;
        CurrentY = normY;
    }

    private void PaintCell(float x, float y)
    {
        // Nothing can be drawn off the unit screen: a FIELD there cannot be written.
        if (x < 0f || x >= 1f || y < 0f || y >= 1f)
        {
            return;
        }

        int col = (int)MathF.Floor(x / PixelSize);
        int row = (int)MathF.Floor(y / PixelSize);
        _paintedCells.Add((col, row));
    }

    public override List<(byte opcode, NaplpsOperands operands)> OnPointerReleased(float normX, float normY)
    {
        IsDragging = false;
        if (_paintedCells.Count == 0) { return []; }

        int minCol = int.MaxValue, maxCol = int.MinValue, minRow = int.MaxValue, maxRow = int.MinValue;
        foreach (var (c, r) in _paintedCells)
        {
            if (c < minCol) { minCol = c; }
            if (c > maxCol) { maxCol = c; }
            if (r < minRow) { minRow = r; }
            if (r > maxRow) { maxRow = r; }
        }

        float size = PixelSize;
        int width = maxCol - minCol + 1;
        int height = maxRow - minRow + 1;

        // Rows top first (the pel steps downward). At the end of a row the decoder discards
        // the rest of the byte it is in, so each row is padded out to a whole byte.
        int padding = (6 - width % 6) % 6;
        var bits = new List<int>((width + padding) * height);

        for (int row = maxRow; row >= minRow; row--)
        {
            for (int col = minCol; col <= maxCol; col++)
            {
                bits.Add(_paintedCells.Contains((col, row)) ? 1 : 0);
            }

            for (int i = 0; i < padding; i++)
            {
                bits.Add(0);
            }
        }

        // A dimension of 1.0 (a box as wide as the screen) is one step more than an operand
        // can carry. The last cell still fits: its far edge is within half a cell of the field's.
        float largest = 1f - Resolution;
        float left = minCol * size;
        float bottom = minRow * size;
        float boxWidth = MathF.Min(width * size, largest);
        float boxHeight = MathF.Min(height * size, largest);
        float top = MathF.Min(bottom + height * size, largest);

        // The origin is the top-left corner and the height is negative: the field lies below
        // its origin, and FIELD leaves the drawing point on the origin (X3.110 5.3.3.6.2).
        var field = NaplpsCommandBuilder.BuildField(new Vector3(left, top, 0), new Vector3(boxWidth, -boxHeight, 0), MultiByteValue);

        _paintedCells.Clear();

        byte coordinateWidth = (byte)MultiByteValue;

        return
        [
            NaplpsCommandBuilder.BuildDomain(SingleByteValue, coordinateWidth, Dimensionality, new Vector3(size, -size, 0)),
            field,

            // 5.3.3.6.3 starts the raster at the drawing point. FIELD has put it on the top-left
            // corner already; this says so outright, and brings the text cursor there with it.
            NaplpsCommandBuilder.BuildPointSetAbsolute(left, top, MultiByteValue),
            NaplpsCommandBuilder.BuildIncrementalPoint(1, [.. bits]),
            NaplpsCommandBuilder.BuildField(multiByteValue: MultiByteValue),
            NaplpsCommandBuilder.BuildDomain(SingleByteValue, coordinateWidth, Dimensionality, new Vector3(RestoreLogicalPel.X, RestoreLogicalPel.Y, 0)),
        ];
    }

    public override ToolPreview? GetPreview()
    {
        if (!IsDragging || _paintedCells.Count == 0)
        {
            return null;
        }

        // The cells painted so far, and the box the raster will cover: all of it is painted,
        // the cells in the drawing color and the rest in the background color.
        float size = PixelSize;

        return new ToolPreview
        {
            Shape = PreviewShape.Rectangle,
            X1 = _paintedCells.Min(cell => cell.col) * size,
            Y1 = _paintedCells.Min(cell => cell.row) * size,
            X2 = (_paintedCells.Max(cell => cell.col) + 1) * size,
            Y2 = (_paintedCells.Max(cell => cell.row) + 1) * size,
            Cells = [.. _paintedCells.Select(cell => (cell.col * size, cell.row * size, size, size))],
        };
    }

    public override void Reset()
    {
        _paintedCells.Clear();
        base.Reset();
    }

    public override void AbortGesture()
    {
        _paintedCells.Clear();
        base.AbortGesture();
    }
}
