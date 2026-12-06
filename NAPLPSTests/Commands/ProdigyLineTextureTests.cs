// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Numerics;
using NAPLPS.Drawing;
using SixLabors.ImageSharp.PixelFormats;

namespace NAPLPSTests.Commands;

/// <summary>
/// Line textures as the Prodigy client drew them. The client did not rasterize NAPLPS itself:
/// it loaded the Microstar MVDI decoder with the screen driver DRIVER.SCR. The numbers below
/// were measured on that decoder's stand-alone viewer (MVDI.COM, MVDI.PLP, VGA640.SCR, which
/// is the same file as DRIVER.SCR, and PBO.EXE) at 640x480, by counting pixels in its frame:
///
/// - dotted is 1 pel on, 1 off; dashed is 3 on, 3 off; dot-dash is 1 on, 1 off, 3 on, 1 off;
/// - with a pel of zero size every line is solid; with a pel of zero width only vertical
///   lines keep their pattern, with one of zero height only level lines do;
/// - every line between two points starts the pattern again, and both its ends are plotted;
/// - the pattern runs from the lower end of the line to the upper end, whichever way the
///   line was given; a level line keeps its direction.
///
/// All of it agrees with X3.110 5.3.2.4.2. A pel of 4/256 is used throughout: it is 10 pixels
/// wide and 10 rows high in that frame.
/// </summary>
[TestClass]
public class ProdigyLineTextureTests
{
    private static readonly SixLabors.ImageSharp.Size Frame = new(640, 480);

    private const float U = 1f / 256f;

    private const byte Dotted = 1;
    private const byte Dashed = 2;
    private const byte DottedDashed = 3;

    private static void Emit(List<byte> bytes, (byte opcode, NaplpsOperands operands) command)
    {
        bytes.Add(command.opcode);

        for (var i = 0; i < command.operands.Count; i++)
        {
            bytes.Add(command.operands[i]);
        }
    }

    /// <summary>A Prodigy page: it opens with DOMAIN as every Prodigy page does, selects
    /// white, sets the pel and the line texture, then draws what the test adds.</summary>
    private static SixLabors.ImageSharp.Image<Rgba32> Render(byte texture, Vector2 pel, Action<List<byte>> draw)
    {
        var bytes = new List<byte>();

        Emit(bytes, NaplpsCommandBuilder.BuildDomain(1, 3, 2, new Vector3(U, U, 0)));
        Emit(bytes, (0xBE, NaplpsEncoder.EncodeSelectColorForeground(7)));
        Emit(bytes, NaplpsCommandBuilder.BuildDomain(1, 3, 2, new Vector3(pel.X * U, pel.Y * U, 0)));
        Emit(bytes, NaplpsCommandBuilder.BuildTexture(texture, false, 0));
        draw(bytes);

        var format = NaplpsFormat.FromBytes([.. bytes]);

        Assert.AreEqual(NaplpsSystemType.Prodigy, format.SystemType);

        using var context = new DrawContext(format, Frame);

        Assert.IsTrue(context.AuthenticGeometry);

        context.Render();

        return context.Image.Clone();
    }

    private static void Line(List<byte> bytes, int x0, int y0, int x1, int y1)
    {
        Emit(bytes, NaplpsCommandBuilder.BuildPointSetAbsolute(x0 * U, y0 * U));
        Emit(bytes, NaplpsCommandBuilder.BuildLineAbsolute(x1 * U, y1 * U));
    }

    private static readonly Vector2 Pen4 = new(4, 4);

    // Device pixels of a point given in 1/256: 2.5 pixels and 2.4 rows per unit.
    private static int Column(int x) => (int)MathF.Round(x * 2.5f);

    private static int Row(int y) => 480 - (int)MathF.Round(y * 2.4f);

    private static bool IsLit(Rgba32 pixel) => pixel.R > 40 || pixel.G > 40 || pixel.B > 40;

    private static string Runs(IEnumerable<bool> flags)
    {
        var runs = new List<(bool Lit, int Length)>();

        foreach (var lit in flags)
        {
            if (runs.Count > 0 && runs[^1].Lit == lit)
            {
                runs[^1] = (lit, runs[^1].Length + 1);
            }
            else
            {
                runs.Add((lit, 1));
            }
        }

        // Without the dark run before the stroke and the one after it.
        if (runs.Count > 0 && !runs[0].Lit)
        {
            runs.RemoveAt(0);
        }

        if (runs.Count > 0 && !runs[^1].Lit)
        {
            runs.RemoveAt(runs.Count - 1);
        }

        return string.Join(" ", runs.Select(r => (r.Lit ? "on" : "off") + r.Length));
    }

