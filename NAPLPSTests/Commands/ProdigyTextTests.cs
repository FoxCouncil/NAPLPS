// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Numerics;
using NAPLPS.Drawing;
using SixLabors.ImageSharp.PixelFormats;
using TextSpacing = NAPLPS.Commands.TextCommand.TextSpacing;

namespace NAPLPSTests.Commands;

/// <summary>
/// The text arithmetic of the Microstar MVDI decoder, the decoder the Prodigy client drew
/// with. The values here are the decoder's own: they come from its code (MVDI.PLP) and were
/// then checked on its stand-alone viewer at 640 by 480. Two pages of text at twelve widths,
/// one with fixed and one with proportional spacing, come out of this library with no pixel
/// different from the viewer's (Examples/Tests/prodigy_text_*.nap and their device
/// references).
///
/// The decoder counts in units of 1/16384 of the screen width: 1/256 is 64 units.
/// </summary>
[TestClass]
public class ProdigyTextTests
{
    private const int Unit256 = 64;

    private static readonly SixLabors.ImageSharp.Size Frame = new(640, 480);

    private static MvdiText.Metrics Measure(int width256, int height256)
    {
        return MvdiText.Measure(width256 * Unit256, height256 * Unit256, 640, 480, 12800);
    }

    /// <summary>
    /// X3.110's proportional spacing for text narrower than 12/256: the table row for the
    /// size gives the displacement of each width class. 5/256 uses row 10 at half scale.
    /// </summary>
    [TestMethod]
    public void Displacements_SmallTextTakeTheStandardsTableRow()
    {
        CollectionAssert.AreEqual(new[] { 128, 160, 192, 192, 224, 256, 288, 256, 288, 320 }, MvdiText.Displacements(5 * Unit256));
        CollectionAssert.AreEqual(new[] { 128, 192, 256, 192, 256, 320, 384, 256, 320, 384 }, MvdiText.Displacements(6 * Unit256));
    }

    /// <summary>
    /// The full width class of a size the table has no whole row for is the largest multiple
    /// the table can give that is not above the size: the default 1/40 (409 units) moves like
    /// 6/256 for every class but the full one is 384, not 409.
    /// </summary>
    [TestMethod]
    public void Displacements_DefaultSizeUsesTheRowFor6()
    {
        CollectionAssert.AreEqual(MvdiText.Displacements(6 * Unit256), MvdiText.Displacements(409));
    }

    /// <summary>X3.110's proportional spacing for text 12/256 and wider, at 16/256.</summary>
    [TestMethod]
    public void Displacements_LargeTextTakeUnitSpacings()
    {
        CollectionAssert.AreEqual(new[] { 256, 384, 512, 512, 640, 768, 896, 768, 896, 1024 }, MvdiText.Displacements(16 * Unit256));
    }

