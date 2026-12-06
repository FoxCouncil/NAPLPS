// naplps_history.td — Animated intro video to the history of NAPLPS
// Covers Telidon (1978), ANSI X3.110-1983, Japan Rail Shinkansen (1986),
// Prodigy (1988), BBS & Packet Radio (1989-90s), and Telidraw preservation.
//
// Compile: Telidraw compile Examples/telidraw/naplps_history.td -o naplps_history.nap
// Export:  Telidraw export naplps_history.nap --format=apng naplps_history.apng

#coord fractions

// ---- Palette aliases (16-color custom videotex CLUT) ----------------
palette black   = 0
palette navy    = 1
palette slate   = 2
palette silver  = 3
palette red     = 4
palette crimson = 5
palette orange  = 6
palette white   = 7
palette blue    = 8
palette sky     = 9
palette cyan    = 10
palette teal    = 11
palette yellow  = 12
palette green   = 13
palette forest  = 14
palette magenta = 15

// ---- Reusable helpers -----------------------------------------------

proc clear_screen(bg) {
  color bg
  move 0 0
  rect 0.996 0.796
}

proc spectrum_bar(y, h) {
  let w = 0.124
  color red
  move 0 y
  rect w h
  color orange
  rect-set (1 * w) y w h
  color yellow
  rect-set (2 * w) y w h
  color green
  rect-set (3 * w) y w h
  color cyan
  rect-set (4 * w) y w h
  color sky
  rect-set (5 * w) y w h
  color blue
  rect-set (6 * w) y w h
  color magenta
  rect-set (7 * w) y 0.128 h
}

proc chapter_header(bar_color, accent_color) {
  color bar_color
  move 0 0.695
  rect 0.996 0.101
  color accent_color
  move 0 0.685
  rect 0.996 0.01
}

proc pause_ticks(n) {
  // Emit spec-valid 7-bit WAIT (61 92 74 = 0x3D 0x5C 0x4A) bracketed by SO/SI
  // so 0x5C is parsed as PDI fixed-format byte, not ASCII '\'.
  SO
  repeat n {
    raw 61 92 74
  }
  SI
}

// =====================================================================
// INIT: Reset, domain, and custom 16-color palette (G, R, B in 0..255)
// =====================================================================

reset
domain 1 3 2

color 0
set-color 0 0 0         // black
color 1
set-color 0 0 85        // navy
color 2
set-color 85 85 85      // slate
color 3
set-color 170 170 170   // silver
color 4
set-color 0 255 0       // red
color 5
set-color 0 170 0       // crimson
color 6
set-color 85 255 0      // orange
color 7
set-color 255 255 255   // white
color 8
set-color 0 0 255       // blue
color 9
set-color 170 85 255    // sky
color 10
set-color 255 0 255     // cyan
color 11
set-color 170 0 170     // teal
color 12
set-color 255 255 0     // yellow
color 13
set-color 255 0 0       // green
color 14
set-color 170 0 85      // forest
color 15
set-color 0 255 255     // magenta

// =====================================================================
// SCENE 0: TITLE CARD — THE HISTORY OF NAPLPS
// =====================================================================

repeat 1 {
  clear_screen navy
}

// CRT border frame
color cyan
rect-set-outline 0.025 0.03 0.946 0.736
color blue
rect-set-outline 0.04 0.045 0.916 0.706

// Top & bottom color spectrum bars
repeat 1 {
  spectrum_bar 0.645 0.035
}
repeat 1 {
  spectrum_bar 0.105 0.025
}

// Vector geometric sunburst rays behind title plaque
color blue
polygon-set 0.50 0.39  0.34 0.635  0.42 0.635
polygon-set 0.50 0.39  0.58 0.635  0.66 0.635
polygon-set 0.50 0.39  0.14 0.50  0.20 0.58
polygon-set 0.50 0.39  0.80 0.58  0.86 0.50

// Dark title plaque for crisp contrast
color black
rect-set 0.08 0.24 0.84 0.35
color yellow
rect-set-outline 0.08 0.24 0.84 0.35

// Main title
color cyan
move 0.19 0.515
text "THE HISTORY OF" 0.044 0.052

color yellow
move 0.19 0.375
text "N A P L P S" 0.056 0.10

color white
move 0.125 0.278
text "North American Presentation Level Protocol Syntax" 0.019 0.032

color silver
move 0.375 0.172
text "1978 - 2026" 0.022 0.034

color cyan
move 0.10 0.06
text "ANSI X3.110-1983  |  1,200 BAUD VECTOR VIDEOTEX" 0.0155 0.026

