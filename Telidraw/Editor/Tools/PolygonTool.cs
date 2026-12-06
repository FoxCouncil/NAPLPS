// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Numerics;

namespace Telidraw.Editor.Tools;

/// <summary>
/// Multi-click polygon tool. Click adds vertices, double-click finalizes.
/// Creates PointSetAbsolute + PolygonFilled/Outlined commands.
/// Once the pen has 3+ vertices and the cursor enters <see cref="SnapRadius"/> of
/// the first vertex, the preview snaps closed and clicking commits the polygon.
/// Ctrl-click overrides the snap to add another real vertex on top of the origin.
/// </summary>
public class PolygonTool : EditorToolBase
{
    public override string Name => "Polygon";

    public bool IsFilled { get; set; } = true;

    public override bool EmitsFilledGeometry => IsFilled;

    public override bool EmitsLineGeometry => !IsFilled;

    private readonly List<(float X, float Y)> _vertices = [];

    /// <summary>Set by code-behind from PointerPressedEventArgs.ClickCount.</summary>
    public int ClickCount { get; set; } = 1;

    /// <summary>Set by the VM before a press when Ctrl is held; bypasses the close-on-snap
    /// behavior so the user can place a vertex on top of the origin.</summary>
    public bool ForceAddVertex { get; set; }

    /// <summary>
    /// Set by the VM before a press when the input is touch or pen. A vertex then lands
    /// where the stylus lifts instead of where it touches down, so the user can drag the
    /// rubber band into place before committing the point. Mouse input keeps press-to-place.
    /// </summary>
    public bool PlaceOnRelease { get; set; }

    /// <summary>Number of vertices placed so far in the in-progress polygon.</summary>
    public int VertexCount => _vertices.Count;

    /// <summary>Normalized-coord radius around the first vertex that snaps the free end
    /// closed. 0.02 ≈ 12 screen pixels on a 640-wide canvas — easy to hit without being
    /// twitchy about accidentally closing.</summary>
    private const float SnapRadius = 0.02f;

    /// <summary>True once the current press has landed inside the snap radius and the
    /// upcoming release should finalize instead of adding another vertex.</summary>
    private bool _shouldFinalize;

    private bool NearFirstVertex(float x, float y)
    {
        if (_vertices.Count < 3) { return false; }
        var first = _vertices[0];
        return MathF.Abs(first.X - x) <= SnapRadius && MathF.Abs(first.Y - y) <= SnapRadius;
    }

    public override void OnPointerPressed(float normX, float normY, bool isRightButton)
    {
        if (isRightButton)
        {
            // Right click cancels polygon
            _vertices.Clear();
            _shouldFinalize = false;
            IsDragging = false;
            return;
        }

        if (ClickCount >= 2 && _vertices.Count >= 2)
        {
            // Double-click finalizes
            _shouldFinalize = true;
            IsDragging = false;
            return;
        }

        if (PlaceOnRelease)
        {
            // Touch/pen: only track the stroke here; the release decides between adding
            // a vertex and closing on the origin.
            CurrentX = normX;
            CurrentY = normY;
            IsDragging = true;
            return;
        }

        // Close-on-snap: clicking inside the snap radius closes the polygon instead of
        // dropping another vertex. Ctrl forces a real add for the rare case the user
        // actually wants a vertex on top of the origin.
        if (!ForceAddVertex && NearFirstVertex(normX, normY))
        {
            _shouldFinalize = true;
            IsDragging = false;
            return;
        }

        _vertices.Add((normX, normY));
        CurrentX = normX;
        CurrentY = normY;
        IsDragging = true;
    }

    public override void OnPointerMoved(float normX, float normY)
    {
        // Visual snap: once closing is possible, lock the preview's free end onto the
        // origin when the pointer is close. Gives live feedback that "a click here closes."
        if (!ForceAddVertex && NearFirstVertex(normX, normY))
        {
            CurrentX = _vertices[0].X;
            CurrentY = _vertices[0].Y;
        }
        else
        {
            CurrentX = normX;
            CurrentY = normY;
        }
    }

