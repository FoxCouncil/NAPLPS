// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Collections.Concurrent;
using NAPLPS.Drawing;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace NAPLPSTests.Visual;

/// <summary>
/// Holds this library's Prodigy rendering against frames from the decoder the Prodigy client
/// drew with (see <see cref="MvdiCapture"/>).
///
/// Visual/DeviceReferences holds one frame per Prodigy example, 640 by 480, as that decoder
/// left it on the screen, and scores.txt: for every page, how many pixels of this library's
/// final frame differ from the device's. The score is a ratchet. A page that moves further
/// from the device fails the test. A page that moves closer asks for its new score to be
/// accepted, so the gain cannot be lost without a failure later.
///
/// With NAPLPS_MVDI_DIR set, the test first plays every Prodigy example in the real decoder
/// and reports the frames that are new or differ from the references. With
/// NAPLPS_MVDI_CAPTURE=missing as well, it plays only the examples that have no reference.
/// </summary>
[TestClass]
public class DeviceReferenceTest
{
    public static string ReferencesDir => Path.Combine(VisualTestContext.SourceDir, "Visual", "DeviceReferences");

    public static string ScoresPath => Path.Combine(ReferencesDir, "scores.txt");

    public static string OutputDir => Path.Combine(AppContext.BaseDirectory, "DeviceRegression");

    public static string CapturedDir => Path.Combine(OutputDir, "Captured");

    public static string ActualScoresPath => Path.Combine(OutputDir, "scores.txt");

    private static readonly SixLabors.ImageSharp.Size Frame = new(MvdiCapture.Width, MvdiCapture.Height);

    /// <summary>The examples that are drawn as Prodigy pages, by their path under Examples.</summary>
    private static List<string> ProdigyExamples()
    {
        var pages = new List<string>();

        foreach (var relativePath in VisualTestContext.DiscoverExampleFiles())
        {
            try
            {
                // A recipe list of the page editor is not a page: the viewer does not play it.
                if (MvdiCapture.IsRecipe(System.IO.File.ReadAllBytes(Path.Combine(VisualTestContext.ExamplesDir, relativePath))))
                {
                    continue;
                }

                if (Load(relativePath).SystemType == NaplpsSystemType.Prodigy)
                {
                    pages.Add(relativePath.Replace('\\', '/'));
                }
            }
            catch
            {
                // Not a NAPLPS stream: the visual baseline test reports it.
            }
        }

        return pages;
    }

    private static NaplpsFormat Load(string relativePath)
    {
        return NaplpsFormat.FromFile(Path.Combine(VisualTestContext.ExamplesDir, relativePath), VisualTestContext.GetForcedSystemType(relativePath));
    }

    private static string ReferencePath(string relativePath) => Path.Combine(ReferencesDir, relativePath + ".png");

    private static Rgba32[] LoadFrame(string path)
    {
        using var image = Image.Load<Rgba32>(path);

        if (image.Width != Frame.Width || image.Height != Frame.Height)
        {
            throw new InvalidDataException($"{path} is {image.Width} by {image.Height}.");
        }

        var pixels = new Rgba32[Frame.Width * Frame.Height];
        image.CopyPixelDataTo(pixels);

        return pixels;
    }

