// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace NAPLPS.Drawing;

/// <summary>
/// The text of the Norpak CRDG MK3, a Telidon decoder board (6809 processor, 256 by 200 pixels).
///
/// The rules in this class are those of the decoder's program (ROM 36-05383-01, software number
/// "Mk3 5382 B"). They were read from a disassembly of the ROM and then checked against the ROM
/// itself: the program was run on a 6809 emulator, fed text commands, and its video memory
/// compared with these rules, pixel for pixel. The addresses in the comments are those of the ROM.
///
/// What the decoder does:
/// 1. It works in whole pixels of its screen. One pixel is 1/256 of the unit screen in both
///    directions; a position or a size loses the part under one pixel.
/// 2. It has two pattern sets (<see cref="NorpakFont"/>): 5 by 9 for a field of 6 by 10, and
///    7 by 11 for a field of 8 by 12. A character field gets one of them, with each pattern pixel
///    repeated a whole number of times across and up (<see cref="Choose"/>). A field under 6 by 10
///    gets no pattern: the decoder puts one dot at the cursor.
/// 3. The bottom left pixel of the pattern is on the cursor. The empty column of the field is on
///    the right and the empty row at the top. Rotation turns the pattern about that pixel, in
///    steps of 90 degrees.
/// 4. A negative character size gives the same picture as a positive one.
/// 5. Proportional spacing sets the first inked column of the pattern on the cursor, and the
///    cursor step is the inked width plus one column. It works only along the width of the
///    character; on a path along its height the decoder spaces by the whole field.
/// 6. Reverse video fills the field in the drawing colour and draws the pattern in black. The
///    field is the cursor step along the path by the field size across it.
/// 7. A non-spacing accent is drawn on the cursor of the character after it.
/// 8. Underline has no effect. The program stores the underline state and never draws a line.
///
/// Not in this class: the decoder moves a character field that crosses the edge of the screen back
/// onto the screen, and it has its own line wrap. Those belong to the cursor, not to the picture
/// of a character.
/// </summary>
public static class NorpakText
{
    /// <summary>Pixels across the decoder's screen. This is also the number of pixels in one unit.</summary>
    public const int ScreenWidth = 256;

    /// <summary>Pixel rows of the decoder's screen.</summary>
    public const int ScreenHeight = 200;

    /// <summary>The pattern set and the scale that a character field gets.</summary>
    /// <param name="Fits">False when the field is under 6 by 10: there is no pattern, only a dot.</param>
    /// <param name="Large">True for the 7 by 11 set, false for the 5 by 9 set.</param>
    /// <param name="ScaleX">The number of screen pixels across for one pattern pixel.</param>
    /// <param name="ScaleY">The number of screen pixels up for one pattern pixel.</param>
    public readonly record struct Fit(bool Fits, bool Large, int ScaleX, int ScaleY);

    /// <summary>
    /// One character in the decoder's own terms. <paramref name="X"/> and <paramref name="Y"/> are
    /// the cursor in pixels, with Y counted up from the bottom row. The field is the character
    /// size in pixels. <paramref name="AccentCode"/> is the supplementary code of a non-spacing
    /// accent that came before the character, if there was one.
    /// </summary>
    public readonly record struct Character(int X, int Y, int FieldWidth, int FieldHeight, int Rotation, TextPath Path, TextSpacing Spacing, int Code, bool Supplementary = false, int? AccentCode = null);

    /// <summary>A position in the decoder's pixels. The part under one pixel is dropped.</summary>
    public static int ToPixel(double normalized)
    {
        // The guard keeps a value that lies on a pixel from falling under it.
        return (int)Math.Floor(normalized * ScreenWidth + 0.001);
    }

    /// <summary>A size in the decoder's pixels. The sign is dropped, and so is the part under one pixel.</summary>
    public static int ToLength(double normalized)
    {
        return (int)Math.Floor(Math.Abs(normalized) * ScreenWidth + 0.001);
    }