    /// <summary>Runs from left to right along the row through the middle of a level stroke at y.</summary>
    private static string Across(SixLabors.ImageSharp.Image<Rgba32> image, int y, int x0, int x1)
    {
        int row = Row(y) - 5;

        return Runs(Enumerable.Range(Column(x0) - 4, Column(x1) - Column(x0) + 24).Select(x => IsLit(image[x, row])));
    }

    /// <summary>Runs from the bottom up along the column through the middle of an upright stroke at x.</summary>
    private static string Upward(SixLabors.ImageSharp.Image<Rgba32> image, int x, int y0, int y1)
    {
        int column = Column(x) + 5;
        int bottom = Row(Math.Min(y0, y1)) + 3;
        int top = Row(Math.Max(y0, y1)) - 14;

        return Runs(Enumerable.Range(0, bottom - top + 1).Select(i => IsLit(image[column, bottom - i])));
    }

    // ---- the patterns ----------------------------------------------------------------------

    [TestMethod]
    public void Dotted_IsOnePelOn_OnePelOff()
    {
        using var image = Render(Dotted, Pen4, bytes => Line(bytes, 32, 166, 224, 166));

        StringAssert.StartsWith(Across(image, 166, 32, 224), "on10 off10 on10 off10 on10 off10");
    }

    /// <summary>Measured: "on30 off30 on30 off30". The library drew "on30 off10" before.</summary>
    [TestMethod]
    public void Dashed_IsThreePelsOn_ThreePelsOff()
    {
        using var image = Render(Dashed, Pen4, bytes => Line(bytes, 32, 156, 224, 156));

        StringAssert.StartsWith(Across(image, 156, 32, 224), "on30 off30 on30 off30 on30 off30");
    }

    [TestMethod]
    public void DottedDashed_IsADot_AGap_ADash_AGap()
    {
        using var image = Render(DottedDashed, Pen4, bytes => Line(bytes, 32, 146, 224, 146));

        StringAssert.StartsWith(Across(image, 146, 32, 224), "on10 off10 on30 off10 on10 off10 on30 off10");
    }

    // ---- a pel with a side of zero ---------------------------------------------------------

    /// <summary>Measured: one run of 481 pixels for each of the three textures.</summary>
    [TestMethod]
    [DataRow(Dotted)]
    [DataRow(Dashed)]
    [DataRow(DottedDashed)]
    public void PelOfNoSize_DrawsASolidLine(byte texture)
    {
        using var image = Render(texture, Vector2.Zero, bytes => Line(bytes, 32, 80, 224, 80));

        int row = Row(80);
        var best = Enumerable.Range(row - 2, 4).Select(r => Runs(Enumerable.Range(76, 492).Select(x => IsLit(image[x, r])))).OrderByDescending(r => r.Length).First();

        Assert.AreEqual("on481", best);
    }

    [TestMethod]
    public void PelOfNoWidth_LevelLineIsSolid_UprightLineKeepsItsDots()
    {
        var pel = new Vector2(0, 4);

        using var level = Render(Dotted, pel, bytes => Line(bytes, 196, 52, 246, 52));
        using var upright = Render(Dotted, pel, bytes => Line(bytes, 200, 8, 200, 32));

        Assert.AreEqual("on126", Runs(Enumerable.Range(480, 150).Select(x => IsLit(level[x, Row(52) - 5]))));
        StringAssert.StartsWith(Runs(Enumerable.Range(0, 80).Select(i => IsLit(upright[Column(200), Row(8) + 2 - i]))), "on10 off10 on10 off10");
    }

    [TestMethod]
    public void PelOfNoHeight_LevelLineKeepsItsDots_UprightLineIsSolid()
    {
        var pel = new Vector2(4, 0);

        using var level = Render(Dotted, pel, bytes => Line(bytes, 196, 42, 246, 42));
        using var upright = Render(Dotted, pel, bytes => Line(bytes, 230, 8, 230, 32));

        var across = Enumerable.Range(Row(42) - 2, 4).Select(r => Runs(Enumerable.Range(480, 150).Select(x => IsLit(level[x, r])))).OrderByDescending(r => r.Length).First();

        StringAssert.StartsWith(across, "on10 off10 on10 off10");
        Assert.AreEqual(1, Runs(Enumerable.Range(0, 80).Select(i => IsLit(upright[Column(230) + 5, Row(8) + 2 - i]))).Split(' ').Length, "the upright line has no gap");
    }

