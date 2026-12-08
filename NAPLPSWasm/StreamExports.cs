// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using NAPLPS;

namespace NAPLPSWasm;

/// <summary>
/// The streaming decoder for JavaScript: [JSExport] entry points over
/// <see cref="NaplpsStreamSession"/>, for a web page that has no Blazor in it. The page imports
/// wwwroot/naplps-stream.js, which starts the runtime and calls these methods.
///
/// A session is named by an integer handle, as in the C ABI (NativeExportsCtx). A method that
/// gets a handle that is not in use throws, and so does a method whose session fails; JavaScript
/// sees the exception as an Error. <see cref="Dispose"/> is the exception: it does nothing for a
/// handle that is not in use, so it is safe to call twice.
///
/// The exceptions thrown here carry no parameter name and take no message from the framework:
/// a published build has the framework's message texts trimmed away, and JavaScript would get
/// resource keys in their place.
///
/// The runtime in a browser has one thread and JavaScript calls these methods one at a time:
/// the session table needs no lock.
/// </summary>
[SupportedOSPlatform("browser")]
public static partial class StreamExports
{
    private sealed class Entry(NaplpsStreamSession session)
    {
        public NaplpsStreamSession Session { get; } = session;

        /// <summary>The copy of the picture that a blit gives to JavaScript. Kept between blits.</summary>
        public byte[] Framebuffer { get; } = new byte[session.Width * session.Height * 4];
    }

    private static readonly Dictionary<int, Entry> Sessions = [];

    private static int _nextHandle = 1;

    /// <summary>
    /// The version of the viewer, "major.minor.patch". It is the version of the NAPLPS library
    /// that the viewer is built from, and of the Telidraw applications built with it.
    /// </summary>
    [JSExport]
    public static string Version()
    {
        // The SDK can add "+<commit>" to the informational version.
        string? version = typeof(NaplpsStreamSession).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false).OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion;

