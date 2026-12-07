// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace NAPLPS.Commands;

[AddCommand(160, "Control", "C0 or C1 control code. See the Command property for the specific function.", Category = CommandCategory.Control)]
public class ControlCommand : NaplpsCommand
{
    public const byte EscapeC0Set = 0x21;
    public const byte EscapeC1Set = 0x22;

    public NaplpsControlCommands Command { get; }

    /// <summary>
    /// For a REPEAT on Prodigy: the corner each repeated character is drawn from. The decoder
    /// puts out every repeated character like one that was sent, so a repeated run wraps at
    /// the field's or the screen's edge. Null where the run is laid out when it is drawn.
    /// </summary>
    public IReadOnlyList<Vector3>? RepeatPens { get; internal set; }

    public ControlCommand(NaplpsControlCommands command, NaplpsState state, byte opcode, NaplpsOperands operands) : base(state, opcode, operands)
    {
        Command = command;

        if (Command == Escape)
        {
            if (operands.Count < 2)
            {
                IsValid = false;
            }
            else if ((NaplpsControlCommands)operands[0] == Repeat && operands.Count == 2)
            {
                IsValid = false;
            }
        }
    }

    public override string ToString()
    {
        return $"{nameof(ControlCommand)}({Command})";
    }
}
