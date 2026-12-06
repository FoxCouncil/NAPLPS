// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace NAPLPS.Commands;

[AddCommand(160, "Wait", "Pause the display stream for N tenths of a second.", Category = CommandCategory.Attribute, DslKeyword = "wait")]
public class WaitCommand : NaplpsCommand
{
    public static new readonly NaplpsOperandType OperandType = NaplpsOperandType.Fixed;

    /// <summary>The time to wait in 1/10 second increments</summary>
    public byte WaitTime { get; }

    public List<byte> WaitTimes { get; } = [];

    public WaitCommand(NaplpsState state, byte opcode, NaplpsOperands operands) : base(state, opcode, operands)
    {
        if (operands.Count < 2)
        {
            IsValid = false;

            return;
        }

        // X3.110 5.3.2.8.2, Figure 28: the six data bits of the fixed format byte are
        // 0 1 1 1 0 0. That byte is 5/12 in a 7-bit stream and 13/12 in an 8-bit one; any
        // other bit combination makes the command a null operation.
        if ((operands[0] & 0x3F) != 0x1C)
        {
            IsValid = false;

            return;
        }

        // ANSI X3.110: wait interval is in bits 6 through 1 (the 6 data bits) of each byte.
        // Bit 7 is the data byte marker. Value = rawByte & 0x3F, range 0-63, in 1/10 second units.
        // Multiple bytes are summed for longer delays. Same encoding as BLINK intervals.
        var rawWaitTime = operands[1];

        WaitTime = (byte)(rawWaitTime & 0x3F);

        if (operands.Count > 2)
        {
            for (int i = 2; i < operands.Count; i++)
            {
                rawWaitTime = operands[i];
                var waitTime = (byte)(rawWaitTime & 0x3F);

                WaitTimes.Add(waitTime);
            }
        }
    }
}