    /// <summary>
    /// The pattern set and the scale for a character field of that many pixels ($A46C).
    ///
    /// The small set is tried first: its scale is the number of whole 6 by 10 fields that go into
    /// the size. The large set takes its place when the size is at least 8 by 12 and either
    /// (a) the width is a whole number of 8-pixel fields, or (b) the width is a whole number of
    /// 6-pixel fields and the large set covers no less of the size (width plus height) than the
    /// small set. With neither width exact the decoder keeps the small set.
    /// </summary>
    public static Fit Choose(int fieldWidth, int fieldHeight)
    {
        int smallX = fieldWidth / NorpakFont.SmallFieldWidth;
        int smallY = fieldHeight / NorpakFont.SmallFieldHeight;

        var fit = new Fit(smallX > 0 && smallY > 0, false, smallX, smallY);

        if (fieldHeight >= NorpakFont.LargeFieldHeight && fieldWidth >= NorpakFont.LargeFieldWidth)
        {
            int largeX = fieldWidth / NorpakFont.LargeFieldWidth;
            int largeY = fieldHeight / NorpakFont.LargeFieldHeight;

            bool largeExact = largeX * NorpakFont.LargeFieldWidth == fieldWidth;
            bool smallExact = smallX * NorpakFont.SmallFieldWidth == fieldWidth;

            int largeCover = largeX * NorpakFont.LargeFieldWidth + largeY * NorpakFont.LargeFieldHeight;
            int smallCover = smallX * NorpakFont.SmallFieldWidth + smallY * NorpakFont.SmallFieldHeight;

            if (largeExact || (smallExact && largeCover >= smallCover))
            {
                fit = new Fit(true, true, largeX, largeY);
            }
        }

        return fit;
    }

    /// <summary>
    /// True when the path runs along the width of the character: right or left for a character
    /// that stands or is upside down, up or down for one on its side.
    /// </summary>
    public static bool PathAlongWidth(int rotation, TextPath path)
    {
        bool sideways = (rotation & 1) != 0;
        bool vertical = path is TextPath.Up or TextPath.Down;

        return sideways == vertical;
    }

    /// <summary>
    /// The size of a character field along the path with the inter-character spacing in it. The
    /// decoder adds a quarter or a half of the size in whole pixels: 7 becomes 8 and 10.
    /// </summary>
    public static int Spaced(int length, TextSpacing spacing)
    {
        return spacing switch
        {
            TextSpacing.FiveQuarters => length + length / 4,
            TextSpacing.ThreeHalves => length + length / 2,
            _ => length,
        };
    }

    /// <summary>
    /// The first inked column of a pattern, counted from bit 7 of its rows, and the column after
    /// the last inked one ($AAB6). Null for a pattern with no ink.
    /// </summary>
    private static (int First, int End)? InkColumns(ReadOnlySpan<byte> rows)
    {
        int union = 0;

        foreach (byte row in rows)
        {
            union |= row;
        }

        if (union == 0)
        {
            return null;
        }

        int first = 0;

        while (((union << first) & 0x80) == 0)
        {
            first++;
        }

        int end = 8;

        while ((union & (1 << (8 - end))) == 0)
        {
            end--;
        }

        return (first, end);
    }

