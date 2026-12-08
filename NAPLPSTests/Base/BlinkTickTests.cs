// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using NAPLPS.Drawing;
using SixLabors.ImageSharp.PixelFormats;

namespace NAPLPSTests.Base;

/// <summary>
/// The blink animation can get several ticks in one call (DrawContext.TickBlink with a step
/// count), so that a caller that fell behind pays for one redraw. The picture and the state of
/// the animation must be those of the same ticks given one at a time.
/// </summary>
[TestClass]
public class BlinkTickTests
{
    private static string? BlinkPage()
    {
        // The first corpus page with blink processes.
        foreach (var file in Directory.GetFiles(NAPLPSTests.Visual.VisualTestContext.ExamplesDir, "*", SearchOption.AllDirectories).Where(f => f.EndsWith(".nap", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f))
        {
            try
            {
                if (NaplpsFormat.FromFile(file).State.BlinkProcesses.Count > 0)
                {
                    return file;
                }
            }
            catch
            {
            }
        }

        return null;
    }

    private static byte[] Pixels(DrawContext context)
    {
        var pixels = new byte[context.Image.Width * context.Image.Height * 4];
        context.Image.CopyPixelDataTo(pixels);

        return pixels;
    }

    [TestMethod]
    public void SeveralTicksInOneCallGiveThePictureOfTheSameTicksOneByOne()
    {
        var file = BlinkPage();

        Assert.IsNotNull(file, "the corpus has a page that blinks");

        foreach (int steps in new[] { 1, 2, 7, 30 })
        {
            using var single = new DrawContext(NaplpsFormat.FromFile(file), new SixLabors.ImageSharp.Size(320, 240));
            using var batched = new DrawContext(NaplpsFormat.FromFile(file), new SixLabors.ImageSharp.Size(320, 240));

            single.Render();
            batched.Render();
            single.InitializeBlinkAnimator();
            batched.InitializeBlinkAnimator();

            // Forty rounds: the animation goes through several on and off phases.
            for (int round = 0; round < 40; round++)
            {
                bool anySingle = false;

                for (int i = 0; i < steps; i++)
                {
                    anySingle |= single.TickBlink(16);
                }

                bool anyBatched = batched.TickBlink(16, steps);

                Assert.AreEqual(anySingle, anyBatched, $"{steps} steps, round {round}: redraw");
                Assert.IsTrue(Pixels(single).AsSpan().SequenceEqual(Pixels(batched)), $"{steps} steps, round {round}: picture");
            }
        }
    }
}
