// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using PointF = SixLabors.ImageSharp.PointF;
using SixLabors.ImageSharp.Advanced;

namespace NAPLPS.Drawing;

/// <summary>
/// What a hard-edged fill paints with: a flat colour, or a tiled on/off pattern with a foreground
/// and an optional background (null background = the gaps are left alone, which is how colour
/// modes 0 and 1 let the canvas show through).
/// </summary>
internal readonly struct FillSource
{
    public FillSource(Rgba32 foreground)
    {
        Foreground = foreground;
        Background = null;
        Pattern = null;
    }

    public FillSource(Rgba32 foreground, Rgba32? background, bool[,] pattern)
    {
        Foreground = foreground;
        Background = background;
        Pattern = pattern;
    }

    public Rgba32 Foreground { get; }

    public Rgba32? Background { get; }

    public bool[,]? Pattern { get; }
}

/// <summary>
/// A polygon scanline filler that is bit-identical on every CPU architecture.
///
/// It exists because ImageSharp's is not. With anti-aliasing off ImageSharp decides a pixel by
/// thresholding its coverage at 0.5, and a pixel whose coverage is EXACTLY 0.5 - which happens
/// constantly on axis-aligned edges at half-pixel coordinates, and on curves at particular radii -
/// is resolved differently on x64 and arm64. That was the last cause of cross-platform baseline
/// mismatches in issue #45, and it cannot be fixed from outside the library: nudging geometry only
/// moves which shapes land on the boundary.
///
/// So the tie-breaking is ours now. Every value here is computed with the IEEE-exact operations
/// (+ - * /) and every ordering is total, so there is no tie left for an architecture to break
/// its own way:
///
///   - a pixel is inside when its CENTRE is inside, the classic convention, which gives the hard
///     edges the device had anyway;
///   - crossings are sorted by (x, edgeIndex), so equal x values still have one defined order;
///   - the even-odd rule matches what ImageSharp applied, so shapes keep their existing topology.
/// </summary>
internal static class ScanlineFiller
{
    /// <summary>Fills the closed polygon described by <paramref name="points"/>.</summary>
    public static void Fill(Image<Rgba32> image, ReadOnlySpan<PointF> points, in FillSource source)
    {
        Fill(image, [points.ToArray()], source);
    }

    /// <summary>
    /// Fills a shape made of several closed contours under one even-odd pass, so a contour inside
    /// another (a stroke outline's inner ring) reads as a hole rather than getting filled over.
    /// </summary>
    public static void Fill(Image<Rgba32> image, IReadOnlyList<PointF[]> contours, in FillSource source)
    {
        FillContours(image, contours, source);
    }