    private static void SaveFrame(string path, Rgba32[] pixels)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        using var image = Image.LoadPixelData<Rgba32>(pixels, Frame.Width, Frame.Height);
        image.SaveAsPng(path);
    }

    /// <summary>The frame this library ends on, at the device's size.</summary>
    private static Rgba32[] RenderFinalFrame(NaplpsFormat format)
    {
        using var context = new DrawContext(format, Frame);
        context.Render();

        var pixels = new Rgba32[Frame.Width * Frame.Height];
        context.Image.CopyPixelDataTo(pixels);

        return pixels;
    }

    private static int DifferingPixels(Rgba32[] device, Rgba32[] ours)
    {
        int count = 0;

        for (int i = 0; i < device.Length; i++)
        {
            if (device[i].R != ours[i].R || device[i].G != ours[i].G || device[i].B != ours[i].B)
            {
                count++;
            }
        }

        return count;
    }

    private static Dictionary<string, int> ReadScores(string path)
    {
        var scores = new Dictionary<string, int>(StringComparer.Ordinal);

        if (!System.IO.File.Exists(path))
        {
            return scores;
        }

        foreach (var line in System.IO.File.ReadAllLines(path))
        {
            int split = line.LastIndexOf(';');

            if (split > 0 && int.TryParse(line.AsSpan(split + 1), out var score))
            {
                scores[line[..split]] = score;
            }
        }

        return scores;
    }

    private static void WriteScores(string path, IReadOnlyDictionary<string, int> scores)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, string.Concat(scores.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => $"{s.Key};{s.Value}\n")));
    }

    [TestMethod]
    [TestCategory("VR")]
    public void DeviceReferences()
    {
        if (Directory.Exists(OutputDir))
        {
            Directory.Delete(OutputDir, recursive: true);
        }

        Directory.CreateDirectory(OutputDir);

        var notes = new List<string>();

        if (MvdiCapture.FindViewer(out _) is { } viewer)
        {
            notes.AddRange(CaptureWithTheRealDecoder(viewer));
        }

        var references = Directory.Exists(ReferencesDir)
            ? Directory.GetFiles(ReferencesDir, "*.png", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(ReferencesDir, f)[..^4].Replace('\\', '/')).ToList()
            : [];

        if (references.Count == 0)
        {
            Assert.Inconclusive($"There are no device references in {ReferencesDir}. {string.Join(" ", notes)}");
        }

        var recorded = ReadScores(ScoresPath);
        var actual = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);
        var errors = new ConcurrentBag<string>();

        Parallel.ForEach(references, relativePath =>
        {
            try
            {
                actual[relativePath] = DifferingPixels(LoadFrame(ReferencePath(relativePath)), RenderFinalFrame(Load(relativePath)));
            }
            catch (Exception ex)
            {
                errors.Add($"{relativePath}: {ex.Message}");
            }
        });

        WriteScores(ActualScoresPath, actual);

        var further = actual.Where(a => recorded.TryGetValue(a.Key, out var score) && a.Value > score).OrderByDescending(a => a.Value - recorded[a.Key]).ToList();
        var closer = actual.Where(a => recorded.TryGetValue(a.Key, out var score) && a.Value < score).ToList();
        var unscored = actual.Keys.Where(k => !recorded.ContainsKey(k)).ToList();
        double mean = actual.Count == 0 ? 0 : 100.0 * actual.Values.Sum(v => (long)v) / ((double)actual.Count * Frame.Width * Frame.Height);

        System.IO.File.WriteAllLines(Path.Combine(OutputDir, "summary.txt"),
        [
            $"{actual.Count} pages, mean {mean:0.000}% of pixels differ from the device",
            $"further from the device than recorded: {further.Count}",
            .. further.Select(f => $"   {f.Key}: {recorded[f.Key]} -> {f.Value}"),
            $"closer to the device than recorded: {closer.Count}",
            .. closer.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => $"   {c.Key}: {recorded[c.Key]} -> {c.Value}"),
            $"without a recorded score: {unscored.Count}",
            .. errors.Select(e => $"error: {e}"),
            .. notes,
        ]);

        if (!errors.IsEmpty)
        {
            Assert.Fail($"{errors.Count} page(s) could not be scored: {string.Join("; ", errors.Take(3))}");
        }

        if (further.Count > 0)
        {
            Assert.Fail($"{further.Count} page(s) moved away from the device render (mean now {mean:0.000}%): {string.Join("; ", further.Take(4).Select(f => $"{f.Key} {recorded[f.Key]} -> {f.Value}"))}. See {Path.Combine(OutputDir, "summary.txt")}");
        }

        if (closer.Count > 0 || unscored.Count > 0 || notes.Count > 0)
        {
            Assert.Inconclusive($"{closer.Count} page(s) are closer to the device than recorded and {unscored.Count} have no score (mean now {mean:0.000}%). {string.Join(" ", notes)} Accept the scores by copying {ActualScoresPath} to {ScoresPath}.");
        }
    }

    /// <summary>
    /// Play every Prodigy example in the real decoder. Frames that are new or that differ from
    /// the reference are left in <see cref="CapturedDir"/> for review. Returns what to tell
    /// the person who runs the test.
    /// </summary>
    private static List<string> CaptureWithTheRealDecoder(string viewer)
    {
        var pages = ProdigyExamples();

        if (string.Equals(Environment.GetEnvironmentVariable("NAPLPS_MVDI_CAPTURE"), "missing", StringComparison.OrdinalIgnoreCase))
        {
            pages = [.. pages.Where(p => !System.IO.File.Exists(ReferencePath(p)))];
        }

        string workDir = MvdiCapture.PrepareWorkDir(viewer, Path.Combine(OutputDir, "work"));
        var changed = new ConcurrentBag<string>();
        var added = new ConcurrentBag<string>();
        var failed = new ConcurrentBag<string>();
        int number = 0;

        // Each emulator takes a processor core for as long as its page is on the screen.
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount - 2, 1, 10) };

        Parallel.ForEach(pages, options, relativePath =>
        {
            string id = $"P{Interlocked.Increment(ref number):D4}000";

            try
            {
                var format = Load(relativePath);
                var stream = System.IO.File.ReadAllBytes(Path.Combine(VisualTestContext.ExamplesDir, relativePath));
                Rgba32[] frame;

                try
                {
                    frame = MvdiCapture.Capture(workDir, Path.Combine(OutputDir, "capture", id), id, stream, MvdiCapture.WaitSeconds(format));
                }
                catch (TimeoutException)
                {
                    // Now and then an emulator does not come back. Once more before giving up.
                    frame = MvdiCapture.Capture(workDir, Path.Combine(OutputDir, "capture", id), id, stream, MvdiCapture.WaitSeconds(format));
                }
                string reference = ReferencePath(relativePath);

                if (!System.IO.File.Exists(reference))
                {
                    added.Add(relativePath);
                    SaveFrame(Path.Combine(CapturedDir, relativePath + ".png"), frame);
                }
                else if (DifferingPixels(LoadFrame(reference), frame) > 0)
                {
                    changed.Add(relativePath);
                    SaveFrame(Path.Combine(CapturedDir, relativePath + ".png"), frame);
                }
            }
            catch (Exception ex)
            {
                failed.Add($"{relativePath}: {ex.Message}");
            }
        });

        System.IO.File.WriteAllLines(Path.Combine(OutputDir, "capture.txt"),
        [
            $"{pages.Count} Prodigy pages played in the real decoder",
            .. added.OrderBy(a => a, StringComparer.Ordinal).Select(a => $"new: {a}"),
            .. changed.OrderBy(c => c, StringComparer.Ordinal).Select(c => $"differs from the reference: {c}"),
            .. failed.OrderBy(f => f, StringComparer.Ordinal).Select(f => $"failed: {f}"),
        ]);

        var notes = new List<string>();

        if (!added.IsEmpty || !changed.IsEmpty)
        {
            notes.Add($"The real decoder drew {added.Count} new frame(s) and {changed.Count} that differ from their reference: review {CapturedDir} and copy what is right into {ReferencesDir}.");
        }

        if (!failed.IsEmpty)
        {
            notes.Add($"{failed.Count} page(s) could not be played: see {Path.Combine(OutputDir, "capture.txt")}.");
        }

        return notes;
    }
}
