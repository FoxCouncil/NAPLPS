// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using NAPLPS.Drawing;
using NAPLPSTests.Visual;

namespace NAPLPSTests.File;

/// <summary>
/// Palette animation of a stream session (<see cref="NaplpsStreamSession.PaletteAnimation"/>).
///
/// With it, a session that is fed a stream in chunks and painted after each chunk must end with
/// the picture of the whole-file path, NaplpsFormat + DrawContext.Render(), for EVERY corpus
/// file: also for the files that define a colour map entry again under the picture, which a
/// session without it cannot follow (see <see cref="StreamSessionEquivalenceTests"/>).
/// </summary>
[TestClass]
public class StreamSessionPaletteTests
{
    private const int W = 640;
    private const int H = 480;

    private static IEnumerable<string> Corpus() => Directory.GetFiles(VisualTestContext.ExamplesDir, "*", SearchOption.AllDirectories).Where(f => f.EndsWith(".nap", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.Ordinal);

    private static byte[] Pixels(NaplpsStreamSession session)
    {
        var pixels = new byte[W * H * 4];
        session.CopyFramebufferTo(pixels);

        return pixels;
    }

    private static byte[] WholeFile(byte[] bytes, out NaplpsFormat format)
    {
        format = NaplpsFormat.FromBytes(bytes);

        using var context = new DrawContext(format, new SixLabors.ImageSharp.Size(W, H));

        context.Render();

        var pixels = new byte[W * H * 4];
        context.Image.CopyPixelDataTo(pixels);

        return pixels;
    }

    private static NaplpsStreamSession Feed(byte[] bytes, int chunk)
    {
        var session = new NaplpsStreamSession(W, H, prodigy: false) { PaletteAnimation = true };

        for (int at = 0; at < bytes.Length; at += chunk)
        {
            session.Append(bytes.AsSpan(at, Math.Min(chunk, bytes.Length - at)).ToArray());
            session.Paint();
        }

        session.Flush();
        session.Paint();

        return session;
    }

    [TestMethod]
    public void EveryCorpusFile_PaintedInChunks_EndsWithThePictureOfTheWholeFile()
    {
        var different = new System.Collections.Concurrent.ConcurrentBag<string>();
        int files = 0;
        int redefining = 0;

        Parallel.ForEach(Corpus(), path =>
        {
            byte[] bytes = System.IO.File.ReadAllBytes(path);

            if (bytes.Length == 0)
            {
                return;
            }

            byte[] whole = WholeFile(bytes, out var format);

            Interlocked.Increment(ref files);

            if (format.SystemType != NaplpsSystemType.Prodigy && format.Commands.Any(s => s.Command is NAPLPS.Commands.SetColorCommand c && s.State.ColorMode is 1 or 2 && c.Operands.Count > 0))
            {
                Interlocked.Increment(ref redefining);
            }

            foreach (int chunk in new[] { 97, 4096 })
            {
                using var session = Feed(bytes, chunk);

                if (!Pixels(session).AsSpan().SequenceEqual(whole) || session.Cursor != format.Commands.Count)
                {
                    different.Add($"{Path.GetRelativePath(VisualTestContext.ExamplesDir, path)} (chunks of {chunk})");
                }
            }
        });

        Assert.IsTrue(files > 300, $"the corpus was found ({files} files)");
        Assert.IsTrue(redefining > 0, "the corpus has files that define a colour map entry again");
        Assert.AreEqual(0, different.Count, $"{different.Count} differ: {string.Join(", ", different.OrderBy(x => x).Take(20))}");
    }

    [TestMethod]
    public void BlinkTicks_GiveThePicturesOfTheWholeFilePath_AndBytesPutTheColoursBack()
    {
        string? path = Corpus().FirstOrDefault(f =>
        {
            try
            {
                return NaplpsFormat.FromFile(f).State.BlinkProcesses.Count > 0;
            }
            catch
            {
                return false;
            }
        });

        if (path == null)
        {
            Assert.Inconclusive("no corpus page has blink processes");
        }

        byte[] bytes = System.IO.File.ReadAllBytes(path);
        byte[] still = WholeFile(bytes, out _);

        var format = NaplpsFormat.FromBytes(bytes);
        using var context = new DrawContext(format, new SixLabors.ImageSharp.Size(W, H));

        context.Render();
        context.InitializeBlinkAnimator();

        using var session = Feed(bytes, 97);

        Assert.IsTrue(session.HasBlink);
        CollectionAssert.AreEqual(still, Pixels(session));

        int changes = 0;

        for (int tick = 0; tick < 100; tick++)
        {
            bool expected = context.TickBlink(100);
            bool changed = session.TickBlink(100);

            Assert.AreEqual(expected, changed, $"tick {tick}");

            var pixels = new byte[W * H * 4];
            context.Image.CopyPixelDataTo(pixels);

            Assert.IsTrue(pixels.AsSpan().SequenceEqual(Pixels(session)), $"the picture after tick {tick}");

            if (changed)
            {
                changes++;
            }
        }

        Assert.IsTrue(changes > 0, "blink changed the picture");

        // More of the stream: the colours that blink changed are put back before it is decoded.
        session.Flush();
        session.Paint();

        CollectionAssert.AreEqual(still, Pixels(session));
    }

    [TestMethod]
    public void WithoutPaletteAnimation_NothingChanges()
    {
        using var session = new NaplpsStreamSession(W, H, prodigy: false);

        Assert.IsFalse(session.PaletteAnimation);
        Assert.IsFalse(session.HasBlink);
        Assert.IsFalse(session.TickBlink(100));
        Assert.AreEqual(0, session.Paint());

        using var transparent = new NaplpsStreamSession(W, H, prodigy: false, transparentBackground: true);

        Assert.ThrowsExactly<InvalidOperationException>(() => transparent.PaletteAnimation = true);
    }
}
