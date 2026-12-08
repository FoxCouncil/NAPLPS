// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Buffers;
using SixLabors.ImageSharp.Drawing.Processing;

namespace NAPLPS.Drawing;

/// <summary>
/// A solid brush for path drawing that gives the pixels of ImageSharp's <see cref="SolidBrush"/>
/// and does not blend the pixels that a path does not cover.
///
/// ImageSharp fills a path one row at a time, and gives the brush the whole row of the bounds of
/// the path with a coverage value for each pixel. Its solid brush then blends every pixel of that
/// row: it converts the row to floating point, mixes, and converts back, also where the coverage
/// is zero. For the outline of a large rectangle nearly all of each row has no coverage, so the
/// outline cost as much as a blended fill of the whole rectangle.
///
/// With a hard edge the coverage of a pixel is exactly 0 or exactly 1. For an opaque colour with
/// the normal blending, coverage 1 gives the colour itself and coverage 0 gives the pixel that
/// was there. This brush writes those results directly. Every other case goes to the blender of
/// the library, as the solid brush does: smooth edges, other blending, and a pixel with coverage
/// 0 that is neither opaque nor empty (the blend changes such a pixel in its last bits).
/// </summary>
internal sealed class SparseSolidBrush : Brush
{
    public SparseSolidBrush(ISColor color)
    {
        Color = color;
    }

    public ISColor Color { get; }

    public override bool Equals(Brush? other)
    {
        return other is SparseSolidBrush brush && brush.Color.Equals(Color);
    }

    public override int GetHashCode()
    {
        return Color.GetHashCode();
    }

    public override BrushApplicator<TPixel> CreateApplicator<TPixel>(Configuration configuration, GraphicsOptions options, ImageFrame<TPixel> source, RectangleF region)
    {
        // The direct write is exact for the pixel format of the renderer, a hard edge, an opaque
        // colour and the normal blend. Every other case gets the solid brush of the library itself.
        if (typeof(TPixel) == typeof(Rgba32)
            && !options.Antialias
            && options.BlendPercentage == 1F
            && options.ColorBlendingMode == PixelColorBlendingMode.Normal
            && options.AlphaCompositionMode == PixelAlphaCompositionMode.SrcOver
            && Color.ToPixel<Rgba32>().A == 255)
        {
            return (BrushApplicator<TPixel>)(object)new DirectApplicator(configuration, options, (ImageFrame<Rgba32>)(object)source, Color.ToPixel<Rgba32>());
        }

        return new SolidBrush(Color).CreateApplicator(configuration, options, source, region);
    }

    /// <summary>
    /// The applicator for Rgba32. It is not generic, so a compiler that works ahead of time makes
    /// it as it stands: a generic applicator ran in a slow shared form of the code on iOS.
    /// </summary>
    private sealed class DirectApplicator : BrushApplicator<Rgba32>
    {
        private readonly Configuration configuration;
        private readonly PixelBlender<Rgba32> blender;
        private readonly Rgba32 color;
        private Rgba32[]? colors;

        public DirectApplicator(Configuration configuration, GraphicsOptions options, ImageFrame<Rgba32> source, Rgba32 color)
            : base(configuration, options, source)
        {
            this.configuration = configuration;
            this.blender = PixelOperations<Rgba32>.Instance.GetPixelBlender(options);
            this.color = color;
        }

        public override void Apply(Span<float> scanline, int x, int y)
        {
            Span<Rgba32> pixels = Target.PixelBuffer.DangerousGetRowSpan(y).Slice(x);

            // Constrain the spans to each other
            if (pixels.Length > scanline.Length)
            {
                pixels = pixels.Slice(0, scanline.Length);
            }
            else
            {
                scanline = scanline.Slice(0, pixels.Length);
            }

            int length = scanline.Length;
            int i = 0;

            while (i < length)
            {
                float amount = scanline[i];

                if (amount == 1F)
                {
                    int start = i;

                    do
                    {
                        i++;
                    }
                    while (i < length && scanline[i] == 1F);

                    pixels.Slice(start, i - start).Fill(color);
                }
                else if (amount == 0F && IsKept(pixels[i]))
                {
                    i++;
                }
                else
                {
                    int start = i;

                    do
                    {
                        i++;
                    }
                    while (i < length && scanline[i] != 1F && !(scanline[i] == 0F && IsKept(pixels[i])));

                    Blend(pixels.Slice(start, i - start), scanline.Slice(start, i - start));
                }
            }
        }

        /// <summary>True for a pixel that a blend with coverage 0 gives back as it is: opaque, or empty.</summary>
        private static bool IsKept(Rgba32 pixel)
        {
            return pixel.A == 255 || pixel.PackedValue == 0;
        }

        /// <summary>The blend of a row part, as the solid brush of the library does it.</summary>
        private void Blend(Span<Rgba32> destination, Span<float> scanline)
        {
            int length = destination.Length;

            if (colors == null || colors.Length < length)
            {
                if (colors != null)
                {
                    ArrayPool<Rgba32>.Shared.Return(colors);
                }

                colors = ArrayPool<Rgba32>.Shared.Rent(Math.Max(length, Target.Width));
                colors.AsSpan().Fill(color);
            }

            blender.Blend<Rgba32>(configuration, destination, destination, colors.AsSpan(0, length), scanline);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && colors != null)
            {
                ArrayPool<Rgba32>.Shared.Return(colors);
                colors = null;
            }

            base.Dispose(disposing);
        }
    }
}
