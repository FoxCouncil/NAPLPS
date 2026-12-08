// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using Telidraw.ViewModels;

namespace NAPLPSTests.Editor;

/// <summary>
/// The Open Example picker shows the corpus as a tree: at every level the folders, closed,
/// and then the files.
/// </summary>
[TestClass]
public class ExampleTreeTests
{
    // In the order the manifest gives them: sorted by repo-relative path, upper case first.
    private static readonly string[] Paths =
    [
        "Examples/Ads From Preview Disks/sears-ad.nap",
        "Examples/COLORBAR.NAP",
        "Examples/Tests/char_grid.nap",
        "Examples/Tests/deep/inner.nap",
        "Examples/Tests/rect.nap",
        "Examples/beer.nap",
        "Examples/telidraw/clock.nap",
        "Examples/telidraw/naplps_history.nap",
    ];

    [TestMethod]
    public void TopLevel_FoldersComeBeforeFiles()
    {
        var roots = ExamplesViewModel.BuildTree(Paths);

        CollectionAssert.AreEqual(
            new[] { "Ads From Preview Disks", "Tests", "telidraw", "COLORBAR.NAP", "beer.nap" },
            roots.Select(n => n.Name).ToArray(),
            "the folders in the order of their paths, then the files in the order of theirs");

        Assert.IsTrue(roots.Take(3).All(n => n.IsFolder));
        Assert.IsTrue(roots.Skip(3).All(n => !n.IsFolder));
    }

    [TestMethod]
    public void EveryFolder_StartsClosed()
    {
        static IEnumerable<ExampleNode> All(IEnumerable<ExampleNode> nodes) => nodes.SelectMany(n => new[] { n }.Concat(All(n.Children)));

        var folders = All(ExamplesViewModel.BuildTree(Paths)).Where(n => n.IsFolder).ToList();

        Assert.HasCount(4, folders, "three top-level folders and one inside Tests");
        Assert.IsTrue(folders.All(f => !f.IsExpanded));
    }

    [TestMethod]
    public void InsideAFolder_FoldersComeBeforeFiles()
    {
        var tests = ExamplesViewModel.BuildTree(Paths).Single(n => n.Name == "Tests");

        CollectionAssert.AreEqual(new[] { "deep", "char_grid.nap", "rect.nap" }, tests.Children.Select(n => n.Name).ToArray());
        Assert.AreEqual("Examples/Tests/deep/inner.nap", tests.Children[0].Children.Single().RelativePath);
    }

    [TestMethod]
    public void AFile_KeepsItsWholePath_AFolderHasNone()
    {
        var roots = ExamplesViewModel.BuildTree(Paths);
        var telidraw = roots.Single(n => n.Name == "telidraw");

        Assert.IsNull(telidraw.RelativePath);
        Assert.AreEqual("Examples/telidraw/naplps_history.nap", telidraw.Children.Single(n => n.Name == "naplps_history.nap").RelativePath);
        Assert.AreEqual("Examples/beer.nap", roots.Single(n => n.Name == "beer.nap").RelativePath);
    }

    [TestMethod]
    public void Open_OnAFolder_OpensTheFolderAndKeepsTheDialog()
    {
        var vm = new ExamplesViewModel();
        vm.Fill(Paths);
        bool closed = false;
        vm.RequestClose += () => closed = true;

        var folder = vm.Roots.Single(n => n.Name == "telidraw");
        vm.SelectedNode = folder;
        vm.OpenCommand.Execute(null);

        Assert.IsTrue(folder.IsExpanded);
        Assert.IsFalse(closed);
        Assert.IsFalse(vm.IsCommitted);
        Assert.IsNull(vm.SelectedPath, "a folder is not an example to load");

        vm.OpenCommand.Execute(null);

        Assert.IsFalse(folder.IsExpanded, "Open on the folder again closes it");
    }

    [TestMethod]
    public void Open_OnAFile_EndsTheDialogWithItsPath()
    {
        var vm = new ExamplesViewModel();
        vm.Fill(Paths);
        bool closed = false;
        vm.RequestClose += () => closed = true;

        vm.SelectedNode = vm.Roots.Single(n => n.Name == "telidraw").Children.Single(n => n.Name == "naplps_history.nap");
        vm.OpenCommand.Execute(null);

        Assert.IsTrue(closed);
        Assert.IsTrue(vm.IsCommitted);
        Assert.AreEqual("Examples/telidraw/naplps_history.nap", vm.SelectedPath);
    }

    [TestMethod]
    public void Fill_CountsTheFilesInTheStatusLine()
    {
        var vm = new ExamplesViewModel();
        vm.Fill(Paths);

        Assert.AreEqual("8 examples from the repository corpus.", vm.Status);
        Assert.HasCount(5, vm.Roots);
    }
}
