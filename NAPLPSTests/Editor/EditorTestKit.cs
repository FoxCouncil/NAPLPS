// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Numerics;
using NAPLPS.Drawing;
using SixLabors.ImageSharp.PixelFormats;
using Telidraw.Editor;

namespace NAPLPSTests.Editor;

/// <summary>
/// Shared plumbing for editor tests: drive a tool the way the view does, commit its output the
/// way the view model does, then decode and render it with the real pipeline. A tool is only
/// right when the library's own decoder and renderer agree with what the user dragged.
/// </summary>
internal static class EditorTestKit
{
    public static readonly SixLabors.ImageSharp.Size Canvas = new(1024, 768);

    /// <summary>One coordinate step at the default 3-byte operand width.</summary>
    public const float Step = 1f / 256f;

    /// <summary>Smallest coordinate step an operand of <paramref name="multiByteValue"/> bytes carries.</summary>
    public static float Resolution(int multiByteValue) => 1f / (1 << (multiByteValue * 3 - 1));

    /// <summary>The decoration the view model adds on commit: SELECT COLOR, plus TEXTURE for fills.</summary>
    public static AddCommandsAction Commit(NaplpsFormat format, List<(byte opcode, NaplpsOperands operands)> commands, bool filled = false, byte foreground = 7, byte background = 0)
    {
        var all = new List<(byte opcode, NaplpsOperands operands)>(commands);
        all.Insert(0, NaplpsCommandBuilder.BuildSelectColor(foreground, background));

        if (filled)
        {
            all.Insert(0, NaplpsCommandBuilder.BuildTexture(0, false, 0, new Vector3(1 / 40f, 1 / 40f, 0), format.State.MultiByteValue));
        }

        var action = new AddCommandsAction(StreamCoding.ForAppend(format, all));
        action.Execute(format);

        // As the undo manager does after an append that had to close an open definition.
        if (action.ClosedDefinition)
        {
            format.Reparse();
        }

        return action;
    }

    /// <summary>Give the tool the context the view model gives it before a gesture.</summary>
    public static T For<T>(this T tool, NaplpsFormat format) where T : EditorToolBase
    {
        tool.MultiByteValue = format.State.MultiByteValue;

        if (tool is global::Telidraw.Editor.Tools.IncrementalPointTool raster)
        {
            raster.SingleByteValue = format.State.SingleByteValue;
            raster.Dimensionality = format.State.Dimensionality;
            raster.RestoreLogicalPel = format.State.LogicalPel;
        }

        return tool;
    }

    /// <summary>Press at the first point, move through evenly spaced points, release at the last.</summary>
    public static List<(byte opcode, NaplpsOperands operands)> Drag(EditorToolBase tool, float x0, float y0, float x1, float y1, int steps = 20)
    {
        tool.OnPointerPressed(x0, y0, false);

        for (int k = 1; k <= steps; k++)
        {
            tool.OnPointerMoved(x0 + (x1 - x0) * k / steps, y0 + (y1 - y0) * k / steps);
        }

        return tool.OnPointerReleased(x1, y1);
    }

    /// <summary>Press, follow the given path, release at its last point.</summary>
    public static List<(byte opcode, NaplpsOperands operands)> Trace(EditorToolBase tool, IReadOnlyList<(float X, float Y)> path)
    {
        tool.OnPointerPressed(path[0].X, path[0].Y, false);

        for (int i = 1; i < path.Count; i++)
        {
            tool.OnPointerMoved(path[i].X, path[i].Y);
        }

        return tool.OnPointerReleased(path[^1].X, path[^1].Y);
    }

    public static List<(float X, float Y)> Circle(float centreX, float centreY, float radius, int samples = 240)
    {
        var path = new List<(float X, float Y)>(samples + 1);

        for (int i = 0; i <= samples; i++)
        {
            double angle = i / (double)samples * Math.PI * 2;
            path.Add((centreX + radius * (float)Math.Cos(angle), centreY + radius * (float)Math.Sin(angle)));
        }

        return path;
    }

    /// <summary>What a save followed by a load gives back.</summary>
    public static NaplpsFormat SaveAndReload(NaplpsFormat format) => NaplpsFormat.FromBytes(format.ToBytes());

    public static SixLabors.ImageSharp.Image<Rgba32> Render(NaplpsFormat format, Func<NaplpsSequence, bool>? filter = null)
    {
        using var context = new DrawContext(format, Canvas) { CommandFilter = filter };
        context.Render();
        return context.Image.Clone();
    }

    /// <summary>The color drawn at a point given in NAPLPS normalized coordinates.</summary>
    public static Rgba32 ColorAt(SixLabors.ImageSharp.Image<Rgba32> image, float x, float y)
    {
        var (fx, fy) = NaplpsUtils.ConvertNormalizedToScreenF(new SixLabors.ImageSharp.Size(image.Width, image.Height), x, y);
        return image[Math.Clamp((int)fx, 0, image.Width - 1), Math.Clamp((int)fy, 0, image.Height - 1)];
    }

    private static bool IsLit(Rgba32 pixel) => pixel.R > 40 || pixel.G > 40 || pixel.B > 40;

    /// <summary>Bounding box of everything drawn, in NAPLPS normalized coordinates, through the
    /// library's own pixel mapping (which scales Y by the display ratio, not by 0.75).</summary>
    public static (float Left, float Bottom, float Right, float Top, int Pixels) LitBounds(SixLabors.ImageSharp.Image<Rgba32> image)
    {
        int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1, count = 0;

        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                if (IsLit(image[x, y]))
                {
                    count++;
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);
                }
            }
        }

        if (count == 0)
        {
            return (0, 0, 0, 0, 0);
        }

        var size = new SixLabors.ImageSharp.Size(image.Width, image.Height);
        var (left, top) = NaplpsUtils.ConvertScreenToNormalizedF(size, minX, minY);
        var (right, bottom) = NaplpsUtils.ConvertScreenToNormalizedF(size, maxX + 1, maxY + 1);

        return (left, bottom, right, top, count);
    }

    public static bool LitNear(SixLabors.ImageSharp.Image<Rgba32> image, float x, float y, int radiusPixels = 3)
    {
        var (fx, fy) = NaplpsUtils.ConvertNormalizedToScreenF(new SixLabors.ImageSharp.Size(image.Width, image.Height), x, y);
        int px = (int)fx, py = (int)fy;

        for (int row = Math.Max(0, py - radiusPixels); row <= Math.Min(image.Height - 1, py + radiusPixels); row++)
        {
            for (int column = Math.Max(0, px - radiusPixels); column <= Math.Min(image.Width - 1, px + radiusPixels); column++)
            {
                if (IsLit(image[column, row]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static int Differences(SixLabors.ImageSharp.Image<Rgba32> a, SixLabors.ImageSharp.Image<Rgba32> b)
    {
        int count = 0;

        for (int y = 0; y < a.Height; y++)
        {
            for (int x = 0; x < a.Width; x++)
            {
                if (a[x, y] != b[x, y])
                {
                    count++;
                }
            }
        }

        return count;
    }
}