repeat 1 {
  pause_ticks 16
}

// =====================================================================
// SCENE 1: 1978 — TELIDON (CANADA)
// =====================================================================

clear_screen black
repeat 1 {
  chapter_header crimson white
}

color white
move 0.04 0.72
text "1978: TELIDON (CANADA)" 0.036 0.052

// Left visual: Canadian Flag / Maple Leaf emblem in NAPLPS polygons
color white
rect-set 0.05 0.27 0.40 0.31
color red
rect-set 0.05 0.27 0.10 0.31
rect-set 0.35 0.27 0.10 0.31

// Stylized geometric maple leaf (center 0.25, 0.42)
color red
polygon-set 0.25 0.54  0.22 0.47  0.18 0.49  0.19 0.44  0.16 0.43  0.20 0.38  0.24 0.38  0.24 0.32  0.26 0.32  0.26 0.38  0.30 0.38  0.34 0.43  0.31 0.44  0.32 0.49  0.28 0.47

// Retro Telidon decoder box beneath flag
color slate
rect-set 0.05 0.12 0.40 0.11
color silver
rect-set-outline 0.05 0.12 0.40 0.11
color green
rect-set 0.08 0.16 0.03 0.03
color yellow
rect-set 0.13 0.16 0.03 0.03
color cyan
move 0.19 0.155
text "CRC TELIDON" 0.020 0.032

// Right column: verified facts
color yellow
move 0.50 0.54
text "AUGUST 15, 1978" 0.026 0.040

color white
move 0.50 0.47
text "Born at Canada's CRC" 0.022 0.034
move 0.50 0.42
text "in Ottawa, Ontario." 0.022 0.034

color cyan
move 0.50 0.34
text "ALPHA-GEOMETRIC PDIs:" 0.021 0.033

color silver
move 0.50 0.28
text "Lines, arcs & polygons" 0.020 0.032
move 0.50 0.23
text "instead of blocky tiles." 0.020 0.032
move 0.50 0.17
text "Resolution-independent!" 0.020 0.032

color navy
move 0 0
rect 0.996 0.058
color sky
move 0.03 0.015
text "Sent over 1,200 baud Bell 202 modems & TV VBI (NABTS)" 0.016 0.028

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// SCENE 2: 1983 — ANSI X3.110 & AT&T
// =====================================================================

clear_screen navy
repeat 1 {
  chapter_header blue cyan
}

color white
move 0.04 0.72
text "1983: ANSI X3.110-1983" 0.036 0.052

// Left visual: PDI geometric primitives showcase card
color black
rect-set 0.05 0.11 0.42 0.49
color cyan
rect-set-outline 0.05 0.11 0.42 0.49

// Overlapping vector primitives demonstrating PDI power
color blue
rect-set 0.09 0.34 0.15 0.18
color magenta
polygon-set 0.23 0.52  0.34 0.34  0.14 0.34
// Clean octagonal vector disc/sun
color yellow
polygon-set 0.38 0.52  0.42 0.50  0.44 0.46  0.42 0.42  0.38 0.40  0.34 0.42  0.32 0.46  0.34 0.50
color orange
polygon-set 0.38 0.49  0.405 0.475  0.415 0.46  0.405 0.445  0.38 0.43  0.355 0.445  0.345 0.46  0.355 0.475

// Polyline waveform
color green
move 0.09 0.22
line 0.16 0.30  0.23 0.20  0.30 0.29  0.37 0.21  0.43 0.27

// Vertical tick marks via for-loop
color cyan
for i in 0..5 {
  move (0.09 + i * 0.068) 0.135
  line (0.09 + i * 0.068) 0.18
}

color white
move 0.10 0.555
text "PDI PRIMITIVES" 0.019 0.028

// Right column: verified 1983 standardization facts
color yellow
move 0.51 0.54
text "AT&T + CANADA -> NAPLPS" 0.019 0.035

color white
move 0.51 0.465
text "AT&T added two key" 0.021 0.033
move 0.51 0.415
text "features to Telidon:" 0.021 0.033

color cyan
move 0.51 0.345
text "* DRCS custom fonts" 0.020 0.032
move 0.51 0.29
text "* Reusable Macros" 0.020 0.032

color silver
move 0.51 0.21
text "Standardized 1983 as" 0.020 0.032
move 0.51 0.16
text "ANSI X3.110 & CSA T500." 0.019 0.032

