// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace NAPLPS.Drawing;

/// <summary>
/// The arc routine of the Microstar MVDI decoder, the decoder the Prodigy client drew with.
/// A port of the decoder's own code (MVDI.PLP), like <see cref="MvdiText"/>.
///
/// How the decoder draws an arc:
///   1. The centre is found in the page's own coordinates: half way between the two points of
///      a circle, the circumcentre of the three points of an arc, rounded to a whole unit. It
///      goes to the screen like any point.
///   2. The lines from the centre to the start and to the end are measured in ROWS, both
///      across and up. The radius is the whole square root of the end line's length.
///   3. The curve is walked in whole rows, clockwise, from the start line to the end line:
///      each step goes across, up or both, whichever leaves the smallest error. A step across
///      moves the screen position by the screen's aspect factor (640 pixels a unit across to
///      614.4 rows a unit up), kept as a whole part and a carried fraction.
///   4. What is drawn is the runs between the steps: short level and upright bars, each as
///      thick as the logical pel. A full circle walks a quarter and draws it four times.
/// </summary>
internal static class MvdiArc
{
    /// <summary>A bar from (X, Y), Y counted up from the bottom row, reaching Width pixels and Height rows beyond it; negative reaches left or down.</summary>
    public readonly record struct Run(int X, int Y, int Width, int Height);

    public sealed class Trace
    {
        /// <summary>The bars of the curve itself, before the pel widens them.</summary>
        public List<Run> Outline { get; } = [];

        /// <summary>For a full circle: the level bars from one side to the other, row by row.</summary>
        public List<Run> Spans { get; } = [];

        /// <summary>The points the walk went through, in order (not mirrored for a circle).</summary>
        public List<(int X, int Y)> Path { get; } = [];

        public bool IsCircle { get; init; }
    }

    private static int RowsOf(long value, int yRes, int yExtent)
    {
        // The row conversion with its rounding term lowered by one, as the arc routine sets it.
        int half = (int)(yExtent / (yRes * 2.0) + 0.5);

        if (half != 0)
        {
            half--;
        }

        return (int)((value < 0 ? value - half : value + half) * yRes / yExtent);
    }

    private static int ColumnOf(long value, int xRes)
    {
        int half = (int)(MvdiText.Unit / (xRes * 2.0) + 0.5);

        return (int)((value < 0 ? value - half : value + half) * xRes / MvdiText.Unit);
    }

    private static int WholeRoot(long value)
    {
        if (value <= 0)
        {
            return 0;
        }

        long root = (long)Math.Sqrt(value);

        while (root * root > value)
        {
            root--;
        }

        while ((root + 1) * (root + 1) <= value)
        {
            root++;
        }

        return (int)root;
    }

