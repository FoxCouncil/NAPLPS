// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using NAPLPS.Drawing;
using SixLabors.ImageSharp.PixelFormats;

namespace NAPLPSTests.Base;

/// <summary>
/// The Japanese NAPLPS pages designate the JIS kanji set as a multiple-byte G-set (ISO 2022:
/// ESC 2/4 and a final byte). Two bytes of such a set are one character. These tests cover the
/// designation forms, the page of the corpus that uses the set, the write-back of the bytes, the
/// patterns and the drawing.
/// </summary>
[TestClass]
public class JisTextTests
{
    private const byte Esc = 0x1B;

    private static readonly SixLabors.ImageSharp.Size Canvas = new(1024, 768);

    private static NaplpsFormat Page(params byte[] bytes)
    {
        return NaplpsFormat.FromBytes(bytes, NaplpsSystemType.NAPLPS);
    }

    private static List<AsciiCharCommand> Characters(NaplpsFormat page)
    {
        return page.Commands.Where(s => !s.IsSynthetic).Select(s => s.Command).OfType<AsciiCharCommand>().ToList();
    }

    private static byte[] Render(NaplpsFormat page, TextEngine? engine = null)
    {
        using var context = new DrawContext(page, Canvas);

        if (engine != null)
        {
            context.TextEngine = engine;
        }

        context.Render();

        var pixels = new byte[Canvas.Width * Canvas.Height * 4];
        context.Image.CopyPixelDataTo(pixels);

        return pixels;
    }

    private static bool Lit(byte[] pixels, int x, int y)
    {
        int i = (y * Canvas.Width + x) * 4;

        return pixels[i] != 0 || pixels[i + 1] != 0 || pixels[i + 2] != 0;
    }

    [TestMethod]
    public void TheKanjiPageOfTheCorpusDecodesAsJisCharacters()
    {
        var path = Path.Combine(NAPLPSTests.Visual.VisualTestContext.ExamplesDir, "ec1060.nap");
        var bytes = System.IO.File.ReadAllBytes(path);
        var page = NaplpsFormat.FromBytes(bytes);
        var characters = Characters(page);
        var kanji = characters.Where(c => c.JisCode != 0).ToList();

        // The heading of the page: full-width I, S, D, N, the hiragana NO and two kanji.
        CollectionAssert.AreEqual(new[] { 0x2349, 0x2353, 0x2344, 0x234E, 0x244E, 0x4643, 0x4427 }, kanji.Take(7).Select(c => c.JisCode).ToArray());

        Assert.IsTrue(kanji.Count > 100, $"{kanji.Count} two-byte characters");
        Assert.IsTrue(kanji.All(c => JisFont.IsCode(c.JisCode)), "every code is a JIS code");
        Assert.IsTrue(kanji.All(c => c.AsciiCharacter == AsciiCharCommand.JisPlaceholder && !c.IsSupplementary));
        Assert.AreEqual(0, characters.Count(c => c.IsSupplementary), "no character of the page is read as a supplementary character");

        // The opcode is the first byte and the one operand is the second.
        Assert.IsTrue(kanji.All(c => c.Operands.Count == 1 && c.JisCode == (((c.OpCode & 0x7F) << 8) | (c.Operands[0] & 0x7F))));

        CollectionAssert.AreEqual(bytes, page.ToBytes(), "the page is written back as it came");
    }

    [TestMethod]
    public void EachDesignationFormMakesTwoBytesOneCharacter()
    {
        var streams = new (string Name, byte[] Bytes)[]
        {
            ("ESC $ B into G0", [Esc, 0x24, 0x42, 0x30, 0x21]),
            ("ESC $ @ into G0", [Esc, 0x24, 0x40, 0x30, 0x21]),
            ("ESC $ ( B into G0", [Esc, 0x24, 0x28, 0x42, 0x30, 0x21]),
            ("ESC $ ) B into G1, shift out", [Esc, 0x24, 0x29, 0x42, 0x0E, 0x30, 0x21]),
            ("ESC $ * B into G2, locking shift 2", [Esc, 0x24, 0x2A, 0x42, Esc, 0x6E, 0x30, 0x21]),
            ("ESC $ * @ into G2, locking shift 2", [Esc, 0x24, 0x2A, 0x40, Esc, 0x6E, 0x30, 0x21]),
            ("ESC $ + B into G3, locking shift 3", [Esc, 0x24, 0x2B, 0x42, Esc, 0x6F, 0x30, 0x21]),
            ("ESC $ * B into G2, locking shift 2 right, 8-bit bytes", [Esc, 0x24, 0x2A, 0x42, Esc, 0x7D, 0xB0, 0xA1]),
        };

        foreach (var (name, bytes) in streams)
        {
            var page = Page(bytes);
            var characters = Characters(page);

            Assert.AreEqual(1, characters.Count, name);
            Assert.AreEqual(0x3021, characters[0].JisCode, name);
            CollectionAssert.AreEqual(bytes, page.ToBytes(), name);
        }
    }

