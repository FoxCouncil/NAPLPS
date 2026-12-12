// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Text;
using NAPLPS;
using NAPLPSSite;

// naplps-site --repo <root> --out <dir> [--base-url <url>] [--history 5]
var repo = ArgOr(args, "--repo", Directory.GetCurrentDirectory());
var outDir = ArgOr(args, "--out", Path.Combine(repo, "_site"));
var baseUrl = ArgOr(args, "--base-url", "https://telidraw.com");

// Pages serves every site over TLS, but configure-pages reports http:// whenever it cannot see
// enforcement turned on, and it is the build's job not to bake that into 382 canonicals. An http
// canonical published once is an http canonical indexed, so the scheme is forced here rather than
// inherited.
if (baseUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
{
    baseUrl = string.Concat("https://", baseUrl.AsSpan("http://".Length));
}
var history = int.Parse(ArgOr(args, "--history", "5"));

var baselinesDir = Path.Combine(repo, "NAPLPSTests", "Visual", "Baselines");
var examplesDir = Path.Combine(repo, "Examples");
const string BaselinesRepoPath = "NAPLPSTests/Visual/Baselines";

if (!Directory.Exists(baselinesDir))
{
    Console.Error.WriteLine($"baselines not found at {baselinesDir}");
    return 1;
}

if (Directory.Exists(outDir))
{
    Directory.Delete(outDir, recursive: true);
}

Directory.CreateDirectory(outDir);

var git = new Git(repo);
var assets = new Assets(outDir);
var builtSha = git.CurrentSha();
var builtAt = DateTimeOffset.UtcNow;

Console.WriteLine($"repo   : {repo}");
Console.WriteLine($"out    : {outDir}");
Console.WriteLine($"base   : {baseUrl}");

// ---------------------------------------------------------------- corpus

// Mirrors VisualTestContext.ForcedProdigyDirs: these collections are known-Prodigy even when the
// file lacks the A1 C8 domain marker, so reporting the auto-detected type would mislabel them.
var forcedProdigy = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    "Ads From Preview Disks", "Screens From Preview Disks", "Anthony Wetzel", "Cyd Gorman 1", "Cyd Gorman 2",
};

var renders = new List<RenderInfo>();
var slugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

var baselineFiles = Directory.GetFiles(baselinesDir, "*.apng", SearchOption.AllDirectories).OrderBy(f => f).ToArray();

// Decoding each animation for its poster and thumbnail is nearly all of the corpus pass, and one
// file does not depend on another, so that part runs on every core. The records are then built in
// file order on one thread, so slugs and the output do not depend on which decode ended first.
var decoded = new (byte[] Bytes, byte[] Poster, byte[] Thumb, int Width, int Height, uint Frames, Exception? Error)[baselineFiles.Length];

Parallel.For(0, baselineFiles.Length, i =>
{
    var data = File.ReadAllBytes(baselineFiles[i]);

    try
    {
        var (p, t, width, height, count) = Assets.RepresentativeFrame(data);
        decoded[i] = (data, p, t, width, height, count, null);
    }
    catch (Exception ex)
    {
        decoded[i] = (data, [], [], 0, 0, 0, ex);
    }
});

for (int fileIndex = 0; fileIndex < baselineFiles.Length; fileIndex++)
{
    var rel = Path.GetRelativePath(baselinesDir, baselineFiles[fileIndex]).Replace('\\', '/');
    var sourceRel = rel[..^".apng".Length];
    var collection = rel.Contains('/') ? rel[..rel.IndexOf('/')] : "Root";

    var (bytes, poster, thumb, w, h, frames, error) = decoded[fileIndex];
    decoded[fileIndex] = default;

    if (error is not null)
    {
        Console.Error.WriteLine($"  skip {rel}: {error.Message}");
        continue;
    }

    // Parse the source for metadata before building the record, so the page can say what the file
    // actually is rather than just how big its render came out.
    var sourcePath = Path.Combine(examplesDir, sourceRel.Replace('/', Path.DirectorySeparatorChar));
    var systemType = "Unknown";
    var commandCount = 0;
    long sourceBytes = 0;

    if (File.Exists(sourcePath))
    {
        sourceBytes = new FileInfo(sourcePath).Length;

        try
        {
            var top = sourceRel.Contains('/') ? sourceRel[..sourceRel.IndexOf('/')] : "";
            var forced = forcedProdigy.Contains(top) ? NaplpsSystemType.Prodigy : (NaplpsSystemType?)null;
            var parsed = NaplpsFormat.FromFile(sourcePath, forced);

            systemType = parsed.SystemType.ToString();
            commandCount = parsed.Commands.Count;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"  meta {rel}: {ex.Message}");
        }
    }

    renders.Add(new RenderInfo
    {
        BaselineRelative = rel,
        SourceRelative = sourceRel,
        Slug = Slug(sourceRel, slugs),
        Title = Path.GetFileName(sourceRel),
        Collection = collection,
        Width = w,
        Height = h,
        FrameCount = frames,
        ApngBytes = bytes.Length,
        SourceBytes = sourceBytes,
        SystemType = systemType,
        CommandCount = commandCount,
        ApngAsset = assets.Store(bytes, "r", ".apng"),
        PosterAsset = assets.Store(poster, "p", ".png"),
        ThumbAsset = assets.Store(thumb, "t", ".png"),
    });
}

