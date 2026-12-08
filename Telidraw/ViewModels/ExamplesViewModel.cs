// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Net.Http;
using System.Text.Json;
using Telidraw.Services;

namespace Telidraw.ViewModels;

/// <summary>
/// One row of the example tree: a folder with the rows under it, or an example file.
/// </summary>
public partial class ExampleNode(string name, string? relativePath) : ObservableObject
{
    /// <summary>The folder's or the file's own name, without the folders above it.</summary>
    public string Name { get; } = name;

    /// <summary>The site-relative path of an example file ("Examples/blinky.nap"). Null for a folder.</summary>
    public string? RelativePath { get; } = relativePath;

    public bool IsFolder => RelativePath is null;

    /// <summary>The rows under a folder: its folders first, then its files.</summary>
    public ObservableCollection<ExampleNode> Children { get; } = [];

    /// <summary>A folder starts closed.</summary>
    [ObservableProperty]
    private bool isExpanded;

    public override string ToString() => Name;
}

/// <summary>
/// Drives the Open Example dialog: shows the example corpus as a tree of folders and files and
/// lets the user pick a .nap to load. The list comes from the app bundle when the host ships
/// the corpus on disk (<see cref="Shell.BundledExamplesDirectory"/>, iOS), otherwise from the
/// site's manifest (examples.json, written by the Pages build next to the WASM bundle), which
/// resolves against <see cref="Shell.BaseUri"/>, which only the browser head sets.
/// </summary>
public partial class ExamplesViewModel : ObservableObject
{
    /// <summary>The top of the tree: the corpus's folders, closed, then the files that lie in no folder.</summary>
    public ObservableCollection<ExampleNode> Roots { get; } = [];

    [ObservableProperty]
    private ExampleNode? selectedNode;

    [ObservableProperty]
    private string status = "Loading example list…";

    public bool IsCommitted { get; private set; }

    /// <summary>The site-relative path of the chosen example, or null when a folder or nothing is selected.</summary>
    public string? SelectedPath => SelectedNode?.RelativePath;

    /// <summary>Raised when the dialog should close; the hosting view routes it to its shell.</summary>
    public event Action? RequestClose;

    [RelayCommand]
    private void Open()
    {
        if (SelectedNode == null)
        {
            return;
        }

        // Open on a folder opens or closes the folder; only a file ends the dialog.
        if (SelectedNode.IsFolder)
        {
            SelectedNode.IsExpanded = !SelectedNode.IsExpanded;
            return;
        }

        IsCommitted = true;
        RequestClose?.Invoke();
    }

    [RelayCommand]
    private void Cancel()
    {
        RequestClose?.Invoke();
    }

    public async Task LoadAsync()
    {
        if (Shell.BundledExamplesDirectory is { } bundleRoot)
        {
            LoadFromBundle(bundleRoot);
            return;
        }

        if (Shell.BaseUri is not { } baseUri)
        {
            Status = "No example corpus available here.";
            return;
        }

        try
        {
            using var http = new HttpClient();
            var json = await http.GetStringAsync(new Uri(baseUri, "examples.json"));

            // JsonDocument, not JsonSerializer: reflection-based serialization is disabled
            // in the WASM runtime and this is a flat string array anyway.
            using var doc = JsonDocument.Parse(json);
            var paths = doc.RootElement.EnumerateArray().Select(e => e.GetString()).OfType<string>().ToArray();

            Fill(paths);
        }
        catch (Exception ex)
        {
            Status = $"Could not load the example list: {ex.Message}";
        }
    }

    private void LoadFromBundle(string bundleRoot)
    {
        try
        {
            var corpus = IOPath.Combine(bundleRoot, "Examples");

            // Same set and order as the Pages manifest: every .nap under Examples, any case,
            // sorted by repo-relative path.
            var paths = Directory.EnumerateFiles(corpus, "*", SearchOption.AllDirectories)
                .Where(f => IOPath.GetExtension(f).Equals(".nap", StringComparison.OrdinalIgnoreCase))
                .Select(f => IOPath.GetRelativePath(bundleRoot, f).Replace('\\', '/'))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToArray();

            Fill(paths);
        }
        catch (Exception ex)
        {
            Status = $"Could not load the example list: {ex.Message}";
        }
    }

    /// <summary>Shows the examples at these repo-relative paths ("Examples/dir/file.nap") as a tree.</summary>
    public void Fill(IEnumerable<string> paths)
    {
        var list = paths.ToList();

        SelectedNode = null;
        Roots.Clear();

        foreach (var node in BuildTree(list))
        {
            Roots.Add(node);
        }

        Status = $"{list.Count} examples from the repository corpus.";
    }

    /// <summary>
    /// Turns repo-relative paths into a tree. At every level the folders come first and the
    /// files after them; within each group the order of the paths is kept. Every folder is
    /// closed. The shared "Examples/" prefix is not a level of its own.
    /// </summary>
    public static IReadOnlyList<ExampleNode> BuildTree(IEnumerable<string> paths)
    {
        var root = new ExampleNode(string.Empty, null);
        var folders = new Dictionary<string, ExampleNode>(StringComparer.Ordinal) { [string.Empty] = root };

        foreach (var path in paths)
        {
            var shown = path.StartsWith("Examples/", StringComparison.OrdinalIgnoreCase) ? path["Examples/".Length..] : path;
            var parts = shown.Split('/', StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length == 0)
            {
                continue;
            }

            var parent = root;
            var key = string.Empty;

            for (var i = 0; i < parts.Length - 1; i++)
            {
                key = key.Length == 0 ? parts[i] : key + "/" + parts[i];

                if (!folders.TryGetValue(key, out var folder))
                {
                    folder = new ExampleNode(parts[i], null);
                    folders[key] = folder;
                    parent.Children.Add(folder);
                }

                parent = folder;
            }

            parent.Children.Add(new ExampleNode(parts[^1], path));
        }

        PutFoldersFirst(root);

        return [.. root.Children];
    }

    private static void PutFoldersFirst(ExampleNode node)
    {
        var ordered = node.Children.Where(c => c.IsFolder).Concat(node.Children.Where(c => !c.IsFolder)).ToList();

        node.Children.Clear();

        foreach (var child in ordered)
        {
            node.Children.Add(child);

            if (child.IsFolder)
            {
                PutFoldersFirst(child);
            }
        }
    }
}
