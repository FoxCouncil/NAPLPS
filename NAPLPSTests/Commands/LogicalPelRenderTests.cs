// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Numerics;
using NAPLPS.Drawing;
using SixLabors.ImageSharp.PixelFormats;

namespace NAPLPSTests.Commands;

/// <summary>
/// X3.110 5.3.2.2.6, Logical Pel, for plain NAPLPS streams. The editor's pen size is this
/// attribute: a pen of n is a logical pel of n/256 by n/256.
///
/// - "The coordinate data following byte 1 of the operand is interpreted to be the width (dx)
///   and height (dy) of the logical pel."
/// - "Drawing operations ... affect all of those pixels that lie under any portion of the
///   logical pel as it is mapped to the display screen. The logical pel, therefore, will
///   always map to at least one and possibly many display pixels."
/// - "The geometric alignment of the drawing point within the logical pel is: (1) Lower left
///   corner if both dx and dy are positive. (2) Lower right corner if dx is negative and dy is
///   positive. (3) Upper left corner if dx is positive and dy is negative. (4) Upper right
///   corner if both dx and dy are negative."
/// - "The new length of the multi-value operands, as set in byte 1, applies to the multi-value
///   logical pel size operand of that DOMAIN command."
/// - "If the logical pel size operand is omitted, the size of the logical pel shall not be
///   changed."
/// - "The default logical pel size is dx = 0, dy = 0."
/// </summary>
[TestClass]
public class LogicalPelRenderTests
{
    private static readonly SixLabors.ImageSharp.Size Frame = new(1024, 768);

    // 4/256 of the unit screen: 16 pixels on a 1024-wide frame.
    private const float Pel = 4f / 256f;
    private const int PelPixels = 16;

    private static readonly Vector2 Start = new(0.30f, 0.40f);
    private static readonly Vector2 End = new(0.60f, 0.40f);

    private static void Emit(List<byte> bytes, (byte opcode, NaplpsOperands operands) command)
    {
        bytes.Add(command.opcode);

        for (var i = 0; i < command.operands.Count; i++)
        {
            bytes.Add(command.operands[i]);
        }
    }

    private static NaplpsFormat Decode(params (byte opcode, NaplpsOperands operands)[] commands)
    {
        var bytes = new List<byte>();

        // SELECT COLOR first: a stream that opens with DOMAIN (A1 C8) is read as Prodigy.
        Emit(bytes, (0xBE, NaplpsEncoder.EncodeSelectColorForeground(7)));

        foreach (var command in commands)
        {
            Emit(bytes, command);
        }

        var format = NaplpsFormat.FromBytes([.. bytes]);

        Assert.AreNotEqual(NaplpsSystemType.Prodigy, format.SystemType, "the stream must be read as plain NAPLPS");

        return format;
    }

    /// <summary>A horizontal LINE from <see cref="Start"/> to <see cref="End"/> under a logical pel.</summary>
    private static SixLabors.ImageSharp.Image<Rgba32> RenderLine(Vector2? pel)
    {
        var commands = new List<(byte opcode, NaplpsOperands operands)>();

        if (pel is { } size)
        {
            commands.Add(NaplpsCommandBuilder.BuildDomain(1, 3, 2, new Vector3(size.X, size.Y, 0)));
        }

        commands.Add(NaplpsCommandBuilder.BuildPointSetAbsolute(Start.X, Start.Y));
        commands.Add(NaplpsCommandBuilder.BuildLineAbsolute(End.X, End.Y));

        using var context = new DrawContext(Decode([.. commands]), Frame);

        context.Render();

        return context.Image.Clone();
    }

    private static bool IsLit(SixLabors.ImageSharp.Image<Rgba32> image, float x, float y)
    {
        var pixel = image[(int)MathF.Round(x), (int)MathF.Round(y)];

        return pixel.R > 40 || pixel.G > 40 || pixel.B > 40;
    }

    /// <summary>
    /// The stroke fills the box the pel sweeps and nothing beside it. <paramref name="right"/>
    /// and <paramref name="up"/> say on which side of the drawing point the pel lies.
    /// </summary>
    private static void AssertSweptBox(SixLabors.ImageSharp.Image<Rgba32> image, bool right, bool up)
    {
        var (startX, row) = NaplpsUtils.ConvertNormalizedToScreenF(Frame, Start.X, Start.Y);
        var (endX, _) = NaplpsUtils.ConvertNormalizedToScreenF(Frame, End.X, End.Y);

        float left = right ? startX : startX - PelPixels;
        float far = right ? endX + PelPixels : endX;
        float top = up ? row - PelPixels : row;
        float bottom = up ? row : row + PelPixels;
        float middleX = (left + far) / 2;
        float middleY = (top + bottom) / 2;
        const float inset = 4;

        Assert.IsTrue(IsLit(image, left + inset, middleY), "lit just inside the near end");
        Assert.IsTrue(IsLit(image, far - inset, middleY), "lit just inside the far end");
        Assert.IsTrue(IsLit(image, middleX, top + inset), "lit just inside the top edge");
        Assert.IsTrue(IsLit(image, middleX, bottom - inset), "lit just inside the bottom edge");

        Assert.IsFalse(IsLit(image, left - inset, middleY), "dark just outside the near end");
        Assert.IsFalse(IsLit(image, far + inset, middleY), "dark just outside the far end");
        Assert.IsFalse(IsLit(image, middleX, top - inset), "dark just above the stroke");
        Assert.IsFalse(IsLit(image, middleX, bottom + inset), "dark just below the stroke");
    }

