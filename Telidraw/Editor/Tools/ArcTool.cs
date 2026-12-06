// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor.Tools;

/// <summary>
/// 3-click arc tool: start, mid, end points.
/// Creates PointSetAbsolute + ArcOutlined/ArcFilled commands. The mid point is coded as a
/// displacement from the start, the end point as a displacement from the mid point.
/// </summary>
public class ArcTool : EditorToolBase
{
    public override string Name => "Arc";

    public bool IsFilled { get; set; } = false;

    public override bool EmitsFilledGeometry => IsFilled;

    public override bool EmitsLineGeometry => !IsFilled;

    private readonly List<(float X, float Y)> _clickPoints = [];

    /// <summary>Shift on the final click projects the end onto the circle defined by start +
    /// through-point, for a clean circular arc instead of a free circumcircle through 3 points.
    /// Set by the ViewModel from the keyboard modifier state.</summary>
    public bool ConstrainToCircle { get; set; }

    /// <summary>
    /// Set by the view model before a press when the input is touch or pen. A point then
    /// lands where the stylus lifts instead of where it touches down, so the user can drag it
    /// into place (and watch the arc bend) before committing it. Mouse input keeps
    /// press-to-place.
    /// </summary>
    public bool PlaceOnRelease { get; set; }

    /// <summary>Number of points placed so far in the in-progress arc.</summary>
    public int PointCount => _clickPoints.Count;

    /// <summary>True when the press now in progress added a point (mouse placement).</summary>
    private bool _pressAddedPoint;

    /// <summary>A final click within this normalized distance (per axis) of the start point emits
    /// a full circle. Matches PolygonTool's close-snap so the felt tolerance is familiar.</summary>
    private const float SnapRadius = 0.02f;

    public override void OnPointerPressed(float normX, float normY, bool isRightButton)
    {
        if (isRightButton)
        {
            _clickPoints.Clear();
            IsDragging = false;
            return;
        }

        CurrentX = normX;
        CurrentY = normY;

        if (PlaceOnRelease)
        {
            // Touch/pen: only track the stroke here; the lift places the point.
            _pressAddedPoint = false;
            IsDragging = true;
            return;
        }

        _clickPoints.Add((normX, normY));
        _pressAddedPoint = true;
        IsDragging = _clickPoints.Count < 3;
    }

    public override void AbortGesture()
    {
        // A point placed by the press that is being abandoned goes with it.
        if (_pressAddedPoint && _clickPoints.Count > 0)
        {
            _clickPoints.RemoveAt(_clickPoints.Count - 1);
        }

        _pressAddedPoint = false;

        // The free end goes back to the last placed point, so the preview does not point at
        // where the finger was.
        if (_clickPoints.Count > 0)
        {
            (CurrentX, CurrentY) = _clickPoints[^1];
        }

        base.AbortGesture();
    }

    public override void OnPointerMoved(float normX, float normY)
    {
        CurrentX = normX;
        CurrentY = normY;
    }

    public override List<(byte opcode, NaplpsOperands operands)> OnPointerReleased(float normX, float normY)
    {
        _pressAddedPoint = false;

        if (PlaceOnRelease && IsDragging)
        {
            _clickPoints.Add((normX, normY));
            CurrentX = normX;
            CurrentY = normY;
            IsDragging = _clickPoints.Count < 3;
        }

        if (_clickPoints.Count < 3)
        {
            return [];
        }

        // We have 3 clicks: start, mid (through), end
        var start = (X: Snap(_clickPoints[0].X), Y: Snap(_clickPoints[0].Y));
        var mid = _clickPoints[1];
        var end = _clickPoints[2];

        var commands = new List<(byte opcode, NaplpsOperands operands)>();

        // Move pen to start
        commands.Add(NaplpsCommandBuilder.BuildPointSetAbsolute(start.X, start.Y, MultiByteValue));

        // X3.110 ARC: the intermediate point is a displacement from the start point, and the
        // end point is a displacement from the INTERMEDIATE point, not from the start.
        float midRelX = Snap(mid.X - start.X);
        float midRelY = Snap(mid.Y - start.Y);

        // Where the decoder puts the intermediate point; the end is measured from here.
        float throughX = start.X + midRelX;
        float throughY = start.Y + midRelY;

        // Final click landing on the start point => CIRCLE form (single vertex = the diameter /
        // through point). A 1-vertex arc is otherwise impossible to hit by pixel-perfect clicking.
        bool closeToStart = MathF.Abs(end.X - start.X) <= SnapRadius && MathF.Abs(end.Y - start.Y) <= SnapRadius;

        if (closeToStart)
        {
            commands.Add(IsFilled
                ? NaplpsCommandBuilder.BuildArcFilledCircle(midRelX, midRelY, MultiByteValue)
                : NaplpsCommandBuilder.BuildArcOutlinedCircle(midRelX, midRelY, MultiByteValue));
        }
        else
        {
            // Shift snaps the end onto the start+through-point circle for a clean circular arc.
            if (ConstrainToCircle)
            {
                var (c, r) = CircleFromDiameter(start, mid);
                end = ProjectOntoCircle(c, r, end);
            }

            float endRelX = Snap(end.X - throughX);
            float endRelY = Snap(end.Y - throughY);
            commands.Add(IsFilled
                ? NaplpsCommandBuilder.BuildArcFilled(midRelX, midRelY, endRelX, endRelY, MultiByteValue)
                : NaplpsCommandBuilder.BuildArcOutlined(midRelX, midRelY, endRelX, endRelY, MultiByteValue));
        }

        _clickPoints.Clear();
        IsDragging = false;
        return commands;
    }

