// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS
//
// The 16-dot patterns of the JIS kanji set (JIS X 0208: 6,877 characters, kanji, kana, Latin,
// Greek, Cyrillic and signs). The patterns are those of the Japanese Industrial Standard
// JIS X 9051-1984, "16-dots Matrix Character Patterns for Display Devices", as the X Window System
// carries them in its font jiskan16 (X.Org font-jis-misc 1.0.4). The notice of that font reads:
// "from JIS X 9051-1984, by permission to use".
//
// The table is the embedded resource Fonts/JISKAN16.BIN: 94 rows by 94 cells (JIS codes 0x2121 to
// 0x7E7E), 32 bytes a character. A character is 16 pattern rows of two bytes, the top row first;
// the high bit of the first byte is the left dot. A code without a pattern is all zero.
//
// This file holds the patterns only. Where a pattern goes in the character field is in JisText.

namespace NAPLPS.Drawing;

public static class JisFont
{
    /// <summary>Dots across and down one pattern.</summary>
    public const int Size = 16;

    /// <summary>The first and the last value of each of the two bytes of a JIS code.</summary>
    public const int FirstByte = 0x21;
    public const int LastByte = 0x7E;

    private const int Cells = LastByte - FirstByte + 1;
    private const int BytesPerCharacter = Size * 2;

    private static readonly Lazy<byte[]> Table = new(Load);

    private static byte[] Load()
    {
        using var stream = typeof(JisFont).Assembly.GetManifestResourceStream("NAPLPS.Fonts.JISKAN16.BIN");

        if (stream == null)
        {
            throw new InvalidOperationException("Could not load the embedded JIS font resource.");
        }

        var table = new byte[Cells * Cells * BytesPerCharacter];

        stream.ReadExactly(table);

        return table;
    }

    /// <summary>True when both bytes of the code are in 0x21 to 0x7E.</summary>
    public static bool IsCode(int jisCode)
    {
        int row = jisCode >> 8;
        int cell = jisCode & 0xFF;

        return row is >= FirstByte and <= LastByte && cell is >= FirstByte and <= LastByte;
    }

    /// <summary>
    /// The 16 rows of a character, two bytes a row, the top row first. The span is empty for a
    /// value that is not a JIS code. A code without a pattern gives 32 zero bytes.
    /// </summary>
    public static ReadOnlySpan<byte> Rows(int jisCode)
    {
        if (!IsCode(jisCode))
        {
            return [];
        }

        int index = ((jisCode >> 8) - FirstByte) * Cells + ((jisCode & 0xFF) - FirstByte);

        return Table.Value.AsSpan(index * BytesPerCharacter, BytesPerCharacter);
    }
}