    /// <summary>
    /// A character 12 pixels wide or less takes its columns from the decoder's table and has
    /// strokes one pixel thick. 5/256 is 12 pixels; letters of width class 5 are one pixel
    /// narrower there than the rest.
    /// </summary>
    [TestMethod]
    public void Metrics_SmallTextUsesTheTableAndThinStrokes()
    {
        var metrics = Measure(5, 10);

        Assert.AreEqual(0, metrics.StrokeWidth, "one pixel wide");
        Assert.AreEqual(0, metrics.StrokeHeight, "a stroke is never higher than it is wide");
        CollectionAssert.AreEqual(new[] { 0, 1, 3, 4, 5, 7, 8 }, metrics.Columns);
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 5, 6, 7 }, metrics.ColumnsFor(5));
        CollectionAssert.AreEqual(metrics.Columns, metrics.ColumnsFor(9));
    }

    /// <summary>
    /// The default text, 6/256 by 10/256: 15 pixels wide, strokes two pixels wide and two
    /// rows high, columns two pixels apart, rows 2.4 apart and truncated.
    /// </summary>
    [TestMethod]
    public void Metrics_DefaultText()
    {
        var metrics = Measure(6, 10);

        Assert.AreEqual(1, metrics.StrokeWidth);
        Assert.AreEqual(1, metrics.StrokeHeight);
        CollectionAssert.AreEqual(new[] { 0, 2, 4, 6, 8, 10, 12 }, metrics.Columns);
        CollectionAssert.AreEqual(new[] { 0, 2, 5, 7, 10, 12, 14, 17, 19, 22, 24 }, metrics.Rows);
    }

    /// <summary>
    /// Above 12 pixels the stroke is 2 * width / 17 pixels more than one, and the columns
    /// share what is left of 85% of the width, made even.
    /// </summary>
    [TestMethod]
    [DataRow(7, 2, new[] { 0, 2, 4, 6, 8, 10, 12 })]
    [DataRow(8, 2, new[] { 0, 2, 5, 7, 9, 12, 14 })]
    [DataRow(10, 2, new[] { 0, 3, 7, 10, 13, 17, 20 })]
    [DataRow(14, 4, new[] { 0, 4, 9, 13, 17, 21, 26 })]
    public void Metrics_WiderTextComputesItsColumns(int width256, int strokeWidth, int[] columns)
    {
        var metrics = Measure(width256, 10);

        Assert.AreEqual(strokeWidth, metrics.StrokeWidth);
        CollectionAssert.AreEqual(columns, metrics.Columns);
        CollectionAssert.AreEqual(columns, metrics.ColumnsFor(5), "one set of columns for every class");
    }

    /// <summary>
    /// The decoder's own short division for a screen 640 wide: 2.5 pixels for 1/256 with half
    /// a pixel added, and the vertical scale of 480 rows for 12800 units.
    /// </summary>
    [TestMethod]
    public void DevicePixels_At640By480()
    {
        Assert.AreEqual(0, MvdiText.DeviceX(0, 640));
        Assert.AreEqual(3, MvdiText.DeviceX(64, 640), "2.5 goes up");
        Assert.AreEqual(5, MvdiText.DeviceX(128, 640));
        Assert.AreEqual(640, MvdiText.DeviceX(16384, 640));
        Assert.AreEqual(2, MvdiText.DeviceY(64, 480, 12800), "2.4 goes down");
        Assert.AreEqual(24, MvdiText.DeviceY(640, 480, 12800));
        Assert.AreEqual(480, MvdiText.DeviceY(12800, 480, 12800));
    }

    private static NaplpsState ProdigyState(float charWidth, TextSpacing spacing)
    {
        return new NaplpsState
        {
            SystemType = NaplpsSystemType.Prodigy,
            CharSize = new Vector2(charWidth, 10f / 256f),
            TextSpacing = spacing,
            Pen = new Vector3(0.25f, 0.5f, 0f),
        };
    }

    /// <summary>
    /// Fixed spacing moves the cursor by the character width in whole units: the default
    /// width of 1/40 is 409.6 units and moves 409.
    /// </summary>
    [TestMethod]
    public void Cursor_FixedSpacingMovesByTheWholeUnitsOfTheWidth()
    {
        var state = ProdigyState(1f / 40f, TextSpacing.One);

        AsciiCharCommand.AdvancePen(state, 'i');

        Assert.AreEqual(0.25f + 409f / 16384f, state.Pen.X, 1e-7f);
        Assert.AreEqual(0.5f, state.Pen.Y, "the row does not change");
    }

    /// <summary>Spacing 5/4 moves by five quarters of the width, truncated: 511 units.</summary>
    [TestMethod]
    public void Cursor_SpacingFiveQuarters()
    {
        var state = ProdigyState(1f / 40f, TextSpacing.FiveQuarters);

        AsciiCharCommand.AdvancePen(state, 'M');

        Assert.AreEqual(0.25f + 511f / 16384f, state.Pen.X, 1e-7f);
    }

    /// <summary>
    /// Proportional spacing moves by the displacement of the character's width class: at
    /// 5/256 an 'i' (class 0) moves 2/256, an 'n' (class 5) 4/256 and an 'M' (class 9) 5/256.
    /// </summary>
    [TestMethod]
    [DataRow('i', 128)]
    [DataRow('n', 256)]
    [DataRow('M', 320)]
    [DataRow(' ', 320)]
    public void Cursor_ProportionalSpacingMovesByTheWidthClass(char character, int units)
    {
        var state = ProdigyState(5f / 256f, TextSpacing.Proportional);

        AsciiCharCommand.AdvancePen(state, character);

        Assert.AreEqual(0.25f + units / 16384f, state.Pen.X, 1e-7f);
    }

    private static Rgba32[] Render(byte[] stream)
    {
        var format = NaplpsFormat.FromBytes(stream, NaplpsSystemType.Prodigy);
        using var context = new DrawContext(format, Frame);
        context.Render();

        var pixels = new Rgba32[Frame.Width * Frame.Height];
        context.Image.CopyPixelDataTo(pixels);

        return pixels;
    }

    private static byte[] TextPage(float charWidth, TextSpacing spacing, string text)
    {
        var bytes = new List<byte>();

        void Emit((byte opcode, NaplpsOperands operands) command)
        {
            bytes.Add(command.opcode);

            for (var i = 0; i < command.operands.Count; i++)
            {
                bytes.Add(command.operands[i]);
            }
        }

        Emit(NaplpsCommandBuilder.BuildDomain(1, 3, 2, new Vector3(0, 0, 0)));
        Emit((0xBE, NaplpsEncoder.EncodeSelectColorForeground(7)));
        Emit(NaplpsCommandBuilder.BuildText(charWidth, 10f / 256f, spacing));
        Emit(NaplpsCommandBuilder.BuildPointSetAbsolute(16f / 256f, 100f / 256f));
        bytes.AddRange(System.Text.Encoding.ASCII.GetBytes(text));

        return [.. bytes];
    }

    private static bool Ink(Rgba32[] pixels, int x, int y) => pixels[y * Frame.Width + x].R != 0;

    /// <summary>
    /// An 'H' at 6/256 by 10/256 with its corner at (40, 240) from the bottom left: stems two
    /// pixels wide at columns 2 and 10 of the character, from the base line (rows 5 and 6 up
    /// from the corner) to the cap line (rows 19 and 20), and a bar two rows high in the
    /// middle (rows 12 and 13).
    /// </summary>
    [TestMethod]
    public void Glyph_DefaultSizeH()
    {
        var pixels = Render(TextPage(6f / 256f, TextSpacing.One, "H"));

        // Corner: x = 16/256 of 640 = 40; the row of y = 100/256 is 479 - 240 = 239.
        const int left = 40, baseRow = 239;

        for (int up = 5; up <= 20; up++)
        {
            int row = baseRow - up;
            Assert.IsTrue(Ink(pixels, left + 2, row) && Ink(pixels, left + 3, row), $"left stem, {up} rows up");
            Assert.IsTrue(Ink(pixels, left + 10, row) && Ink(pixels, left + 11, row), $"right stem, {up} rows up");
            Assert.IsFalse(Ink(pixels, left + 1, row) || Ink(pixels, left + 12, row), $"nothing beside the stems, {up} rows up");
            Assert.AreEqual(up is 12 or 13, Ink(pixels, left + 6, row), $"the bar, {up} rows up");
        }

        Assert.IsFalse(Ink(pixels, left + 2, baseRow - 4), "nothing below the base line");
        Assert.IsFalse(Ink(pixels, left + 2, baseRow - 21), "nothing above the cap line");
    }

    /// <summary>
    /// The same 'H' at 5/256 wide: 12 pixels, so the strokes are one pixel wide and one row
    /// high. 'H' is of width class 5: its stems stand on columns 1 and 6.
    /// </summary>
    [TestMethod]
    public void Glyph_SmallSizeHHasThinStrokes()
    {
        var pixels = Render(TextPage(5f / 256f, TextSpacing.One, "H"));
        const int left = 40, baseRow = 239;

        for (int up = 5; up <= 19; up++)
        {
            int row = baseRow - up;
            Assert.IsTrue(Ink(pixels, left + 1, row), $"left stem, {up} rows up");
            Assert.IsTrue(Ink(pixels, left + 6, row), $"right stem, {up} rows up");
            Assert.IsFalse(Ink(pixels, left, row) || Ink(pixels, left + 2, row) && up != 12, $"the left stem is one pixel wide, {up} rows up");
            Assert.AreEqual(up == 12, Ink(pixels, left + 3, row), $"the bar is one row high, {up} rows up");
        }
    }

    /// <summary>
    /// Proportional spacing sets the glyph's leftmost column on the cursor: the stem of an
    /// 'H' that stands on column 1 under fixed spacing stands on column 0.
    /// </summary>
    [TestMethod]
    public void Glyph_ProportionalSpacingStartsAtTheCursor()
    {
        var pixels = Render(TextPage(5f / 256f, TextSpacing.Proportional, "H"));
        const int left = 40, baseRow = 239;

        Assert.IsTrue(Ink(pixels, left, baseRow - 10), "the left stem is on the cursor's column");
        Assert.IsTrue(Ink(pixels, left + 5, baseRow - 10), "the right stem five pixels on");
        Assert.IsFalse(Ink(pixels, left + 6, baseRow - 10));
    }
}