Console.WriteLine($"corpus : {renders.Count} renders");

// ---------------------------------------------------------------- history

var commits = new List<CommitInfo>();

foreach (var commit in git.CommitsTouching(BaselinesRepoPath, history))
{
    var info = new CommitInfo { Commit = commit, Slug = commit.ShortSha };
    var changed = git.ChangedFiles(commit.Sha, BaselinesRepoPath);
    var pending = new List<(ChangeInfo Change, byte[] Before, byte[] After)>();

    foreach (var repoPath in changed)
    {
        if (!repoPath.EndsWith(".apng", StringComparison.OrdinalIgnoreCase))
        {
            continue;
        }

        var rel = repoPath[(BaselinesRepoPath.Length + 1)..];
        var after = git.FileAt(commit.Sha, repoPath);

        if (after is null)
        {
            info.Removed.Add(Path.GetFileName(rel[..^".apng".Length]));
            continue;
        }

        var before = git.FileAt($"{commit.Sha}^", repoPath);

        var change = new ChangeInfo
        {
            BaselineRelative = rel,
            Slug = Slug(rel[..^".apng".Length], slugs, register: false),
            Title = Path.GetFileName(rel[..^".apng".Length]),
            AfterApngAsset = assets.Store(after, "r", ".apng"),
            IsNew = before is null,
        };

        if (before is not null)
        {
            change.BeforeApngAsset = assets.Store(before, "r", ".apng");
            pending.Add((change, before, after));
        }

        info.Changes.Add(change);
    }

    // The comparisons of one commit run on every core. Their results are stored afterwards in
    // the order of the changed files, on one thread.
    var compared = new (byte[]? Diff, long Total, int ChangedFrames, uint BeforeFrames, uint AfterFrames, Exception? Error)[pending.Count];

    Parallel.For(0, pending.Count, i =>
    {
        try
        {
            var (diff, total, changedFrames, bf, af) = Assets.Compare(pending[i].Before, pending[i].After);
            compared[i] = (diff, total, changedFrames, bf, af, null);
        }
        catch (Exception ex)
        {
            compared[i] = (null, 0, 0, 0, 0, ex);
        }
    });

    for (int i = 0; i < pending.Count; i++)
    {
        var change = pending[i].Change;
        var (diff, total, changedFrames, bf, af, error) = compared[i];

        if (error is not null)
        {
            change.Note = $"diff unavailable: {error.Message}";
            continue;
        }

        change.DiffPixels = total;
        change.ChangedFrames = changedFrames;
        change.BeforeFrames = bf;
        change.AfterFrames = af;

        if (diff is not null)
        {
            change.DiffAsset = assets.Store(diff, "d", ".png");
        }
        else if (total == 0 && bf != af)
        {
            change.Note = "frame count changed; overlapping frames identical";
        }
    }

    info.Changes.Sort((x, y) => y.DiffPixels.CompareTo(x.DiffPixels));
    commits.Add(info);
    Console.WriteLine($"commit : {commit.ShortSha} {info.Changes.Count} changed");
}

// ---------------------------------------------------------------- emit

Pages.WriteStyle(outDir);
Pages.WritePlayer(outDir);
Pages.WritePrivacy(outDir, baseUrl, builtSha, builtAt);
Home.Write(outDir, baseUrl, repo, renders, builtSha, builtAt);
Pages.WriteGallery(outDir, baseUrl, renders, commits, builtSha, builtAt);
Pages.WriteRenderPages(outDir, baseUrl, renders, builtSha, builtAt);
Pages.WriteChangeIndex(outDir, baseUrl, commits, builtSha, builtAt);
Pages.WriteCommitPages(outDir, baseUrl, commits, builtSha, builtAt);
Pages.WriteSitemap(outDir, baseUrl, renders, commits);
Pages.WriteRobots(outDir, baseUrl);
Pages.WriteFeed(outDir, baseUrl, commits);

var siteBytes = Directory.GetFiles(outDir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
Console.WriteLine($"assets : {assets.Count} files, {Html.Bytes(assets.BytesWritten)}");
Console.WriteLine($"site   : {Html.Bytes(siteBytes)} total");

return 0;

static string ArgOr(string[] args, string name, string fallback)
{
    var i = Array.IndexOf(args, name);

    return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
}

static string Slug(string relative, HashSet<string> taken, bool register = true)
{
    var s = new StringBuilder();

    foreach (var c in relative.ToLowerInvariant())
    {
        s.Append(char.IsLetterOrDigit(c) ? c : '-');
    }

    var basis = s.ToString().Trim('-');

    while (basis.Contains("--"))
    {
        basis = basis.Replace("--", "-");
    }

    if (!register)
    {
        return basis;
    }

    var candidate = basis;
    int n = 2;

    while (!taken.Add(candidate))
    {
        candidate = $"{basis}-{n++}";
    }

    return candidate;
}
