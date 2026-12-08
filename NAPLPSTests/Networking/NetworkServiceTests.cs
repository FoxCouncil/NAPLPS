// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Net.Sockets;
using NAPLPS.Networking;

namespace NAPLPSTests.Networking;

/// <summary>
/// Smoke tests for the TCP NAPLPS bridge. These bind to ephemeral ports on the loopback
/// interface so they're safe to run in CI. Each test cleans up its listener in a finally.
/// </summary>
[TestClass]
public class NetworkServiceTests
{
    private static int FindFreePort()
    {
        // Bind to port 0 to get OS-assigned free port, then release.
        var l = new TcpListener(System.Net.IPAddress.Loopback, 0);
        l.Start();
        int port = ((System.Net.IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    [TestMethod]
    public async Task SendAsync_DeliversBytesToReceivedBuffer()
    {
        int port = FindFreePort();
        using var svc = new NaplpsNetworkService();

        var receivedBytes = new TaskCompletionSource<byte[]>();
        svc.BytesReceived += b => receivedBytes.TrySetResult(b);

        svc.StartListening(port);

        try
        {
            var payload = new byte[] { 0x18, 0x1F, 0xC0, 0xC0, 0xA0, 0xC0, 0xC0 };
            await NaplpsNetworkService.SendAsync("127.0.0.1", port, payload);

            var got = await receivedBytes.Task.WaitAsync(System.TimeSpan.FromSeconds(5));
            CollectionAssert.AreEqual(payload, got, "Receiver got the same bytes the sender sent");

            // Buffer snapshot should match too.
            var snapshot = svc.SnapshotReceivedBuffer();
            CollectionAssert.AreEqual(payload, snapshot);
        }
        finally
        {
            svc.StopListening();
        }
    }

    [TestMethod]
    public void StartListening_Idempotent()
    {
        int port = FindFreePort();
        using var svc = new NaplpsNetworkService();

        svc.StartListening(port);
        Assert.IsTrue(svc.IsListening);

        // Second start on a different port should stop the first cleanly and bind anew.
        int otherPort = FindFreePort();
        svc.StartListening(otherPort);
        Assert.IsTrue(svc.IsListening);

        svc.StopListening();
        Assert.IsFalse(svc.IsListening);
    }

    /// <summary>A server on the loopback interface that hands its one client to the test.</summary>
    private static (TcpListener Listener, int Port) StartServer()
    {
        var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();

        return (listener, ((System.Net.IPEndPoint)listener.LocalEndpoint).Port);
    }

    [TestMethod]
    public async Task ConnectAsync_ReadsTheByteStreamUntilTheRemoteCloses()
    {
        var (listener, port) = StartServer();
        using var svc = new NaplpsNetworkService();

        var closed = new TaskCompletionSource();
        var statuses = new System.Collections.Concurrent.ConcurrentQueue<string>();
        svc.ConnectionClosed += () => closed.TrySetResult();
        svc.StatusChanged += statuses.Enqueue;

        try
        {
            var accept = listener.AcceptTcpClientAsync();
            await svc.ConnectAsync("127.0.0.1", port);

            Assert.IsTrue(svc.IsConnected);

            byte[] first = [0x18, 0x1F, 0x40, 0x40];
            byte[] second = [0x0E, 0x24, 0x49, 0x64, 0x64, 0x0F, 0x41, 0x42];

            using (var remote = await accept.WaitAsync(TimeSpan.FromSeconds(5)))
            {
                var stream = remote.GetStream();

                // Two writes with a gap: the bytes are one ordered stream whatever the chunks.
                await stream.WriteAsync(first);
                await stream.FlushAsync();
                await Task.Delay(100);
                await stream.WriteAsync(second);
                await stream.FlushAsync();
            }

            await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));

            CollectionAssert.AreEqual(first.Concat(second).ToArray(), svc.SnapshotReceivedBuffer());
            Assert.IsFalse(svc.IsConnected, "the connection is over when the remote closes it");
            Assert.IsTrue(statuses.Any(s => s.StartsWith("Connected to 127.0.0.1:")), string.Join(" | ", statuses));
            Assert.IsTrue(statuses.Any(s => s.StartsWith("Remote closed the connection")), string.Join(" | ", statuses));
        }
        finally
        {
            listener.Stop();
        }
    }

    [TestMethod]
    public async Task Disconnect_ClosesTheStreamFromThisSide()
    {
        var (listener, port) = StartServer();
        using var svc = new NaplpsNetworkService();

        var closed = new TaskCompletionSource();
        var received = new TaskCompletionSource<byte[]>();
        var statuses = new System.Collections.Concurrent.ConcurrentQueue<string>();
        svc.ConnectionClosed += () => closed.TrySetResult();
        svc.BytesReceived += b => received.TrySetResult(b);
        svc.StatusChanged += statuses.Enqueue;

        try
        {
            var accept = listener.AcceptTcpClientAsync();
            await svc.ConnectAsync("127.0.0.1", port);

            using var remote = await accept.WaitAsync(TimeSpan.FromSeconds(5));
            await remote.GetStream().WriteAsync(new byte[] { 0x41 });

            CollectionAssert.AreEqual(new byte[] { 0x41 }, await received.Task.WaitAsync(TimeSpan.FromSeconds(5)));

            // The remote keeps the stream open. This side ends it.
            svc.Disconnect();

            await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.IsFalse(svc.IsConnected);
            Assert.IsTrue(statuses.Any(s => s.StartsWith("Disconnected")), string.Join(" | ", statuses));

            // The remote sees the end of the stream.
            var buffer = new byte[1];
            int read = await remote.GetStream().ReadAsync(buffer).AsTask().WaitAsync(TimeSpan.FromSeconds(5));

            Assert.AreEqual(0, read);

            // A second Disconnect does nothing.
            svc.Disconnect();
        }
        finally
        {
            listener.Stop();
        }
    }

    [TestMethod]
    public async Task ConnectAsync_ThrowsWhenNothingListens()
    {
        int port = FindFreePort();
        using var svc = new NaplpsNetworkService();

        var statuses = new System.Collections.Concurrent.ConcurrentQueue<string>();
        svc.StatusChanged += statuses.Enqueue;

        await Assert.ThrowsExactlyAsync<SocketException>(() => svc.ConnectAsync("127.0.0.1", port));

        Assert.IsFalse(svc.IsConnected);
        Assert.IsTrue(statuses.Any(s => s.StartsWith("Connect failed")), string.Join(" | ", statuses));
    }

    [TestMethod]
    public async Task ConnectAsync_ClosesTheStreamThatWasOpen()
    {
        var (listener, port) = StartServer();
        using var svc = new NaplpsNetworkService();

        try
        {
            var firstAccept = listener.AcceptTcpClientAsync();
            await svc.ConnectAsync("127.0.0.1", port);
            using var firstRemote = await firstAccept.WaitAsync(TimeSpan.FromSeconds(5));

            var secondAccept = listener.AcceptTcpClientAsync();
            await svc.ConnectAsync("127.0.0.1", port);
            using var secondRemote = await secondAccept.WaitAsync(TimeSpan.FromSeconds(5));

            // The first stream ended when the second was opened.
            var buffer = new byte[1];
            int read = await firstRemote.GetStream().ReadAsync(buffer).AsTask().WaitAsync(TimeSpan.FromSeconds(5));

            Assert.AreEqual(0, read);
            Assert.IsTrue(svc.IsConnected, "the second stream is open");

            // Bytes of the second stream arrive.
            var received = new TaskCompletionSource<byte[]>();
            svc.BytesReceived += b => received.TrySetResult(b);
            await secondRemote.GetStream().WriteAsync(new byte[] { 0x42 });

            CollectionAssert.AreEqual(new byte[] { 0x42 }, await received.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally
        {
            svc.Disconnect();
            listener.Stop();
        }
    }

    [TestMethod]
    public void ClearReceivedBuffer_Empties()
    {
        using var svc = new NaplpsNetworkService();
        // No data sent; buffer is empty by default. Calling Clear should leave it empty.
        svc.ClearReceivedBuffer();
        Assert.AreEqual(0, svc.SnapshotReceivedBuffer().Length);
    }
}
