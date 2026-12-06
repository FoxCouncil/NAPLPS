// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Numerics;
using NAPLPS.Drawing;
using SixLabors.ImageSharp.PixelFormats;

namespace NAPLPSTests.Commands;

/// <summary>
/// The size of the logical pel on a Prodigy screen. Measured on the Microstar MVDI decoder the
/// Prodigy client drew with (its stand-alone viewer, 640 by 480), on solid lines and points
/// with pels of 1 to 7 in 256, each at twelve consecutive heights:
///
///   pel, in 1/256      1   2   3   4   5   6   7
///   pixels wide        3   5   8  10  13  15  18
///   rows high          2   5   7  10  12  14  17
///
/// The width is the pel at the horizontal scale, 2.5 pixels for 1/256. The height is the pel
/// at the vertical scale, 2.4 rows for 1/256. Both are rounded to the nearest whole, and the
/// size does not depend on where the pel is drawn.
/// </summary>
[TestClass]
public class ProdigyLogicalPelTests
{
    private static readonly SixLabors.ImageSharp.Size Frame = new(640, 480);

    private const float U = 1f / 256f;

    private static void Emit(List<byte> bytes, (byte opcode, NaplpsOperands operands) command)
    {
        bytes.Add(command.opcode);

        for (var i = 0; i < command.operands.Count; i++)
        {
            bytes.Add(command.operands[i]);
        }
    }

    private static SixLabors.ImageSharp.Image<Rgba32> Render(int pel, Action<List<byte>> draw)
    {
        var bytes = new List<byte>();

        Emit(bytes, NaplpsCommandBuilder.BuildDomain(1, 3, 2, new Vector3(U, U, 0)));
        Emit(bytes, (0xBE, NaplpsEncoder.EncodeSelectColorForeground(7)));
        Emit(bytes, NaplpsCommandBuilder.BuildDomain(1, 3, 2, new Vector3(pel * U, pel * U, 0)));
        draw(bytes);

        var format = NaplpsFormat.FromBytes([.. bytes]);

        Assert.AreEqual(NaplpsSystemType.Prodigy, format.SystemType);

        using var context = new DrawContext(format, Frame);
        context.Render();

        return context.Image.Clone();
    }

    /// <summary>Width and height of everything that is lit.</summary>
    private static (int Width, int Height) Extent(SixLabors.ImageSharp.Image<Rgba32> image)
    {
        int left = int.MaxValue, right = -1, top = int.MaxValue, bottom = -1;

        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                var pixel = image[x, y];

                if (pixel.R > 40 || pixel.G > 40 || pixel.B > 40)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }
        }

        return (right - left + 1, bottom - top + 1);
    }

    [TestMethod]
    [DataRow(1, 3, 2)]
    [DataRow(2, 5, 5)]
    [DataRow(3, 8, 7)]
    [DataRow(4, 10, 10)]
    [DataRow(5, 13, 12)]
    [DataRow(6, 15, 14)]
    [DataRow(7, 18, 17)]
    public void APoint_IsThePel(int pel, int pixelsWide, int rowsHigh)
    {
        using var image = Render(pel, bytes => Emit(bytes, NaplpsCommandBuilder.BuildPointAbsolute(190 * U, 100 * U)));

        Assert.AreEqual((pixelsWide, rowsHigh), Extent(image));
    }

    /// <summary>A level line 40/256 long: 100 pixels of travel, and the pel at its end.</summary>
    [TestMethod]
    [DataRow(1, 3, 2)]
    [DataRow(2, 5, 5)]
    [DataRow(3, 8, 7)]
    [DataRow(4, 10, 10)]
    [DataRow(5, 13, 12)]
    [DataRow(6, 15, 14)]
    [DataRow(7, 18, 17)]
    public void ALevelLine_IsAsHighAsThePel(int pel, int pixelsWide, int rowsHigh)
    {
        using var image = Render(pel, bytes =>
        {
            Emit(bytes, NaplpsCommandBuilder.BuildPointSetAbsolute(16 * U, 100 * U));
            Emit(bytes, NaplpsCommandBuilder.BuildLineAbsolute(56 * U, 100 * U));
        });

        Assert.AreEqual((100 + pixelsWide, rowsHigh), Extent(image));
    }

    /// <summary>The height does not depend on where the line is: twelve consecutive heights.</summary>
    [TestMethod]
    [DataRow(1, 2)]
    [DataRow(3, 7)]
    public void TheHeight_IsTheSameAtEveryPosition(int pel, int rowsHigh)
    {
        for (int y = 60; y < 72; y++)
        {
            using var image = Render(pel, bytes =>
            {
                Emit(bytes, NaplpsCommandBuilder.BuildPointSetAbsolute(16 * U, y * U));
                Emit(bytes, NaplpsCommandBuilder.BuildLineAbsolute(24 * U, y * U));
            });

            Assert.AreEqual(rowsHigh, Extent(image).Height, $"at y = {y}/256");
        }
    }
}
