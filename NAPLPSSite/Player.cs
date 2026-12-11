// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace NAPLPSSite;

/// <summary>
/// The frame-accurate APNG player served with the site.
///
/// Browsers animate APNG but expose no control over it - no seek, no pause, no rate. So the file is
/// decoded in JavaScript instead. The trick that keeps this small: rather than inflating pixel data
/// by hand, each frame's compressed data is re-wrapped as a standalone single-frame PNG and handed
/// to the browser's own decoder via createImageBitmap. No zlib implementation, no filter
/// reconstruction - just chunk surgery and a CRC.
///
/// Frames are stored as dirty rectangles (see ApngWriter), so the decoded bitmaps are small and
/// compositing forward is cheap. Seeking backwards replays from the nearest snapshot of the fully
/// composited canvas; a bounded number of those are kept so a drag on a multi-thousand-frame file
/// does not have to replay the whole animation to move one frame.
///
/// A frame is a change to the frame before it, so a seek has to compose every frame on the way.
/// That is done on a canvas that is not on the page, after the frames on the way are decoded
/// together, and the page gets the finished target frame in one copy. The frames between are
/// never shown.
///
/// Seeks are serialised. A drag emits input events far faster than an async seek completes, and
/// letting them interleave corrupts both the canvas and the frame index.
/// </summary>
public static class Player
{
    public const string FileName = "player.js";