color black
move 0 0
rect 0.996 0.058
color yellow
move 0.03 0.015
text "Featured in BYTE Magazine (Feb-May 1983) & Viewtron Sceptre" 0.0155 0.027

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// SCENE 3: 1986 — JAPAN RAIL & SHINKANSEN
// =====================================================================

clear_screen black
repeat 1 {
  chapter_header blue white
}

color white
move 0.04 0.72
text "1986: JAPAN RAIL & SHINKANSEN" 0.030 0.050

// Scenic Japanese backdrop (sky, rising sun, Mt. Fuji, viaduct, bullet train!)
// Sky box
color navy
rect-set 0.04 0.34 0.92 0.31

// Rising sun
color red
polygon-set 0.80 0.56  0.84 0.54  0.86 0.50  0.84 0.46  0.80 0.44  0.76 0.46  0.74 0.50  0.76 0.54

// Mt. Fuji silhouette + snow cap
color sky
polygon-set 0.18 0.34  0.35 0.56  0.41 0.56  0.58 0.34
color white
polygon-set 0.31 0.50  0.35 0.56  0.41 0.56  0.45 0.50  0.41 0.48  0.38 0.51  0.35 0.48

// Distant green hills
color forest
polygon-set 0.04 0.34  0.15 0.40  0.28 0.34
polygon-set 0.55 0.34  0.72 0.41  0.96 0.34

// Elevated Shinkansen concrete viaduct
color slate
rect-set 0.04 0.30 0.92 0.04
color silver
rect-set 0.04 0.335 0.92 0.01
for p in 0..5 {
  color slate
  rect-set (0.08 + p * 0.16) 0.25 0.05 0.05
}

// 100 Series Shinkansen Bullet Train (iconic white + blue stripe + sharp nose!)
// Main body
color white
polygon-set 0.10 0.345  0.74 0.345  0.88 0.355  0.85 0.385  0.73 0.43  0.10 0.43

// Classic Shinkansen blue stripe
color blue
polygon-set 0.10 0.365  0.83 0.365  0.85 0.378  0.10 0.378
rect-set 0.10 0.415 0.63 0.008

// Cockpit window
color black
polygon-set 0.73 0.395  0.80 0.395  0.77 0.418  0.73 0.418

// Passenger windows (double-decker / coach windows)
color cyan
for w in 0..8 {
  rect-set (0.14 + w * 0.068) 0.390 0.042 0.020
}

// Fact panel below viaduct
color yellow
move 0.04 0.205
text "MARCH 1986: 100 SERIES SHINKANSEN" 0.022 0.034

color white
move 0.04 0.15
text "Onboard NAPLPS videotex terminals (Hitachi B16/EX)" 0.018 0.029
move 0.04 0.105
text "showed timetables, transfers & sightseeing guides!" 0.018 0.029

color navy
move 0 0
rect 0.996 0.058
color cyan
move 0.03 0.015
text "1987: JIS TR001 added Kanji/Kana for Japanese BBS & Nifty-Serve" 0.0148 0.026

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// SCENE 4: 1988 — PRODIGY ONLINE SERVICE
// =====================================================================

clear_screen blue
// Classic Prodigy-inspired yellow/blue/black UI layout!
color yellow
move 0 0.695
rect 0.996 0.101
color black
move 0.04 0.72
text "1988: PRODIGY ONLINE" 0.036 0.052

// Left side: Prodigy-style interactive videotex screen mockup
color black
rect-set 0.04 0.11 0.46 0.50
color white
rect-set-outline 0.04 0.11 0.46 0.50

// Prodigy mock top bar
color blue
rect-set 0.045 0.545 0.45 0.06
color yellow
move 0.07 0.56
text "PRODIGY  [JUMP]" 0.020 0.030

// Prodigy star/diamond emblem
color cyan
polygon-set 0.14 0.51  0.19 0.46  0.14 0.41  0.09 0.46
color yellow
polygon-set 0.14 0.49  0.17 0.46  0.14 0.43  0.11 0.46

// Menu items
color white
move 0.22 0.48
text "1 NEWS" 0.018 0.028
move 0.22 0.43
text "2 WEATHER" 0.018 0.028
move 0.22 0.38
text "3 STOCKS" 0.018 0.028
move 0.22 0.33
text "4 SHOPPING" 0.018 0.028

// Famous Prodigy bottom graphical ad banner!
color crimson
rect-set 0.055 0.125 0.43 0.16
color yellow
rect-set-outline 0.055 0.125 0.43 0.16
color white
move 0.08 0.22
text "SEARS * IBM * CBS" 0.020 0.030
color yellow
move 0.08 0.155
text "GRAPHIC AD BANNER!" 0.019 0.028