    /// <summary>
    /// Walks the arc from <paramref name="start"/> through <paramref name="middle"/> to
    /// <paramref name="end"/> (normalized coordinates; a circle has start = end and the middle
    /// point opposite). Returns null where the three points give no circle.
    /// <paramref name="shiftX"/> and <paramref name="shiftY"/> move the whole curve on the screen.
    /// </summary>
    public static Trace? Walk(Vector3 start, Vector3 middle, Vector3 end, bool circle, bool fill, int xRes, int yRes, int yExtent, int shiftX = 0, int shiftY = 0)
    {
        long ax = MvdiText.ToInternal(start.X), ay = MvdiText.ToInternal(start.Y);
        long bx = MvdiText.ToInternal(middle.X), by = MvdiText.ToInternal(middle.Y);
        long cx = MvdiText.ToInternal(end.X), cy = MvdiText.ToInternal(end.Y);
        long centreX, centreY;

        if (circle)
        {
            centreX = (ax + bx) / 2;
            centreY = (ay + by) / 2;
        }
        else
        {
            double d = 2.0 * (ax * (double)(by - cy) + bx * (double)(cy - ay) + cx * (double)(ay - by));

            if (Math.Abs(d) < 1e-9)
            {
                return null;
            }

            double a2 = ax * (double)ax + ay * (double)ay, b2 = bx * (double)bx + by * (double)by, c2 = cx * (double)cx + cy * (double)cy;
            centreX = (long)((a2 * (by - cy) + b2 * (cy - ay) + c2 * (ay - by)) / d + 0.5);
            centreY = (long)((a2 * (cx - bx) + b2 * (ax - cx) + c2 * (bx - ax)) / d + 0.5);

            // The walk goes clockwise. An arc given the other way round is walked from its end.
            double turn = (bx - ax) * (double)(cy - by) - (by - ay) * (double)(cx - bx);

            if (turn > 0)
            {
                (ax, ay, cx, cy) = (cx, cy, ax, ay);
            }
        }

        int startX = RowsOf(ax - centreX, yRes, yExtent), startY = RowsOf(ay - centreY, yRes, yExtent);
        int endX = RowsOf(cx - centreX, yRes, yExtent), endY = RowsOf(cy - centreY, yRes, yExtent);
        int radius = WholeRoot((long)endX * endX + (long)endY * endY);

        if (radius > 0x3FFF)
        {
            return null;
        }

        // Lines to the start and to the end that are the same in rows make a full circle.
        if (startX == endX && startY == endY)
        {
            circle = true;
        }

        // The aspect factor, as the decoder works it out when the screen is set up.
        double aspect = xRes * (double)yExtent / (yRes * (double)MvdiText.Unit) + 0.000061;
        int aspectWhole = (int)aspect;
        int aspectPart = (int)((aspect - aspectWhole) * MvdiText.Unit);

        // The shift is the decoder's alignment of the pen: one pixel left for a pen that reaches
        // left of the drawing point, one row down for a pen that reaches below it.
        int originX = ColumnOf(centreX, xRes) + shiftX;
        int originY = RowsOf(centreY, yRes, yExtent) + shiftY;

        var trace = new Trace { IsCircle = circle };
        int x, y, stepX, stepY, count;
        int across = 0;      // the screen offset across from the centre
        int part = 0;        // the carried fraction of the aspect factor
        int carry = 0;

        void Carry(int at)
        {
            carry = 0;
            int toward;

            if (at == 0)
            {
                part = aspectPart;
                return;
            }

            if (at < 0)
            {
                if (stepX < 0) { part += aspectPart; toward = -1; } else { part -= aspectPart; toward = 1; }
            }
            else
            {
                if (stepX > 0) { part += aspectPart; toward = 1; } else { part -= aspectPart; toward = -1; }
            }

            if (part >= MvdiText.Unit)
            {
                part -= MvdiText.Unit;
                carry = toward;
            }
            else if (part <= 0)
            {
                part += MvdiText.Unit;
                carry = toward;
            }
        }

        if (circle)
        {
            count = Math.Max(2, radius * 2);
            x = 0;
            y = radius;
            endX = radius;
            endY = 0;
            stepX = 1;
            stepY = -1;
        }
        else
        {
            count = Math.Max(2, radius * 8);
            int walkX = startY > 0 || (startY == 0 && startX <= 0) ? 1 : -1;
            stepY = startX > 0 || (startX == 0 && startY > 0) ? -1 : 1;

            // The screen offset of the start: one step across at a time, out from the centre.
            int sign = startX < 0 ? -1 : 1;
            stepX = sign;

            for (int i = 0; i < Math.Abs(startX); i++)
            {
                Carry(sign);
                across += sign * aspectWhole + carry;
            }

            stepX = walkX;
            x = startX;
            y = startY;
        }

        int aspectStep = stepX * aspectWhole;
        int pendingX = 0, pendingY = 0;
        bool newRow = true;
        int error = 0;

        void Emit()
        {
            if (pendingX > 0) { pendingX--; } else if (pendingX < 0) { pendingX++; }
            if (pendingY > 0) { pendingY--; } else if (pendingY < 0) { pendingY++; }

            int px = pendingX, py = pendingY;

            if (circle)
            {
                if (fill && newRow)
                {
                    trace.Spans.Add(new Run(originX + across, originY + y, -2 * across, -py));
                    trace.Spans.Add(new Run(originX + across, originY - y, -2 * across, py));
                }

                trace.Outline.Add(new Run(originX + across, originY + y, -px, -py));
                trace.Outline.Add(new Run(originX - across, originY - y, px, py));
                trace.Outline.Add(new Run(originX - across, originY + y, px, -py));
                trace.Outline.Add(new Run(originX + across, originY - y, -px, py));
            }
            else
            {
                trace.Outline.Add(new Run(originX + across - px, originY + y - py, px, py));
            }

            trace.Path.Add((originX + across, originY + y));
            newRow = false;
            pendingX = 0;
            pendingY = 0;
        }

        Emit();

        bool done = false;

        while (true)
        {
            int errorAcross = error + (stepX < 0 ? -2 * x : 2 * x) + 1;
            int errorUp = error + (stepY < 0 ? -2 * y : 2 * y) + 1;
            int errorBoth = errorAcross + errorUp - error;
            int sizeAcross = Math.Abs(errorAcross), sizeUp = Math.Abs(errorUp), sizeBoth = Math.Abs(errorBoth);

            if (sizeBoth < sizeAcross && sizeBoth < sizeUp)
            {
                if (pendingX != 0 || pendingY != 0)
                {
                    Emit();
                }

                error = errorBoth;
                x += stepX;
                Carry(x);
                int move = aspectStep + carry;
                across += move;
                pendingX += move;

                if (x == 0)
                {
                    pendingX -= across;
                    across = 0;
                }

                if (!circle && Math.Abs(pendingX) > 1)
                {
                    int nudge = x < 0 && y > 0 ? -1 : x > 0 && y < 0 ? 1 : 0;

                    if (nudge != 0)
                    {
                        int kept = across;
                        across += nudge;
                        pendingX += nudge;
                        Emit();
                        across = kept;
                    }
                }

                newRow = true;
                y += stepY;
                count--;
                Emit();
            }
            else if (sizeUp < sizeAcross && sizeUp <= sizeBoth)
            {
                if (pendingX != 0)
                {
                    Emit();
                }

                error = errorUp;
                y += stepY;
                pendingY += stepY;
                newRow = true;
            }
            else
            {
                if (pendingY != 0)
                {
                    Emit();
                }

                error = errorAcross;
                x += stepX;
                Carry(x);
                int move = aspectStep + carry;
                across += move;
                pendingX += move;

                if (x == 0)
                {
                    pendingX -= across;
                    across = 0;
                    Emit();
                }
            }

            // Past the level line the walk turns back across; past the upright line it turns up or down.
            if (y == 0)
            {
                stepX = -stepX;
                aspectStep = -aspectStep;
            }

            if (x == 0)
            {
                stepY = -stepY;
                part = 0;
            }

            if (!circle)
            {
                int leftAcross = Math.Abs(x - endX), leftUp = Math.Abs(y - endY);

                if (leftUp < 2 && leftAcross < 2)
                {
                    if (pendingX != 0 || pendingY != 0)
                    {
                        Emit();
                    }

                    bool lands = !(fill && leftUp != 0 && endY - y != stepY);

                    if (leftUp != 0 && lands)
                    {
                        y = endY;
                        newRow = true;
                        pendingY = 1;
                    }

                    if (leftAcross != 0)
                    {
                        int last = endX - x;

                        if (last != stepX)
                        {
                            aspectStep = -aspectStep;
                        }

                        if (lands)
                        {
                            stepX = last;
                            x = endX;
                            Carry(x);
                            int move = aspectStep + carry;
                            across += move;
                            pendingX += move;
                        }
                    }

                    if (!lands)
                    {
                        pendingX = 0;
                        pendingY = 0;
                    }

                    done = true;
                }
            }

            count--;

            if (count <= 0 || done)
            {
                break;
            }
        }

        if (pendingX != 0 || pendingY != 0)
        {
            Emit();
        }

        return trace;
    }

    /// <summary>
    /// Widens a bar by the pen (how far the pen reaches beyond its own pixel, signed) the way
    /// the decoder does before it draws the bar: the bar covers every place the pen stood.
    /// </summary>
    public static Run Widen(Run run, int penWidth, int penHeight)
    {
        int x = run.X, y = run.Y, width = run.Width, height = run.Height;

        if (penWidth != 0)
        {
            if ((width < 0) == (penWidth > 0))
            {
                x += penWidth;
                width -= penWidth;
            }
            else
            {
                width += penWidth;
            }
        }

        if (penHeight != 0)
        {
            if ((height < 0) == (penHeight > 0))
            {
                y += penHeight;
                height -= penHeight;
            }
            else
            {
                height += penHeight;
            }
        }

        return new Run(x, y, width, height);
    }
}
