// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace NAPLPS.Networking;

/// <summary>
/// Lightweight TCP server + client for streaming NAPLPS bytes between this editor and a
/// remote NAPLPS endpoint. NAPLPS was originally designed for videotex terminals over
/// serial / dial-up; this lets the editor act as either a transmitter (push the current
/// document to a viewer) or a receiver (accept a streamed scene and render incrementally).
///
/// TCP is unavailable in a browser, which can neither open a raw socket nor listen on a port. Heads
/// that cannot use this one use <see cref="NaplpsWebSocketClient"/> instead; both derive from
/// <see cref="NaplpsEndpoint"/> so the buffering and events a consumer sees are identical.
/// </summary>
public class NaplpsNetworkService : NaplpsEndpoint
{
    private TcpListener? _listener;
    private CancellationTokenSource? _listenerCts;
    private Task? _listenerTask;
    public bool IsListening => _listener != null;

    private TcpClient? _client;
    private CancellationTokenSource? _clientCts;

    /// <summary>True while a connection made by <see cref="ConnectAsync"/> is open.</summary>
    public bool IsConnected => _client != null;

    /// <summary>
    /// Begin listening for incoming NAPLPS streams on <paramref name="port"/>. Idempotent —
    /// stops any prior listener first. Each accepted client is read until close; bytes are
    /// raised via <see cref="BytesReceived"/> in chunks so the UI can render incrementally.
    /// </summary>
    public void StartListening(int port)
    {
        StopListening();

        _listener = new TcpListener(IPAddress.Any, port);
        _listenerCts = new CancellationTokenSource();
        _listener.Start();

        RaiseStatus($"Listening on port {port}");
        _listenerTask = Task.Run(() => AcceptLoopAsync(_listenerCts.Token));
    }

    public void StopListening()
    {
        try
        {
            _listenerCts?.Cancel();
            _listener?.Stop();
        }
        catch { /* best-effort */ }

        _listener = null;
        _listenerCts = null;
        _listenerTask = null;
        RaiseStatus("Stopped");
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        if (_listener == null) { return; }

        while (!ct.IsCancellationRequested)
        {
            TcpClient client;

            try
            {
                client = await _listener.AcceptTcpClientAsync(ct);
            }
            catch (OperationCanceledException) { return; }
            catch (System.Exception ex) { RaiseStatus($"Accept error: {ex.Message}"); return; }

            // Each client gets its own background read loop. Multiple concurrent senders
            // would interleave bytes — fine for stress test, weird for real use; the editor
            // shows the union of all streams as one rendered canvas.
            _ = Task.Run(() => ReadClientAsync(client, ct), ct);
        }
    }

    private async Task ReadClientAsync(TcpClient client, CancellationToken ct)
    {
        var endpoint = client.Client.RemoteEndPoint?.ToString() ?? "unknown";
        RaiseStatus($"Client connected: {endpoint}");

        try
        {
            using (client)
            using (var stream = client.GetStream())
            {
                var buf = new byte[4096];
                while (!ct.IsCancellationRequested)
                {
                    int n = await stream.ReadAsync(buf, 0, buf.Length, ct);
                    if (n <= 0) { break; }

                    var chunk = new byte[n];
                    System.Array.Copy(buf, chunk, n);

                    Receive(chunk);
                }
            }
        }
        catch (System.Exception ex)
        {
            RaiseStatus($"Read error: {ex.Message}");
        }

        RaiseStatus($"Client disconnected: {endpoint}");
    }

    /// <summary>
    /// Connects to <paramref name="host"/>:<paramref name="port"/> and reads the byte stream that
    /// the remote sends, until <see cref="Disconnect"/> or until the remote closes. The bytes
    /// surface through <see cref="NaplpsEndpoint.BytesReceived"/> as they arrive, in order. A
    /// connection that is open is closed first. Throws when the connection cannot be made.
    /// </summary>
    public async Task ConnectAsync(string host, int port, CancellationToken ct = default)
    {
        Disconnect();

        var client = new TcpClient();

        try
        {
            await client.ConnectAsync(host, port, ct);
        }
        catch (System.Exception ex)
        {
            client.Dispose();
            RaiseStatus($"Connect failed: {ex.Message}");

            throw;
        }

        var cts = new CancellationTokenSource();

        _client = client;
        _clientCts = cts;

        RaiseStatus($"Connected to {host}:{port}");
        _ = Task.Run(() => ReadConnectionAsync(client, cts, $"{host}:{port}"), CancellationToken.None);
    }

    /// <summary>Closes the connection made by <see cref="ConnectAsync"/>, if one is open.</summary>
    public void Disconnect()
    {
        var client = Interlocked.Exchange(ref _client, null);
        var cts = Interlocked.Exchange(ref _clientCts, null);

        if (client == null)
        {
            return;
        }

        try
        {
            cts?.Cancel();
            client.Close();
        }
        catch { /* best-effort */ }
    }

    private async Task ReadConnectionAsync(TcpClient client, CancellationTokenSource cts, string remote)
    {
        string end = "Remote closed the connection";

        try
        {
            using var stream = client.GetStream();
            var buffer = new byte[4096];

            while (!cts.IsCancellationRequested)
            {
                int count = await stream.ReadAsync(buffer, cts.Token);

                if (count <= 0)
                {
                    break;
                }

                Receive(buffer.AsSpan(0, count).ToArray());
            }
        }
        catch (System.Exception ex) when (ex is OperationCanceledException or ObjectDisposedException || cts.IsCancellationRequested)
        {
            end = "Disconnected";
        }
        catch (System.Exception ex)
        {
            end = $"Read error: {ex.Message}";
        }

        if (cts.IsCancellationRequested)
        {
            end = "Disconnected";
        }

        // The remote ended the connection: this side still holds it. A newer connection is not touched.
        if (Interlocked.CompareExchange(ref _client, null, client) == client)
        {
            Interlocked.CompareExchange(ref _clientCts, null, cts);
        }

        client.Dispose();
        cts.Dispose();

        RaiseStatus($"{end}: {remote}");
        RaiseConnectionClosed();
    }

    /// <summary>
    /// Connect to <paramref name="host"/>:<paramref name="port"/> and push <paramref name="bytes"/>
    /// in a single send-and-close. Throws on connection failure; caller should wrap in try.
    /// </summary>
    public static async Task SendAsync(string host, int port, byte[] bytes, CancellationToken ct = default)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(host, port, ct);
        using var stream = client.GetStream();
        await stream.WriteAsync(bytes, 0, bytes.Length, ct);
        await stream.FlushAsync(ct);
    }

    public override void Dispose()
    {
        Disconnect();
        StopListening();
        base.Dispose();
    }
}
