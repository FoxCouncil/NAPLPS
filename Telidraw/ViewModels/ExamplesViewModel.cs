// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Net.Http;
using System.Text.Json;
using Telidraw.Services;

namespace Telidraw.ViewModels;

/// <summary>
/// Drives the Open Example dialog: lists the example corpus and lets the user pick a
/// .nap to load. The list comes from the app bundle when the host ships the corpus on
/// disk (<see cref="Shell.BundledExamplesDirectory"/>, iOS), otherwise from the site's
/// manifest (examples.json, written by the Pages build next to the WASM bundle), which
/// resolves against <see cref="Shell.BaseUri"/>, which only the browser head sets.
/// </summary>
public partial class ExamplesViewModel : ObservableObject
{
    /// <summary>An entry in the manifest: display name plus the site-relative path.</summary>
    public sealed record ExampleEntry(string Name, string RelativePath)
    {
        public override string ToString() => Name;
    }

    public ObservableCollection<ExampleEntry> Examples { get; } = [];

    [ObservableProperty]
    private ExampleEntry? selectedExample;

    [ObservableProperty]
    private string status = "Loading example list…";

    public bool IsCommitted { get; private set; }

    /// <summary>Raised when the dialog should close; the hosting view routes it to its shell.</summary>
    public event Action? RequestClose;

    [RelayCommand]
    private void Open()
    {
        if (SelectedExample == null)
        {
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

    private void Fill(IEnumerable<string> paths)
    {
        Examples.Clear();

        foreach (var path in paths)
        {
            // Entries are repo-relative ("Examples/blinky.nap"); display them without the
            // shared prefix.
            var name = path.StartsWith("Examples/", StringComparison.OrdinalIgnoreCase) ? path["Examples/".Length..] : path;
            Examples.Add(new ExampleEntry(name, path));
        }

        Status = $"{Examples.Count} examples from the repository corpus.";
    }
}