    // ---- ends, corners and direction -------------------------------------------------------

    /// <summary>A dotted line 5 pels long. Measured: "on10 off10 on10 off10 on20": the dot of
    /// the pattern at pel 4 and the end point at pel 5 touch.</summary>
    [TestMethod]
    public void TheEndPointIsPlotted_WhereThePatternIsOff()
    {
        using var image = Render(Dotted, Pen4, bytes => Line(bytes, 32, 48, 52, 48));

        Assert.AreEqual("on10 off10 on10 off10 on20", Across(image, 48, 32, 52));
    }

    /// <summary>A dashed line 5 pels long. Measured: "on30 off20 on10".</summary>
    [TestMethod]
    public void TheEndPointIsPlotted_AfterADash()
    {
        using var image = Render(Dashed, Pen4, bytes => Line(bytes, 32, 38, 52, 38));

        Assert.AreEqual("on30 off20 on10", Across(image, 38, 32, 52));
    }

    /// <summary>
    /// Dotted strokes 5.5 pels long. The half pel left over shows where the pattern began.
    /// Measured: a level stroke begins it at its first point, to the east and to the west
    /// alike; an upright stroke begins it at the bottom, drawn upward or downward.
    /// </summary>
    [TestMethod]
    public void ThePatternStartsAtTheLowerEnd_AndALevelLineKeepsItsDirection()
    {
        using var east = Render(Dotted, Pen4, bytes => Line(bytes, 20, 170, 42, 170));
        using var west = Render(Dotted, Pen4, bytes => Line(bytes, 102, 170, 80, 170));
        using var north = Render(Dotted, Pen4, bytes => Line(bytes, 150, 150, 150, 172));
        using var south = Render(Dotted, Pen4, bytes => Line(bytes, 200, 172, 200, 150));

        Assert.AreEqual("on10 off10 on10 off10 on10 off5 on10", Across(east, 170, 20, 42), "east: from the left end");
        Assert.AreEqual("on10 off5 on10 off10 on10 off10 on10", Across(west, 170, 80, 102), "west: from the right end");
        Assert.AreEqual(Upward(north, 150, 150, 172), Upward(south, 200, 150, 172), "an upright stroke is the same drawn either way");
        StringAssert.StartsWith(Upward(north, 150, 150, 172), "on10 off10 on10 off10 on10 off");
    }

    /// <summary>A line through three points, 21, 7 and 21 pels. Measured on the last part:
    /// it starts with a dot on the corner and ends "on20": the pattern began again there.</summary>
    [TestMethod]
    public void EveryPartOfAMultiPointLine_StartsThePatternAgain()
    {
        using var image = Render(Dotted, Pen4, bytes =>
        {
            Emit(bytes, NaplpsCommandBuilder.BuildPointSetAbsolute(16 * U, 190 * U));
            Emit(bytes, NaplpsCommandBuilder.BuildLineAbsolute([new Vector3(100 * U, 190 * U, 0), new Vector3(100 * U, 162 * U, 0), new Vector3(184 * U, 162 * U, 0)]));
        });

        var first = Across(image, 190, 16, 100);
        var last = Across(image, 162, 100, 184);

        StringAssert.StartsWith(first, "on10 off10 on10 off10");
        StringAssert.EndsWith(first, "off10 on20");
        StringAssert.StartsWith(last, "on10 off10 on10 off10");
        StringAssert.EndsWith(last, "off10 on20");
    }

    /// <summary>LINE SET, two lines of 12.5 pels. Measured: each is "on10 off10 ... on15".</summary>
    [TestMethod]
    public void EveryLineOfALineSet_StartsThePatternAgain()
    {
        using var image = Render(Dotted, Pen4, bytes => Emit(bytes, NaplpsCommandBuilder.BuildLineSetAbsolute(
        [
            new Vector3(196 * U, 190 * U, 0), new Vector3(246 * U, 190 * U, 0),
            new Vector3(196 * U, 176 * U, 0), new Vector3(246 * U, 176 * U, 0),
        ])));

        const string measured = "on10 off10 on10 off10 on10 off10 on10 off10 on10 off10 on10 off10 on15";

        Assert.AreEqual(measured, Across(image, 190, 196, 246));
        Assert.AreEqual(measured, Across(image, 176, 196, 246));
    }
}
