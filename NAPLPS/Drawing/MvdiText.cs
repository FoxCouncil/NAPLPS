// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using SixLabors.ImageSharp.Advanced;

namespace NAPLPS.Drawing;

/// <summary>
/// The text arithmetic of the Microstar MVDI decoder, the decoder the Prodigy client drew with.
///
/// This is a port of the decoder's own code (MVDI.PLP, (C) 1985 Microstar Software Ltd.), not a
/// fit to its output. The decoder is 16-bit C: it keeps positions as integers with the unit
/// screen 16384 wide, and every division truncates toward zero. The tables are the decoder's.
/// A page of text at twelve sizes, drawn through this class, matches the real decoder pixel
/// for pixel (see NAPLPSTests/Commands/ProdigyTextTests).
///
/// How the decoder sizes a character:
///   1. The displacement table: for each of the ten width classes of X3.110, how far the
///      cursor moves after a character of that class. Class 9 is the full character width.
///   2. The glyph is drawn on a grid 7 columns by 11 rows. The width of the full character in
///      pixels selects the columns: 12 pixels or less takes them from a table made by hand,
///      and the strokes are one pixel thick. Wider takes strokes of 2 * width / 17 extra pixels
///      and spreads the columns over what is left of 85% of the width.
///   3. The rows are the character height in pixels, made even, in ten equal parts. Strokes
///      are 2 * height / 39 extra rows thick, and not thicker than they are wide.
/// </summary>
public static class MvdiText
{
    /// <summary>The width of the unit screen in the decoder's coordinates.</summary>
    public const int Unit = 0x4000;

    // Grid column to pixel offset for a character 0 to 12 pixels wide. Characters of width
    // class 5 (most letters and digits) use the second table, which is one pixel narrower at
    // 11 and 12 pixels.
    private static readonly int[][] SmallColumns =
    [
        [0, 0, 0, 0, 0, 0, 0],
        [0, 0, 0, 0, 0, 0, 0],
        [0, 0, 0, 1, 1, 1, 1],
        [0, 0, 1, 1, 2, 2, 2],
        [0, 0, 1, 1, 2, 2, 2],
        [0, 1, 2, 2, 3, 4, 4],
        [0, 1, 2, 2, 3, 4, 4],
        [0, 1, 2, 2, 3, 4, 4],
        [0, 1, 2, 3, 4, 5, 6],
        [0, 1, 2, 3, 4, 5, 6],
        [0, 1, 2, 3, 4, 5, 6],
        [0, 1, 3, 4, 5, 7, 8],
        [0, 1, 3, 4, 5, 7, 8],
    ];

    private static readonly int[][] SmallColumnsClass5 =
    [
        [0, 0, 0, 0, 0, 0, 0],
        [0, 0, 0, 0, 0, 0, 0],
        [0, 0, 0, 1, 1, 1, 1],
        [0, 0, 1, 1, 2, 2, 2],
        [0, 0, 1, 1, 2, 2, 2],
        [0, 1, 2, 2, 3, 4, 4],
        [0, 1, 2, 2, 3, 4, 4],
        [0, 1, 2, 2, 3, 4, 4],
        [0, 1, 2, 3, 4, 5, 6],
        [0, 1, 2, 3, 4, 5, 6],
        [0, 1, 2, 3, 4, 5, 6],
        [0, 1, 2, 3, 5, 6, 7],
        [0, 1, 2, 3, 5, 6, 7],
    ];

    // X3.110 proportional spacing: the displacement for text 6/256 to 11/256 wide, by width
    // class, in units of the text size divided by the row number.
    private static readonly int[][] SmallDisplacements =
    [
        [2, 3, 4, 3, 4, 5, 6, 4, 5, 6],
        [3, 4, 5, 4, 5, 6, 7, 5, 6, 7],
        [2, 3, 4, 4, 5, 6, 7, 6, 7, 8],
        [3, 4, 5, 5, 6, 7, 8, 7, 8, 9],
        [4, 5, 6, 6, 7, 8, 9, 8, 9, 10],
        [3, 4, 6, 6, 7, 8, 10, 8, 10, 11],
    ];

    // X3.110 proportional spacing: the unit spacing numbers for text 12/256 and wider.
    private static readonly int[] UnitSpacing = [6, 5, 4, 4, 3, 2, 1, 2, 1, 0];

    // Quarters of the character size for the intercharacter spacings 1, 5/4, 3/2 and
    // proportional, and for the interrow spacings 1, 5/4, 3/2 and 2.
    private static readonly int[] CharacterSpacingQuarters = [4, 5, 6, 4];
    private static readonly int[] RowSpacingQuarters = [4, 5, 6, 8];