    [TestMethod]
    public void ASingleShiftGivesOneKanjiAndThenThePrimarySetAgain()
    {
        // G2 holds the kanji set; SS2 takes the next character from it. The character is two bytes.
        byte[] bytes = [Esc, 0x24, 0x2A, 0x42, 0x19, 0x30, 0x21, 0x41];
        var characters = Characters(Page(bytes));

        Assert.AreEqual(2, characters.Count);
        Assert.AreEqual(0x3021, characters[0].JisCode);
        Assert.AreEqual(0, characters[1].JisCode);
        Assert.AreEqual('A', characters[1].AsciiCharacter);
    }

    [TestMethod]
    public void TheSpaceIsASpaceAndAHalfPairStaysAByte()
    {
        // 2/0 is not of the 94 by 94 set. The last byte has no second byte after it.
        byte[] bytes = [Esc, 0x24, 0x42, 0x20, 0x30, 0x21, 0x30];
        var page = Page(bytes);
        var characters = Characters(page);

        Assert.AreEqual(2, characters.Count);
        Assert.AreEqual(' ', characters[0].AsciiCharacter);
        Assert.AreEqual(0, characters[0].JisCode);
        Assert.AreEqual(0x3021, characters[1].JisCode);
        CollectionAssert.AreEqual(bytes, page.ToBytes());

        // A control code after the first byte: the pair is not complete, and the control code works.
        byte[] broken = [Esc, 0x24, 0x42, 0x30, 0x0D, 0x30, 0x21];
        var brokenPage = Page(broken);

        Assert.AreEqual(1, Characters(brokenPage).Count);
        Assert.AreEqual(0x3021, Characters(brokenPage)[0].JisCode);
        CollectionAssert.AreEqual(broken, brokenPage.ToBytes());
    }

    [TestMethod]
    public void AnotherDesignationOrAResetEndsTheKanjiSet()
    {
        // ESC ( B puts the primary set back into G0.
        var characters = Characters(Page(Esc, 0x24, 0x42, 0x30, 0x21, Esc, 0x28, 0x42, 0x30, 0x21));

        Assert.AreEqual(3, characters.Count);
        Assert.AreEqual(0x3021, characters[0].JisCode);
        Assert.AreEqual("0!", new string(characters.Skip(1).Select(c => c.AsciiCharacter).ToArray()));
        Assert.IsTrue(characters.Skip(1).All(c => c.JisCode == 0));

        // NSR (1/15) resets the G-sets.
        characters = Characters(Page(Esc, 0x24, 0x42, 0x30, 0x21, 0x1F, 0x30, 0x21));

        Assert.AreEqual(3, characters.Count);
        Assert.AreEqual("0!", new string(characters.Skip(1).Select(c => c.AsciiCharacter).ToArray()));

        // A multiple-byte set that is not the JIS kanji set is not taken: the bytes stay single.
        characters = Characters(Page(Esc, 0x24, 0x41, 0x30, 0x21));

        Assert.AreEqual(2, characters.Count);
        Assert.IsTrue(characters.All(c => c.JisCode == 0));
    }

