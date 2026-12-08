// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

// NAPLPS stream player for a web page (ES module).
//
// Draws NAPLPS on a canvas: a live byte stream from a WebSocket, or a .nap file. The decoder is
// the NAPLPS library compiled to WebAssembly; this module starts it and calls its exports
// (StreamExports.cs).
//
//     <canvas id="screen"></canvas>
//     <script type="module">
//         import { connect } from './naplps-stream.js';
//
//         const player = await connect('wss://example.org/naplps', document.getElementById('screen'));
//
//         await player.done;      // the server closed the stream; the canvas keeps the last picture
//     </script>
//
// open() takes any source: the address of a .nap file, a File, the bytes, or a ws:// or wss://
// address.
//
//         import { open } from './naplps-stream.js';
//
//         const player = await open('pages/welcome.nap', document.getElementById('screen'));
//
// Host the published wwwroot folder as it is: this file with the _framework folder beside it.
// The module finds _framework from its own address, so the folder can be at any path of any
// static server. A page on another origin can import the module when the server sends CORS
// headers for these files.

import { dotnet } from './_framework/dotnet.js';

// One ImageData for each canvas, used again for every blit.
const frames = new WeakMap();

// The JavaScript half of StreamExports.Blit. `rgba` is a view of the memory of the decoder that
// is valid during this call only, so the pixels are copied out before the canvas takes them.
function blit(canvas, width, height, rgba) {
    if (canvas.width !== width) { canvas.width = width; }
    if (canvas.height !== height) { canvas.height = height; }

    let frame = frames.get(canvas);

    if (!frame || frame.image.width !== width || frame.image.height !== height) {
        const image = new ImageData(width, height);

        // The view copies into a Uint8Array only: this one is the memory of the ImageData.
        frame = { image, bytes: new Uint8Array(image.data.buffer) };
        frames.set(canvas, frame);
    }

    rgba.copyTo(frame.bytes);
    canvas.getContext('2d').putImageData(frame.image, 0, 0);
}

let loading = null;

// Starts the decoder, once for the page, and gives its exports:
//
//     Version()                            the version of the viewer: that of the NAPLPS library
//     Create(width, height, prodigy)       makes a session and returns its handle
//     SetPaletteAnimation(session, on)     makes the colour map live (see connect())
//     Append(session, chunk)               adds a Uint8Array and draws the commands it completed
//     Flush(session)                       ends the stream and draws its last command
//     Tick(session, milliseconds)          gives the BLINK processes time; true when the picture changed
//     HasBlink(session)                    true when a BLINK process runs
//     Blit(session, canvas)                puts the picture (RGBA8888) on a canvas
//     Dispose(session)                     frees the session
//
// connect() and open() do all of this. Call the exports directly for a stream that comes from
// somewhere else.
export function load() {
    loading ??= (async () => {
        const runtime = await dotnet.create();

        runtime.setModuleImports('naplps-stream', { blit });

        return (await runtime.getAssemblyExports('NAPLPSWasm')).NAPLPSWasm.StreamExports;
    })();

    return loading;
}

// The version of the viewer, "major.minor.patch": the version of the NAPLPS library it is built
// from, and of the Telidraw applications of the same release.
export async function version() {
    return (await load()).Version();
}

// The unit of a BLINK interval is 100 ms: the picture cannot change more often.
const BLINK_TICK = 100;

// The picture that draws on each canvas. A canvas has one: a new picture ends the one before it,
// which would go on drawing its blink on the same canvas.
const pictures = new WeakMap();

