// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace NAPLPS.Drawing;

/// <summary>
/// Draws a character of a two-byte JIS kanji set (<see cref="AsciiCharCommand.JisCode"/>).
///
/// The Japanese NAPLPS pages designate the JIS kanji set as a multiple-byte G-set, and their
/// decoders drew a kanji from the 16-dot patterns of the display machine. The cell rule here is
/// that of RHINO 0.43a, a NAPLPS decoder for those pages whose source is public (typetext.c,
/// getkanji): a character is 16 by 16 dots in a cell of 16 by 20, with one empty row above the
/// pattern and three under it, and that cell is stretched over one character field. A kanji thus
/// takes the same field as a Latin character, with twice the dots across.
///
/// Each dot of the cell becomes a block of canvas pixels. In a field that has fewer pixels than
/// the cell has dots, dots share a pixel, and a pixel is lit when one of its dots is.
///
/// The colours follow the rest of the text: colour mode 2 and reverse video paint the field, and
/// reverse video draws the pattern in the background colour. The underline lies on the base of the
/// field, as thick as the logical pel is high.
///
/// Not checked against a decoder: the place of the field at rotations other than 0. No page of
/// the corpus turns its kanji.
/// </summary>
internal static class JisText
{
    /// <summary>Dots across and down the cell that is stretched over the character field.</summary>
    public const int CellWidth = 16;
    public const int CellHeight = 20;

    /// <summary>Empty rows of the cell above the pattern.</summary>
    public const int RowsAbove = 1;

    internal static void Draw(DrawableAsciiChar character, Image<Rgba32> image, NaplpsState state, Size size)
    {
        var pen = character.Pen;
        int rotation = (int)state.TextRotation & 3;
        bool sideways = (rotation & 1) != 0;

        // A negative character size gives the size of the field only; the pattern is not mirrored.
        double fieldX = Math.Abs(state.CharSize.X);
        double fieldY = Math.Abs(state.CharSize.Y);

        // The field turns about the cursor. Its edges are taken from unit coordinates, so that the
        // fields of a line touch without a gap or an overlap.
        var (x0, x1, y0, y1) = rotation switch
        {
            1 => (pen.X - fieldY, (double)pen.X, (double)pen.Y, pen.Y + fieldX),
            2 => (pen.X - fieldX, (double)pen.X, pen.Y - fieldY, (double)pen.Y),
            3 => ((double)pen.X, pen.X + fieldY, pen.Y - fieldX, (double)pen.Y),
            _ => ((double)pen.X, pen.X + fieldX, (double)pen.Y, pen.Y + fieldY),
        };

        var (left, low) = NaplpsUtils.ConvertNormalizedToScreenScale(size, x0, y0);
        var (right, high) = NaplpsUtils.ConvertNormalizedToScreenScale(size, x1, y1);

        right = Math.Max(right, left + 1);
        high = Math.Max(high, low + 1);

        // The size of the field in the character's own directions, in canvas pixels.
        int across = sideways ? high - low : right - left;
        int up = sideways ? right - left : high - low;

        var (foreground, background) = character.GetISColorFromState(state);
        Rgba32 ink = foreground.ToPixel<Rgba32>();
        Rgba32? paper = null;

        if (state.IsReverseVideo)
        {
            // The field takes the drawing colour and the pattern the background colour. Colour
            // modes 0 and 1 have no background colour: the pattern then takes the first entry of
            // the colour map, as the rest of the text does.
            paper = ink;
            ink = (state.ColorMode == 2 || !state.ColorMap.TryGetValue(0, out var first) ? background : first.ToColor().ToISColor()).ToPixel<Rgba32>();
        }
        else if (state.ColorMode == 2)
        {
            paper = background.ToPixel<Rgba32>();
        }

        // Fills a block given in the character's own directions: from its left and from its bottom.
        void Fill(int fromLeft, int toLeft, int fromBottom, int toBottom, Rgba32 color)
        {
            var (blockLeft, blockRight, blockLow, blockHigh) = rotation switch
            {
                1 => (left + up - toBottom, left + up - fromBottom, low + fromLeft, low + toLeft),
                2 => (left + across - toLeft, left + across - fromLeft, low + up - toBottom, low + up - fromBottom),
                3 => (left + fromBottom, left + toBottom, low + across - toLeft, low + across - fromLeft),
                _ => (left + fromLeft, left + toLeft, low + fromBottom, low + toBottom),
            };

            blockLeft = Math.Max(blockLeft, 0);
            blockRight = Math.Min(blockRight, image.Width);

            if (blockRight <= blockLeft)
            {
                return;
            }

            // Canvas rows count down from the top; the field is measured up from the bottom.
            int top = Math.Max(image.Height - blockHigh, 0);
            int end = Math.Min(image.Height - blockLow, image.Height);

            var pixelBuffer = image.Frames.RootFrame.PixelBuffer;

            for (int row = top; row < end; row++)
            {
                pixelBuffer.DangerousGetRowSpan(row).Slice(blockLeft, blockRight - blockLeft).Fill(color);
            }
        }

        if (paper is Rgba32 paperColor)
        {
            Fill(0, across, 0, up, paperColor);
        }

        if (state.IsUnderline)
        {
            var (_, pelRows) = NaplpsUtils.ConvertNormalizedToScreenScale(size, 0, Math.Abs(state.LogicalPel.Y));

            Fill(0, across, 0, Math.Clamp(pelRows, 1, up), ink);
        }

        var rows = JisFont.Rows(character.Command.JisCode);

        if (rows.IsEmpty)
        {
            return;
        }

        for (int row = 0; row < JisFont.Size; row++)
        {
            int bits = (rows[row * 2] << 8) | rows[row * 2 + 1];

            if (bits == 0)
            {
                continue;
            }

            // The row of the cell, counted from the bottom of the field.
            int cellRow = CellHeight - 1 - (RowsAbove + row);
            int fromBottom = cellRow * up / CellHeight;
            int toBottom = Math.Max((cellRow + 1) * up / CellHeight, fromBottom + 1);
            int column = 0;

            // Each run of dots in the row is one block.
            while (column < JisFont.Size)
            {
                if ((bits & (0x8000 >> column)) == 0)
                {
                    column++;
                    continue;
                }

                int start = column;

                while (column < JisFont.Size && (bits & (0x8000 >> column)) != 0)
                {
                    column++;
                }

                int fromLeft = start * across / CellWidth;
                int toLeft = Math.Max(column * across / CellWidth, fromLeft + 1);

                Fill(fromLeft, toLeft, fromBottom, toBottom, ink);
            }
        }
    }
}
