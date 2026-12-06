// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor;

/// <summary>
/// How the commands the editor writes are coded for the stream they go into.
///
/// The tools build PDI commands in their 8-bit form: opcode 0xA0-0xBF, operands 0xC0-0xFF,
/// read through the right half of the in-use table (GR). A file made for a 7-bit channel
/// has no byte above 0x7F. There the same commands are opcode 0x20-0x3F and operands
/// 0x40-0x7F, read through the left half (GL), and only while the PDI set is invoked there
/// (SO). Text is read through GL too, and only while the text set is invoked there (SI).
/// So what a tool wrote is right or wrong depending on where in the stream it lands.
/// </summary>
public static class StreamCoding
{
    /// <summary>SO: invoke G1 (the PDI set) into GL.</summary>
    public const byte ShiftOut = 0x0E;

    /// <summary>SI: invoke G0 (the text set) into GL.</summary>
    public const byte ShiftIn = 0x0F;

    /// <summary>
    /// END, the control that closes a macro, DRCS or texture definition: the C1 code in an
    /// 8-bit document, its ESC form (ESC 4/5) in a 7-bit one.
    /// </summary>
    public static (byte opcode, NaplpsOperands operands) EndOfDefinition(NaplpsFormat format)
    {
        return IsSevenBit(format) ? ((byte)0x1B, new NaplpsOperands { 0x45 }) : (NaplpsCommandBuilder.OpEnd, new NaplpsOperands());
    }

    /// <summary>The sets a stream can have in GL, as far as the editor tells them apart.</summary>
    public enum LeftSet
    {
        /// <summary>The primary character set: a byte in 0x20-0x7F is a character.</summary>
        Text,

        /// <summary>The PDI set: 0x20-0x3F are opcodes, 0x40-0x7F numeric data.</summary>
        Pdi,

        /// <summary>The supplementary character set (accented letters, symbols).</summary>
        Supplementary,

        /// <summary>The mosaic set.</summary>
        Mosaic,

        Other,
    }

    /// <summary>
    /// Which set GL holds under this state, read from the in-use table. Works on a
    /// per-command snapshot as well as on the live state: both carry the table.
    /// </summary>
    public static LeftSet Left(NaplpsState state)
    {
        if (state.InUseTable[NaplpsCommandBuilder.OpPointSetAbsolute & 0x7F]?.CommandType == typeof(PointSetAbsoluteCommand))
        {
            return LeftSet.Pdi;
        }

        var entry = state.InUseTable['!'];

        if (entry?.CommandType == typeof(MosaicElementCommand))
        {
            return LeftSet.Mosaic;
        }

        if (entry?.CommandType == typeof(AsciiCharCommand) && entry.Parameters is [char character, ..])
        {
            // Both character sets give characters; they differ in which ones.
            return character == '!' ? LeftSet.Text : LeftSet.Supplementary;
        }

        return LeftSet.Other;
    }

    /// <summary>
    /// The locking shift that puts <paramref name="set"/> into GL, with the sets where the
    /// standard puts them at the start (G0 text, G1 PDI, G2 supplementary, G3 mosaic):
    /// SI, SO, LS2 (ESC 6/14), LS3 (ESC 6/15). Null when the editor cannot name the set.
    /// </summary>
    public static (byte opcode, NaplpsOperands operands)? ShiftTo(LeftSet set) => set switch
    {
        LeftSet.Text => (ShiftIn, new NaplpsOperands()),
        LeftSet.Pdi => (ShiftOut, new NaplpsOperands()),
        LeftSet.Supplementary => ((byte)0x1B, new NaplpsOperands { 0x6E }),
        LeftSet.Mosaic => ((byte)0x1B, new NaplpsOperands { 0x6F }),
        _ => null,
    };

    /// <summary>True when a byte in 0x20-0x3F is read as a PDI opcode under this state.</summary>
    public static bool LeftIsPdi(NaplpsState state) => Left(state) == LeftSet.Pdi;

    /// <summary>True when a byte in 0x20-0x7F is read as a character of the primary set
    /// under this state.</summary>
    public static bool LeftIsText(NaplpsState state) => Left(state) == LeftSet.Text;

