# Telidraw: App Store media and copy

Everything the App Store listing needs, for the iPad app and the Mac app.

## Files

| Folder | Holds | Size |
|---|---|---|
| `appstore/ipad/` | 4 screenshots with a caption, ready to upload (iPad 13-inch) | 2064 × 2752 |
| `appstore/mac/` | 5 screenshots with a caption, ready to upload | 2880 × 1800 |
| `screenshots/ipad/` | the same 4 screenshots without a caption | 2064 × 2752 |
| `screenshots/mac/` | the same 5 screenshots without a caption | 2880 × 1800 |
| `icons/ipad-1024.png` | iPad app icon | 1024 × 1024 |
| `icons/mac-1024.png` | Mac app icon | 1024 × 1024 |

The screenshots are PNG with no alpha channel. App Store Connect takes the icon from the build, so the icon files are for reference and for other uses.

## Captions

| Screenshot | Caption | Page shown |
|---|---|---|
| `1-view` | View NAPLPS art from the 1980s | `Examples/canada1.nap` |
| `2-playback` | Step through a page as it draws | Mac: `Examples/canada1.nap`, frame 1,051 of 2,205. iPad: `Examples/telidraw/naplps_history.nap` |
| `3-draw` | Draw with the shapes, colors and text of NAPLPS | `Examples/telidraw/naplps_history.nap` |
| `4-kanji` | Japanese pages, with their kanji | `Examples/dragon.nap` |
| `5-history` (Mac only) | A tour of NAPLPS history is built in | `Examples/telidraw/naplps_history.nap`, frame 6,001 |

## Listing copy

**Name**

Telidraw

**Subtitle** (30 characters at most)

NAPLPS viewer and editor

**Promotional text** (170 characters at most)

Open the vector pictures of Telidon, Prodigy and the BBS years. Watch them draw line by line, as they did over a modem. Then draw your own.

**Description**

Telidraw opens, plays and edits NAPLPS pictures.

NAPLPS (ANSI X3.110-1983) is the vector graphics standard of 1980s videotex. Telidon in Canada, Prodigy in the United States and many bulletin boards sent their pages with it. A NAPLPS page is a list of drawing commands, not a grid of pixels. It draws itself on your screen, shape by shape.

VIEW
• Open .nap files from Telidon, Prodigy and bulletin boards.
• Text is drawn with the stroke fonts of the decoders of the time.
• Japanese pages show their JIS kanji.
• Hundreds of example pages to open.

PLAY
• Watch a page draw at the speed of the line it came over. 1,200 baud is the default.
• Step forward and back through a page, one command at a time.
• WAIT commands, blink and palette animation play.

DRAW
• Lines, rectangles, polygons, arcs, text and fills.
• Palette, texture, text size and blink controls.
• Undo and redo.
• Apple Pencil on iPad.

CONNECT
• Receive a live NAPLPS stream from a server, over TCP or WebSocket.

Telidraw is free and open source. It has no accounts, no ads and no tracking.

**Keywords** (100 characters at most)

NAPLPS,Telidon,Prodigy,videotex,BBS,vector,retro,teletext,1980s,graphics,ANSI,modem

**Category**

Graphics & Design

**Copyright**

2026 FoxCouncil

## Addresses

| Field | Value |
|---|---|
| Support URL | https://github.com/FoxCouncil/NAPLPS/issues |
| Marketing URL | https://telidraw.com |
| Privacy Policy URL | https://telidraw.com/privacy/ |

## App Privacy answers

Data collection: **No, we do not collect data from this app.**

## Notes for App Review

No account or sign-in is needed.

To see a picture: File > Open Example, then pick any page.

To test the network feature: NAPLPS > Network > Connect. The address is filled in already (`wss://serve.telidraw.com/ws/nap`). The app then draws the public NAPLPS stream from that server.

The app asks for local network access (iPad) because a user can connect to a NAPLPS server on their own network.

## How the screenshots were made

- iPad: the app in the iPad Pro 13-inch simulator, status bar set to 9:41.
- Mac: the app's own window content, drawn at twice its size (as a Retina display draws it).
- Captions: white text on `#0d1117`, the screenshot below.