// One picture on one canvas: a session of the decoder, the draw of the canvas once for each
// frame of the display, and the blink clock. connect() and open() feed it.
function begin(stream, canvas, { width = 1024, height = 768, prodigy = false, paletteAnimation = true }) {
    pictures.get(canvas)?.free();

    const session = stream.Create(width, height, prodigy);

    let pending = 0;        // the animation frame that will draw the canvas, or 0
    let clock = 0;          // the interval of the blink clock, or 0
    let freed = false;
    let picture = null;

    const free = () => {
        if (freed) {
            return;
        }

        freed = true;
        cancelAnimationFrame(pending);
        clearInterval(clock);
        stream.Dispose(session);

        if (pictures.get(canvas) === picture) { pictures.delete(canvas); }
    };

    try {
        if (paletteAnimation) {
            stream.SetPaletteAnimation(session, true);
        }

        // The cleared screen shows until the first bytes arrive.
        stream.Blit(session, canvas);
    } catch (error) {
        free();

        throw error;
    }

    if (paletteAnimation) {
        let last = performance.now();
        let rest = 0;

        clock = setInterval(() => {
            const now = performance.now();

            // A blink step draws the whole picture again. After one, the clock rests for the
            // time the draw took, so that the page gets at least half of the time.
            if (now < rest) {
                return;
            }

            // A page in a background tab gets few timer calls: blink does not run to catch up.
            const elapsed = Math.min(Math.round(now - last), 10 * BLINK_TICK);

            last = now;

            if (stream.Tick(session, elapsed)) {
                stream.Blit(session, canvas);
                rest = performance.now() + (performance.now() - now);
            }
        }, BLINK_TICK);
    }

    picture = {
        get freed() { return freed; },

        // Adds bytes. Many chunks can arrive between two frames of the display: one draw shows
        // them all.
        append(bytes) {
            if (freed) {
                return;
            }

            stream.Append(session, bytes);

            pending ||= requestAnimationFrame(() => {
                pending = 0;
                stream.Blit(session, canvas);
            });
        },

        // The stream has ended. With `whole` its last command is complete: the decoder is told,
        // and draws it. The session is freed, unless a BLINK process runs: the picture then
        // changes with time, and the session lives until free() is called.
        end(whole) {
            if (freed) {
                return;
            }

            try {
                if (whole) { stream.Flush(session); }

                cancelAnimationFrame(pending);
                pending = 0;
                stream.Blit(session, canvas);
            } catch (error) {
                free();

                throw error;
            }

            if (!(paletteAnimation && stream.HasBlink(session))) {
                free();
            }
        },

        free,
    };

    pictures.set(canvas, picture);

    return picture;
}

// Connects a WebSocket that sends a NAPLPS byte stream in binary messages to a canvas, and
// draws the stream as it arrives. Options:
//
//     width, height        the picture in pixels (1024 by 768)
//     prodigy              true decodes the stream as Prodigy whatever its first bytes are
//     paletteAnimation     the colour map is live (true): a SET COLOR that defines a map entry
//                          again changes what is already drawn in that entry, and BLINK runs.
//                          The picture is then the one of the Telidraw editor. With false a
//                          pixel never changes after it is drawn.
//     protocols            the subprotocols for the WebSocket
//
// Resolves when the decoder is ready and the socket is made, with:
//
//     socket     the WebSocket, to send bytes to the server or to watch its events
//     done       a promise that resolves when the stream has ended and its last picture is on the
//                canvas, with the event that ended it (the close event of the socket, or its
//                error event when the browser sends no close event); it rejects when the decoder
//                fails
//     close()    stops the stream from this side, and stops blink; the canvas keeps the picture
//                it has
export async function connect(url, canvas, options = {}) {
    const stream = await load();
    const picture = begin(stream, canvas, options);

    let socket;

    try {
        socket = new WebSocket(url, options.protocols);
    } catch (error) {
        picture.free();

        throw error;
    }

    socket.binaryType = 'arraybuffer';

    let stopped = false;    // close() was called on this side
    let ended = false;      // the stream has ended

    const done = new Promise((resolve, reject) => {
        socket.addEventListener('message', (event) => {
            // Only binary messages are decoded: a text message cannot carry an 8-bit stream.
            if (ended || !(event.data instanceof ArrayBuffer)) {
                return;
            }

            // Another picture took the canvas: this stream has nowhere to draw.
            if (picture.freed) {
                stopped = true;
                socket.close();

                return;
            }

            try {
                picture.append(new Uint8Array(event.data));
            } catch (error) {
                // The decoder cannot go on.
                ended = true;
                picture.free();
                socket.close();
                reject(error);
            }
        });

        const finish = (event) => {
            if (ended) {
                return;
            }

            ended = true;

            try {
                // The server ended the stream, so its last command is complete. A stream that
                // this side stopped can end inside a command, and that command is not drawn.
                picture.end(!stopped);

                if (stopped) { picture.free(); }

                resolve(event);
            } catch (error) {
                reject(error);
            }
        };

        socket.addEventListener('close', finish);

        // A close event follows an error event in the same task. A connection that the browser
        // itself blocks (a port or a content policy) gets no close event in some engines: one
        // task later the error event ends the stream.
        socket.addEventListener('error', (event) => setTimeout(() => finish(event), 0));
    });

    return {
        socket,
        done,
        close() {
            stopped = true;

            // After the end of the stream only blink is left to stop. Before it, the close
            // event of the socket draws the last picture and frees the session.
            if (ended) { picture.free(); }

            socket.close();
        },
    };
}