    /// <summary>True for a PDI command that was coded in GL: a 7-bit opcode.</summary>
    public static bool IsSevenBitPdi(NaplpsSequence sequence)
    {
        byte opcode = sequence.Command.OpCode;

        // The same code in GR is the PDI set's entry for it (GR holds the PDI set unless a
        // locking shift took it away; then nothing here claims to know).
        return opcode is >= 0x20 and <= 0x3F
            && sequence.State.InUseTable[opcode | 0x80]?.CommandType is { } type
            && type == sequence.Command.GetType()
            && type != typeof(AsciiCharCommand);
    }

    /// <summary>
    /// True for a document whose drawing commands are coded for a 7-bit channel: no byte in
    /// it has the high bit set, and at least one PDI command is coded in GL. A new document
    /// is not: it has no drawing commands yet, and the tools write the 8-bit form.
    /// </summary>
    public static bool IsSevenBit(NaplpsFormat format)
    {
        return format.Is7Bit && format.Commands.Any(IsSevenBitPdi) && !format.Commands.Any(HasHighBit);
    }

    private static bool HasHighBit(NaplpsSequence sequence)
    {
        if (sequence.IsSynthetic)
        {
            return false;
        }

        return sequence.Command.OpCode >= 0x80 || sequence.Command.Operands.Any(operand => operand >= 0x80);
    }

    /// <summary>True for an 8-bit PDI command: the kind the tools and the builder write.</summary>
    public static bool IsEightBitPdi(byte opcode) => opcode >= 0xA0;

    /// <summary>The 7-bit form of an 8-bit PDI command: the high bit off every byte.</summary>
    public static (byte opcode, NaplpsOperands operands) ToSevenBit(byte opcode, NaplpsOperands operands)
    {
        var stripped = new NaplpsOperands();

        foreach (byte operand in operands)
        {
            stripped.Add((byte)(operand & 0x7F));
        }

        return ((byte)(opcode & 0x7F), stripped);
    }

    /// <summary>The 8-bit form of a 7-bit PDI command: the high bit on every byte.</summary>
    public static (byte opcode, NaplpsOperands operands) ToEightBit(byte opcode, NaplpsOperands operands)
    {
        var raised = new NaplpsOperands();

        foreach (byte operand in operands)
        {
            raised.Add((byte)(operand | 0x80));
        }

        return ((byte)(opcode | 0x80), raised);
    }

    /// <summary>True when the 7-bit form of this command is read back as the same command:
    /// a PDI opcode whose operands are all numeric data.</summary>
    private static bool CanBeSevenBit(byte opcode, NaplpsOperands operands)
    {
        return opcode <= 0x7F || (opcode >= 0xA0 && opcode <= 0xBF && operands.All(operand => operand >= 0xC0));
    }

    /// <summary>
    /// Code what a tool wrote (8-bit PDI commands, characters) for the end of
    /// <paramref name="format"/>:
    ///   in a 7-bit document, PDI commands in their 7-bit form, after SO when GL does not
    ///   hold the PDI set;
    ///   in any document, SI in front of characters when GL does not hold the text set.
    /// A document that is not 7-bit gets the commands as they are, apart from that SI.
    /// </summary>
    public static List<(byte opcode, NaplpsOperands operands)> ForAppend(NaplpsFormat format, IReadOnlyList<(byte opcode, NaplpsOperands operands)> commands)
    {
        bool sevenBit = IsSevenBit(format) && commands.All(command => CanBeSevenBit(command.opcode, command.operands));
        bool leftIsPdi = LeftIsPdi(format.State);
        bool leftIsText = LeftIsText(format.State);

        var coded = new List<(byte opcode, NaplpsOperands operands)>(commands.Count + 2);

        foreach (var (opcode, operands) in commands)
        {
            if (opcode is >= 0x20 and <= 0x7F)
            {
                // A character.
                if (!leftIsText)
                {
                    coded.Add((ShiftIn, []));
                    leftIsText = true;
                    leftIsPdi = false;
                }

                coded.Add((opcode, operands));
            }
            else if (sevenBit && IsEightBitPdi(opcode))
            {
                if (!leftIsPdi)
                {
                    coded.Add((ShiftOut, []));
                    leftIsPdi = true;
                    leftIsText = false;
                }

                coded.Add(ToSevenBit(opcode, operands));
            }
            else
            {
                if (opcode == ShiftOut)
                {
                    leftIsPdi = true;
                    leftIsText = false;
                }
                else if (opcode == ShiftIn)
                {
                    leftIsText = true;
                    leftIsPdi = false;
                }

                coded.Add((opcode, operands));
            }
        }

        return coded;
    }
}
