// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor;

/// <summary>
/// Hit-tests NAPLPS commands against a normalized coordinate point.
/// Returns the index of the command under the cursor, or -1 if nothing hit.
/// Iterates in reverse so topmost (last drawn) commands are found first.
///
/// A command is hit where it is drawn: on its stroke when it is an outline, anywhere inside
/// when it is filled. Drawn commands win over the invisible drawing-point commands, which can
/// only be picked where nothing drawn is in the way.
/// </summary>
public static class CommandHitTester
{
    private const float DefaultTolerance = 0.015f;

    /// <summary>
    /// Returns the command index at the given normalized position, or -1.
    /// <paramref name="include"/> leaves commands out of the test (hidden or locked layers).
    /// </summary>
    public static int HitTest(NaplpsFormat format, float normX, float normY, float tolerance = DefaultTolerance, Func<NaplpsSequence, bool>? include = null)
    {
        for (int i = format.Commands.Count - 1; i >= 0; i--)
        {
            var sequence = format.Commands[i];

            if (SelectionEditor.IsDrawn(sequence.Command) && (include == null || include(sequence)) && Hits(sequence, normX, normY, tolerance))
            {
                return i;
            }
        }

        // Nothing drawn here: a bare drawing-point position can be picked (to drag it).
        for (int i = format.Commands.Count - 1; i >= 0; i--)
        {
            var sequence = format.Commands[i];

            if (sequence.Command is PointSetAbsoluteCommand or PointSetRelativeCommand
                && (include == null || include(sequence))
                && sequence.Command is GeometricDrawingCommandBase point
                && point.Points.Any(p => Distance(normX, normY, p.X, p.Y) < tolerance))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Hit-test every drawn command and return all matching indices, topmost first.
    /// Empty list if nothing hit.
    /// </summary>
    public static List<int> HitTestAll(NaplpsFormat format, float normX, float normY, float tolerance = DefaultTolerance, Func<NaplpsSequence, bool>? include = null)
    {
        var hits = new List<int>();

        for (int i = format.Commands.Count - 1; i >= 0; i--)
        {
            var sequence = format.Commands[i];

            if (SelectionEditor.IsDrawn(sequence.Command) && (include == null || include(sequence)) && Hits(sequence, normX, normY, tolerance))
            {
                hits.Add(i);
            }
        }

        return hits;
    }

    /// <summary>
    /// Rubber-band rectangle select: returns indices of every drawn command whose bounding box
    /// intersects the given rectangle (in normalized coords).
    /// </summary>
    public static List<int> HitTestRect(NaplpsFormat format, float x1, float y1, float x2, float y2, Func<NaplpsSequence, bool>? include = null)
    {
        float rectMinX = MathF.Min(x1, x2);
        float rectMaxX = MathF.Max(x1, x2);
        float rectMinY = MathF.Min(y1, y2);
        float rectMaxY = MathF.Max(y1, y2);

        var hits = new List<int>();

        for (int i = 0; i < format.Commands.Count; i++)
        {
            var sequence = format.Commands[i];

            if (!SelectionEditor.IsDrawn(sequence.Command) || (include != null && !include(sequence)))
            {
                continue;
            }

            var bbox = GetBoundingBox(format, i);

            if (!bbox.HasValue)
            {
                continue;
            }

            var (bx, by, bw, bh) = bbox.Value;

            // AABB intersection.
            if (bx <= rectMaxX && bx + bw >= rectMinX && by <= rectMaxY && by + bh >= rectMinY)
            {
                hits.Add(i);
            }
        }

        return hits;
    }

    /// <summary>
    /// Returns the bounding box (in NAPLPS coords) of the command at the given index,
    /// or null if not calculable.
    /// </summary>
    public static (float X, float Y, float W, float H)? GetBoundingBox(NaplpsFormat format, int index)
    {
        if (index < 0 || index >= format.Commands.Count)
        {
            return null;
        }

        var outline = Outline(format.Commands[index]);

        if (outline.Count == 0)
        {
            return null;
        }

        float minX = outline.Min(p => p.X);
        float minY = outline.Min(p => p.Y);

        return (minX, minY, outline.Max(p => p.X) - minX, outline.Max(p => p.Y) - minY);
    }

    /// <summary>Bounding box of several commands together, or null when none has one.</summary>
    public static (float X, float Y, float W, float H)? GetBoundingBox(NaplpsFormat format, IEnumerable<int> indices)
    {
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        bool any = false;

        foreach (int index in indices)
        {
            if (GetBoundingBox(format, index) is { } box)
            {
                any = true;
                minX = MathF.Min(minX, box.X);
                minY = MathF.Min(minY, box.Y);
                maxX = MathF.Max(maxX, box.X + box.W);
                maxY = MathF.Max(maxY, box.Y + box.H);
            }
        }

        return any ? (minX, minY, maxX - minX, maxY - minY) : null;
    }

    private static bool Hits(NaplpsSequence sequence, float x, float y, float tolerance)
    {
        var command = sequence.Command;

        switch (command)
        {
            case AsciiCharCommand or MosaicElementCommand or IncrementalPointCommand:
            {
                // Cells and rasters: the area itself. Text cells abut, so no slack sideways,
                // or a tap on one letter picks its neighbour.
                var box = Outline(sequence);

                if (box.Count == 0)
                {
                    return false;
                }

                float minX = box.Min(p => p.X), maxX = box.Max(p => p.X);
                float minY = box.Min(p => p.Y), maxY = box.Max(p => p.Y);

                return x >= minX && x <= maxX && y >= minY - tolerance && y <= maxY + tolerance;
            }

            case LineSetRelativeCommand lineSet:
            {
                // Pairs of (start, end): the gaps between pairs are not drawn.
                for (int i = 0; i + 1 < lineSet.Points.Count; i += 2)
                {
                    if (SegmentDistance(x, y, lineSet.Points[i], lineSet.Points[i + 1]) < tolerance)
                    {
                        return true;
                    }
                }

                return false;
            }

            case PointCommand point:
            {
                return point.Points.Any(p => Distance(x, y, p.X, p.Y) < tolerance);
            }
        }

        var outline = Outline(sequence);

        if (outline.Count == 0)
        {
            return false;
        }

        if (outline.Count == 1)
        {
            return Distance(x, y, outline[0].X, outline[0].Y) < tolerance;
        }

        for (int i = 0; i + 1 < outline.Count; i++)
        {
            if (SegmentDistance(x, y, outline[i], outline[i + 1]) < tolerance)
            {
                return true;
            }
        }

        return IsFilled(command) && Contains(outline, x, y);
    }

    private static bool IsFilled(NaplpsCommand command) => command switch
    {
        FillableGeometricDrawingCommandBase fillable => fillable.ShouldFill,
        IncrementalPolygonFilledCommand => true,
        _ => false
    };

    /// <summary>
    /// The path a drawn command traces, in normalized coordinates: its stroke for a line or
    /// an outline, its boundary for a filled shape, the cell for a character.
    /// </summary>
    private static List<Vector3> Outline(NaplpsSequence sequence)
    {
        switch (sequence.Command)
        {
            case RectangleCommand or RectangleSetCommand:
            {
                var corners = SelectionEditor.Shape(sequence);

                if (corners.Length < 2)
                {
                    return [];
                }

                var a = corners[0];
                var b = corners[1];

                return [a, new Vector3(b.X, a.Y, 0), b, new Vector3(a.X, b.Y, 0), a];
            }

            case ArcCommand { IsValid: true } arc:
            {
                var curve = ArcGeometry.Sample(
                    (arc.StartPoint.X, arc.StartPoint.Y),
                    (arc.IntermediatePointDisplacement.X, arc.IntermediatePointDisplacement.Y),
                    (arc.EndPointDisplacement.X, arc.EndPointDisplacement.Y));

                var points = curve.Select(p => new Vector3(p.X, p.Y, 0)).ToList();

                // A filled arc is closed by its chord.
                if (arc.ShouldFill && points.Count > 2 && points[^1] != points[0])
                {
                    points.Add(points[0]);
                }

                return points;
            }

            case AsciiCharCommand character:
            {
                return Cell(character.DrawPen, sequence.State.CharSize);
            }

            case MosaicElementCommand:
            {
                return Cell(sequence.State.Pen, sequence.State.CharSize);
            }

            case IncrementalPointCommand raster:
            {
                if (raster.Deposits.Count == 0)
                {
                    return [];
                }

                float minX = raster.Deposits.Min(d => MathF.Min(d.X, d.X + raster.PelSize.X));
                float maxX = raster.Deposits.Max(d => MathF.Max(d.X, d.X + raster.PelSize.X));
                float minY = raster.Deposits.Min(d => MathF.Min(d.Y, d.Y + raster.PelSize.Y));
                float maxY = raster.Deposits.Max(d => MathF.Max(d.Y, d.Y + raster.PelSize.Y));

                return [new Vector3(minX, minY, 0), new Vector3(maxX, minY, 0), new Vector3(maxX, maxY, 0), new Vector3(minX, maxY, 0), new Vector3(minX, minY, 0)];
            }

            case GeometricDrawingCommandBase geometry:
            {
                return geometry.Points;
            }

            default:
            {
                return [];
            }
        }
    }

    private static List<Vector3> Cell(Vector3 origin, Vector2 size)
    {
        return
        [
            origin,
            new Vector3(origin.X + size.X, origin.Y, 0),
            new Vector3(origin.X + size.X, origin.Y + size.Y, 0),
            new Vector3(origin.X, origin.Y + size.Y, 0),
            origin,
        ];
    }

    /// <summary>Even-odd point-in-polygon test.</summary>
    private static bool Contains(List<Vector3> polygon, float x, float y)
    {
        bool inside = false;

        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var a = polygon[i];
            var b = polygon[j];

            if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    private static float Distance(float x1, float y1, float x2, float y2)
    {
        float dx = x2 - x1;
        float dy = y2 - y1;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    private static float SegmentDistance(float px, float py, Vector3 a, Vector3 b)
    {
        float dx = b.X - a.X;
        float dy = b.Y - a.Y;
        float lenSq = dx * dx + dy * dy;

        if (lenSq < 1e-10f)
        {
            return Distance(px, py, a.X, a.Y);
        }

        float t = Math.Clamp(((px - a.X) * dx + (py - a.Y) * dy) / lenSq, 0f, 1f);

        return Distance(px, py, a.X + t * dx, a.Y + t * dy);
    }
}