    public static string Script => """
        (function () {
          'use strict';

          console.log("Yip! I'm a foxie!");

          const CRC = (function () {
            const t = new Uint32Array(256);
            for (let n = 0; n < 256; n++) {
              let c = n;
              for (let k = 0; k < 8; k++) { c = (c & 1) ? (0xEDB88320 ^ (c >>> 1)) : (c >>> 1); }
              t[n] = c >>> 0;
            }
            return t;
          })();

          function crc32(bytes) {
            let c = 0xFFFFFFFF;
            for (let i = 0; i < bytes.length; i++) { c = CRC[(c ^ bytes[i]) & 0xFF] ^ (c >>> 8); }
            return (c ^ 0xFFFFFFFF) >>> 0;
          }

          function be32(v) {
            return new Uint8Array([(v >>> 24) & 255, (v >>> 16) & 255, (v >>> 8) & 255, v & 255]);
          }

          function chunk(tag, data) {
            const t = new Uint8Array([tag.charCodeAt(0), tag.charCodeAt(1), tag.charCodeAt(2), tag.charCodeAt(3)]);
            const body = new Uint8Array(4 + data.length);
            body.set(t, 0);
            body.set(data, 4);
            const out = new Uint8Array(8 + data.length + 4);
            out.set(be32(data.length), 0);
            out.set(body, 4);
            out.set(be32(crc32(body)), 8 + data.length);
            return out;
          }

          // Walk the APNG chunk stream, collecting each frame's control block and data.
          function parse(buffer) {
            const d = new Uint8Array(buffer);
            const dv = new DataView(buffer);
            let p = 8, ihdr = null, width = 0, height = 0;
            const extra = [], frames = [];
            let cur = null;

            while (p + 8 <= d.length) {
              const len = dv.getUint32(p);
              const tag = String.fromCharCode(d[p + 4], d[p + 5], d[p + 6], d[p + 7]);
              const data = d.subarray(p + 8, p + 8 + len);

              if (tag === 'IHDR') {
                ihdr = data.slice();
                width = dv.getUint32(p + 8);
                height = dv.getUint32(p + 12);
              } else if (tag === 'PLTE' || tag === 'tRNS' || tag === 'gAMA' || tag === 'sRGB') {
                extra.push({ tag: tag, data: data.slice() });
              } else if (tag === 'fcTL') {
                const v = new DataView(data.buffer, data.byteOffset, data.byteLength);
                cur = {
                  w: v.getUint32(4), h: v.getUint32(8), x: v.getUint32(12), y: v.getUint32(16),
                  dn: v.getUint16(20), dd: v.getUint16(22) || 100,
                  dispose: data[24], blend: data[25], parts: [],
                };
                frames.push(cur);
              } else if (tag === 'IDAT') {
                if (cur) { cur.parts.push(data.slice()); }
              } else if (tag === 'fdAT') {
                if (cur) { cur.parts.push(data.slice(4)); }   // first 4 bytes are the sequence number
              } else if (tag === 'IEND') {
                break;
              }

              p += 12 + len;
            }

            return { width: width, height: height, ihdr: ihdr, extra: extra, frames: frames };
          }

          // Re-wrap one frame as a complete single-frame PNG the browser can decode natively.
          function framePng(a, f) {
            const ihdr = a.ihdr.slice();
            const hv = new DataView(ihdr.buffer, ihdr.byteOffset, ihdr.byteLength);
            hv.setUint32(0, f.w);
            hv.setUint32(4, f.h);

            const parts = [new Uint8Array([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', ihdr)];
            for (const e of a.extra) { parts.push(chunk(e.tag, e.data)); }

            let n = 0;
            for (const q of f.parts) { n += q.length; }
            const idat = new Uint8Array(n);
            let o = 0;
            for (const q of f.parts) { idat.set(q, o); o += q.length; }

            parts.push(chunk('IDAT', idat));
            parts.push(chunk('IEND', new Uint8Array(0)));

            let size = 0;
            for (const q of parts) { size += q.length; }
            const out = new Uint8Array(size);
            let off = 0;
            for (const q of parts) { out.set(q, off); off += q.length; }

            return out;
          }

          class ApngPlayer {
            constructor(root) {
              this.root = root;
              this.src = root.dataset.src;
              this.canvas = root.querySelector('canvas');
              this.view = this.canvas.getContext('2d', { willReadFrequently: false });
              // Frames are composed here, off the page. present() copies the result to the page.
              this.work = document.createElement('canvas');
              this.ctx = this.work.getContext('2d', { willReadFrequently: false });
              this.bitmaps = [];
              this.index = -1;
              this.playing = false;
              // Files carry authentic 1200-baud timing (NaplpsBaud.Default), and the speed
              // control offers LINE RATES, not multipliers: the playback multiplier is the
              // chosen baud over 1200. Default is live - the speed the picture arrived at.
              this.rate = 1;
              this.loop = false;   // deliberately off: a looping animation is hard to read
              this.timer = null;
              this.run = 0;        // counts plays, so the timer chain of an earlier play stops
              this.ended = false;  // true after a play ran to its last frame

              // Seeks are async and a drag fires input events far faster than they complete, so
              // they have to be serialised: a newer seek supersedes whatever is still running.
              this.seekToken = 0;
              this.seeking = null;
              this.dragging = false;

              // Snapshots of the fully composited canvas at intervals. Without them a backward
              // seek has to replay from frame 0, which on a 2400-frame file means thousands of
              // awaited decodes before the first drag step lands.
              this.keys = new Map();
            }

            async load() {
              const res = await fetch(this.src);
              if (!res.ok) { throw new Error('fetch failed: ' + res.status); }

              this.apng = parse(await res.arrayBuffer());
              if (!this.apng.frames.length) { throw new Error('no frames'); }

              this.canvas.width = this.apng.width;
              this.canvas.height = this.apng.height;
              this.work.width = this.apng.width;
              this.work.height = this.apng.height;
              this.ctx.imageSmoothingEnabled = false;
              this.view.imageSmoothingEnabled = false;

              this.total = this.apng.frames.length;
              this.duration = this.apng.frames.reduce((s, f) => s + (f.dn / f.dd), 0);

              // At most ~16 snapshots regardless of length: a full-canvas bitmap is ~3MB, so this
              // trades a bounded amount of memory for a bounded worst-case replay.
              this.keyInterval = this.total > 64 ? Math.ceil(this.total / 16) : 0;

              // Cumulative elapsed time per frame, so the readout does not re-sum on every step.
              this.elapsed = new Array(this.total);
              let acc = 0;
              for (let i = 0; i < this.total; i++) {
                this.elapsed[i] = acc;
                acc += this.apng.frames[i].dn / this.apng.frames[i].dd;
              }

              this.bind();

              // ?frame=N opens the page on frame N (counted from 1, as the readout counts) and
              // does not start the play.
              const want = parseInt(new URLSearchParams(location.search).get('frame'), 10);
              if (want >= 1) {
                await this.seek(want - 1);
              } else {
                await this.seek(0);
                this.play();
              }

              // Decode the rest of the file now, in the background, so that a later seek to any
              // frame finds its frames decoded and has only to compose them.
              this.decode(0, this.total - 1, () => true).catch(() => { /* a seek decodes what it needs */ });
            }

            async bitmap(i) {
              if (!this.bitmaps[i]) {
                const png = framePng(this.apng, this.apng.frames[i]);
                this.bitmaps[i] = await createImageBitmap(new Blob([png], { type: 'image/png' }));
              }
              return this.bitmaps[i];
            }

            // Decodes frames first to last together. The browser decodes them side by side,
            // which a loop that waits for each frame in turn does not let it do.
            async decode(first, last, live) {
              const batch = 256;

              for (let i = first; i <= last && live(); i += batch) {
                const jobs = [];
                for (let j = i; j <= last && j < i + batch; j++) { jobs.push(this.bitmap(j)); }
                await Promise.all(jobs);
              }
            }

            // Copies the composed frame to the canvas on the page.
            present() {
              this.view.clearRect(0, 0, this.canvas.width, this.canvas.height);
              this.view.drawImage(this.work, 0, 0);
            }

            // Draws one decoded frame on top of the composed picture, honouring its blend and
            // dispose ops.
            step(i) {
              const f = this.apng.frames[i];
              let saved = null;

              if (f.dispose === 2) { saved = this.ctx.getImageData(f.x, f.y, f.w, f.h); }
              if (f.blend === 0) { this.ctx.clearRect(f.x, f.y, f.w, f.h); }

              this.ctx.drawImage(this.bitmaps[i], f.x, f.y);

              if (f.dispose === 1) { this.ctx.clearRect(f.x, f.y, f.w, f.h); }
              else if (f.dispose === 2 && saved) { this.ctx.putImageData(saved, f.x, f.y); }
            }

            // Frames are cumulative, so going backwards means replaying - from the nearest snapshot
            // rather than from the start. Each forward step is a small blit because frames carry
            // only their changed rectangle.
            async seek(target) {
              target = Math.max(0, Math.min(this.total - 1, target));
              this.ended = false;

              const token = ++this.seekToken;
              const run = (async () => {
                // Let any in-flight seek unwind first so they cannot interleave on the canvas.
                if (this.seeking) { try { await this.seeking; } catch (e) { /* superseded */ } }
                if (token !== this.seekToken) { return; }

                if (target < this.index || this.index < 0) {
                  const key = this.nearestKey(target);

                  if (key >= 0) {
                    this.ctx.clearRect(0, 0, this.canvas.width, this.canvas.height);
                    this.ctx.drawImage(this.keys.get(key), 0, 0);
                    this.index = key;
                  } else {
                    this.ctx.clearRect(0, 0, this.canvas.width, this.canvas.height);
                    this.index = -1;
                  }
                }

                await this.decode(this.index + 1, target, () => token === this.seekToken);

                // A newer seek arrived while the frames were decoded. Nothing is composed yet,
                // so the canvas and the index still agree, and the newer seek starts from them.
                if (token !== this.seekToken) { return; }

                for (let i = this.index + 1; i <= target; i++) {
                  this.step(i);
                  this.index = i;

                  this.snapshot(i);
                }

                this.index = target;
                this.present();
                this.sync();
              })();

              this.seeking = run;
              return run;
            }

            nearestKey(target) {
              let best = -1;
              for (const k of this.keys.keys()) {
                if (k <= target && k > best) { best = k; }
              }
              return best;
            }

            // A snapshot is a canvas, filled by one copy. createImageBitmap of the canvas took
            // about 47 ms each in WebKit, which was most of the time of a long seek.
            snapshot(i) {
              if (this.keyInterval <= 0 || i % this.keyInterval !== 0 || this.keys.has(i)) { return; }

              try {
                const key = document.createElement('canvas');
                key.width = this.work.width;
                key.height = this.work.height;
                key.getContext('2d').drawImage(this.work, 0, 0);
                this.keys.set(i, key);
              } catch (e) {
                // Snapshots are an optimisation; losing one only costs replay time.
              }
            }

            sync() {
              const elapsed = this.elapsed[Math.max(0, this.index)] || 0;

              // Never fight the user's thumb while they are dragging it.
              if (!this.dragging) { this.scrub.value = this.index; }

              this.label.textContent = 'Frame ' + (this.index + 1).toLocaleString() + ' / ' + this.total.toLocaleString();
              this.time.textContent = elapsed.toFixed(1) + 's / ' + this.duration.toFixed(1) + 's';
              this.playBtn.textContent = this.playing ? '⏸ Pause' : '▶ Play';
              this.playBtn.setAttribute('aria-label', this.playing ? 'Pause' : 'Play');
              this.link();
            }

            // Keeps ?frame=N in the address while a frame is held, so the address can be copied
            // as a link to that frame. A play, and the stop at the end of a play, take it out.
            // The write waits for a pause in the input: a browser allows only so many address
            // changes in a given time, and a drag or a held key makes more than that.
            link() {
              clearTimeout(this.linkTimer);
              this.linkTimer = setTimeout(() => {
                const url = new URL(location.href);
                if (this.playing || this.ended || this.index < 0) { url.searchParams.delete('frame'); }
                else { url.searchParams.set('frame', this.index + 1); }
                if (url.href === location.href) { return; }
                try { history.replaceState(history.state, '', url); } catch (e) { /* the link is a convenience */ }
              }, 250);
            }

            // One frame forward or back from the keyboard. A paused page stays paused. A playing
            // page keeps playing from the new frame, so the right arrow ends a long WAIT at once.
            async nudge(delta) {
              const resume = this.playing && this.index + delta >= 0 && this.index + delta < this.total;
              this.pause();
              await this.seek(this.index + delta);
              if (resume) { this.play(); }
            }

            play() {
              // Fastest is unpaced drawing: the finished picture, immediately.
              if (this.rate <= 0) { this.pause(); this.seek(this.total - 1); return; }

              // Starting from the end replays from the beginning rather than sitting there.
              if (this.index >= this.total - 1) { this.seek(0); }

              this.playing = true;
              const run = ++this.run;
              this.sync();

              // Playback follows a clock, not a timer for each frame. A timer for each frame adds
              // its own overshoot and the decode time to every frame, so the picture falls behind
              // the line rate. clockStart is the time at which frame 0 started at the present rate.
              // It is set again when play starts, when the animation loops and when the rate changes.
              this.clockRate = 0;

              // The time at which frame i ends, on the clock.
              const ends = i => {
                const f = this.apng.frames[i];
                return this.clockStart + (this.elapsed[i] + f.dn / f.dd) * 1000 / this.rate;
              };

              const tick = () => {
                if (!this.playing || run !== this.run) { return; }

                const shown = Math.max(0, this.index);

                if (this.clockRate !== this.rate) {
                  // The frame on the canvas starts now.
                  this.clockStart = performance.now() - this.elapsed[shown] * 1000 / this.rate;
                  this.clockRate = this.rate;
                }

                this.timer = setTimeout(async () => {
                  if (!this.playing || run !== this.run) { return; }

                  const at = Math.max(0, this.index);

                  if (at !== shown || this.clockRate !== this.rate) {
                    // The frame or the rate changed while the timer ran. Start the clock again
                    // from the frame on the canvas.
                    this.clockRate = 0;
                    tick();
                    return;
                  }

                  if (at + 1 >= this.total) {
                    if (!this.loop) { this.ended = true; this.pause(); return; }
                    await this.seek(0);
                    this.clockRate = 0;
                  } else {
                    // Go to the frame that the clock shows now. Frames whose time has passed
                    // are drawn on the way, but not shown.
                    const now = performance.now();
                    let target = at + 1;
                    while (target + 1 < this.total && ends(target) <= now) { target++; }
                    await this.seek(target);
                  }

                  tick();
                }, Math.max(0, ends(shown) - performance.now()));
              };

              tick();
            }

            pause() {
              this.playing = false;
              clearTimeout(this.timer);
              this.sync();
            }

            bind() {
              const q = s => this.root.querySelector(s);
              this.playBtn = q('.p-play');
              this.scrub = q('.p-scrub');
              this.label = q('.p-frame');
              this.time = q('.p-time');

              this.scrub.max = this.total - 1;
              this.scrub.disabled = false;

              this.playBtn.addEventListener('click', () => this.playing ? this.pause() : this.play());
              q('.p-prev').addEventListener('click', async () => { this.pause(); await this.seek(this.index - 1); });
              q('.p-next').addEventListener('click', async () => { this.pause(); await this.seek(this.index + 1); });
              q('.p-start').addEventListener('click', async () => { this.pause(); await this.seek(0); });
              q('.p-end').addEventListener('click', async () => { this.pause(); await this.seek(this.total - 1); });
              // pointerdown/up bracket the drag so sync() leaves the thumb alone in between;
              // 'input' fires continuously during the drag, 'change' catches keyboard and click.
              this.scrub.addEventListener('pointerdown', () => { this.dragging = true; this.pause(); });
              this.scrub.addEventListener('pointerup', () => { this.dragging = false; });
              this.scrub.addEventListener('pointercancel', () => { this.dragging = false; });
              // The value is read before pause(): pause() runs sync(), which puts the thumb back on the
              // present frame unless a pointer drag is on, and a move by the keyboard is not a drag.
              this.scrub.addEventListener('input', () => { const to = +this.scrub.value; this.pause(); this.seek(to); });
              this.scrub.addEventListener('change', () => { this.dragging = false; this.seek(+this.scrub.value); });
              q('.p-rate').addEventListener('change', e => {
                const baud = parseInt(e.target.value, 10);
                this.rate = baud > 0 ? baud / 1200 : 0;
                // Fastest means unpaced drawing: the finished picture, immediately.
                if (this.rate <= 0) { this.pause(); this.seek(this.total - 1); }
              });

              this.loopBtn = q('.p-loop');
              this.loopBtn.addEventListener('click', () => {
                this.loop = !this.loop;
                this.loopBtn.classList.toggle('on', this.loop);
                this.loopBtn.setAttribute('aria-pressed', this.loop ? 'true' : 'false');
                this.loopBtn.title = this.loop ? 'Looping' : 'Play once';
              });

              this.root.querySelectorAll('button, input, select').forEach(el => { el.disabled = false; });

              document.addEventListener('keydown', async e => {
                if (e.target.matches('input, select, textarea')) { return; }
                if (e.key === ' ') { e.preventDefault(); this.playing ? this.pause() : this.play(); }
                else if (e.key === 'ArrowLeft') { e.preventDefault(); await this.nudge(-1); }
                else if (e.key === 'ArrowRight') { e.preventDefault(); await this.nudge(1); }
                else if (e.key === 'Home') { e.preventDefault(); this.pause(); await this.seek(0); }
                else if (e.key === 'End') { e.preventDefault(); this.pause(); await this.seek(this.total - 1); }
              });
            }
          }

          document.querySelectorAll('.player').forEach(root => {
            const player = new ApngPlayer(root);
            player.load().catch(err => {
              // Decoding is a progressive enhancement: if anything goes wrong the page still shows
              // the animation, just without transport controls.
              console.error('APNG player failed', err);
              root.classList.add('failed');
              const img = root.querySelector('.p-fallback');
              if (img) { img.hidden = false; }
            });
          });
        })();
        """;
}
