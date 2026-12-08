// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using NAPLPS.Drawing;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using static NAPLPS.Commands.TextCommand;

namespace NAPLPSTests.Base;

/// <summary>
/// The Norpak engine (<see cref="NorpakText"/>) against the decoder it copies. The file
/// NorpakFirmwareScenes.txt holds runs of text as the program ROM of the Norpak CRDG MK3 drew them
/// when it ran on a 6809 emulator. These tests draw the same runs and compare every pixel.
/// </summary>
[TestClass]
public class NorpakTextTests
{
    private static readonly SixLabors.ImageSharp.Size Screen = new(NorpakText.ScreenWidth, NorpakText.ScreenHeight);

    private static readonly Rgba32 White = new(255, 255, 255);
    private static readonly Rgba32 Black = new(0, 0, 0);

    /// <summary>The part of the unit screen that 200 rows of 1/256 show.</summary>
    private const float ScreenRatio = NorpakText.ScreenHeight / (float)NorpakText.ScreenWidth;

    private sealed record Scene(int Line, int Rotation, TextPath Path, TextSpacing Spacing, int Width, int Height, bool Reverse, int X, int Y, string[] Characters, string Picture)
    {
        public string Name => $"line {Line}: rotation {Rotation}, path {Path}, spacing {Spacing}, field {Width}x{Height}, reverse {Reverse}";
    }

    private static List<Scene> ReadScenes()
    {
        var path = System.IO.Path.Combine(NAPLPSTests.Visual.VisualTestContext.SourceDir, "Base", "NorpakFirmwareScenes.txt");
        var scenes = new List<Scene>();
        int lineNumber = 0;

        foreach (var line in System.IO.File.ReadLines(path))
        {
            lineNumber++;

            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var parts = line.Split('|');
            var settings = parts[0].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();

            scenes.Add(new Scene(lineNumber, settings[0], (TextPath)settings[1], (TextSpacing)settings[2], settings[3], settings[4], settings[5] != 0, settings[6], settings[7], parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries), parts[2].Trim()));
        }

