// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Numerics;
using NAPLPS.Drawing;
using SixLabors.ImageSharp.PixelFormats;

namespace NAPLPSTests.Commands;

/// <summary>
/// X3.110 5.3.2.4.2 (page 44, Figure 20, Table 12), for plain NAPLPS streams:
///
/// - The line texture "determines the style of lines and outlines drawn with the LINE, ARC,
///   RECTANGLE, POLYGON, and INCREMENTAL LINE PDIs".
/// - "The size of the dot is set equal to the size of the logical pel", and the inter-dot
///   spacing is one logical pel.
/// - "The width (length) of the dash and the inter-dash spacing are equal to three times the
///   width of the logical pel."
/// - "The inter-dot-dash spacing is equivalent to the inter-dot spacing."
/// - "All end points of lines and arcs and all vertices of incremental lines (with the draw
///   flag on) ... must be plotted regardless of the line texture used."
/// - "If logical pel size dx = 0, all nonvertical lines are solid. If logical pel size
///   dy = 0, all nonhorizontal lines are solid."
///
/// These streams are not Prodigy, so they are drawn by the renderer's default geometry. The
/// Prodigy geometry is fitted to that service's own rasterizer and is not tested here.
/// </summary>
[TestClass]
public class LineTextureRenderTests
{
    private static readonly SixLabors.ImageSharp.Size Frame = new(1024, 768);

    // 4/256 of the unit screen: 16 pixels on a 1024-wide frame.
    private const float Pel = 4f / 256f;
    private const int PelPixels = 16;

    private const byte Solid = 0;
    private const byte Dotted = 1;
    private const byte Dashed = 2;
    private const byte DottedDashed = 3;

    public enum Shape
    {
        Line,
        LineSet,
        IncrementalLine
    }

    private static void Emit(List<byte> bytes, (byte opcode, NaplpsOperands operands) command)
    {
        bytes.Add(command.opcode);

        for (var i = 0; i < command.operands.Count; i++)
        {
            bytes.Add(command.operands[i]);
        }
    }

    /// <summary>
    /// One stroke from <paramref name="from"/> to <paramref name="to"/> under a line texture
    /// and a logical pel. An incremental line gets there in steps two pels long.
    /// </summary>
    private static SixLabors.ImageSharp.Image<Rgba32> Render(byte lineTexture, Shape shape, Vector2 pel, Vector2 from, Vector2 to)
    {
        var bytes = new List<byte>();

        // SELECT COLOR first: a stream that opens with DOMAIN (A1 C8) is read as Prodigy.
        Emit(bytes, (0xBE, NaplpsEncoder.EncodeSelectColorForeground(7)));
        Emit(bytes, NaplpsCommandBuilder.BuildDomain(1, 3, 2, new Vector3(pel.X, pel.Y, 0)));
        Emit(bytes, NaplpsCommandBuilder.BuildTexture(lineTexture, false, 0));

        switch (shape)
        {
            case Shape.Line:
            {
                Emit(bytes, NaplpsCommandBuilder.BuildPointSetAbsolute(from.X, from.Y));
                Emit(bytes, NaplpsCommandBuilder.BuildLineAbsolute(to.X, to.Y));
            }
            break;

            case Shape.LineSet:
            {
                Emit(bytes, NaplpsCommandBuilder.BuildLineSetAbsolute([new Vector3(from.X, from.Y, 0), new Vector3(to.X, to.Y, 0)]));
            }
            break;

            case Shape.IncrementalLine:
            {
                // Steps of two pels along the stroke: 01 steps in x, 10 steps in y.
                bool horizontal = from.Y == to.Y;
                int steps = (int)MathF.Round((horizontal ? to.X - from.X : to.Y - from.Y) / (2 * Pel));

                Emit(bytes, NaplpsCommandBuilder.BuildPointSetAbsolute(from.X, from.Y));
                Emit(bytes, NaplpsCommandBuilder.BuildIncrementalLine(2 * Pel, 2 * Pel, [.. Enumerable.Repeat((byte)(horizontal ? 0b01 : 0b10), steps)]));
            }
            break;
        }

        var format = NaplpsFormat.FromBytes([.. bytes]);

        Assert.AreNotEqual(NaplpsSystemType.Prodigy, format.SystemType, "the stream must be drawn as plain NAPLPS");

        using var context = new DrawContext(format, Frame);

        Assert.IsFalse(context.AuthenticGeometry, "plain NAPLPS uses the default geometry");

        context.Render();

        return context.Image.Clone();
    }

