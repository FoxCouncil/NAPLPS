// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using NAPLPS.Drawing;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace NAPLPSTests.Base;

/// <summary>
/// Text is drawn by an engine (<see cref="TextEngine"/>). X3.110 defines no font, so the engine is
/// a choice: every system starts with the strokes of the MVDI decoder, the others can be set, and
/// a new engine is a class.
/// </summary>
[TestClass]
public class TextEngineTests
{
    private static readonly SixLabors.ImageSharp.Size Canvas = new(640, 480);

    /// <summary>A page of plain text for the NAPLPS system: "Hello, World" on one line.</summary>
    private static NaplpsFormat TextPage(NaplpsSystemType system = NaplpsSystemType.NAPLPS)
    {
        return NaplpsFormat.FromBytes(System.Text.Encoding.ASCII.GetBytes("Hello, World"), system);
    }

    private static byte[] Render(NaplpsFormat page, TextEngine? engine = null)
    {
        using var context = new DrawContext(page, Canvas);

        if (engine != null)
        {
            context.TextEngine = engine;
        }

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
    public void EverySystemStartsWithTheMvdiEngine()
    {
        Assert.AreSame(TextEngine.Mvdi, TextEngine.Default);

        foreach (var system in new[] { NaplpsSystemType.NAPLPS, NaplpsSystemType.Prodigy })
        {
            using var context = new DrawContext(TextPage(system), Canvas);

            Assert.AreSame(TextEngine.Mvdi, context.TextEngine, $"{system}");
            Assert.IsTrue(context.UseMvdiFont, $"{system}");
        }
    }

    [TestMethod]
    public void TheBuiltInEnginesHaveNamesAndAreFoundByName()
    {
        Assert.AreEqual(4, TextEngine.BuiltIn.Count);
        Assert.AreEqual(TextEngine.BuiltIn.Count, TextEngine.BuiltIn.Select(e => e.Name).Distinct().Count(), "the names are distinct");

        foreach (var engine in TextEngine.BuiltIn)
        {
            Assert.AreSame(engine, TextEngine.Find(engine.Name));
            Assert.AreSame(engine, TextEngine.Find(engine.Name.ToUpperInvariant()));
            Assert.IsFalse(engine.Name.Contains(' '), engine.Name);
        }

        Assert.IsNull(TextEngine.Find("no such engine"));
    }

    [TestMethod]
    public void EachBuiltInEngineDrawsTheTextAndInItsOwnWay()
    {
        var page = TextPage();
        var pictures = new Dictionary<string, byte[]>();

        foreach (var engine in TextEngine.BuiltIn)
        {
            var pixels = Render(page, engine);

            Assert.IsTrue(Lit(pixels) > 50, $"{engine.Name} draws the text ({Lit(pixels)} pixels)");
            pictures[engine.Name] = pixels;
        }

        Assert.IsFalse(pictures["mvdi"].AsSpan().SequenceEqual(pictures["truetype"]), "mvdi and truetype differ");
        Assert.IsFalse(pictures["mvdi"].AsSpan().SequenceEqual(pictures["bitmap"]), "mvdi and bitmap differ");
        Assert.IsFalse(pictures["truetype"].AsSpan().SequenceEqual(pictures["bitmap"]), "truetype and bitmap differ");
        Assert.IsFalse(pictures["norpak"].AsSpan().SequenceEqual(pictures["mvdi"]), "norpak and mvdi differ");
        Assert.IsFalse(pictures["norpak"].AsSpan().SequenceEqual(pictures["bitmap"]), "norpak and bitmap differ");

        // With no engine set the page is drawn by the MVDI engine.
        Assert.IsTrue(pictures["mvdi"].AsSpan().SequenceEqual(Render(page)));
    }

    [TestMethod]
    public void TheOldSwitchPicksBetweenMvdiAndTrueType()
    {
        using var context = new DrawContext(TextPage(), Canvas);

        context.UseMvdiFont = false;
        Assert.AreSame(TextEngine.TrueType, context.TextEngine);

        context.UseMvdiFont = true;
        Assert.AreSame(TextEngine.Mvdi, context.TextEngine);
    }

    /// <summary>An engine made outside the library: it counts and marks one pixel for each character.</summary>
    private sealed class CountingEngine : TextEngine
    {
        public List<(char Character, float X)> Drawn { get; } = [];

        public override string Name => "counting";

        public override void Draw(DrawableAsciiChar character, Image<Rgba32> image, NaplpsState state, SixLabors.ImageSharp.Size size)
        {
            Drawn.Add((character.Command.AsciiCharacter, character.Pen.X));
            image[Drawn.Count, 0] = new Rgba32(255, 255, 255);
        }
    }

    [TestMethod]
    public void ANewEngineIsAClassThatGetsEachCharacterAndItsPen()
    {
        var engine = new CountingEngine();
        var pixels = Render(TextPage(), engine);

        Assert.AreEqual("Hello, World", new string(engine.Drawn.Select(d => d.Character).ToArray()));

        // The decoder placed the characters: each pen is to the right of the one before it.
        for (int i = 1; i < engine.Drawn.Count; i++)
        {
            Assert.IsTrue(engine.Drawn[i].X > engine.Drawn[i - 1].X, $"character {i}");
        }

        Assert.AreEqual(engine.Drawn.Count, Lit(pixels), "only the engine drew");
    }

    [TestMethod]
    public void TwoContextsWithDifferentEnginesDoNotMix()
    {
        var page = TextPage();
        var expectedMvdi = Render(page, TextEngine.Mvdi);
        var expectedTrueType = Render(page, TextEngine.TrueType);

        // Renders on many threads at once, each with its own engine.
        Parallel.For(0, 24, i =>
        {
            var engine = i % 2 == 0 ? TextEngine.Mvdi : TextEngine.TrueType;
            var pixels = Render(page, engine);

            Assert.IsTrue(pixels.AsSpan().SequenceEqual(i % 2 == 0 ? expectedMvdi : expectedTrueType), $"render {i} with {engine.Name}");
        });
    }
}
