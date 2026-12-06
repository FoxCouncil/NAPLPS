// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.Processing;
using PointF = SixLabors.ImageSharp.PointF;

namespace NAPLPS.Drawing;

/// <summary>
/// Renders INCREMENTAL POLYGON (Filled): the same outline an INCREMENTAL LINE would trace,
/// closed on its start point and filled (X3.110 5.3.3.6.5).
/// </summary>
public class DrawableIncrementalPolygonFilled : Drawable, IDrawable
{
    private readonly IncrementalPolygonFilledCommand _command;

    public DrawableIncrementalPolygonFilled(IncrementalPolygonFilledCommand command) : base(command)
    {
        _command = command;
    }

    public void Draw(Image<Rgba32> image, NaplpsState state, Size size)
    {
        if (!_command.IsValid || _command.Segments.Count == 0)
        {
            return;
        }

        // ANSI X3.110 §5.3.2.5.1: a transparent drawing color produces no output.
        if (state.IsTransparent)
        {
            return;
        }

        // The outline starts at the drawing point itself: the command's first operand is the
        // step size, not an offset. Walk in normalized space and map every vertex on its own,
        // so per-step pixel rounding cannot add up (see DrawableIncrementalLine).
        float x = state.Pen.X;
        float y = state.Pen.Y;

        var first = ConvertNormalizedToPoint(size, x, y);
        var points = new List<PointF> { new PointF(first.X, first.Y) };

        foreach (var segment in _command.Segments)
        {
            x += segment.Dx;
            y += segment.Dy;

            var mapped = ConvertNormalizedToPoint(size, x, y);
            var point = new PointF(mapped.X, mapped.Y);

            // Steps smaller than a pixel land on the vertex before them.
            if (point != points[^1])
            {
                points.Add(point);
            }
        }

        // X3.110 5.3.3.6.5 (3): the final drawing point is implicitly the initial one.
        if (points.Count > 2 && points[^1] != points[0])
        {
            points.Add(points[0]);
        }

        if (points.Count < 3)
        {
            return;
        }

        // Get colors
        var (fgColor, bgColor) = GetISColorFromState(state);
        var brush = Brushes.Solid(fgColor);
        var pen = Pens.Solid(fgColor, GetPenWidth(size));

        // Create and fill the polygon
        var polygon = new Polygon(points.ToArray());

        var fillOptions = FillOptions();

        image.Mutate(ctx =>
        {
            ctx.Fill(fillOptions, brush, polygon);
            ctx.Draw(fillOptions, pen, polygon);
        });

        // No pen write-back: `state` is this command's own snapshot, reused on every redraw.
    }

    // Uses centralized NaplpsUtils.ConvertScreenToNormalizedF
}
