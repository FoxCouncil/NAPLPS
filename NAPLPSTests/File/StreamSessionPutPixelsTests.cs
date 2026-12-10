// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace NAPLPSTests.File;

/// <summary>
/// NaplpsStreamSession.PutPixels, behind naplps_ctx_put_pixels: a host storing a pixel
/// rectangle into the canvas. The pixels land where given, clipped to the canvas; commands
/// painted later draw over them; painting elsewhere leaves them; decoder state and the
/// command list are untouched; palette animation and a session with no canvas refuse it.
/// </summary>
[TestClass]
public class StreamSessionPutPixelsTests
{
    private const int W = 640;
    private const int H = 480;

    private static readonly byte[] Magenta = [255, 0, 255, 255];

    /// <summary>A width x height block of one colour, rows stride bytes apart.</summary>
    private static byte[] Block(int width, int height, int stride, byte[] rgba)
    {
        var buf = new byte[(height - 1) * stride + width * 4];

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                rgba.CopyTo(buf, y * stride + x * 4);
            }
        }

        return buf;
    }

    private static byte[] Frame(NaplpsStreamSession session)
    {
        var frame = new byte[W * H * 4];
        session.CopyFramebufferTo(frame);
        return frame;
    }

    private static bool IsMagenta(byte[] frame, int x, int y) =>
        frame.AsSpan((y * W + x) * 4, 4).SequenceEqual(Magenta);

    private static int CountMagenta(byte[] frame)
    {
        var n = 0;

        for (var i = 0; i < W * H; i++)
        {
            if (frame.AsSpan(i * 4, 4).SequenceEqual(Magenta)) { n++; }
        }

        return n;
    }

    [TestMethod]
    public void PixelsLandWhereGiven()
    {
        using var session = new NaplpsStreamSession(W, H, prodigy: true);

        // A stride wider than the row: the padding is not stored.
        session.PutPixels(100, 50, 20, 10, Block(20, 10, 20 * 4 + 12, Magenta), 20 * 4 + 12);
        var frame = Frame(session);

        Assert.AreEqual(200, CountMagenta(frame));
        Assert.IsTrue(IsMagenta(frame, 100, 50), "top-left");
        Assert.IsTrue(IsMagenta(frame, 119, 59), "bottom-right");
        Assert.IsFalse(IsMagenta(frame, 120, 59), "right of the block");
        Assert.IsFalse(IsMagenta(frame, 119, 60), "below the block");
    }

    [TestMethod]
    public void RectangleIsClippedToTheCanvas()
    {
        using var session = new NaplpsStreamSession(W, H, prodigy: true);

        // Overhanging the top-left corner: the 3 x 2 on the canvas lands.
        session.PutPixels(-1, -1, 4, 3, Block(4, 3, 16, Magenta), 16);
        // Overhanging the bottom-right corner: 2 x 3 lands.
        session.PutPixels(W - 2, H - 3, 5, 6, Block(5, 6, 20, Magenta), 20);
        // Wholly outside: nothing.
        session.PutPixels(W, 0, 4, 3, Block(4, 3, 16, Magenta), 16);
        session.PutPixels(0, -10, 4, 3, Block(4, 3, 16, Magenta), 16);

        var frame = Frame(session);

        Assert.AreEqual(6 + 6, CountMagenta(frame));
        Assert.IsTrue(IsMagenta(frame, 0, 0));
        Assert.IsTrue(IsMagenta(frame, 2, 1));
        Assert.IsTrue(IsMagenta(frame, W - 1, H - 1));
        Assert.IsTrue(IsMagenta(frame, W - 2, H - 3));
    }

    [TestMethod]
    public void BytesAreStoredAsGiven()
    {
        using var session = new NaplpsStreamSession(W, H, prodigy: true);

        // One row of distinct pixels, alpha included.
        byte[] row = [1, 2, 3, 4, 250, 251, 252, 253, 10, 20, 30, 40];
        session.PutPixels(7, 9, 3, 1, row, row.Length);

        var frame = Frame(session);
        CollectionAssert.AreEqual(row, frame.AsSpan((9 * W + 7) * 4, row.Length).ToArray());
    }

    [TestMethod]
    public void LaterCommandsDrawOverThePixels()
    {
        using var session = new NaplpsStreamSession(W, H, prodigy: true);

        // Columns 100..399, rows 200..299.
        session.PutPixels(100, 200, 300, 100, Block(300, 100, 1200, Magenta), 1200);

        // A filled rectangle over columns 192..319 that covers row 250.
        var count = session.FillRect(0.3, 0.3, 0.2, 0.15, 2);
        session.ExecTo(count - 1);

        var frame = Frame(session);

        Assert.IsFalse(IsMagenta(frame, 250, 250), "under the rectangle");
        Assert.IsTrue(IsMagenta(frame, 120, 250), "left of the rectangle");
        Assert.IsTrue(IsMagenta(frame, 380, 250), "right of the rectangle");
    }

    [TestMethod]
    public void CommandsDecodedBeforeAndPaintedAfterDrawOverThePixels()
    {
        using var session = new NaplpsStreamSession(W, H, prodigy: true);

        // Decoded, not painted.
        var count = session.FillRect(0.3, 0.3, 0.2, 0.15, 2);

        session.PutPixels(100, 200, 300, 100, Block(300, 100, 1200, Magenta), 1200);
        session.ExecTo(count - 1);

        var frame = Frame(session);

        Assert.IsFalse(IsMagenta(frame, 250, 250), "under the rectangle");
        Assert.IsTrue(IsMagenta(frame, 120, 250), "left of the rectangle");
    }

    [TestMethod]
    public void PixelsPersistAcrossExecTo()
    {
        using var session = new NaplpsStreamSession(W, H, prodigy: true);

        var first = session.FillRect(0.05, 0.05, 0.1, 0.1, 3);
        session.ExecTo(first - 1);

        session.PutPixels(400, 20, 50, 40, Block(50, 40, 200, Magenta), 200);

        // More commands, painted clear of the block, one at a time and then the rest.
        session.DrawText(0.1, 0.1, 7, 0, 6.0 / 256, 10.0 / 256, "HELLO"u8.ToArray());
        var last = session.FillRect(0.05, 0.4, 0.1, 0.1, 5);
        session.ExecNext();
        session.ExecTo(last - 1);

        Assert.AreEqual(50 * 40, CountMagenta(Frame(session)));
    }

    [TestMethod]
    public void DecoderStateAndCommandListAreUnchanged()
    {
        using var session = new NaplpsStreamSession(W, H, prodigy: true);

        var count = session.FillRect(0.05, 0.05, 0.1, 0.1, 3);
        session.ExecTo(0);
        var cursor = session.Cursor;

        session.PutPixels(0, 0, 10, 10, Block(10, 10, 40, Magenta), 40);

        Assert.AreEqual(count, session.CommandCount);
        Assert.AreEqual(cursor, session.Cursor);
    }

    [TestMethod]
    public void ResetDropsThePixels()
    {
        using var session = new NaplpsStreamSession(W, H, prodigy: true);

        session.PutPixels(0, 0, 10, 10, Block(10, 10, 40, Magenta), 40);
        session.Reset();

        Assert.AreEqual(0, CountMagenta(Frame(session)));
    }

    [TestMethod]
    public void RefusedWithPaletteAnimation()
    {
        using var session = new NaplpsStreamSession(W, H, prodigy: true) { PaletteAnimation = true };

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            session.PutPixels(0, 0, 10, 10, Block(10, 10, 40, Magenta), 40));
        Assert.AreEqual(0, CountMagenta(Frame(session)));
    }

    [TestMethod]
    public void RefusedWithoutACanvas()
    {
        // Not forced to Prodigy and nothing appended: the system type is not established.
        using var session = new NaplpsStreamSession(W, H, prodigy: false);

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            session.PutPixels(0, 0, 10, 10, Block(10, 10, 40, Magenta), 40));
    }

    [TestMethod]
    public void ArgumentErrors()
    {
        using var session = new NaplpsStreamSession(W, H, prodigy: true);
        var block = Block(10, 10, 40, Magenta);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => session.PutPixels(0, 0, 0, 10, block, 40));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => session.PutPixels(0, 0, 10, -1, block, 40));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => session.PutPixels(0, 0, 10, 10, block, 39));
        Assert.ThrowsExactly<ArgumentException>(() => session.PutPixels(0, 0, 10, 11, block, 40));
        Assert.AreEqual(0, CountMagenta(Frame(session)));
    }
}