    [TestMethod]
    public void AKanjiTakesOneCharacterFieldAndIsDrawnInIt()
    {
        var page = Page(Esc, 0x24, 0x42, 0x30, 0x21, 0x30, 0x22);
        var sequences = page.Commands.Where(s => s.Command is AsciiCharCommand).ToList();
        var first = (AsciiCharCommand)sequences[0].Command;
        var second = (AsciiCharCommand)sequences[1].Command;
        var field = sequences[0].State.CharSize;

        Assert.AreEqual(first.DrawPen.X + field.X, second.DrawPen.X, 1e-6f, "the second character starts one field after the first");
        Assert.AreEqual(first.DrawPen.Y, second.DrawPen.Y, 1e-6f);

        var pixels = Render(page);
        float ratio = NaplpsUtils.DefaultDisplayRatio;

        int left = (int)Math.Floor(first.DrawPen.X * Canvas.Width + 0.5);
        int right = (int)Math.Floor((second.DrawPen.X + field.X) * Canvas.Width + 0.5);
        int bottom = Canvas.Height - (int)Math.Floor(first.DrawPen.Y / ratio * Canvas.Height + 0.5);
        int top = Canvas.Height - (int)Math.Floor((first.DrawPen.Y + field.Y) / ratio * Canvas.Height + 0.5);
        int middle = (left + right) / 2;
        int inFirst = 0, inSecond = 0, outside = 0;

        for (int y = 0; y < Canvas.Height; y++)
        {
            for (int x = 0; x < Canvas.Width; x++)
            {
                if (!Lit(pixels, x, y))
                {
                    continue;
                }

                if (x >= left && x < right && y >= top && y < bottom)
                {
                    inFirst += x < middle ? 1 : 0;
                    inSecond += x >= middle ? 1 : 0;
                }
                else
                {
                    outside++;
                }
            }
        }

        Assert.IsTrue(inFirst > 50, $"{inFirst} lit pixels in the first field");
        Assert.IsTrue(inSecond > 50, $"{inSecond} lit pixels in the second field");
        Assert.AreEqual(0, outside, "no pixel is lit outside the two fields");
    }

    [TestMethod]
    public void EveryTextEngineShowsTheSameKanji()
    {
        var page = Page(Esc, 0x24, 0x42, 0x30, 0x21, 0x46, 0x7C, 0x4B, 0x5C);
        var expected = Render(page);

        foreach (var engine in TextEngine.BuiltIn)
        {
            Assert.IsTrue(expected.AsSpan().SequenceEqual(Render(page, engine)), engine.Name);
        }
    }

    [TestMethod]
    public void ReverseVideoAndUnderlineChangeThePictureOfAKanji()
    {
        byte[] kanji = [Esc, 0x24, 0x42, 0x30, 0x21];
        var plain = Render(Page(kanji));

        // ESC 4/8 is REVERSE VIDEO and ESC 5/9 is UNDERLINE START in a 7-bit stream.
        var reverse = Render(Page([Esc, 0x48, .. kanji]));
        var underline = Render(Page([Esc, 0x59, .. kanji]));

        int Count(byte[] pixels)
        {
            int lit = 0;

            for (int y = 0; y < Canvas.Height; y++)
            {
                for (int x = 0; x < Canvas.Width; x++)
                {
                    lit += Lit(pixels, x, y) ? 1 : 0;
                }
            }

            return lit;
        }

        Assert.IsTrue(Count(reverse) > Count(plain), "reverse video lights the field around the pattern");
        Assert.IsTrue(Count(underline) > Count(plain), "the underline adds a line");
    }

    [TestMethod]
    public void TheFontHoldsThePatternsOfTheSet()
    {
        // 0x2121 is the ideographic space: a code of the set with no dots.
        Assert.AreEqual(32, JisFont.Rows(0x2121).Length);
        Assert.IsTrue(JisFont.Rows(0x2121).ToArray().All(b => b == 0));

        // 0x2349 is the full-width capital I.
        var rows = JisFont.Rows(0x2349).ToArray();
        var words = Enumerable.Range(0, 16).Select(i => (rows[i * 2] << 8) | rows[i * 2 + 1]).ToArray();

        CollectionAssert.AreEqual(new[] { 0x0000, 0x07C0, 0x0100, 0x0100, 0x0100, 0x0100, 0x0100, 0x0100, 0x0100, 0x0100, 0x0100, 0x0100, 0x0100, 0x07C0, 0x0000, 0x0000 }, words);

        // Values that are not JIS codes have no rows.
        Assert.AreEqual(0, JisFont.Rows(0x7F21).Length);
        Assert.AreEqual(0, JisFont.Rows(0x2120).Length);
        Assert.AreEqual(0, JisFont.Rows(0x41).Length);

        // The font has 6,877 characters; one of them is the space.
        int inked = 0;

        for (int row = JisFont.FirstByte; row <= JisFont.LastByte; row++)
        {
            for (int cell = JisFont.FirstByte; cell <= JisFont.LastByte; cell++)
            {
                inked += JisFont.Rows((row << 8) | cell).ToArray().Any(b => b != 0) ? 1 : 0;
            }
        }

        Assert.AreEqual(6876, inked);
    }
}