    // ---- alignment of the drawing point in the pel -----------------------------------------

    [TestMethod]
    public void BothPositive_TheDrawingPointIsTheLowerLeftCorner()
    {
        using var image = RenderLine(new Vector2(Pel, Pel));

        AssertSweptBox(image, right: true, up: true);
    }

    [TestMethod]
    public void NegativeWidth_TheDrawingPointIsTheLowerRightCorner()
    {
        using var image = RenderLine(new Vector2(-Pel, Pel));

        AssertSweptBox(image, right: false, up: true);
    }

    [TestMethod]
    public void NegativeHeight_TheDrawingPointIsTheUpperLeftCorner()
    {
        using var image = RenderLine(new Vector2(Pel, -Pel));

        AssertSweptBox(image, right: true, up: false);
    }

    [TestMethod]
    public void BothNegative_TheDrawingPointIsTheUpperRightCorner()
    {
        using var image = RenderLine(new Vector2(-Pel, -Pel));

        AssertSweptBox(image, right: false, up: false);
    }

    // ---- size ------------------------------------------------------------------------------

    /// <summary>"The logical pel ... will always map to at least one ... display pixel": the
    /// default pel of no size still draws a line.</summary>
    [TestMethod]
    public void DefaultPel_OfNoSize_StillDrawsTheLine()
    {
        using var image = RenderLine(null);

        var (startX, row) = NaplpsUtils.ConvertNormalizedToScreenF(Frame, Start.X, Start.Y);
        var (endX, _) = NaplpsUtils.ConvertNormalizedToScreenF(Frame, End.X, End.Y);
        int lit = 0;

        for (int x = (int)startX + 2; x < (int)endX - 2; x++)
        {
            if (IsLit(image, x, row) || IsLit(image, x, row - 1) || IsLit(image, x, row + 1))
            {
                lit++;
            }
        }

        Assert.AreEqual((int)endX - 2 - ((int)startX + 2), lit, "every column of the line has a lit pixel");
        Assert.IsFalse(IsLit(image, (startX + endX) / 2, row - 4), "and it is no thicker than a hairline");
    }

    [TestMethod]
    public void DefaultPel_IsZeroByZero()
    {
        var format = Decode(NaplpsCommandBuilder.BuildPointSetAbsolute(0.5f, 0.5f));

        Assert.AreEqual(Vector2.Zero, format.State.LogicalPel);
    }

    // ---- the DOMAIN operand ----------------------------------------------------------------

    /// <summary>"The new length of the multi-value operands, as set in byte 1, applies to the
    /// multi-value logical pel size operand of that DOMAIN command."</summary>
    [TestMethod]
    [DataRow((byte)2, 1f / 32f)]
    [DataRow((byte)3, 5f / 256f)]
    [DataRow((byte)4, 9f / 2048f)]
    public void PelOperand_IsReadAtTheWidthItsOwnDomainSets(byte multiByteValue, float size)
    {
        var format = Decode(NaplpsCommandBuilder.BuildDomain(1, multiByteValue, 2, new Vector3(size, size, 0)));

        Assert.AreEqual(multiByteValue, format.State.MultiByteValue);
        Assert.AreEqual(size, format.State.LogicalPel.X, 1e-6f);
        Assert.AreEqual(size, format.State.LogicalPel.Y, 1e-6f);
    }

    /// <summary>"If the logical pel size operand is omitted, the size of the logical pel shall
    /// not be changed."</summary>
    [TestMethod]
    public void DomainWithoutAPelOperand_LeavesThePelAsItWas()
    {
        var format = Decode(
            NaplpsCommandBuilder.BuildDomain(1, 3, 2, new Vector3(Pel, -Pel, 0)),
            NaplpsCommandBuilder.BuildDomain(1, 3, 2));

        Assert.AreEqual(Pel, format.State.LogicalPel.X, 1e-6f);
        Assert.AreEqual(-Pel, format.State.LogicalPel.Y, 1e-6f);
    }
}