    // The width class of each character 0x20 to 0x7F, primary set and supplementary set.
    private static readonly byte[] PrimaryClass =
    [
        9, 0, 4, 6, 9, 9, 9, 0, 1, 1, 9, 9, 3, 5, 0, 9, 5, 1, 5, 5, 5, 5, 5, 5, 5, 5, 0, 3, 5, 8, 5, 8,
        9, 5, 5, 5, 5, 5, 5, 8, 5, 2, 5, 5, 5, 9, 5, 9, 5, 6, 5, 5, 9, 5, 9, 9, 9, 9, 9, 4, 9, 4, 2, 9,
        1, 5, 5, 5, 5, 5, 5, 5, 5, 0, 4, 5, 0, 9, 5, 5, 5, 5, 5, 5, 2, 5, 9, 9, 9, 5, 5, 5, 0, 5, 9, 0,
    ];

    private static readonly byte[] SupplementaryClass =
    [
        9, 0, 9, 5, 9, 9, 9, 6, 9, 1, 6, 8, 9, 7, 9, 7, 4, 9, 4, 4, 7, 6, 9, 0, 9, 1, 6, 8, 9, 9, 9, 8,
        9, 2, 2, 2, 9, 5, 5, 0, 4, 9, 1, 7, 9, 4, 8, 2, 5, 1, 9, 9, 9, 6, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9,
        6, 9, 6, 5, 9, 9, 9, 5, 9, 9, 9, 5, 5, 9, 6, 9, 9, 9, 6, 5, 6, 0, 4, 4, 7, 9, 9, 6, 4, 2, 5, 0,
    ];

    // Which step the cursor takes along x and along y for one character forward, by
    // rotation * 4 + path: 0 none, 1 and 2 the step along the character's width (plus and
    // minus), 3 and 4 the step along its height.
    private static readonly byte[] ForwardX = [1, 2, 0, 0, 3, 4, 0, 0, 1, 2, 0, 0, 3, 4, 0, 0];
    private static readonly byte[] ForwardY = [0, 0, 3, 4, 0, 0, 1, 2, 0, 0, 3, 4, 0, 0, 1, 2];

    // True where the intercharacter spacing applies to the character's width, and the interrow
    // spacing to its height. Elsewhere it is the other way round.
    private static readonly byte[] SpacingOnWidth = [1, 1, 0, 0, 0, 0, 1, 1, 1, 1, 0, 0, 0, 0, 1, 1];

    /// <summary>A normalized coordinate (unit screen = 1) in the decoder's units.</summary>
    public static int ToInternal(double normalized)
    {
        // The pen is a sum of binary fractions and is exact; the guard only keeps a value
        // that lies on a unit from falling under it.
        return (int)Math.Floor(normalized * Unit + 0.001);
    }

    /// <summary>The decoder's units as a normalized coordinate.</summary>
    public static float ToNormalized(int value) => value / (float)Unit;

    /// <summary>The vertical extent, in the decoder's units, that the screen's rows show.</summary>
    public static int VerticalExtent => (int)Math.Round(NaplpsUtils.DisplayRatio * Unit);

    /// <summary>
    /// A horizontal position or length in pixels on a screen <paramref name="xRes"/> pixels
    /// wide. Half a pixel is added before the division; the decoder has its own short forms
    /// for screens 320, 512 and 640 pixels wide, which round in their own way.
    /// </summary>
    public static int DeviceX(int x, int xRes)
    {
        int half = (int)(Unit / (xRes * 2.0) + 0.5);

        switch (xRes)
        {
            case 320:
            {
                int bias = half / 4 + half;
                int value = x + x / 4;

                return (x < 0 ? value - bias : value + bias) / 64;
            }

            case 512:
            {
                return (x < 0 ? x - half : x + half) / 32;
            }

            case 640:
            {
                int bias = half / 2 + half * 2;
                int value = 2 * x + x / 2;

                return (x < 0 ? value - bias : value + bias) / 64;
            }

            default:
            {
                return (int)((long)(x < 0 ? x - half : x + half) * xRes / Unit);
            }
        }
    }

    /// <summary>A vertical position or length in rows, counted up from the bottom of the screen.</summary>
    public static int DeviceY(int y, int yRes, int yExtent)
    {
        int half = (int)(yExtent / (yRes * 2.0) + 0.5);

        return (int)((long)(y < 0 ? y - half : y + half) * yRes / yExtent);
    }

