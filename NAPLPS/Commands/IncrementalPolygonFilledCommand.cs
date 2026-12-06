// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace NAPLPS.Commands;

/// <summary>
/// INCREMENTAL POLYGON (Filled) (0x3B), X3.110 5.3.3.6.5. "The interpretation of the operand
/// data following the opcode is exactly the same as for the INCREMENTAL LINE opcode, with
/// the following exceptions":
/// 1. The draw flag is always on.
/// 2. A modify instruction to change the draw flag is treated as a null, and the value
///    after it is interpreted as the modify instruction.
/// 3. The final drawing point is implicitly taken as the initial drawing point.
/// 4. The figure is filled in the current color and texture pattern.
/// </summary>
[AddCommand(240, "Incremental Polygon Filled", "Efficient filled polygon via 2-bit motion codes.", Category = CommandCategory.Incremental, DslKeyword = "incrPolyFilled")]
public class IncrementalPolygonFilledCommand : GeometricDrawingCommandBase
{
    public static new readonly NaplpsOperandType OperandType = NaplpsOperandType.MultiValueAndString;

    /// <summary>
    /// The step size (dx, dy), as in <see cref="IncrementalLineCommand.StartOffset"/>. The
    /// name is historical; it is not an offset applied to the start of the outline.
    /// </summary>
    public Vector3 StartOffset { get; }

    /// <summary>
    /// The outline, one segment per move value. Every segment is drawn.
    /// </summary>
    public List<IncrementalLineCommand.MotionSegment> Segments { get; } = new();

    /// <summary>
    /// Whether the command is valid.
    /// </summary>
    public new bool IsValid { get; }

    public IncrementalPolygonFilledCommand(NaplpsState state, byte opcode, NaplpsOperands operands) : base(state, opcode, operands)
    {
        if (operands.Count == 0)
        {
            IsValid = false;
            return;
        }

        IsValid = true;

        StartOffset = IncrementalLineCommand.ReadStep(this, operands);
        Segments.AddRange(IncrementalLineCommand.ParseMotion(operands, State.MultiByteValue, StartOffset.X, StartOffset.Y, polygon: true));

        // The outline, for hit-testing and bounds. The figure closes on its initial point,
        // and that is where the drawing point is left.
        var start = State.Pen;
        SetPen(start);

        foreach (var segment in Segments)
        {
            MovePen(new Vector3(segment.Dx, segment.Dy, 0));
        }

        SetPen(start);
    }
}
