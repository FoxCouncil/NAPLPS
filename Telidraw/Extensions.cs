// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Buffers;
using System.Runtime.InteropServices;
using SixLabors.ImageSharp.Formats.Bmp;

namespace Telidraw;

public static class Extensions
{
    /// <summary>
    /// Copies the canvas into a screen bitmap, pixel for pixel. The alpha of the canvas is not used:
    /// the picture is opaque, as it was through the 24-bit BMP that this copy replaces. The BMP was
    /// written and read again for each command; on an iPad that took 15 ms for a 1024x768 canvas,
    /// which is longer than the 8.3 ms that one byte takes at 1200 baud.
    /// </summary>
    public static Bitmap ToBitmap(this DrawContext ctx)
    {
        // The browser target keeps the BMP path. The direct copy is not yet verified on that target.
        if (OperatingSystem.IsBrowser())
        {
            using var memoryStream = new MemoryStream();

            ctx.Image.Save(memoryStream, new BmpEncoder());

            memoryStream.Position = 0;

            return new Bitmap(memoryStream);
        }

        var image = ctx.Image;
        int width = image.Width;
        int height = image.Height;
        int stride = width * 4;

        var bitmap = new WriteableBitmap(new Avalonia.PixelSize(width, height), new Avalonia.Vector(96, 96), Avalonia.Platform.PixelFormats.Rgba8888, Avalonia.Platform.AlphaFormat.Opaque);

        // One row at a time, through a buffer of one row: no second copy of the whole canvas.
        byte[] row = ArrayPool<byte>.Shared.Rent(stride);

        try
        {
            var pixels = image.Frames.RootFrame.PixelBuffer;

            using var frame = bitmap.Lock();

            for (int y = 0; y < height; y++)
            {
                MemoryMarshal.AsBytes(pixels.DangerousGetRowSpan(y)).CopyTo(row);
                Marshal.Copy(row, 0, frame.Address + y * frame.RowBytes, stride);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(row);
        }

        return bitmap;
    }
}