    /// <summary>The width class (0 narrowest to 9 full width) of a character.</summary>
    public static int WidthClass(int code, bool supplementary)
    {
        int index = code - 0x20;

        if ((uint)index >= 96)
        {
            return 9;
        }

        return supplementary ? SupplementaryClass[index] : PrimaryClass[index];
    }

    /// <summary>
    /// The cursor displacement for each width class at a character width, in the decoder's
    /// units. This is the proportional spacing algorithm of X3.110 in the decoder's integers.
    /// </summary>
    public static int[] Displacements(int charWidth)
    {
        var displacement = new int[10];
        int n = charWidth / 4;

        for (int widthClass = 0; widthClass < 10; widthClass++)
        {
            if (n < 0x10)
            {
                // Narrower than 1/256.
                displacement[widthClass] = charWidth * widthClass / 8 + 2;
            }
            else if (n < 0xC0)
            {
                // Narrower than 12/256: the table row for the size, halved until it is under 12.
                int scale = 1;
                int row = n;

                while (row >= 12)
                {
                    scale <<= 1;
                    row = n / scale;
                }

                displacement[widthClass] = SmallDisplacements[row - 6][widthClass] * scale * 4;
            }
            else
            {
                int whole = n & ~0xF;
                int spacingUnit = ((whole * 11 / 13 - 16) & ~0x10) & ~0xF;
                int trimmed = (UnitSpacing[widthClass] * spacingUnit / 6 + 8) & ~0xF;

                displacement[widthClass] = (whole - trimmed) * 4;
            }
        }

        return displacement;
    }

    /// <summary>What the decoder works out when the character size is set.</summary>
    public sealed class Metrics
    {
        /// <summary>The cursor displacement by width class, in the decoder's units.</summary>
        public required int[] Displacement { get; init; }

        /// <summary>The pixel offset of each of the 7 grid columns.</summary>
        public required int[] Columns { get; init; }

        /// <summary>The same for characters of width class 5.</summary>
        public required int[] ColumnsClass5 { get; init; }

        /// <summary>The row offset of each of the 11 grid rows, counted up.</summary>
        public required int[] Rows { get; init; }

        /// <summary>How many pixels a stroke is wider than one pixel.</summary>
        public required int StrokeWidth { get; init; }

        /// <summary>How many rows a stroke is higher than one row.</summary>
        public required int StrokeHeight { get; init; }

        public int[] ColumnsFor(int widthClass) => widthClass == 5 ? ColumnsClass5 : Columns;
    }

    private static int Even(int value) => (value + (value < 0 ? 1 : 0)) & ~1;

    /// <summary>
    /// The glyph grid and the stroke size for a character size (in the decoder's units, both
    /// at least 1) on a screen of <paramref name="xRes"/> by <paramref name="yRes"/> pixels.
    /// With <paramref name="sideways"/> (text rotated 90 or 270 degrees) the character's width
    /// runs along the screen's rows, so its columns are measured in rows and its rows in pixels.
    /// </summary>
    public static Metrics Measure(int charWidth, int charHeight, int xRes, int yRes, int yExtent, bool sideways = false)
    {
        var displacement = Displacements(charWidth);

        int AcrossPixels(int value) => sideways ? DeviceY(value, yRes, yExtent) : DeviceX(value, xRes);
        int UpPixels(int value) => sideways ? DeviceX(value, xRes) : DeviceY(value, yRes, yExtent);
        long acrossRes = sideways ? yRes : xRes, acrossExtent = sideways ? yExtent : Unit;
        long upRes = sideways ? xRes : yRes, upExtent = sideways ? Unit : yExtent;

        // The glyph is as wide as a character of the full width class.
        int width = (int)(displacement[9] * acrossRes / acrossExtent);
        int strokeWidth = width * 2 / 17;
        int[] columns, columnsClass5;

        if (width <= 12)
        {
            strokeWidth = 0;
            columns = SmallColumns[Math.Max(0, width)];
            columnsClass5 = SmallColumnsClass5[Math.Max(0, width)];
        }
        else
        {
            int usable = width - (width * 15 / 100 + strokeWidth);
            int columnUnit = (int)(Even(usable) * acrossExtent / acrossRes) / 6;

            columns = new int[7];

            for (int column = 0; column < 7; column++)
            {
                columns[column] = AcrossPixels(columnUnit * column);
            }

            columnsClass5 = columns;
        }

        int height = UpPixels(charHeight);
        int strokeHeight = height * 2 / 39;
        int evenHeight = Even(height);

        if (strokeHeight > strokeWidth)
        {
            strokeHeight--;
        }

        int rowUnit = (int)(evenHeight * upExtent / upRes) / (evenHeight > 2 ? 10 : 11);
        var rows = new int[11];

        for (int row = 0; row < 11; row++)
        {
            rows[row] = UpPixels(rowUnit * row);
        }

        return new Metrics
        {
            Displacement = displacement,
            Columns = columns,
            ColumnsClass5 = columnsClass5,
            Rows = rows,
            StrokeWidth = strokeWidth,
            StrokeHeight = strokeHeight,
        };
    }

