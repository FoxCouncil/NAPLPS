// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.Processing;
using PointF = SixLabors.ImageSharp.PointF;

namespace NAPLPS.Drawing;

/// <summary>
/// Renders INCREMENTAL LINE (scribble) commands.
/// Draws polylines with motion-based segments using rectangular pel sweep.
/// </summary>
public class DrawableIncrementalLine : Drawable, IDrawable
{
    private readonly IncrementalLineCommand _command;

    public DrawableIncrementalLine(IncrementalLineCommand command) : base(command)
    {
        _command = command;
    }

    public void Draw(Image<Rgba32> image, NaplpsState state, Size size)
    {
        if (!_command.IsValid || _command.Segments.Count == 0)
        {
            return;
        }

        // The line starts at the drawing point itself: the command's first operand is the
        // step size, not an offset (X3.110 5.3.3.6.4).
        //
        // Walk in normalized space and map every vertex on its own. Mapping one step to whole
        // pixels and adding those up compounds the rounding: a 1/256 step is 3.75 px on a
        // 768-line canvas, drawn as 4, and a hundred of them come out 7% too tall.
        float x = state.Pen.X;
        float y = state.Pen.Y;

        var previous = ToPointF(size, x, y);

        // Get pen color
        var (fgColor, _) = GetISColorFromState(state);

        // X3.110 5.3.3.6.4: every step with the draw flag on draws a line "in the current line
        // texture" from the drawing point before the step to the one after it, so the dot and
        // dash pattern starts again at each vertex. 5.3.2.4.2: every vertex of an incremental
        // line is plotted, whatever the texture.
        var pelPattern = DrawableLine.PelDashPattern(state.Texture.LineTexture);

        if (pelPattern != null)
        {
            var gapColor = TextureGapColor(state);

            foreach (var segment in _command.Segments)
            {
                x += segment.Dx;
                y += segment.Dy;

                var next = ToPointF(size, x, y);

                if (segment.Draw)
                {
                    PlotTexturedStrokes(image, [previous, next], asSet: false, pelPattern, fgColor, gapColor, size);
                }

                previous = next;
            }

            return;
        }

        // Rectangular pel sweep with sign-aware offsets
        var (dxMin, dxMax, dyMin, dyMax) = GetPelOffsets(size);

        var hulls = new List<PointF[]>();

        foreach (var segment in _command.Segments)
        {
            x += segment.Dx;
            y += segment.Dy;

            var next = ToPointF(size, x, y);

            if (segment.Draw)
            {
                hulls.Add(DrawableLine.ConvexHullOfSweptPel(previous, next, dxMin, dxMax, dyMin, dyMax));
            }

            previous = next;
        }

        foreach (var h in hulls)
        {
            FillShape(image, h, fgColor);
        }

        // No pen write-back: `state` is this command's own snapshot, reused on every redraw.
        // The command advanced the drawing point when it was decoded.
    }

    private static PointF ToPointF(Size size, float normalizedX, float normalizedY)
    {
        var point = ConvertNormalizedToPoint(size, normalizedX, normalizedY);
        return new PointF(point.X, point.Y);
    }
}
