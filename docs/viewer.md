# Viewer

```
https://telidraw.com/viewer/naplps-stream.js
```

ES module. Latest build of `main`. 8.9 MB, loaded once per page. CORS: `*`.

```js
import { version } from 'https://telidraw.com/viewer/naplps-stream.js';

await version();    // "0.13.0": the version of the NAPLPS library and of the Telidraw apps
```

## Any source to canvas

```html
<canvas id="screen"></canvas>
<script type="module">
    import { open } from 'https://telidraw.com/viewer/naplps-stream.js';

    const canvas = document.getElementById('screen');

    await open('pages/welcome.nap', canvas);                    // a file, by address
    await open('https://example.org/art/girl.nap', canvas);     // another origin: needs CORS
    await open('wss://serve.telidraw.com/ws/nap', canvas);      // a live feed
    await open(fileInput.files[0], canvas);                     // a File or a Blob
    await open(new Uint8Array(bytes), canvas);                  // the bytes
</script>
```

| Source | |
|---|---|
| `http:`, `https:`, `blob:`, `data:`, relative address | `.nap` file, drawn as it downloads |
| `ws:`, `wss:` | the same as `connect()` |
| `File`, `Blob` | file from `<input type="file">` or drag and drop |
| `ArrayBuffer`, typed array | bytes |
| `tcp:` | refused: a web page has no TCP. Put a WebSocket in front of the feed. |

```js
const player = await open(source, canvas, { paletteAnimation: true });

await player.done;      // the whole source is on the canvas
player.close();         // stops the download or the stream, and blink
```

One canvas holds one picture: a new `open()` or `connect()` on the canvas ends the one before it.

## WebSocket to canvas

```html
<canvas id="screen"></canvas>
<script type="module">
    import { connect } from 'https://telidraw.com/viewer/naplps-stream.js';

    const player = await connect('wss://example.org/naplps', document.getElementById('screen'));

    // bytes to the server
    player.socket.addEventListener('open', () => player.socket.send(new Uint8Array([0x0D])));

    await player.done;      // the server closed the stream
    player.close();         // or: stop from this side
</script>
```

| Option | Default | |
|---|---|---|
| `width` | `1024` | pixels |
| `height` | `768` | pixels |
| `prodigy` | `false` | `true`: decode as Prodigy |
| `paletteAnimation` | `true` | live colour map: SET COLOR changes what is drawn, BLINK runs. `false`: a pixel never changes after it is drawn |
| `protocols` | none | WebSocket subprotocols |
| `fetch` | none | `open()` only: options of the file request |

```js
const player = await connect(url, canvas, { width: 640, height: 480, prodigy: true });
```

Binary messages only. An `https:` page needs a `wss:` address.

## File to canvas

```html
<canvas id="screen"></canvas>
<script type="module">
    import { load } from 'https://telidraw.com/viewer/naplps-stream.js';

    const naplps = await load();
    const bytes = new Uint8Array(await (await fetch('page.nap')).arrayBuffer());
    const session = naplps.Create(1024, 768, false);

    naplps.Append(session, bytes);
    naplps.Flush(session);
    naplps.Blit(session, document.getElementById('screen'));
    naplps.Dispose(session);
</script>
```

## Any byte source to canvas

```js
import { load } from 'https://telidraw.com/viewer/naplps-stream.js';

const naplps = await load();
const canvas = document.getElementById('screen');
const session = naplps.Create(1024, 768, false);
const reader = (await fetch('/live.nap')).body.getReader();

for (;;) {
    const { done, value } = await reader.read();

    if (done) { break; }

    naplps.Append(session, value);      // Uint8Array, any size
    naplps.Blit(session, canvas);
}

naplps.Flush(session);
naplps.Blit(session, canvas);
naplps.Dispose(session);
```

## Exports of `load()`

| Call | |
|---|---|
| `Version()` | `"0.13.0"` |
| `Create(width, height, prodigy)` | returns a session handle |
| `SetPaletteAnimation(session, on)` | live colour map, off from the start |
| `Append(session, chunk)` | `Uint8Array` in; draws each command the chunk completes |
| `Flush(session)` | end of stream; draws the last command |
| `Tick(session, milliseconds)` | time for BLINK; `true`: the picture changed, blit it |
| `HasBlink(session)` | `true`: a BLINK process runs; keep the session and call `Tick` |
| `Blit(session, canvas)` | RGBA8888 picture to the canvas; sets the canvas size |
| `Dispose(session)` | frees the session |

## Result of `connect()` and `open()`

| Member | |
|---|---|
| `socket` | the `WebSocket` (a WebSocket source only) |
| `done` | promise; resolves when the source has ended and its last picture is on the canvas, rejects when the download or the decoder fails |
| `close()` | stops the stream and blink; the canvas keeps its picture |

## Own host

```bash
dotnet publish NAPLPSWasm/NAPLPSWasm.csproj -c Release -o out
cp -r out/wwwroot /var/www/naplps
```

```js
import { connect } from '/naplps/naplps-stream.js';
```

Any static server, any path. Keep `_framework/` beside `naplps-stream.js`. Another origin needs `Access-Control-Allow-Origin` on these files.