    public override ToolPreview? GetPreview()
    {
        if (_clickPoints.Count == 0)
        {
            return null;
        }

        var preview = new ToolPreview
        {
            Shape = PreviewShape.Polygon,
            IsFilled = IsFilled
        };

        // Show the clicks the user has already planted so they know where their anchors are.
        foreach (var p in _clickPoints)
        {
            preview.Handles.Add(p);
        }

        if (_clickPoints.Count == 1)
        {
            // First segment — just a straight line from the start to the cursor. No arc yet.
            preview.Points.Add(_clickPoints[0]);
            preview.Points.Add((CurrentX, CurrentY));
            return preview;
        }

        // 2 clicks: live arc through start, mid-click, and cursor-as-end.
        // 3 clicks: frozen arc through all three (brief window between press-3 and release-3).
        var start = _clickPoints[0];
        var mid   = _clickPoints[1];
        var end   = _clickPoints.Count >= 3 ? _clickPoints[2] : (CurrentX, CurrentY);

        // Faint full-circle ghost (diameter = start→through-point) so the user can see exactly
        // which circle a click-on-start or a Shift-snap will produce.
        var (gc, gr) = CircleFromDiameter(start, mid);
        preview.GhostCenter = gc;
        preview.GhostRadius = gr;

        // Shift constrains the live end onto that circle for a clean circular arc.
        if (ConstrainToCircle && _clickPoints.Count < 3)
        {
            end = ProjectOntoCircle(gc, gr, end);
        }

        foreach (var p in ArcGeometry.SampleArc(start, mid, end))
        {
            preview.Points.Add(p);
        }

        return preview;
    }

    public override void Reset()
    {
        _clickPoints.Clear();
        base.Reset();
    }

    public override string? ToolHint => _clickPoints.Count switch
    {
        0 => "Arc: click the START point",
        1 => "Arc: click a point the arc passes THROUGH (same spot as start makes a circle)",
        2 => "Arc: click END  —  Shift snaps onto the circle, click on START for a full circle",
        _ => null
    };

    /// <summary>Circle whose diameter is the segment start→mid (matches DrawableArc's circle form).</summary>
    private static ((float X, float Y) center, float r) CircleFromDiameter((float X, float Y) start, (float X, float Y) mid)
    {
        var c = ((start.X + mid.X) * 0.5f, (start.Y + mid.Y) * 0.5f);
        float r = MathF.Sqrt((mid.X - start.X) * (mid.X - start.X) + (mid.Y - start.Y) * (mid.Y - start.Y)) * 0.5f;
        return (c, r);
    }

    /// <summary>Project point p radially onto the circle (center c, radius r).</summary>
    private static (float X, float Y) ProjectOntoCircle((float X, float Y) c, float r, (float X, float Y) p)
    {
        float dx = p.X - c.X, dy = p.Y - c.Y;
        float d = MathF.Sqrt(dx * dx + dy * dy);
        if (d < 1e-6f) { return (c.X + r, c.Y); }
        return (c.X + dx / d * r, c.Y + dy / d * r);
    }
}