    /// <summary>
    /// Moves the cursor for one character. <paramref name="x"/> and <paramref name="y"/> come
    /// in as the cursor before the character and go out as the cursor after it; the character
    /// is drawn with its field's corner at <paramref name="drawX"/>, <paramref name="drawY"/>.
    /// All values are in the decoder's units; the character size is positive.
    /// </summary>
    public static void Advance(int rotation, int path, int spacing, int rowSpacing, int charWidth, int charHeight, int widthClass, ref int x, ref int y, out int drawX, out int drawY)
    {
        int mode = (rotation & 3) * 4 + (path & 3);
        var (alongWidth, alongHeight) = Steps(mode, spacing, rowSpacing, charWidth, charHeight);

        if (spacing != 3)
        {
            drawX = x;
            drawY = y;
            Step(mode, alongWidth, alongHeight, forward: true, ref x, ref y);

            return;
        }

        int displacement = Displacements(charWidth)[widthClass];

        // Where the path runs against the character's own direction, the decoder first goes
        // back one full step and forward by the character's own width, draws there, and then
        // takes the full step.
        bool reversed = (path == 1 && rotation == 0) || (path == 0 && rotation == 2) || (path == 2 && rotation == 3) || (path == 3 && rotation == 1);

        if (reversed)
        {
            Step(mode, alongWidth, alongHeight, forward: false, ref x, ref y);
            Step(mode, displacement, alongHeight, forward: true, ref x, ref y);
            drawX = x;
            drawY = y;
            Step(mode, alongWidth, alongHeight, forward: true, ref x, ref y);

            return;
        }

        drawX = x;
        drawY = y;
        Step(mode, displacement, alongHeight, forward: true, ref x, ref y);
    }

    /// <summary>
    /// The cursor steps along the character's width and along its height for a rotation and
    /// path: the character size times the intercharacter or the interrow spacing, whichever
    /// runs along that side.
    /// </summary>
    public static (int AlongWidth, int AlongHeight) Steps(int mode, int spacing, int rowSpacing, int charWidth, int charHeight)
    {
        int characterQuarters = CharacterSpacingQuarters[spacing & 3];
        int rowQuarters = RowSpacingQuarters[rowSpacing & 3];

        return SpacingOnWidth[mode] == 1
            ? (charWidth * characterQuarters / 4, charHeight * rowQuarters / 4)
            : (charWidth * rowQuarters / 4, charHeight * characterQuarters / 4);
    }

    private static void Step(int mode, int alongWidth, int alongHeight, bool forward, ref int x, ref int y)
    {
        int sign = forward ? 1 : -1;
        x += sign * Component(ForwardX[mode], alongWidth, alongHeight);
        y += sign * Component(ForwardY[mode], alongWidth, alongHeight);
    }

    private static int Component(int selector, int alongWidth, int alongHeight)
    {
        return selector switch
        {
            1 => alongWidth,
            2 => -alongWidth,
            3 => alongHeight,
            4 => -alongHeight,
            _ => 0,
        };
    }