    public override void AbortGesture()
    {
        // The press that is given up moved the free end of the rubber band to the pointer.
        // Put it back on the last vertex, so nothing points at where the finger was.
        _shouldFinalize = false;

        if (_vertices.Count > 0)
        {
            (CurrentX, CurrentY) = _vertices[^1];
        }

        base.AbortGesture();
    }

    public override void Reset()
    {
        _vertices.Clear();
        _shouldFinalize = false;
        ClickCount = 1;
        base.Reset();
    }

    public override List<(byte opcode, NaplpsOperands operands)> OnPointerReleased(float normX, float normY)
    {
        if (_shouldFinalize)
        {
            _shouldFinalize = false;
            return Finalize();
        }

        if (PlaceOnRelease)
        {
            if (!ForceAddVertex && NearFirstVertex(normX, normY))
            {
                return Finalize();
            }

            _vertices.Add((normX, normY));
            CurrentX = normX;
            CurrentY = normY;
            return [];
        }

        if (ClickCount < 2 || _vertices.Count < 3)
        {
            // Not finalizing yet
            return [];
        }

        return Finalize();
    }

    /// <summary>Close and emit the in-progress polygon now (the on-canvas Finish button).
    /// Returns no commands, and clears the vertices, when fewer than three are placed.</summary>
    public List<(byte opcode, NaplpsOperands operands)> FinishNow()
    {
        _shouldFinalize = false;
        return Finalize();
    }

    private List<(byte opcode, NaplpsOperands operands)> Finalize()
    {
        if (_vertices.Count < 3)
        {
            _vertices.Clear();
            return [];
        }

        var commands = new List<(byte opcode, NaplpsOperands operands)>();

        // Move pen to first vertex
        float penX = Snap(_vertices[0].X), penY = Snap(_vertices[0].Y);
        commands.Add(NaplpsCommandBuilder.BuildPointSetAbsolute(penX, penY, MultiByteValue));

        // Each vertex is coded as a displacement from the one before. Measure it from where
        // the decoder will really be (the sum of the displacements already coded), not from
        // the vertex the user clicked: otherwise every vertex adds its own rounding error and
        // a 30-vertex polygon ends up 15 steps out of place.
        var relativeVerts = new Vector3[_vertices.Count - 1];

        for (int i = 1; i < _vertices.Count; i++)
        {
            float dx = Snap(_vertices[i].X - penX);
            float dy = Snap(_vertices[i].Y - penY);

            relativeVerts[i - 1] = new Vector3(dx, dy, 0);

            penX += dx;
            penY += dy;
        }

        if (IsFilled)
        {
            commands.Add(NaplpsCommandBuilder.BuildPolygonFilled(relativeVerts, MultiByteValue));
        }
        else
        {
            commands.Add(NaplpsCommandBuilder.BuildPolygonOutlined(relativeVerts, MultiByteValue));
        }

        _vertices.Clear();
        IsDragging = false;
        return commands;
    }

    public override ToolPreview? GetPreview()
    {
        if (_vertices.Count == 0)
        {
            return null;
        }

        var preview = new ToolPreview
        {
            Shape = PreviewShape.Polygon,
            IsFilled = IsFilled
        };

        foreach (var v in _vertices)
        {
            preview.Points.Add(v);
        }

        // Add current mouse position as a live preview vertex
        preview.Points.Add((CurrentX, CurrentY));

        // The origin is drawn as a handle. It marks where the polygon starts: a tap leaves no
        // rubber band behind, so without it one placed vertex shows nothing. Once three
        // vertices are placed it is also the snap target: if the cursor is currently snapped,
        // CurrentX/Y already equals vertex[0], so the preview polyline visibly closes the shape.
        preview.Handles.Add(_vertices[0]);

        return preview;
    }
}
