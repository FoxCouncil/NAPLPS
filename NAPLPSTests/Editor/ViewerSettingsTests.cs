// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Net.Sockets;
using Telidraw.ViewModels;

namespace NAPLPSTests.Editor;

/// <summary>
/// The settings a new session starts with, when the top toolbar shows, the history page that the app carries, and the byte
/// stream connection of the view model. These tests run without a window: what the canvas shows
/// is checked in the app itself.
/// </summary>
[TestClass]
public class ViewerSettingsTests
{
    [TestMethod]
    public void ASessionStartsWithAnimationAndPaletteAnimationOn()
    {
        var vm = new MainWindowViewModel();

        Assert.IsTrue(vm.IsAnimated);
        Assert.IsTrue(vm.IsPaletteAnimationMode);
        Assert.IsFalse(vm.IsTopToolbarVisible, "outside edit mode the toolbar is hidden until it is asked for");
        Assert.IsFalse(vm.IsFullscreen);
        Assert.IsFalse(vm.IsNetworkConnected);
        Assert.AreEqual("wss://serve.telidraw.com/ws/nap", vm.NetworkConnectHost, "the Connect dialog starts with the public stream");
        Assert.AreEqual("127.0.0.1", vm.NetworkRemoteHost, "Send keeps its own TCP address");
        Assert.IsFalse(vm.IsEditorMode);
    }

    [TestMethod]
    public void TheToolbarShowsInEditModeAndOnRequestOutsideIt()
    {
        var vm = new MainWindowViewModel();
        var changes = new List<string?>();
        vm.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        // Edit mode: the toolbar shows, and the view is told.
        vm.IsEditorMode = true;

        Assert.IsTrue(vm.IsTopToolbarVisible);
        CollectionAssert.Contains(changes, nameof(MainWindowViewModel.IsTopToolbarVisible));

        // In edit mode the toggle does nothing: the toolbar stays, and the setting for the
        // time outside edit mode is not changed.
        vm.ToggleTopToolbarCommand.Execute(null);

        Assert.IsTrue(vm.IsTopToolbarVisible);
        Assert.IsFalse(vm.ShowTopToolbarOutsideEditMode);

        // Edit mode ends: the toolbar goes.
        changes.Clear();
        vm.IsEditorMode = false;

        Assert.IsFalse(vm.IsTopToolbarVisible);
        CollectionAssert.Contains(changes, nameof(MainWindowViewModel.IsTopToolbarVisible));

        // Outside edit mode the toggle shows it and hides it.
        changes.Clear();
        vm.ToggleTopToolbarCommand.Execute(null);

        Assert.IsTrue(vm.IsTopToolbarVisible);
        CollectionAssert.Contains(changes, nameof(MainWindowViewModel.IsTopToolbarVisible));

        // A toolbar that was asked for stays through edit mode and after it.
        vm.IsEditorMode = true;
        Assert.IsTrue(vm.IsTopToolbarVisible);

        vm.IsEditorMode = false;
        Assert.IsTrue(vm.IsTopToolbarVisible);

        vm.ToggleTopToolbarCommand.Execute(null);
        Assert.IsFalse(vm.IsTopToolbarVisible);
    }

    [TestMethod]
    public void TheAppCarriesTheHistoryPageOfTheExamples()
    {
        using var resource = typeof(MainWindowViewModel).Assembly.GetManifestResourceStream("Telidraw.naplps_history.nap");

        Assert.IsNotNull(resource, "the history page is a resource of the app");

        using var copy = new MemoryStream();
        resource.CopyTo(copy);

        var example = System.IO.File.ReadAllBytes(Path.Combine(NAPLPSTests.Visual.VisualTestContext.ExamplesDir, "telidraw", "naplps_history.nap"));

        CollectionAssert.AreEqual(example, copy.ToArray(), "the resource is the example itself");

        // The page decodes without an error.
        var page = NaplpsFormat.FromBytes(copy.ToArray());

        Assert.IsFalse(page.IsErrored);
        Assert.IsTrue(page.Commands.Count > 1000, $"{page.Commands.Count} commands");
    }

    [TestMethod]
    public void TheConnectDialogNeedsAHost()
    {
        var dialog = new ConnectDialogViewModel();
        int closes = 0;
        dialog.RequestClose += () => closes++;

        // No host: Connect does not close the dialog.
        dialog.OkCommand.Execute(null);

        Assert.IsFalse(dialog.IsCommitted);
        Assert.AreEqual(0, closes);

        dialog.Host = "bbs.example.org";
        dialog.Port = 23;
        dialog.OkCommand.Execute(null);

        Assert.IsTrue(dialog.IsCommitted);
        Assert.AreEqual(1, closes);

        var cancelled = new ConnectDialogViewModel { Host = "bbs.example.org" };
        cancelled.CancelCommand.Execute(null);

        Assert.IsFalse(cancelled.IsCommitted);
    }

    [TestMethod]
    public async Task TheViewModelConnectsToAByteStreamAndDisconnects()
    {
        var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;

        var vm = new MainWindowViewModel();

        try
        {
            var accept = listener.AcceptTcpClientAsync();

            Assert.IsTrue(await vm.ConnectToStreamAsync("127.0.0.1", port));
            Assert.IsTrue(vm.IsNetworkConnected);
            // The count of bytes received stands next to the host; no byte has come in yet.
            Assert.AreEqual($"Connected: 127.0.0.1:{port} \u00b7 0 B", vm.ConnectionStatus);

            using var remote = await accept.WaitAsync(TimeSpan.FromSeconds(5));

            await vm.DisconnectFromStreamAsync();

            Assert.IsFalse(vm.IsNetworkConnected);
            Assert.IsFalse(vm.IsNetworkReconnecting, "a stream that the user closed is not opened again");
            Assert.AreEqual("Disconnected", vm.ConnectionStatus);

            // The remote sees the end of the stream.
            var buffer = new byte[1];
            int read = await remote.GetStream().ReadAsync(buffer).AsTask().WaitAsync(TimeSpan.FromSeconds(5));

            Assert.AreEqual(0, read);
        }
        finally
        {
            await vm.DisconnectFromStreamAsync();
            listener.Stop();
        }
    }

    [TestMethod]
    public async Task AConnectionThatFailsLeavesTheViewModelDisconnected()
    {
        var probe = new TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start();
        int port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        var vm = new MainWindowViewModel();

        Assert.IsFalse(await vm.ConnectToStreamAsync("127.0.0.1", port));
        Assert.IsFalse(vm.IsNetworkConnected);
        StringAssert.StartsWith(vm.NetworkStatus, "Network: connect failed");
        Assert.AreEqual($"Connect failed: 127.0.0.1:{port}", vm.ConnectionStatus);
        Assert.IsFalse(vm.IsNetworkReconnecting, "a first connection that fails is not tried again");
    }
}