    private static readonly Vector2 SquarePel = new(Pel, Pel);

    // A horizontal stroke 38 pels long and a vertical one 24 pels long.
    private static readonly Vector2 Left = new(0.20f, 0.40f);
    private static readonly Vector2 Right = new(0.20f + 38 * Pel, 0.40f);
    private static readonly Vector2 Bottom = new(0.50f, 0.20f);
    private static readonly Vector2 Top = new(0.50f, 0.20f + 24 * Pel);

    private static bool IsLit(Rgba32 pixel) => pixel.R > 40 || pixel.G > 40 || pixel.B > 40;

    /// <summary>
    /// Lit and dark runs, in pixels, met while walking the stroke from one end to the other
    /// through the middle of the pel that draws it. The pel stands on the drawing point and
    /// reaches right and up. A pel of zero size leaves a hairline: one pixel either side of
    /// the path counts.
    /// </summary>
    private static List<(bool Lit, int Length)> Runs(SixLabors.ImageSharp.Image<Rgba32> image, Vector2 pel, Vector2 from, Vector2 to)
    {
        var (x0, y0) = NaplpsUtils.ConvertNormalizedToScreenF(Frame, from.X, from.Y);
        var (x1, y1) = NaplpsUtils.ConvertNormalizedToScreenF(Frame, to.X, to.Y);

        int halfX = pel.X == 0 ? 0 : PelPixels / 2;
        int halfY = pel.Y == 0 ? 0 : PelPixels / 2;
        bool horizontal = MathF.Abs(x1 - x0) >= MathF.Abs(y1 - y0);
        int length = (int)MathF.Round(horizontal ? MathF.Abs(x1 - x0) : MathF.Abs(y1 - y0));
        var runs = new List<(bool Lit, int Length)>();

        // Stay inside the stroke: one pel in from each end.
        for (int i = PelPixels; i <= length - PelPixels; i++)
        {
            int x = (int)MathF.Round(x0) + (horizontal ? i : 0) + halfX;
            int y = (int)MathF.Round(y0) - (horizontal ? 0 : i) - halfY;
            bool lit = false;

            for (int spread = -1; spread <= 1 && !lit; spread++)
            {
                int sx = horizontal ? x : x + (halfX == 0 ? spread : 0);
                int sy = horizontal ? y + (halfY == 0 ? spread : 0) : y;

                lit = IsLit(image[sx, sy]);
            }

            if (runs.Count > 0 && runs[^1].Lit == lit)
            {
                runs[^1] = (lit, runs[^1].Length + 1);
            }
            else
            {
                runs.Add((lit, 1));
            }
        }

        return runs;
    }

    /// <summary>The run lengths in pels, without the cut-off runs at the two ends of the walk.</summary>
    private static string Pattern(SixLabors.ImageSharp.Image<Rgba32> image, Vector2 pel, Vector2 from, Vector2 to)
    {
        var runs = Runs(image, pel, from, to);
        var inner = runs.Count > 2 ? runs.GetRange(1, runs.Count - 2) : runs;

        return string.Join(" ", inner.Take(10).Select(r => (r.Lit ? "on" : "off") + (r.Length / (float)PelPixels).ToString("0.#")));
    }