// Right side: verified Prodigy history
color yellow
move 0.53 0.55
text "TRINTEX -> PRODIGY" 0.023 0.035

color white
move 0.53 0.48
text "Founded Feb 13, 1984" 0.020 0.031
move 0.53 0.43
text "by IBM, Sears & CBS." 0.020 0.031
move 0.53 0.37
text "Launched 1988 on PCs" 0.020 0.031
move 0.53 0.32
text "(DOS, Windows, Mac)." 0.020 0.031

color yellow
move 0.53 0.24
text "PEAK: ~2 MILLION" 0.023 0.035
move 0.53 0.19
text "SUBSCRIBERS (1994)!" 0.022 0.034

color black
move 0 0
rect 0.996 0.058
color yellow
move 0.03 0.015
text "NAPLPS powered Prodigy's GUI, charts & electronic commerce" 0.0155 0.027

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// SCENE 5: 1989-1990s — BBSes & PACKET RADIO
// =====================================================================

clear_screen black
repeat 1 {
  chapter_header forest green
}

color white
move 0.04 0.72
text "1989-90s: BBS & PACKET RADIO" 0.031 0.050

// Retro CRT monitor bezel on left
color slate
rect-set 0.04 0.13 0.46 0.47
color black
rect-set 0.07 0.21 0.40 0.36
color green
rect-set-outline 0.07 0.21 0.40 0.36

// Live NAPLPS sunset art inside the CRT screen!
color navy
rect-set 0.075 0.39 0.39 0.175
color orange
rect-set 0.075 0.33 0.39 0.06
color yellow
polygon-set 0.27 0.44  0.31 0.42  0.32 0.39  0.22 0.39  0.23 0.42
color forest
polygon-set 0.075 0.33  0.17 0.44  0.26 0.33
polygon-set 0.24 0.33  0.35 0.46  0.465 0.33
color blue
rect-set 0.075 0.215 0.39 0.115
// Water reflection lines
color yellow
move 0.21 0.30
line 0.33 0.30
move 0.23 0.27
line 0.31 0.27
move 0.25 0.24
line 0.29 0.24

// Modem status LEDs on CRT bezel
color green
rect-set 0.08 0.155 0.03 0.025
color red
rect-set 0.13 0.155 0.03 0.025
color yellow
rect-set 0.18 0.155 0.03 0.025
color white
move 0.24 0.152
text "PP3 2400 BAUD" 0.017 0.026

// Right column: BBS & ham radio facts
color green
move 0.53 0.54
text "GRASSROOTS ART SCENE" 0.021 0.034

color white
move 0.53 0.47
text "Shareware DOS viewers" 0.020 0.031
move 0.53 0.42
text "like Microstar PP3" 0.020 0.031
move 0.53 0.37
text "brought NAPLPS to" 0.020 0.031
move 0.53 0.32
text "dial-up BBSes." 0.020 0.031

color cyan
move 0.53 0.24
text "ASCII-NET & HAM RADIO" 0.020 0.032

color silver
move 0.53 0.18
text "Amateurs sent vector" 0.020 0.031
move 0.53 0.13
text "art over packet radio!" 0.020 0.031

color navy
move 0 0
rect 0.996 0.058
color green
move 0.025 0.015
text "Compact byte streams drew full scenes over slow phone lines" 0.0155 0.027

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// SCENE 6: TODAY — TELIDRAW & PRESERVATION
// =====================================================================

clear_screen navy
repeat 1 {
  spectrum_bar 0.746 0.05
}
repeat 1 {
  spectrum_bar 0.00 0.05
}

// Central plaque
color black
rect-set 0.06 0.10 0.88 0.59
color cyan
rect-set-outline 0.06 0.10 0.88 0.59
color blue
rect-set-outline 0.075 0.115 0.85 0.56

color yellow
move 0.18 0.57
text "40+ YEARS OF NAPLPS" 0.033 0.055

color white
move 0.12 0.465
text "From Telidon & Shinkansen to Prodigy" 0.021 0.034
move 0.12 0.405
text "& dial-up BBSes -- vector videotex" 0.021 0.034
move 0.12 0.345
text "pioneered the graphical online world." 0.021 0.034

// Decorative divider
color magenta
move 0.15 0.29
line 0.85 0.29

color cyan
move 0.22 0.21
text "AUTHORED IN TELIDRAW (.td)" 0.022 0.036

color green
move 0.21 0.145
text "ANSI X3.110-1983 LIVES ON!" 0.022 0.036

repeat 1 {
  pause_ticks 22
}
