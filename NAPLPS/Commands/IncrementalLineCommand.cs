// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace NAPLPS.Commands;

/// <summary>
/// INCREMENTAL LINE (0x3A) - Defines a scribble which is an efficient representation
/// for certain types of polylines such as a signature (X3.110 5.3.3.6.4).
///
/// The first multi-value operand is the step size (dx, dy), as signed displacements. The
/// string operand that follows is a run of two-bit move values, three to a byte, read b6 to
/// b1 (Table 16): 01 steps dx, 10 steps dy, 11 steps both, and 00 makes the next value a
/// modify instruction (Table 17): 00 changes the draw flag, 01 the sign of dx, 10 the sign of
/// dy, 11 both signs. The line starts at the current drawing point, with the draw flag on,
/// and leaves the drawing point at its end.
/// </summary>
[AddCommand(240, "Incremental Line", "Efficient polyline via 2-bit motion codes (signatures, scribbles).", Category = CommandCategory.Incremental, DslKeyword = "scribble")]
public class IncrementalLineCommand : GeometricDrawingCommandBase
{
    public static new readonly NaplpsOperandType OperandType = NaplpsOperandType.MultiValueAndString;

    /// <summary>
    /// The step size (dx, dy): how far one move value advances the drawing point on each
    /// axis. The name is historical; it is not an offset applied to the start of the line.
    /// </summary>
    public Vector3 StartOffset { get; }

    /// <summary>
    /// List of motion segments parsed from the string data.
    /// </summary>
    public List<MotionSegment> Segments { get; } = new();

    /// <summary>
    /// Whether the command is valid.
    /// </summary>
    public new bool IsValid { get; }

    public IncrementalLineCommand(NaplpsState state, byte opcode, NaplpsOperands operands) : base(state, opcode, operands)
    {
        if (operands.Count == 0)
        {
            IsValid = false;
            return;
        }

        IsValid = true;

        StartOffset = ReadStep(this, operands);
        Segments.AddRange(ParseMotion(operands, State.MultiByteValue, StartOffset.X, StartOffset.Y, polygon: false));

        // The path, for hit-testing and bounds, and the drawing point left at its end.
        SetPen(State.Pen);

        foreach (var segment in Segments)
        {
            MovePen(new Vector3(segment.Dx, segment.Dy, 0));
        }
    }

    /// <summary>The step size operand: the first coordinate of the command. A short operand
    /// is zero-filled, as for every multi-value operand.</summary>
    internal static Vector3 ReadStep(GeometricDrawingCommandBase command, NaplpsOperands operands)
    {
        int width = Math.Min(command.State.MultiByteValue, operands.Count);
        return command.ProcessVertices(operands[..width]).FirstOrDefault();
    }

    /// <summary>
    /// Decode the move values that follow the step size operand (Tables 16 and 17).
    /// With <paramref name="polygon"/> set, the two INCREMENTAL POLYGON exceptions that touch
    /// decoding apply (5.3.3.6.5): the draw flag is always on, and a change-draw-flag
    /// instruction is a null whose following value is itself the modify instruction.
    /// </summary>
    internal static List<MotionSegment> ParseMotion(NaplpsOperands operands, int stepBytes, float dx, float dy, bool polygon)
    {
        var segments = new List<MotionSegment>();

        int byteIndex = Math.Min(stepBytes, operands.Count);
        int valueInByte = 0; // 0..2: b6-b5, b4-b3, b2-b1

        int Next()
        {
            if (byteIndex >= operands.Count)
            {
                return -1;
            }

            int value = (operands[byteIndex] >> (4 - 2 * valueInByte)) & 0b11;

            if (++valueInByte == 3)
            {
                valueInByte = 0;
                byteIndex++;
            }

            return value;
        }

        int signDx = 1;
        int signDy = 1;
        bool draw = true;

        while (true)
        {
            int move = Next();

            if (move < 0)
            {
                break;
            }

            if (move == 0b00)
            {
                int modify = Next();

                while (polygon && modify == 0b00)
                {
                    modify = Next();
                }

                if (modify < 0)
                {
                    break;
                }

                switch (modify)
                {
                    case 0b00:
                    {
                        draw = !draw;
                    }
                    break;

                    case 0b01:
                    {
                        signDx = -signDx;
                    }
                    break;

                    case 0b10:
                    {
                        signDy = -signDy;
                    }
                    break;

                    case 0b11:
                    {
                        signDx = -signDx;
                        signDy = -signDy;
                    }
                    break;
                }

                continue;
            }

            segments.Add(new MotionSegment
            {
                Draw = draw,
                Dx = (move & 0b01) != 0 ? signDx * dx : 0,
                Dy = (move & 0b10) != 0 ? signDy * dy : 0
            });
        }

        return segments;
    }

    public struct MotionSegment
    {
        public bool Draw { get; set; }   // Whether to draw a line (or just move)
        public float Dx { get; set; }    // Delta X displacement for this segment
        public float Dy { get; set; }    // Delta Y displacement for this segment
    }
}