// Draws NAPLPS from any source on a canvas. `source` is one of:
//
//     the address of a .nap file      a string or a URL: http:, https:, blob:, data:, or an
//                                     address relative to the page. The file is drawn as it
//                                     downloads. A file on another origin needs CORS headers.
//     a ws:// or wss:// address       the same as connect()
//     a File or a Blob                a file the user chose (<input type="file">, drag and drop)
//     an ArrayBuffer or a typed array the bytes of a file
//
// A tcp:// address is refused: a web page cannot open a TCP connection. Put a WebSocket in
// front of the TCP feed and give its ws:// or wss:// address.
//
// The options are those of connect(), and `fetch` (the options of the request for a file).
// Resolves with the same object as connect(); `socket` is there for a WebSocket only. `done`
// resolves when the whole source is on the canvas, and rejects when the download or the decoder
// fails.
export async function open(source, canvas, options = {}) {
    const bytesOf = (value) => {
        if (value instanceof ArrayBuffer) { return new Uint8Array(value); }
        if (ArrayBuffer.isView(value)) { return new Uint8Array(value.buffer, value.byteOffset, value.byteLength); }

        return null;
    };

    let address = null;

    if (typeof source === 'string' || source instanceof URL) {
        address = new URL(source, document.baseURI);

        if (address.protocol === 'ws:' || address.protocol === 'wss:') {
            return connect(address.href, canvas, options);
        }

        if (address.protocol === 'tcp:' || address.protocol === 'telnet:') {
            throw new Error(`a web page cannot open a TCP connection (${address.href}): put a WebSocket in front of the feed and open its ws:// or wss:// address`);
        }
    } else if (!(source instanceof Blob) && !bytesOf(source)) {
        throw new TypeError('the source must be an address, a File, a Blob, an ArrayBuffer or a typed array');
    }

    const stream = await load();
    const picture = begin(stream, canvas, options);
    const abort = new AbortController();

    let stopped = false;

    // Gives the picture the bytes of the source, in the parts they come in.
    const feed = async () => {
        if (!address) {
            picture.append(bytesOf(source) ?? new Uint8Array(await source.arrayBuffer()));

            return;
        }

        const response = await fetch(address, { ...options.fetch, signal: abort.signal });

        if (!response.ok) {
            throw new Error(`${address.href} gave HTTP status ${response.status}`);
        }

        const reader = response.body.getReader();

        for (;;) {
            const { done: last, value } = await reader.read();

            if (last || picture.freed) {
                return;
            }

            if (value.byteLength > 0) { picture.append(value); }
        }
    };

    const done = feed().then(
        () => {
            // A source that this side stopped can end inside a command: that command is not drawn.
            if (!stopped) { picture.end(true); }
        },
        (error) => {
            picture.free();

            if (!stopped) { throw error; }
        });

    return {
        done,
        close() {
            stopped = true;
            abort.abort();
            picture.free();
        },
    };
}
