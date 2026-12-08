// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

// NAPLPS stream player for a web page (ES module).
//
// Draws a live NAPLPS byte stream on a canvas. The decoder is the NAPLPS library compiled to
// WebAssembly; this module starts it and calls its exports (StreamExports.cs).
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
//     Create(width, height, prodigy)    makes a session and returns its handle
//     Append(session, chunk)            adds a Uint8Array and draws the commands it completed
//     Flush(session)                    ends the stream and draws its last command
//     Blit(session, canvas)             puts the picture (RGBA8888) on a canvas
//     Dispose(session)                  frees the session
//
// connect() does all of this for a WebSocket. Call the exports directly for a stream that comes
// from somewhere else.
export function load() {
    loading ??= (async () => {
        const runtime = await dotnet.create();

        runtime.setModuleImports('naplps-stream', { blit });

        return (await runtime.getAssemblyExports('NAPLPSWasm')).NAPLPSWasm.StreamExports;
    })();

    return loading;
}

// Connects a WebSocket that sends a NAPLPS byte stream in binary messages to a canvas, and
// draws the stream as it arrives. Options: `width` and `height` of the picture in pixels
// (1024 by 768), `prodigy` (true decodes the stream as Prodigy whatever its first bytes are),
// `protocols` (the subprotocols for the WebSocket).
//
// Resolves when the decoder is ready and the socket is made, with:
//
//     socket     the WebSocket, to send bytes to the server or to watch its events
//     done       a promise that resolves when the stream has ended and its last picture is on the
//                canvas, with the event that ended it (the close event of the socket, or its
//                error event when the browser sends no close event); it rejects when the decoder
//                fails
//     close()    stops the stream from this side; the canvas keeps the picture it has
export async function connect(url, canvas, { width = 1024, height = 768, prodigy = false, protocols } = {}) {
    const stream = await load();
    const session = stream.Create(width, height, prodigy);

    let socket;

    try {
        // The cleared screen shows until the first bytes arrive.
        stream.Blit(session, canvas);

        socket = new WebSocket(url, protocols);
    } catch (error) {
        stream.Dispose(session);

        throw error;
    }

    socket.binaryType = 'arraybuffer';

    let pending = 0;        // the animation frame that will draw the canvas, or 0
    let stopped = false;    // close() was called on this side
    let ended = false;      // the session is freed

    // Frees the session. The canvas keeps the picture it has.
    const free = () => {
        ended = true;
        cancelAnimationFrame(pending);
        stream.Dispose(session);
    };

    const done = new Promise((resolve, reject) => {
        socket.addEventListener('message', (event) => {
            // Only binary messages are decoded: a text message cannot carry an 8-bit stream.
            if (ended || !(event.data instanceof ArrayBuffer)) {
                return;
            }

            try {
                stream.Append(session, new Uint8Array(event.data));
            } catch (error) {
                // The decoder cannot go on.
                free();
                socket.close();
                reject(error);

                return;
            }

            // Many chunks can arrive between two frames of the display: one draw shows them all.
            pending ||= requestAnimationFrame(() => {
                pending = 0;
                stream.Blit(session, canvas);
            });
        });

        const finish = (event) => {
            if (ended) {
                return;
            }

            try {
                // The server ended the stream, so its last command is complete: the decoder is
                // told, and draws it. A stream that this side stopped can end inside a command,
                // and that command is not drawn.
                if (!stopped) { stream.Flush(session); }

                stream.Blit(session, canvas);
                resolve(event);
            } catch (error) {
                reject(error);
            } finally {
                free();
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
            socket.close();
        },
    };
}