    /// <summary>
    /// Draws one character as the decoder does, on a canvas of any size: each pixel of the
    /// decoder's screen becomes a block of canvas pixels. <paramref name="paper"/> is the colour
    /// of the character field, or null when the field is not painted.
    /// </summary>
    /// <returns>The cursor step along the path, in the decoder's pixels.</returns>
    public static int Draw(Image<Rgba32> image, Size size, in Character character, Rgba32 ink, Rgba32? paper)
    {
        int rotation = character.Rotation & 3;
        var fit = Choose(character.FieldWidth, character.FieldHeight);
        bool alongWidth = PathAlongWidth(rotation, character.Path);

        int patternWidth = fit.Large ? NorpakFont.LargeWidth : NorpakFont.SmallWidth;
        int patternHeight = fit.Large ? NorpakFont.LargeHeight : NorpakFont.SmallHeight;

        // The columns of a row that are drawn: all of the pattern, from its highest bit down.
        int firstColumn = 8 - patternWidth;
        int endColumn = 8;

        // The field in the character's own directions: across its width and up its height.
        int fieldAcross = alongWidth ? Spaced(character.FieldWidth, character.Spacing) : character.FieldWidth;
        int fieldUp = alongWidth ? character.FieldHeight : Spaced(character.FieldHeight, character.Spacing);

        ReadOnlySpan<byte> rows = [];
        ReadOnlySpan<byte> accentRows = [];

        if (fit.Fits)
        {
            // A supplementary code without a pattern is a space. The space has rows; they are empty.
            rows = NorpakFont.Rows(fit.Large, character.Code, character.Supplementary);

            if (rows.IsEmpty)
            {
                rows = NorpakFont.Rows(fit.Large, ' ', supplementary: false);
            }

            if (character.AccentCode is int accentCode)
            {
                accentRows = NorpakFont.Rows(fit.Large, accentCode, supplementary: true);
            }
        }

        if (character.Spacing == TextSpacing.Proportional && alongWidth)
        {
            if (fit.Fits)
            {
                // Only the inked columns are drawn, and the step is one column more. A pattern
                // with no ink keeps all its columns. An accent that is wider than its character
                // sets the columns for both.
                if (InkColumns(rows) is (int first, int end))
                {
                    (firstColumn, endColumn) = (first, end);
                }

                if (!accentRows.IsEmpty && InkColumns(accentRows) is (int accentFirst, int accentEnd) && accentEnd - accentFirst > endColumn - firstColumn)
                {
                    (firstColumn, endColumn) = (accentFirst, accentEnd);
                }

                fieldAcross = (endColumn - firstColumn + 1) * fit.ScaleX;
            }
            else
            {
                // With no pattern the decoder's step is zero.
                fieldAcross = 0;
            }
        }

        if (paper is Rgba32 paperColor && fieldAcross > 0 && fieldUp > 0)
        {
            FillTurned(image, size, character.X, character.Y, rotation, 0, 0, fieldAcross, fieldUp, paperColor);
        }

        if (!fit.Fits)
        {
            FillTurned(image, size, character.X, character.Y, rotation, 0, 0, 1, 1, ink);
        }
        else
        {
            DrawPattern(image, size, character.X, character.Y, rotation, rows, firstColumn, endColumn, fit, ink);

            if (!accentRows.IsEmpty)
            {
                DrawPattern(image, size, character.X, character.Y, rotation, accentRows, firstColumn, endColumn, fit, ink);
            }
        }

        return alongWidth ? fieldAcross : fieldUp;
    }

    /// <summary>
    /// Draws the rows of a pattern from the bottom row up ($A9F8). Each run of inked columns in a
    /// row is one block.
    /// </summary>
    private static void DrawPattern(Image<Rgba32> image, Size size, int x, int y, int rotation, ReadOnlySpan<byte> rows, int firstColumn, int endColumn, Fit fit, Rgba32 ink)
    {
        int columns = endColumn - firstColumn;

        for (int row = 0; row < rows.Length; row++)
        {
            int bits = rows[rows.Length - 1 - row];
            int column = 0;

            while (column < columns)
            {
                if ((bits & (0x80 >> (firstColumn + column))) == 0)
                {
                    column++;
                    continue;
                }

                int start = column;

                while (column < columns && (bits & (0x80 >> (firstColumn + column))) != 0)
                {
                    column++;
                }

                FillTurned(image, size, x, y, rotation, start * fit.ScaleX, row * fit.ScaleY, (column - start) * fit.ScaleX, fit.ScaleY, ink);
            }
        }
    }