        return (version ?? "0.0.0").Split('+')[0];
    }

    /// <summary>
    /// Makes a session with a picture of <paramref name="width"/> by <paramref name="height"/>
    /// pixels, cleared to black. With <paramref name="prodigy"/> the stream is decoded as Prodigy
    /// whatever its first bytes are; without it the system is found from the stream. Returns the
    /// handle of the session.
    /// </summary>
    [JSExport]
    public static int Create(int width, int height, bool prodigy)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(null, $"the width and the height of the picture must be 1 or more, not {width} by {height}");
        }

        // The framebuffer is one array of width x height x 4 bytes: that length must fit an int.
        if ((long)width * height * 4 > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(null, $"a picture of {width} by {height} pixels is too large");
        }

        var entry = new Entry(new NaplpsStreamSession(width, height, prodigy));
        int handle = _nextHandle++;

        Sessions[handle] = entry;

        return handle;
    }

    /// <summary>
    /// Adds a chunk of the byte stream (a Uint8Array) and draws every command that the chunk
    /// completed. A chunk can end anywhere: a command that the end of the chunk cuts is drawn
    /// when its last byte arrives. An empty chunk adds nothing. Returns the number of commands
    /// drawn since the session was made.
    /// </summary>
    [JSExport]
    public static int Append(int session, [JSMarshalAs<JSType.Array<JSType.Number>>] byte[] chunk)
    {
        var entry = Get(session);

        if (chunk is null)
        {
            throw new ArgumentNullException(null, "the chunk must be a Uint8Array");
        }

        if (chunk.Length > 0)
        {
            entry.Session.Append(chunk);
        }

        return Paint(entry.Session);
    }

    /// <summary>
    /// Turns palette animation on or off (off from the start). With it the colour map is live,
    /// as on a terminal with a colour look-up table: a SET COLOR that defines a map entry again
    /// changes what is already drawn in that entry, and BLINK processes run when
    /// <see cref="Tick"/> gives them time. The picture is then the one that the Telidraw editor
    /// shows. Without it a pixel never changes after it is drawn.
    /// </summary>
    [JSExport]
    public static void SetPaletteAnimation(int session, bool on)
    {
        Get(session).Session.PaletteAnimation = on;
    }

    /// <summary>
    /// Gives the BLINK processes of the session <paramref name="milliseconds"/> of time and
    /// draws the picture again when one of them changed a colour. Returns true when the picture
    /// changed: blit it then. Does nothing without palette animation. Blink runs between chunks:
    /// a chunk puts the colours back and starts the processes again.
    /// </summary>
    [JSExport]
    public static bool Tick(int session, int milliseconds)
    {
        if (milliseconds < 0)
        {
            throw new ArgumentOutOfRangeException(null, $"the time of a tick must be 0 or more, not {milliseconds}");
        }

        return Get(session).Session.TickBlink(milliseconds);
    }

    /// <summary>
    /// True when palette animation is on and the stream so far has a BLINK process that has not
    /// ended: the picture changes with time, so keep the session and call <see cref="Tick"/>.
    /// </summary>
    [JSExport]
    public static bool HasBlink(int session)
    {
        return Get(session).Session.HasBlink;
    }

    /// <summary>
    /// Tells the session that the stream has ended, and draws the command that this releases.
    /// The last command of a stream has no byte after it to show that it is complete, so the
    /// decoder holds it until this call. Call it only when no more bytes will come: on a stream
    /// that only pauses, a command that is cut would be drawn as if it were whole. Returns the
    /// number of commands drawn since the session was made.
    /// </summary>
    [JSExport]
    public static int Flush(int session)
    {
        var entry = Get(session);

        entry.Session.Flush();

        return Paint(entry.Session);
    }

    /// <summary>
    /// Puts the picture of the session on a canvas: the RGBA8888 framebuffer (top row first, four
    /// bytes a pixel) goes to the 2D context of <paramref name="canvas"/>, an HTMLCanvasElement or
    /// an OffscreenCanvas. The canvas gets the pixel size of the session.
    /// </summary>
    [JSExport]
    public static void Blit(int session, JSObject canvas)
    {
        var entry = Get(session);

        if (canvas is null)
        {
            throw new ArgumentNullException(null, "the canvas is missing");
        }

        try
        {
            entry.Session.CopyFramebufferTo(entry.Framebuffer);

            BlitToCanvas(canvas, entry.Session.Width, entry.Session.Height, entry.Framebuffer);
        }
        finally
        {
            // The proxy holds the canvas for JavaScript until it is released. It is released
            // here and not when the garbage collector finds it, so that a canvas the page has
            // removed can go.
            canvas.Dispose();
        }
    }

    /// <summary>Ends a session and frees its memory. Does nothing for a handle that is not in use.</summary>
    [JSExport]
    public static void Dispose(int session)
    {
        if (Sessions.Remove(session, out var entry))
        {
            entry.Session.Dispose();
        }
    }

    private static Entry Get(int session)
    {
        if (!Sessions.TryGetValue(session, out var entry))
        {
            throw new ArgumentException($"no stream session has the handle {session}");
        }

        return entry;
    }

    /// <summary>
    /// Draws the commands that are decoded and not yet drawn. Returns the number of commands
    /// drawn since the session was made.
    /// </summary>
    private static int Paint(NaplpsStreamSession session)
    {
        return session.Paint();
    }

    /// <summary>
    /// The JavaScript half of <see cref="Blit"/>. wwwroot/naplps-stream.js supplies it under the
    /// module name "naplps-stream". The pixels are a view of the memory of this runtime that is
    /// valid during the call only: the function copies them.
    /// </summary>
    [JSImport("blit", "naplps-stream")]
    private static partial void BlitToCanvas(JSObject canvas, int width, int height, [JSMarshalAs<JSType.MemoryView>] Span<byte> rgba);
}