        return scenes;
    }

    /// <summary>The picture of a scene as the decoder drew it: true for a lit pixel, row 0 at the bottom.</summary>
    private static bool[,] Expected(Scene scene)
    {
        var lit = new bool[NorpakText.ScreenWidth, NorpakText.ScreenHeight];

        foreach (var row in scene.Picture.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var halves = row.Split(':');
            int y = int.Parse(halves[0]);

            foreach (var run in halves[1].Split(','))
            {
                var ends = run.Split('-');

                for (int x = int.Parse(ends[0]); x <= int.Parse(ends[1]); x++)
                {
                    lit[x, y] = true;
                }
            }
        }

        return lit;
    }

    /// <summary>
    /// Draws the run of a scene with the engine, one character after the other. The cursor moves
    /// by the step the engine gives, along the path, as it does on the decoder.
    /// </summary>
    private static Image<Rgba32> Draw(Scene scene, SixLabors.ImageSharp.Size canvas)
    {
        var image = new Image<Rgba32>(canvas.Width, canvas.Height, Black);
        int x = scene.X;
        int y = scene.Y;
        int? accent = null;

        foreach (var token in scene.Characters)
        {
            bool supplementary = token[0] == 's';
            int code = Convert.ToInt32(supplementary ? token[1..] : token, 16);

            // A non-spacing accent waits for the character after it.
            if (supplementary && code is > 0x40 and < 0x50)
            {
                accent = code;
                continue;
            }

            var character = new NorpakText.Character(x, y, scene.Width, scene.Height, scene.Rotation, scene.Path, scene.Spacing, code, supplementary, accent);
            int step = NorpakText.Draw(image, canvas, character, scene.Reverse ? Black : White, scene.Reverse ? White : null);

            accent = null;

            switch (scene.Path)
            {
                case TextPath.Right:
                {
                    x += step;
                }
                break;

                case TextPath.Left:
                {
                    x -= step;
                }
                break;

                case TextPath.Up:
                {
                    y += step;
                }
                break;

                case TextPath.Down:
                {
                    y -= step;
                }
                break;
            }
        }

        return image;
    }

    /// <summary>Runs a test body with the canvas set to show the decoder's 200 rows.</summary>
    private static void WithScreenRatio(Action body)
    {
        float before = NaplpsUtils.DisplayRatio;
        NaplpsUtils.DisplayRatio = ScreenRatio;

        try
        {
            body();
        }
        finally
        {
            NaplpsUtils.DisplayRatio = before;
        }
    }

    [TestMethod]
    public void EveryRunIsThePictureTheDecoderDrew()
    {
        var scenes = ReadScenes();
        var problems = new List<string>();

        Assert.IsTrue(scenes.Count > 200, $"{scenes.Count} scenes");

        WithScreenRatio(() =>
        {
            foreach (var scene in scenes)
            {
                var expected = Expected(scene);
                using var image = Draw(scene, Screen);
                int wrong = 0;
                string? first = null;

                for (int y = 0; y < NorpakText.ScreenHeight; y++)
                {
                    for (int x = 0; x < NorpakText.ScreenWidth; x++)
                    {
                        bool lit = image[x, NorpakText.ScreenHeight - 1 - y] != Black;

                        if (lit != expected[x, y])
                        {
                            wrong++;
                            first ??= $"first at ({x},{y}): the decoder has it {(expected[x, y] ? "lit" : "dark")}";
                        }
                    }
                }

                if (wrong > 0)
                {
                    problems.Add($"{scene.Name}: {wrong} pixels differ, {first}");
                }
            }
        });

        Assert.AreEqual(0, problems.Count, string.Join("\n", problems.Take(10)));
    }

    [TestMethod]
    public void TheScenesCoverEveryRotationPathAndSpacingAndBothSets()
    {
        var scenes = ReadScenes();

        for (int rotation = 0; rotation < 4; rotation++)
        {
            foreach (var path in Enum.GetValues<TextPath>())
            {
                foreach (var spacing in Enum.GetValues<TextSpacing>())
                {
                    Assert.IsTrue(scenes.Any(s => s.Rotation == rotation && s.Path == path && s.Spacing == spacing), $"rotation {rotation}, path {path}, spacing {spacing}");
                }
            }
        }

        Assert.IsTrue(scenes.Any(s => s.Reverse), "reverse video");
        Assert.IsTrue(scenes.Any(s => NorpakText.Choose(s.Width, s.Height) is { Fits: true, Large: true }), "the large set");
        Assert.IsTrue(scenes.Any(s => NorpakText.Choose(s.Width, s.Height) is { Fits: true, Large: false }), "the small set");
        Assert.IsTrue(scenes.Any(s => !NorpakText.Choose(s.Width, s.Height).Fits), "a field with no pattern");
        Assert.IsTrue(scenes.Any(s => s.Characters.Any(c => c[0] == 's')), "the supplementary set");

        // Every code of the two primary sets is in a run.
        var codes = scenes.SelectMany(s => s.Characters).Where(c => c[0] != 's').Select(c => Convert.ToInt32(c, 16)).ToHashSet();

        for (int code = 0x20; code <= 0x7F; code++)
        {
            Assert.IsTrue(codes.Contains(code), $"code {code:X2}");
        }
    }

    [TestMethod]
    public void ACharacterFieldGetsTheSetAndScaleOfTheDecoder()
    {
        // The default field of 1/40 by 5/128 is 6 by 10 pixels: the small set, once.
        Assert.AreEqual(new NorpakText.Fit(true, false, 1, 1), NorpakText.Choose(6, 10));

        // 8 by 12 is the field of the large set.
        Assert.AreEqual(new NorpakText.Fit(true, true, 1, 1), NorpakText.Choose(8, 12));

        // Double size: each set twice.
        Assert.AreEqual(new NorpakText.Fit(true, false, 2, 2), NorpakText.Choose(12, 20));
        Assert.AreEqual(new NorpakText.Fit(true, true, 2, 2), NorpakText.Choose(16, 24));

        // The two directions scale apart: double height is the small set once across, twice up.
        Assert.AreEqual(new NorpakText.Fit(true, false, 1, 2), NorpakText.Choose(6, 20));

        // A width that neither set fills keeps the small set.
        Assert.AreEqual(new NorpakText.Fit(true, false, 1, 1), NorpakText.Choose(9, 13));
        Assert.AreEqual(new NorpakText.Fit(true, false, 3, 2), NorpakText.Choose(20, 24));

        // A width that only the small set fills goes to the large set when that covers as much.
        Assert.AreEqual(new NorpakText.Fit(true, true, 1, 2), NorpakText.Choose(12, 24));
        Assert.AreEqual(new NorpakText.Fit(true, true, 2, 2), NorpakText.Choose(18, 24));
        Assert.AreEqual(new NorpakText.Fit(true, false, 2, 2), NorpakText.Choose(12, 20));

        // Under 6 by 10 there is no pattern.
        Assert.IsFalse(NorpakText.Choose(5, 10).Fits);
        Assert.IsFalse(NorpakText.Choose(6, 9).Fits);
    }

    [TestMethod]
    public void TheSpacingIsAddedInWholePixels()
    {
        Assert.AreEqual(7, NorpakText.Spaced(7, TextSpacing.One));
        Assert.AreEqual(8, NorpakText.Spaced(7, TextSpacing.FiveQuarters));
        Assert.AreEqual(10, NorpakText.Spaced(7, TextSpacing.ThreeHalves));
        Assert.AreEqual(16, NorpakText.Spaced(13, TextSpacing.FiveQuarters));
        Assert.AreEqual(19, NorpakText.Spaced(13, TextSpacing.ThreeHalves));
    }

    [TestMethod]
    public void APixelOfTheDecoderIsABlockOnALargerCanvas()
    {
        var scene = ReadScenes().First(s => s.Rotation == 1 && s.Reverse && s.Width == 16);
        var large = new SixLabors.ImageSharp.Size(NorpakText.ScreenWidth * 4, NorpakText.ScreenHeight * 4);

        WithScreenRatio(() =>
        {
            using var small = Draw(scene, Screen);
            using var big = Draw(scene, large);
            int lit = 0;

            for (int y = 0; y < large.Height; y++)
            {
                for (int x = 0; x < large.Width; x++)
                {
                    Assert.AreEqual(small[x / 4, y / 4], big[x, y], $"canvas pixel ({x},{y})");
                    lit += big[x, y] != Black ? 1 : 0;
                }
            }

            Assert.IsTrue(lit > 1000, $"{lit} lit pixels");
        });
    }

    private static readonly SixLabors.ImageSharp.Size Canvas = new(1024, 768);

    private static byte[] Render(byte[] stream, TextEngine engine)
    {
        using var context = new DrawContext(NaplpsFormat.FromBytes(stream, NaplpsSystemType.NAPLPS), Canvas) { TextEngine = engine };

        context.Render();

        var pixels = new byte[Canvas.Width * Canvas.Height * 4];
        context.Image.CopyPixelDataTo(pixels);

        return pixels;
    }

    private static int Lit(byte[] pixels)
    {
        int lit = 0;

        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 0 || pixels[i + 1] != 0 || pixels[i + 2] != 0)
            {
                lit++;
            }
        }

        return lit;
    }

    [TestMethod]
    public void APageOfTextIsDrawnOnTheGridOfTheDecoder()
    {
        var pixels = Render(System.Text.Encoding.ASCII.GetBytes("Hello, World"), TextEngine.Norpak);

        Assert.IsTrue(Lit(pixels) > 1000, $"{Lit(pixels)} lit pixels");
        Assert.IsFalse(pixels.AsSpan().SequenceEqual(Render(System.Text.Encoding.ASCII.GetBytes("Hello, World"), TextEngine.Mvdi)), "the Norpak engine and the MVDI engine differ");

        // The canvas is 4 times the decoder's screen across: every lit run starts and ends on a
        // column of the decoder, so its length is a multiple of 4.
        for (int y = 0; y < Canvas.Height; y++)
        {
            int run = 0;

            for (int x = 0; x <= Canvas.Width; x++)
            {
                bool lit = x < Canvas.Width && (pixels[(y * Canvas.Width + x) * 4] != 0 || pixels[(y * Canvas.Width + x) * 4 + 1] != 0 || pixels[(y * Canvas.Width + x) * 4 + 2] != 0);

                if (lit)
                {
                    run++;
                }
                else
                {
                    Assert.AreEqual(0, run % 4, $"row {y}, run that ends at column {x}");
                    run = 0;
                }
            }
        }
    }

    [TestMethod]
    public void UnderlineDrawsNoLineAsOnTheDecoder()
    {
        // ESC 5/9 is UNDERLINE START in a 7-bit stream.
        var plain = System.Text.Encoding.ASCII.GetBytes("Hello");
        byte[] underlined = [0x1B, 0x59, .. plain];

        Assert.IsTrue(Render(plain, TextEngine.Norpak).AsSpan().SequenceEqual(Render(underlined, TextEngine.Norpak)), "the Norpak engine draws no underline");
        Assert.IsFalse(Render(plain, TextEngine.Mvdi).AsSpan().SequenceEqual(Render(underlined, TextEngine.Mvdi)), "the stream does underline: the MVDI engine draws it");
    }
}