    private static void AssertSolid(SixLabors.ImageSharp.Image<Rgba32> image, Vector2 pel, Vector2 from, Vector2 to, string what)
    {
        var runs = Runs(image, pel, from, to);

        Assert.IsTrue(runs.Count == 1 && runs[0].Lit, $"{what}: one lit run expected, found {string.Join(" ", runs.Take(8).Select(r => (r.Lit ? "on" : "off") + r.Length))}");
    }

    // ---- the three textures ----------------------------------------------------------------

    [TestMethod]
    [DataRow(Shape.Line)]
    [DataRow(Shape.LineSet)]
    [DataRow(Shape.IncrementalLine)]
    public void Solid_HasNoGap(Shape shape)
    {
        using var image = Render(Solid, shape, SquarePel, Left, Right);

        AssertSolid(image, SquarePel, Left, Right, "solid texture");
    }

    [TestMethod]
    [DataRow(Shape.Line)]
    [DataRow(Shape.LineSet)]
    public void Dotted_IsOnePelOn_OnePelOff(Shape shape)
    {
        using var image = Render(Dotted, shape, SquarePel, Left, Right);

        StringAssert.Contains(Pattern(image, SquarePel, Left, Right), "on1 off1 on1 off1 on1 off1");
    }

    [TestMethod]
    [DataRow(Shape.Line)]
    [DataRow(Shape.LineSet)]
    public void Dotted_VerticalStroke_IsOnePelOn_OnePelOff(Shape shape)
    {
        using var image = Render(Dotted, shape, SquarePel, Bottom, Top);

        StringAssert.Contains(Pattern(image, SquarePel, Bottom, Top), "on1 off1 on1 off1 on1 off1");
    }

    /// <summary>"The width (length) of the dash and the inter-dash spacing are equal to three
    /// times the width of the logical pel."</summary>
    [TestMethod]
    [DataRow(Shape.Line)]
    [DataRow(Shape.LineSet)]
    public void Dashed_IsThreePelsOn_ThreePelsOff(Shape shape)
    {
        using var image = Render(Dashed, shape, SquarePel, Left, Right);

        StringAssert.Contains(Pattern(image, SquarePel, Left, Right), "on3 off3 on3 off3 on3 off3");
    }

    /// <summary>"The inter-dot-dash spacing is equivalent to the inter-dot spacing."</summary>
    [TestMethod]
    [DataRow(Shape.Line)]
    [DataRow(Shape.LineSet)]
    public void DottedDashed_IsADot_AGap_ADash_AGap(Shape shape)
    {
        using var image = Render(DottedDashed, shape, SquarePel, Left, Right);

        StringAssert.Contains(Pattern(image, SquarePel, Left, Right), "on1 off1 on3 off1 on1 off1 on3 off1");
    }

    // ---- end points and vertices -----------------------------------------------------------

    /// <summary>
    /// "All end points of lines ... must be plotted regardless of the line texture used." The
    /// stroke is 5 pels long, so its end falls where the dotted pattern is off.
    /// </summary>
    [TestMethod]
    [DataRow(Shape.Line, Dotted)]
    [DataRow(Shape.LineSet, Dotted)]
    [DataRow(Shape.Line, Dashed)]
    [DataRow(Shape.LineSet, Dashed)]
    public void EndPoints_ArePlotted(Shape shape, byte texture)
    {
        var end = new Vector2(Left.X + 5 * Pel, Left.Y);

        using var image = Render(texture, shape, SquarePel, Left, end);

        var (startX, row) = NaplpsUtils.ConvertNormalizedToScreenF(Frame, Left.X, Left.Y);
        var (endX, _) = NaplpsUtils.ConvertNormalizedToScreenF(Frame, end.X, end.Y);
        int y = (int)MathF.Round(row) - PelPixels / 2;

        Assert.IsTrue(IsLit(image[(int)MathF.Round(startX) + PelPixels / 2, y]), "the start point is plotted");
        Assert.IsTrue(IsLit(image[(int)MathF.Round(endX) + PelPixels / 2, y]), "the end point is plotted");
    }