    /// <summary>
    /// Fills a block given in the character's own directions (<paramref name="across"/> from its
    /// left, <paramref name="up"/> from its bottom), turned about the cursor. The cursor pixel is
    /// the bottom left pixel of the character at every rotation.
    /// </summary>
    private static void FillTurned(Image<Rgba32> image, Size size, int x, int y, int rotation, int across, int up, int width, int height, Rgba32 color)
    {
        var (left, bottom, blockWidth, blockHeight) = rotation switch
        {
            1 => (x - up - height + 1, y + across, height, width),
            2 => (x - across - width + 1, y - up - height + 1, width, height),
            3 => (x + up, y - across - width + 1, height, width),
            _ => (x + across, y + up, width, height),
        };

        Fill(image, size, left, bottom, blockWidth, blockHeight, color);
    }

    /// <summary>The canvas column where a column of the decoder's screen starts.</summary>
    private static int CanvasX(int x, Size size)
    {
        return (int)Math.Floor(x * (double)size.Width / ScreenWidth + 0.5);
    }

    /// <summary>
    /// The canvas row, counted up from the bottom, where a row of the decoder's screen starts. One
    /// row is 1/256 of a unit, and the canvas shows <see cref="NaplpsUtils.DisplayRatio"/> of a unit.
    /// </summary>
    private static int CanvasY(int y, Size size)
    {
        return (int)Math.Floor(y * (double)size.Height / (ScreenWidth * (double)NaplpsUtils.DisplayRatio) + 0.5);
    }

    /// <summary>
    /// Fills a block of the decoder's pixels on the canvas. A pixel of the decoder is never less
    /// than one canvas pixel.
    /// </summary>
    private static void Fill(Image<Rgba32> image, Size size, int x, int y, int width, int height, Rgba32 color)
    {
        int left = CanvasX(x, size);
        int right = Math.Max(CanvasX(x + width, size), left + 1);
        int low = CanvasY(y, size);
        int high = Math.Max(CanvasY(y + height, size), low + 1);

        left = Math.Max(left, 0);
        right = Math.Min(right, image.Width);

        if (right <= left)
        {
            return;
        }

        // Canvas rows count down from the top; the decoder's rows count up from the bottom.
        int top = Math.Max(image.Height - high, 0);
        int end = Math.Min(image.Height - low, image.Height);

        var pixelBuffer = image.Frames.RootFrame.PixelBuffer;

        for (int row = top; row < end; row++)
        {
            pixelBuffer.DangerousGetRowSpan(row).Slice(left, right - left).Fill(color);
        }
    }

    /// <summary>
    /// Draws the character of a command with the state of that command: the cursor and the
    /// character size go to the decoder's pixels, and the colours come from the state.
    /// </summary>
    internal static void Draw(DrawableAsciiChar character, Image<Rgba32> image, NaplpsState state, Size size)
    {
        var command = character.Command;
        var pen = character.Pen;

        var request = new Character(
            ToPixel(pen.X),
            ToPixel(pen.Y),
            ToLength(state.CharSize.X),
            ToLength(state.CharSize.Y),
            (int)state.TextRotation,
            state.TextPath,
            state.TextSpacing,
            command.IsSupplementary ? command.SupplementaryCode : command.AsciiCharacter,
            command.IsSupplementary,
            command.OverlayAccentCode);

        var (foreground, background) = character.GetISColorFromState(state);

        Rgba32 ink = foreground.ToPixel<Rgba32>();
        Rgba32? paper = null;

        if (state.IsReverseVideo)
        {
            // The field takes the drawing colour. The pattern takes the background colour, which
            // is black on the decoder; colour mode 2 of X3.110 has a background colour of its own.
            paper = ink;
            ink = state.ColorMode == 2 ? background.ToPixel<Rgba32>() : new Rgba32(0, 0, 0);
        }
        else if (state.ColorMode == 2)
        {
            paper = background.ToPixel<Rgba32>();
        }

        Draw(image, size, request, ink, paper);
    }
}
