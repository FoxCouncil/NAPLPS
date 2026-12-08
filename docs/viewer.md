# Viewer

```
https://telidraw.com/viewer/naplps-stream.js
```

ES module. Latest build of `main`. 8.9 MB, loaded once per page. CORS: `*`.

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
| `protocols` | none | WebSocket subprotocols |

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
| `Create(width, height, prodigy)` | returns a session handle |
| `Append(session, chunk)` | `Uint8Array` in; draws each command the chunk completes |
| `Flush(session)` | end of stream; draws the last command |
| `Blit(session, canvas)` | RGBA8888 picture to the canvas; sets the canvas size |
| `Dispose(session)` | frees the session |

## Result of `connect()`

| Member | |
|---|---|
| `socket` | the `WebSocket` |
| `done` | promise; resolves with the event that ended the stream, rejects when the decoder fails |
| `close()` | stops the stream; the canvas keeps its picture |

## Own host

```bash
dotnet publish NAPLPSWasm/NAPLPSWasm.csproj -c Release -o out
cp -r out/wwwroot /var/www/naplps
```

```js
import { connect } from '/naplps/naplps-stream.js';
```

Any static server, any path. Keep `_framework/` beside `naplps-stream.js`. Another origin needs `Access-Control-Allow-Origin` on these files.
