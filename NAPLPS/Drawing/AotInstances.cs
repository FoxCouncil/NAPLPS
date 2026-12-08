// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Runtime.CompilerServices;
using SixLabors.ImageSharp.Drawing;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.Drawing.Processing.Processors.Drawing;
using SixLabors.ImageSharp.Drawing.Processing.Processors.Text;

namespace NAPLPS.Drawing;

/// <summary>
/// Names the generic code of ImageSharp that the renderer runs with its one pixel format, Rgba32.
///
/// ImageSharp makes each of its drawing processors through a generic interface method, and each
/// brush makes its applicator through a generic abstract method. A compiler that works ahead of
/// time (iOS) cannot see which pixel format such a call gets at run time, so it compiles no code
/// for Rgba32 and the runtime uses a shared form of the code that serves any value type. That
/// form is slow. Measured on an iPad: every text and path processor ran in it, and the calls into
/// it were about a third of the time to draw a page of text.
///
/// The calls below are direct calls with Rgba32, which the compiler does see. It then makes the
/// Rgba32 code, and the runtime finds it. This method is never called: on a platform with a JIT
/// it changes nothing.
/// </summary>
internal static class AotInstances
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Name()
    {
        Configuration configuration = null!;
        Image<Rgba32> image = null!;
        ImageFrame<Rgba32> frame = null!;
        DrawingOptions drawing = null!;
        GraphicsOptions graphics = null!;
        Brush brush = null!;
        Pen pen = null!;
        IPath path = null!;

        new FillProcessor(drawing, brush).CreatePixelSpecificProcessor(configuration, image, default);
        new FillPathProcessor(drawing, brush, path).CreatePixelSpecificProcessor(configuration, image, default);
        new DrawPathProcessor(drawing, pen, path).CreatePixelSpecificProcessor(configuration, image, default);
        new DrawTextProcessor(drawing, null!, null!, brush, pen).CreatePixelSpecificProcessor(configuration, image, default);

        new SolidBrush(default).CreateApplicator(configuration, graphics, frame, default);
        new PatternBrush(default, default, null!).CreateApplicator(configuration, graphics, frame, default);
        new SparseSolidBrush(default).CreateApplicator(configuration, graphics, frame, default);
    }
}