    private static void FillContours(Image<Rgba32> image, IReadOnlyList<PointF[]> contours, in FillSource source)
    {
        int width = image.Width;
        int height = image.Height;

        bool any = false;
        float minYf = 0f;
        float maxYf = 0f;

        foreach (var contour in contours)
        {
            if (contour.Length < 3)
            {
                continue;
            }

            foreach (var p in contour)
            {
                if (!any) { minYf = maxYf = p.Y; any = true; continue; }
                if (p.Y < minYf) { minYf = p.Y; }
                if (p.Y > maxYf) { maxYf = p.Y; }
            }
        }

        if (!any)
        {
            return;
        }

        int yStart = Math.Max(0, (int)Math.Floor(minYf - 0.5));
        int yEnd = Math.Min(height - 1, (int)Math.Ceiling(maxYf));

        if (yStart > yEnd)
        {
            return;
        }

        // Every edge, with the rows it can cross. A row tests only the edges that are active on
        // it. Before, each row tested every edge of the shape, which for a curve of some hundred
        // points on a large canvas was most of the time of the fill. The rows of an edge are taken
        // one row too wide on each side, and the test below is the same as before, so the
        // crossings of a row are the same as before.
        int edgeTotal = 0;

        foreach (var points in contours)
        {
            if (points.Length >= 3)
            {
                edgeTotal += points.Length;
            }
        }

        var edgeA = new PointF[edgeTotal];
        var edgeB = new PointF[edgeTotal];
        var edgeFirstRow = new int[edgeTotal];
        var edgeLastRow = new int[edgeTotal];
        bool finite = true;

        {
            int edge = 0;

            foreach (var points in contours)
            {
                if (points.Length < 3)
                {
                    continue;
                }

                for (int e = 0; e < points.Length; e++)
                {
                    var a = points[e];
                    var b = points[(e + 1) % points.Length];

                    edgeA[edge] = a;
                    edgeB[edge] = b;

                    if (!float.IsFinite(a.X) || !float.IsFinite(a.Y) || !float.IsFinite(b.X) || !float.IsFinite(b.Y))
                    {
                        finite = false;
                    }
                    else
                    {
                        double low = Math.Min(a.Y, b.Y);
                        double high = Math.Max(a.Y, b.Y);

                        edgeFirstRow[edge] = (int)Math.Clamp(Math.Floor(low - 0.5) - 1, yStart, (double)yEnd + 1);
                        edgeLastRow[edge] = (int)Math.Clamp(Math.Ceiling(high - 0.5) + 1, (double)yStart - 1, yEnd);
                    }

                    edge++;
                }
            }
        }

        if (!finite)
        {
            // A coordinate that is not a number: every edge is active on every row, as before.
            for (int edge = 0; edge < edgeTotal; edge++)
            {
                edgeFirstRow[edge] = yStart;
                edgeLastRow[edge] = yEnd;
            }
        }

        // The edges that start on each row, as a chain for each row: rowHead is the first edge of
        // the row and edgeNext the next one. No sort is needed to find the edges of a row.
        var rowHead = new int[yEnd - yStart + 2];
        var edgeNext = new int[edgeTotal];

        rowHead.AsSpan().Fill(-1);

        for (int edge = 0; edge < edgeTotal; edge++)
        {
            int slot = edgeFirstRow[edge] - yStart;

            edgeNext[edge] = rowHead[slot];
            rowHead[slot] = edge;
        }

        // The crossings of one row: x and edge index, in two arrays. The edge index is a GLOBAL
        // index across contours, carried purely to make the sort a total order.
        var crossX = new double[edgeTotal];
        var crossEdge = new int[edgeTotal];

        var pixelBuffer = image.Frames.RootFrame.PixelBuffer;
        var active = new int[edgeTotal];
        int activeCount = 0;

        for (int py = yStart; py <= yEnd; py++)
        {
            double sampleY = py + 0.5;
            int crossCount = 0;

            for (int edge = rowHead[py - yStart]; edge >= 0; edge = edgeNext[edge])
            {
                active[activeCount++] = edge;
            }

            for (int i = 0; i < activeCount; i++)
            {
                int edge = active[i];

                if (edgeLastRow[edge] < py)
                {
                    // The edge is above this row now: take it out of the active list.
                    active[i--] = active[--activeCount];
                    continue;
                }

                var a = edgeA[edge];
                var b = edgeB[edge];

                double ay = a.Y;
                double by = b.Y;

                // Half-open in Y so a vertex shared by two edges is counted exactly once.
                bool spans = (ay <= sampleY && by > sampleY) || (by <= sampleY && ay > sampleY);

                if (!spans)
                {
                    continue;
                }

                double t = (sampleY - ay) / (by - ay);

                crossX[crossCount] = a.X + t * (b.X - a.X);
                crossEdge[crossCount] = edge;
                crossCount++;
            }

            if (crossCount < 2)
            {
                continue;
            }

            SortCrossings(crossX, crossEdge, 0, crossCount - 1);

            // The row is taken once. A write through the indexer of the image for each pixel
            // made the fill many times slower, and it is most of the time on a large canvas.
            Span<Rgba32> row = pixelBuffer.DangerousGetRowSpan(py);

            for (int i = 0; i + 1 < crossCount; i += 2)
            {
                double xa = crossX[i];
                double xb = crossX[i + 1];

                // Pixel px is inside when px + 0.5 lies in [xa, xb).
                int pxStart = (int)Math.Ceiling(xa - 0.5);
                int pxEnd = (int)Math.Ceiling(xb - 0.5) - 1;

                if (pxStart < 0) { pxStart = 0; }
                if (pxEnd > width - 1) { pxEnd = width - 1; }

                if (pxEnd < pxStart)
                {
                    continue;
                }

                if (source.Pattern is not bool[,] pattern)
                {
                    row.Slice(pxStart, pxEnd - pxStart + 1).Fill(source.Foreground);
                    continue;
                }

                int ph = pattern.GetLength(0);
                int pw = pattern.GetLength(1);

                // py and px are not negative here, so the tile position is the plain remainder.
                int patternRow = py % ph;
                int patternColumn = pxStart % pw;
                Rgba32 foreground = source.Foreground;
                Rgba32? background = source.Background;

                for (int px = pxStart; px <= pxEnd; px++)
                {
                    if (pattern[patternRow, patternColumn])
                    {
                        row[px] = foreground;
                    }
                    else if (background is Rgba32 bg)
                    {
                        row[px] = bg;
                    }

                    if (++patternColumn == pw)
                    {
                        patternColumn = 0;
                    }
                }
            }
        }
    }

    /// <summary>
    /// True when crossing (xa, edgeA) comes before crossing (xb, edgeB): by x, and by edge index
    /// where the x values are equal. The order is total, so the sorted row has one form.
    /// </summary>
    private static bool Before(double xa, int edgeA, double xb, int edgeB)
    {
        return xa != xb ? xa.CompareTo(xb) < 0 : edgeA < edgeB;
    }

    /// <summary>
    /// Sorts the crossings from <paramref name="low"/> to <paramref name="high"/>. Written for
    /// the two plain arrays: a generic sort of pairs with a comparison delegate goes through a
    /// slow shared path on platforms that compile ahead of time.
    /// </summary>
    private static void SortCrossings(double[] x, int[] edge, int low, int high)
    {
        while (high - low > 16)
        {
            // Quicksort on the middle element; the smaller part first, to keep the depth low.
            int middle = low + ((high - low) >> 1);
            double pivotX = x[middle];
            int pivotEdge = edge[middle];
            int i = low;
            int j = high;

            while (i <= j)
            {
                while (Before(x[i], edge[i], pivotX, pivotEdge))
                {
                    i++;
                }

                while (Before(pivotX, pivotEdge, x[j], edge[j]))
                {
                    j--;
                }

                if (i <= j)
                {
                    (x[i], x[j]) = (x[j], x[i]);
                    (edge[i], edge[j]) = (edge[j], edge[i]);
                    i++;
                    j--;
                }
            }

            if (j - low < high - i)
            {
                SortCrossings(x, edge, low, j);
                low = i;
            }
            else
            {
                SortCrossings(x, edge, i, high);
                high = j;
            }
        }

        for (int i = low + 1; i <= high; i++)
        {
            double valueX = x[i];
            int valueEdge = edge[i];
            int j = i - 1;

            while (j >= low && Before(valueX, valueEdge, x[j], edge[j]))
            {
                x[j + 1] = x[j];
                edge[j + 1] = edge[j];
                j--;
            }

            x[j + 1] = valueX;
            edge[j + 1] = valueEdge;
        }
    }
}