    /// <summary>
    /// Draws one stroke the way the screen driver does. Coordinates are pixels with y counted
    /// up from the bottom row. The line is stepped from its lower end; the error term starts
    /// at minus half the longer side and the shorter side steps when it goes above zero. At
    /// each point the pen is stamped: <paramref name="penWidth"/> and <paramref name="penHeight"/>
    /// are how far it reaches beyond its own pixel, to the right and up when positive, to the
    /// left and down when negative.
    /// </summary>
    public static void Stroke(Image<Rgba32> image, int ax, int ay, int bx, int by, int penWidth, int penHeight, Rgba32 color)
    {
        if (ay > by)
        {
            (ax, ay, bx, by) = (bx, by, ax, ay);
        }

        int dx = bx - ax;
        int dy = by - ay;
        int stepX = dx >= 0 ? 1 : -1;
        int lengthX = Math.Abs(dx);
        int x = ax, y = ay;

        // The pen rectangle is filled at every step of the line (see Fill), in one colour, so the
        // picture is the union of those rectangles. A step moves the pen by one pixel at most, so
        // in each row the union is one run of pixels. The line collects the extent of that run
        // for each row, and each row is filled once. A rectangle for each step wrote each pixel
        // as many times as the pen is wide or high, which was most of the time of large text.
        int width = image.Width;
        int height = image.Height;

        // The pen at (x, y) covers the columns [x + columnLow, x + columnHigh] and, in the rows of
        // the image, [height - 1 - (y + rowHigh), height - 1 - (y + rowLow)]. This is what Fill does.
        int columnLow = Math.Min(0, penWidth);
        int columnHigh = Math.Max(0, penWidth);
        int rowLow = Math.Min(0, penHeight);
        int rowHigh = Math.Max(0, penHeight);

        // y only goes up along the line, so the image rows go from the last stamp to the first.
        int rowFirst = Math.Max(0, height - 1 - (by + rowHigh));
        int rowLast = Math.Min(height - 1, height - 1 - (ay + rowLow));

        if (rowFirst > rowLast)
        {
            return;
        }

        int rows = rowLast - rowFirst + 1;
        int[] extents = System.Buffers.ArrayPool<int>.Shared.Rent(rows * 2);

        try
        {
            // extents[i] is the first column of row i, extents[rows + i] is its last column.
            extents.AsSpan(0, rows).Fill(int.MaxValue);
            extents.AsSpan(rows, rows).Fill(int.MinValue);

            // The stamps of one run: the pen at height cy, for each x from xa to xb.
            void Run(int xa, int xb, int cy)
            {
                int first = Math.Min(xa, xb) + columnLow;
                int last = Math.Max(xa, xb) + columnHigh;
                int from = Math.Max(height - 1 - (cy + rowHigh), rowFirst);
                int to = Math.Min(height - 1 - (cy + rowLow), rowLast);

                for (int row = from; row <= to; row++)
                {
                    int i = row - rowFirst;

                    if (first < extents[i])
                    {
                        extents[i] = first;
                    }

                    if (last > extents[rows + i])
                    {
                        extents[rows + i] = last;
                    }
                }
            }

            int runY = y;
            int runStart = x;
            int runEnd = x;

            if (lengthX > dy)
            {
                int error = -(lengthX / 2);

                for (int i = 0; i < lengthX; i++)
                {
                    x += stepX;
                    error += dy;

                    if (error > 0)
                    {
                        y++;
                        error -= lengthX;
                    }

                    if (y != runY)
                    {
                        Run(runStart, runEnd, runY);
                        runY = y;
                        runStart = x;
                    }

                    runEnd = x;
                }
            }
            else
            {
                int error = -(dy / 2);

                for (int i = 0; i < dy; i++)
                {
                    y++;
                    error += lengthX;

                    if (error > 0)
                    {
                        x += stepX;
                        error -= dy;
                    }

                    Run(runStart, runEnd, runY);
                    runY = y;
                    runStart = x;
                    runEnd = x;
                }
            }

            Run(runStart, runEnd, runY);

            var pixelBuffer = image.Frames.RootFrame.PixelBuffer;

            for (int i = 0; i < rows; i++)
            {
                int first = Math.Max(extents[i], 0);
                int last = Math.Min(extents[rows + i], width - 1);

                if (last >= first)
                {
                    pixelBuffer.DangerousGetRowSpan(rowFirst + i).Slice(first, last - first + 1).Fill(color);
                }
            }
        }
        finally
        {
            System.Buffers.ArrayPool<int>.Shared.Return(extents);
        }
    }

    /// <summary>
    /// Fills the rectangle that starts at pixel (x, y), y counted up from the bottom row, and
    /// reaches <paramref name="extraWidth"/> pixels and <paramref name="extraHeight"/> rows
    /// beyond it (to the left or down when negative).
    /// </summary>
    public static void Fill(Image<Rgba32> image, int x, int y, int extraWidth, int extraHeight, Rgba32 color)
    {
        int left = Math.Max(0, Math.Min(x, x + extraWidth));
        int right = Math.Min(image.Width - 1, Math.Max(x, x + extraWidth));
        int low = Math.Min(y, y + extraHeight);
        int high = Math.Max(y, y + extraHeight);
        int top = Math.Max(0, image.Height - 1 - high);
        int bottom = Math.Min(image.Height - 1, image.Height - 1 - low);

        if (right < left)
        {
            return;
        }

        var pixelBuffer = image.Frames.RootFrame.PixelBuffer;

        for (int row = top; row <= bottom; row++)
        {
            pixelBuffer.DangerousGetRowSpan(row).Slice(left, right - left + 1).Fill(color);
        }
    }
}