    /// <summary>
    /// 5.3.3.6.4: each step is a line of its own in the current line texture, and every vertex
    /// is plotted. With steps two pels long, a dotted incremental line is a dot on each vertex
    /// and a gap between them.
    /// </summary>
    [TestMethod]
    public void IncrementalLine_Dotted_IsADotOnEveryVertex()
    {
        using var image = Render(Dotted, Shape.IncrementalLine, SquarePel, Left, Right);

        StringAssert.Contains(Pattern(image, SquarePel, Left, Right), "on1 off1 on1 off1 on1 off1");

        var (first, row) = NaplpsUtils.ConvertNormalizedToScreenF(Frame, Left.X, Left.Y);

        for (int vertex = 0; vertex <= 19; vertex++)
        {
            int x = (int)MathF.Round(first) + vertex * 2 * PelPixels + PelPixels / 2;

            Assert.IsTrue(IsLit(image[x, (int)MathF.Round(row) - PelPixels / 2]), $"vertex {vertex} is plotted");
        }
    }

    /// <summary>Each step is two pels long and both its ends are plotted: a dash of three pels
    /// and its gap of three do not fit, so the stroke has no gap.</summary>
    [TestMethod]
    public void IncrementalLine_Dashed_WithStepsShorterThanADash_HasNoGap()
    {
        using var image = Render(Dashed, Shape.IncrementalLine, SquarePel, Left, Right);

        AssertSolid(image, SquarePel, Left, Right, "dashed incremental line, two-pel steps");
    }

    // ---- the note on a logical pel of zero size --------------------------------------------

    /// <summary>"If logical pel size dx = 0, all nonvertical lines are solid. If logical pel
    /// size dy = 0, all nonhorizontal lines are solid." With both zero, every line is solid.</summary>
    [TestMethod]
    [DataRow(Shape.Line, Dotted)]
    [DataRow(Shape.LineSet, Dotted)]
    [DataRow(Shape.IncrementalLine, Dotted)]
    [DataRow(Shape.Line, Dashed)]
    [DataRow(Shape.Line, DottedDashed)]
    public void ZeroLogicalPel_EveryLineIsSolid(Shape shape, byte texture)
    {
        var none = Vector2.Zero;

        using var across = Render(texture, shape, none, Left, Right);
        using var up = Render(texture, shape, none, Bottom, Top);

        AssertSolid(across, none, Left, Right, "horizontal stroke, pel 0 x 0");
        AssertSolid(up, none, Bottom, Top, "vertical stroke, pel 0 x 0");
    }

    [TestMethod]
    [DataRow(Shape.Line)]
    [DataRow(Shape.LineSet)]
    public void ZeroWidthPel_OnlyVerticalLinesAreTextured(Shape shape)
    {
        var pel = new Vector2(0, Pel);

        using var across = Render(Dotted, shape, pel, Left, Right);
        using var up = Render(Dotted, shape, pel, Bottom, Top);

        AssertSolid(across, pel, Left, Right, "horizontal stroke, pel of zero width");
        StringAssert.Contains(Pattern(up, pel, Bottom, Top), "on1 off1 on1 off1");
    }

    [TestMethod]
    [DataRow(Shape.Line)]
    [DataRow(Shape.LineSet)]
    public void ZeroHeightPel_OnlyHorizontalLinesAreTextured(Shape shape)
    {
        var pel = new Vector2(Pel, 0);

        using var across = Render(Dotted, shape, pel, Left, Right);
        using var up = Render(Dotted, shape, pel, Bottom, Top);

        StringAssert.Contains(Pattern(across, pel, Left, Right), "on1 off1 on1 off1");
        AssertSolid(up, pel, Bottom, Top, "vertical stroke, pel of zero height");
    }
}
