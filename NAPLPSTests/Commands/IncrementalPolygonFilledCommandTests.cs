// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace NAPLPSTests.Commands;

/// <summary>
/// X3.110 5.3.3.6.5: "The interpretation of the operand data following the opcode is exactly
/// the same as for the INCREMENTAL LINE opcode", with four exceptions: the draw flag is always
/// on; a change-draw-flag instruction is a null and the nibble after it is the modify
/// instruction; the figure closes on its initial point; it is filled.
/// </summary>
[TestClass]
public class IncrementalPolygonFilledCommandTests
{
    private const float Step = 1f / 256f;

    private static NaplpsOperands Data(params byte[] nibbles)
    {
        var (_, operands) = NaplpsCommandBuilder.BuildIncrementalLine(Step, Step, nibbles);
        return operands;
    }

    [TestMethod]
    public void SameData_DecodesToTheSamePathAsIncrementalLine()
    {
        // x, y, x+y, then "change sign of dx", then x
        byte[] nibbles = [0b01, 0b10, 0b11, 0b00, 0b01, 0b01];

        var line = new IncrementalLineCommand(new NaplpsState(), NaplpsCommandBuilder.OpIncrementalLine, Data(nibbles));
        var polygon = new IncrementalPolygonFilledCommand(new NaplpsState(), NaplpsCommandBuilder.OpIncrementalPolygonFilled, Data(nibbles));

        Assert.HasCount(4, line.Segments);
        Assert.HasCount(line.Segments.Count, polygon.Segments);

        for (int i = 0; i < line.Segments.Count; i++)
        {
            Assert.AreEqual(line.Segments[i].Dx, polygon.Segments[i].Dx, 1e-6f, $"segment {i} dx");
            Assert.AreEqual(line.Segments[i].Dy, polygon.Segments[i].Dy, 1e-6f, $"segment {i} dy");
        }

        Assert.AreEqual(-Step, polygon.Segments[3].Dx, 1e-6f, "dx after its sign was changed");
    }

    [TestMethod]
    public void ChangeDrawFlag_IsANull_AndTheNextNibbleIsTheModifyInstruction()
    {
        // 00 00 01 01 : modify, (draw flag = null), change sign of dx, step x
        byte[] nibbles = [0b00, 0b00, 0b01, 0b01];

        var polygon = new IncrementalPolygonFilledCommand(new NaplpsState(), NaplpsCommandBuilder.OpIncrementalPolygonFilled, Data(nibbles));

        Assert.HasCount(1, polygon.Segments);
        Assert.IsTrue(polygon.Segments[0].Draw, "the draw flag is always on");
        Assert.AreEqual(-Step, polygon.Segments[0].Dx, 1e-6f);
        Assert.AreEqual(0f, polygon.Segments[0].Dy, 1e-6f);

        // The same data in INCREMENTAL LINE turns the draw flag off and steps +x twice.
        var line = new IncrementalLineCommand(new NaplpsState(), NaplpsCommandBuilder.OpIncrementalLine, Data(nibbles));

        Assert.HasCount(2, line.Segments);
        Assert.IsFalse(line.Segments[0].Draw);
        Assert.AreEqual(Step, line.Segments[0].Dx, 1e-6f);
    }
}
