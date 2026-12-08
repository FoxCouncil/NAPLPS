// naplps_history.td — Animated intro video to the history of NAPLPS
// 23 slides: Title card + 3 slides per topic + Classic closing card:
//   1. Telidon (1978, Canada's CRC, PDIs, Ida/Vista/Grassroots)
//   2. ANSI X3.110-1983 & AT&T (PDI primitives, ISO 2022, Viewtron/Sceptre/BYTE)
//   3. Japan Rail & Shinkansen (1986 100 Series, Hitachi B16/EX optical net, JIS TR001)
//   4. Prodigy Online Service (1988 launch, $9.95 flat-rate ads, distributed architecture)
//   5. BBSes & Packet Radio (1989-90s PP3, Dave Hughes/BBSCON, AX.25 ham radio)
//   6. Preservation & Revival (UVic/InterAccess, Open Source decoders, Prodigy Reloaded)
//   7. Telidraw (Modern .td DSL, multi-platform editor & designers, FoxCouncil!)
//   8. Classic Closing Card (40+ Years of NAPLPS)
//
// Compile: Telidraw compile Examples/telidraw/naplps_history.td -o Examples/telidraw/naplps_history.nap
// Export:  Telidraw export Examples/telidraw/naplps_history.nap --format=apng naplps_history.apng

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
// TOPIC 1 (SLIDE 1/3): 1978 — TELIDON ORIGINS (CANADA)
// =====================================================================

clear_screen black
repeat 1 {
  chapter_header crimson white
}

color white
move 0.04 0.72
text "1978: TELIDON (CANADA)" 0.034 0.052
color yellow
move 0.89 0.725
text "1/3" 0.024 0.040

// Left visual: Canadian Flag with 11-point Maple Leaf in NAPLPS polygons
// Aligned to exact 1/256 domain grid for zero cumulative rounding drift!
color white
rect-set 12/256 69/256 104/256 79/256
color red
rect-set 12/256 69/256 26/256 79/256
rect-set 90/256 69/256 26/256 79/256

// Official-style 11-point Canadian maple leaf (25 vertices, exact 1/256 symmetry around 64/256)
color red
polygon-set 64/256 141/256  60/256 129/256  55/256 132/256  58/256 115/256  49/256 122/256  48/256 116/256  42/256 114/256  46/256 108/256  44/256 102/256  53/256 99/256  51/256 94/256  62/256 96/256  62/256 77/256  66/256 77/256  66/256 96/256  77/256 94/256  75/256 99/256  84/256 102/256  82/256 108/256  86/256 114/256  80/256 116/256  79/256 122/256  70/256 115/256  73/256 132/256  68/256 129/256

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

// Right column: verified origins
color yellow
move 0.50 0.55
text "AUGUST 15, 1978" 0.026 0.040

color white
move 0.50 0.48
text "Unveiled by Canada's" 0.021 0.033
move 0.50 0.43
text "Dept. of Communications" 0.019 0.032
move 0.50 0.38
text "& CRC in Ottawa." 0.021 0.033

color cyan
move 0.50 0.30
text "FATHER OF TELIDON:" 0.021 0.033

color silver
move 0.50 0.24
text "Herb Bown & CRC team" 0.020 0.032
move 0.50 0.19
text "(O'Brien, Sawchuck," 0.020 0.032
move 0.50 0.14
text "Storey & Warburton)." 0.020 0.032

color navy
move 0 0
rect 0.996 0.058
color sky
move 0.03 0.015
text "Greek 'tele' + 'idon' (seeing at a distance) -- 1,200 baud & VBI" 0.0148 0.026

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 1 (SLIDE 2/3): TELIDON ALPHA-GEOMETRIC PDIs
// =====================================================================

clear_screen black
repeat 1 {
  chapter_header crimson white
}

color white
move 0.04 0.72
text "TELIDON: ALPHA-GEOMETRIC" 0.031 0.052
color yellow
move 0.89 0.725
text "2/3" 0.024 0.040

// Left visual: Side-by-side Mosaic vs Vector PDI comparison!
// Top box: Blocky European Alpha-Mosaic (Prestel / Antiope)
color navy
rect-set 0.05 0.38 0.41 0.24
color slate
rect-set-outline 0.05 0.38 0.41 0.24
color silver
move 0.07 0.575
text "EUROPE: ALPHA-MOSAIC" 0.0165 0.026
// Stair-step blocky triangle
color red
rect-set 0.14 0.41 0.20 0.03
rect-set 0.17 0.44 0.14 0.03
rect-set 0.20 0.47 0.08 0.03
rect-set 0.22 0.50 0.04 0.03
color yellow
move 0.07 0.40
text "Blocky" 0.014 0.022
move 0.335 0.40
text "2x3 cells" 0.013 0.022

// Bottom box: Crisp Telidon Alpha-Geometric PDI
color navy
rect-set 0.05 0.10 0.41 0.24
color cyan
rect-set-outline 0.05 0.10 0.41 0.24
color cyan
move 0.07 0.295
text "TELIDON: VECTOR PDIs" 0.0165 0.026
// Smooth vector triangle + arc/circle + diagonal line
color green
polygon-set 0.12 0.13  0.22 0.27  0.32 0.13
color yellow
polygon-set 0.37 0.26  0.40 0.245  0.415 0.215  0.40 0.185  0.37 0.17  0.34 0.185  0.325 0.215  0.34 0.245
color white
move 0.08 0.14
line 0.43 0.25

// Right column: PDI engineering details
color yellow
move 0.50 0.56
text "1970: IGPL & PDIs" 0.024 0.038

color white
move 0.50 0.49
text "Picture Description" 0.021 0.033
move 0.50 0.44
text "Instructions encoded" 0.021 0.033
move 0.50 0.39
text "lines, arcs & polygons." 0.020 0.032

color cyan
move 0.50 0.31
text "RESOLUTION INDEPENDENT" 0.019 0.032

color silver
move 0.50 0.25
text "Unit screen (0..1) scaled" 0.0185 0.030
move 0.50 0.20
text "to any CRT. Supported" 0.0185 0.030
move 0.50 0.15
text "1-way TV or 2-way modem." 0.0185 0.030

color navy
move 0 0
rect 0.996 0.058
color sky
move 0.03 0.015
text "Norpak Ltd. built MK1 decoders; $27.5M federal fund (1981-83)" 0.0148 0.026

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 1 (SLIDE 3/3): TELIDON FIELD TRIALS — IDA, VISTA & GRASSROOTS
// =====================================================================

clear_screen black
repeat 1 {
  chapter_header crimson white
}

color white
move 0.04 0.72
text "TELIDON: FIELD TRIALS" 0.033 0.052
color yellow
move 0.89 0.725
text "3/3" 0.024 0.040

// Left visual: Canadian Prairies & Grassroots videotex network map
color navy
rect-set 0.05 0.11 0.41 0.51
color sky
rect-set-outline 0.05 0.11 0.41 0.51

// Prairie sky + golden wheat fields + farm barn
color blue
rect-set 0.06 0.37 0.39 0.24
color forest
rect-set 0.06 0.26 0.39 0.11
color yellow
rect-set 0.06 0.21 0.39 0.06
// Red barn silhouette
color crimson
rect-set 0.10 0.27 0.10 0.09
polygon-set 0.09 0.36  0.15 0.42  0.21 0.36
color white
rect-set 0.135 0.285 0.03 0.045

// Modem signal lines from Winnipeg Hub to farms
color cyan
move 0.15 0.42
line 0.33 0.50
move 0.33 0.50
line 0.41 0.35
move 0.33 0.50
line 0.27 0.32

// Winnipeg Hub node
color yellow
rect-set 0.29 0.48 0.08 0.06
color black
move 0.305 0.498
text "MTS" 0.017 0.025

// Stats badge inside graphic
color black
rect-set 0.08 0.125 0.35 0.07
color yellow
rect-set-outline 0.08 0.125 0.35 0.07
color cyan
move 0.105 0.145
text "20,000 FARM PAGES" 0.0165 0.028

// Right column: verified Canadian trials
color yellow
move 0.50 0.56
text "PROJECT IDA (1980)" 0.023 0.036
color white
move 0.50 0.50
text "Manitoba Tel's first" 0.020 0.031
move 0.50 0.455
text "public Telidon trial." 0.020 0.031

color cyan
move 0.50 0.385
text "BELL CANADA VISTA (1981)" 0.0185 0.032
color silver
move 0.50 0.33
text "Largest Canadian trial;" 0.0195 0.030
move 0.50 0.285
text "debuted at Videotex '81." 0.0195 0.030

color green
move 0.50 0.215
text "GRASSROOTS (INFOMART)" 0.020 0.032
color white
move 0.50 0.16
text "Live grain prices & weather" 0.0175 0.029
move 0.50 0.115
text "across MB, SK, AB & N. US." 0.0175 0.029

color navy
move 0 0
rect 0.996 0.058
color sky
move 0.03 0.015
text "CRC ended Telidon Mar 31, 1985 -- its PDIs became NAPLPS!" 0.015 0.026

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 2 (SLIDE 1/3): 1983 — ANSI X3.110 & AT&T
// =====================================================================

clear_screen navy
repeat 1 {
  chapter_header blue cyan
}

color white
move 0.04 0.72
text "1983: ANSI X3.110-1983" 0.034 0.052
color yellow
move 0.89 0.725
text "1/3" 0.024 0.040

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
text "Joint US/Canada standard: ANSI X3.110-1983 / CSA T500-1983" 0.0155 0.027

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 2 (SLIDE 2/3): INSIDE THE PROTOCOL — ISO 2022 & COLOR MODES
// =====================================================================

clear_screen navy
repeat 1 {
  chapter_header blue cyan
}

color white
move 0.04 0.72
text "ANSI X3.110: ARCHITECTURE" 0.031 0.052
color yellow
move 0.89 0.725
text "2/3" 0.024 0.040

// Left visual: ISO 2022 G0-G3 code table + 16-color CLUT diagram
color black
rect-set 0.05 0.11 0.42 0.50
color cyan
rect-set-outline 0.05 0.11 0.42 0.50

color yellow
move 0.08 0.56
text "ISO 2022 IN-USE TABLE" 0.017 0.028

// Four G-set boxes
color blue
rect-set 0.08 0.46 0.17 0.08
color white
move 0.095 0.485
text "G0: ASCII" 0.0155 0.025

color forest
rect-set 0.27 0.46 0.17 0.08
color white
move 0.285 0.485
text "G1: PDI" 0.0155 0.025

color crimson
rect-set 0.08 0.36 0.17 0.08
color white
move 0.095 0.385
text "G2: SUPP" 0.0155 0.025

color teal
rect-set 0.27 0.36 0.17 0.08
color white
move 0.285 0.385
text "G3: DRCS" 0.0155 0.025

// SI / SO arrow label
color cyan
move 0.10 0.315
text "SI=G0   SO=G1   ESC=DESIG" 0.014 0.022

// 16-color CLUT strip (2 rows of 8)
color silver
move 0.08 0.265
text "16-COLOR CLUT & BLINK:" 0.015 0.024
for c in 0..7 {
  color c
  rect-set (0.08 + c * 0.045) 0.20 0.042 0.05
}
for c in 8..15 {
  color c
  rect-set (0.08 + (c - 8) * 0.045) 0.14 0.042 0.05
}

// Right column: protocol mechanics
color yellow
move 0.51 0.56
text "OSI LAYER 6 PROTOCOL" 0.021 0.034

color white
move 0.51 0.49
text "6 graphic primitives:" 0.020 0.032
move 0.51 0.44
text "Point, Line, Arc, Rect," 0.019 0.031
move 0.51 0.39
text "Polygon & Incremental." 0.019 0.031

color cyan
move 0.51 0.315
text "8 CONTROL OPCODES" 0.021 0.033

color silver
move 0.51 0.255
text "Domain, Text, Texture," 0.0195 0.031
move 0.51 0.205
text "Set/Select Color, Wait," 0.0195 0.031
move 0.51 0.155
text "Reset & Blink cycles." 0.0195 0.031

color black
move 0 0
rect 0.996 0.058
color yellow
move 0.03 0.015
text "Bit 7 = 0 marks opcodes; bit 7 = 1 marks multi-byte coordinates" 0.0148 0.026

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 2 (SLIDE 3/3): VIEWTRON, AT&T SCEPTRE & BYTE MAGAZINE (1983)
// =====================================================================

clear_screen navy
repeat 1 {
  chapter_header blue cyan
}

color white
move 0.04 0.72
text "1983: VIEWTRON & SCEPTRE" 0.031 0.052
color yellow
move 0.89 0.725
text "3/3" 0.024 0.040

// Left visual: AT&T Sceptre decoder + CRT TV + wireless keyboard
color slate
rect-set 0.09 0.34 0.34 0.26
color black
rect-set 0.115 0.365 0.25 0.21
color cyan
rect-set-outline 0.115 0.365 0.25 0.21
// Viewtron welcome screen on TV
color yellow
move 0.14 0.51
text "VIEWTRON" 0.023 0.034
color white
move 0.135 0.45
text "1 NEWS" 0.017 0.026
move 0.135 0.41
text "2 BANKING" 0.017 0.026
color green
move 0.135 0.375
text "3 SHOPPING" 0.017 0.026
// TV knobs
color silver
rect-set 0.385 0.51 0.025 0.025
rect-set 0.385 0.46 0.025 0.025

// AT&T Sceptre decoder box
color silver
rect-set 0.08 0.23 0.36 0.08
color black
move 0.10 0.255
text "AT&T SCEPTRE 8088" 0.0175 0.028

// Wireless IR keyboard
color slate
rect-set 0.06 0.11 0.40 0.09
color white
for k in 0..7 {
  rect-set (0.085 + k * 0.045) 0.155 0.032 0.025
  rect-set (0.095 + k * 0.042) 0.122 0.030 0.022
}

// Right column: Viewtron, Gateway & BYTE facts
color yellow
move 0.50 0.56
text "VIEWTRON (OCT 30, 1983)" 0.0195 0.034

color white
move 0.50 0.495
text "Knight-Ridder & AT&T" 0.020 0.031
move 0.50 0.445
text "in South Florida after" 0.020 0.031
move 0.50 0.395
text "Coral Gables trial." 0.020 0.031

color cyan
move 0.50 0.32
text "SCEPTRE: $600 - $900" 0.020 0.032
color silver
move 0.50 0.265
text "Intel 8088, 127K ROM," 0.0195 0.030
move 0.50 0.215
text "48K RAM. Also powered" 0.0195 0.030
move 0.50 0.165
text "LA Times Gateway (1984)." 0.0185 0.030

color black
move 0 0
rect 0.996 0.058
color yellow
move 0.03 0.015
text "Featured in BYTE Magazine's 4-part NAPLPS series (Feb-May 1983)" 0.0148 0.026

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 3 (SLIDE 1/3): 1986 — JAPAN RAIL & SHINKANSEN
// =====================================================================

clear_screen black
repeat 1 {
  chapter_header blue white
}

color white
move 0.04 0.72
text "1986: JAPAN RAIL & SHINKANSEN" 0.028 0.050
color yellow
move 0.89 0.725
text "1/3" 0.024 0.040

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
text "Double-decker 100 Series prototype tested live passenger videotex" 0.0148 0.026

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 3 (SLIDE 2/3): SHINKANSEN OPTICAL NETWORK & HITACHI B16/EX
// =====================================================================

clear_screen black
repeat 1 {
  chapter_header blue white
}

color white
move 0.04 0.72
text "SHINKANSEN: HITACHI B16/EX" 0.030 0.050
color yellow
move 0.89 0.725
text "2/3" 0.024 0.040

// Left visual: Car 7 <-> Car 9 optical multiplex schematic
color navy
rect-set 0.04 0.11 0.44 0.51
color cyan
rect-set-outline 0.04 0.11 0.44 0.51

color yellow
move 0.07 0.565
text "ONBOARD TRAIN NETWORK" 0.017 0.028

// Car 7 box
color white
rect-set 0.07 0.42 0.15 0.11
color blue
rect-set 0.07 0.45 0.15 0.025
color black
move 0.095 0.49
text "CAR 7" 0.018 0.026
move 0.08 0.425
text "B16/EX" 0.015 0.022

// Car 9 box
color white
rect-set 0.30 0.42 0.15 0.11
color blue
rect-set 0.30 0.45 0.15 0.025
color black
move 0.325 0.49
text "CAR 9" 0.018 0.026
move 0.31 0.425
text "B16/EX" 0.015 0.022

// Optical link lines
color yellow
move 0.22 0.49
line 0.30 0.49
color green
move 0.22 0.46
line 0.30 0.46

color cyan
move 0.07 0.365
text "FIBER BUS: 32.064 Mbps" 0.0155 0.025
color green
move 0.07 0.325
text "MODEM LINK: 1,200 bps" 0.0155 0.025

// Passenger keypad mockup
color slate
rect-set 0.11 0.135 0.30 0.16
color silver
rect-set-outline 0.11 0.135 0.30 0.16
color white
move 0.135 0.255
text "PASSENGER KEYPAD" 0.015 0.023
for k in 0..4 {
  color cyan
  rect-set (0.14 + k * 0.05) 0.205 0.036 0.032
  rect-set (0.14 + k * 0.05) 0.155 0.036 0.032
}

// Right column: verified Hitachi Hyoron 1987 engineering facts
color yellow
move 0.51 0.56
text "OPTICAL MULTIPLEXING" 0.021 0.034

color white
move 0.51 0.49
text "Hitachi linked Car 7 &" 0.020 0.031
move 0.51 0.44
text "Car 9 over a 32.064 Mbps" 0.019 0.031
move 0.51 0.39
text "optical digital bus." 0.020 0.031

color cyan
move 0.51 0.315
text "1,200 BPS NAPLPS LINK" 0.020 0.032

color silver
move 0.51 0.255
text "Hitachi B16/EX PCs ran" 0.0195 0.030
move 0.51 0.205
text "NAPLPS with keypad nav" 0.0195 0.030
move 0.51 0.155
text "& auto error-retransmit." 0.019 0.030

color navy
move 0 0
rect 0.996 0.058
color cyan
move 0.03 0.015
text "Source: Hitachi Hyoron (Nov 1987) -- Shinkansen Optical System" 0.0148 0.026

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 3 (SLIDE 3/3): JIS TR001-1987 & JAPANESE VIDEOTEX NETWORKS
// =====================================================================

clear_screen black
repeat 1 {
  chapter_header blue white
}

color white
move 0.04 0.72
text "1987: JIS TR001 & JAPAN BBS" 0.029 0.050
color yellow
move 0.89 0.725
text "3/3" 0.024 0.040

// Left visual: Japanese NAPLPS PC terminal + network hubs
color slate
rect-set 0.05 0.13 0.42 0.49
color black
rect-set 0.08 0.22 0.36 0.36
color sky
rect-set-outline 0.08 0.22 0.36 0.36

// Geometric Torii gate drawn inside Japanese NAPLPS screen!
color red
rect-set 0.13 0.49 0.26 0.028
rect-set 0.155 0.44 0.21 0.020
rect-set 0.175 0.30 0.024 0.19
rect-set 0.32 0.30 0.024 0.19
color yellow
move 0.145 0.535
text "JIS TR001-1987" 0.016 0.025
color cyan
move 0.115 0.25
text "KANJI * KANA * PDI" 0.0145 0.023

// Bottom label on bezel
color white
move 0.12 0.16
text "JAPANESE VIDEOTEX" 0.0165 0.026

// Right column: JIS TR001 & Japanese online scene
color yellow
move 0.51 0.56
text "ISO-2022 JAPANESE EXT." 0.020 0.034

color white
move 0.51 0.49
text "ANSI NAPLPS only carried" 0.019 0.031
move 0.51 0.44
text "7-bit ASCII. JIS TR001" 0.019 0.031
move 0.51 0.39
text "added Kanji, Hiragana &" 0.019 0.031
move 0.51 0.34
text "Katakana code switching." 0.019 0.031

color cyan
move 0.51 0.26
text "NIFTY-SERVE & PC BBS" 0.020 0.032

color silver
move 0.51 0.20
text "Shared art across Japan's" 0.0185 0.030
move 0.51 0.15
text "online networks alongside" 0.0185 0.030
move 0.51 0.105
text "NTT's CAPTAIN videotex." 0.0185 0.030

color navy
move 0 0
rect 0.996 0.058
color cyan
move 0.03 0.015
text "Japanese NAPLPS art communities & archives still live online!" 0.015 0.026

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 4 (SLIDE 1/3): 1988 — PRODIGY ONLINE SERVICE
// =====================================================================

clear_screen blue
// Classic Prodigy-inspired yellow/blue/black UI layout!
color yellow
move 0 0.695
rect 0.996 0.101
color black
move 0.04 0.72
text "1988: PRODIGY ONLINE" 0.034 0.052
color blue
move 0.89 0.725
text "1/3" 0.024 0.040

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
text "White Plains, NY -- CBS exited 1986; regional debut 1988" 0.0155 0.027

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 4 (SLIDE 2/3): PRODIGY — $9.95 FLAT RATE & AD-SUPPORTED MODEL
// =====================================================================

clear_screen blue
color yellow
move 0 0.695
rect 0.996 0.101
color black
move 0.04 0.72
text "PRODIGY: $9.95 FLAT RATE" 0.031 0.052
color blue
move 0.89 0.725
text "2/3" 0.024 0.040

// Left visual: Pricing disruption & growth bar chart
color black
rect-set 0.04 0.11 0.45 0.50
color yellow
rect-set-outline 0.04 0.11 0.45 0.50

color cyan
move 0.07 0.555
text "SUBSCRIBER GROWTH" 0.018 0.029

// Bar chart: 1990 (465K) vs 1994 (2.0M)
color silver
move 0.07 0.49
text "1990: 465K" 0.016 0.025
color sky
rect-set 0.07 0.44 0.11 0.04

color yellow
move 0.07 0.38
text "1994: ~2.0M PEAK" 0.016 0.025
color green
rect-set 0.07 0.33 0.38 0.04

// Flat-rate badge
color crimson
rect-set 0.07 0.14 0.39 0.15
color yellow
rect-set-outline 0.07 0.14 0.39 0.15
color yellow
move 0.095 0.23
text "$9.95 / MONTH" 0.022 0.034
color white
move 0.095 0.165
text "UNLIMITED LOCAL DIAL-UP" 0.0145 0.024

// Right side: business model details
color yellow
move 0.52 0.56
text "DISRUPTING THE METER" 0.020 0.034

color white
move 0.52 0.49
text "Rivals like CompuServe" 0.0195 0.031
move 0.52 0.44
text "billed by the hour." 0.0195 0.031
move 0.52 0.39
text "Prodigy charged $9.95" 0.0195 0.031
move 0.52 0.34
text "flat via local numbers." 0.0195 0.031

color cyan
move 0.52 0.26
text "1988 REGIONAL DEBUT:" 0.0195 0.032
color silver
move 0.52 0.20
text "Atlanta, Hartford &" 0.0195 0.030
move 0.52 0.15
text "San Francisco -> US 1990." 0.018 0.030

color black
move 0 0
rect 0.996 0.058
color yellow
move 0.03 0.015
text "Bottom-screen NAPLPS graphic ads subsidized flat-rate access!" 0.0148 0.026

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 4 (SLIDE 3/3): PRODIGY ARCHITECTURE — RECEPTION SYSTEM
// =====================================================================

clear_screen blue
color yellow
move 0 0.695
rect 0.996 0.101
color black
move 0.04 0.72
text "PRODIGY: ARCHITECTURE" 0.032 0.052
color blue
move 0.89 0.725
text "3/3" 0.024 0.040

// Left visual: Distributed Mainframe -> Regional Cache -> PC Reception System
color black
rect-set 0.04 0.11 0.45 0.50
color white
rect-set-outline 0.04 0.11 0.45 0.50

// Top box: IBM Mainframes
color navy
rect-set 0.08 0.48 0.37 0.095
color cyan
rect-set-outline 0.08 0.48 0.37 0.095
color yellow
move 0.11 0.535
text "IBM MAINFRAME HOST" 0.0165 0.026
color white
move 0.11 0.495
text "News, Mail, Commerce" 0.015 0.023

// Arrow down
color yellow
move 0.265 0.48
line 0.265 0.43

// Middle box: Local Regional Node
color forest
rect-set 0.08 0.335 0.37 0.095
color green
rect-set-outline 0.08 0.335 0.37 0.095
color white
move 0.10 0.39
text "REGIONAL CACHE NODE" 0.016 0.026
color yellow
move 0.10 0.35
text "Cached NAPLPS Pages" 0.015 0.023

// Arrow down
color yellow
move 0.265 0.335
line 0.265 0.285

// Bottom box: Home PC Reception System
color crimson
rect-set 0.08 0.15 0.37 0.135
color yellow
rect-set-outline 0.08 0.15 0.37 0.135
color yellow
move 0.10 0.24
text "RECEPTION SYSTEM" 0.0175 0.027
color white
move 0.10 0.20
text "NAPLPS Vector Engine" 0.015 0.023
color cyan
move 0.10 0.165
text "+ Local P-Code Forms" 0.015 0.023

// Right side: architecture & legacy
color yellow
move 0.52 0.56
text "DISTRIBUTED VIDEOTEX" 0.020 0.034

color white
move 0.52 0.49
text "Local nodes cached" 0.020 0.031
move 0.52 0.44
text "NAPLPS art & ads near" 0.020 0.031
move 0.52 0.39
text "users for snappy 2400" 0.020 0.031
move 0.52 0.34
text "baud dial-up response." 0.020 0.031

color cyan
move 0.52 0.26
text "PRE-WEB CONSUMER GUI" 0.0195 0.032
color silver
move 0.52 0.20
text "Banking, stocks, travel," 0.019 0.030
move 0.52 0.15
text "boards & e-mail ran" 0.019 0.030
move 0.52 0.105
text "on Prodigy 1988-2001." 0.019 0.030

color black
move 0 0
rect 0.996 0.058
color yellow
move 0.03 0.015
text "Prodigy Classic was the largest NAPLPS deployment in history" 0.015 0.026

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 5 (SLIDE 1/3): 1989-1990s — BBSes & MICROSTAR PP3
// =====================================================================

clear_screen black
repeat 1 {
  chapter_header forest green
}

color white
move 0.04 0.72
text "1989-90s: BBS & PACKET RADIO" 0.029 0.050
color yellow
move 0.89 0.725
text "1/3" 0.024 0.040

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

// Right column: BBS & Microstar PP3 facts
color green
move 0.53 0.55
text "GRASSROOTS ART SCENE" 0.021 0.034

color white
move 0.53 0.48
text "Microstar Personality" 0.020 0.031
move 0.53 0.43
text "Plus III (PP3) brought" 0.020 0.031
move 0.53 0.38
text "shareware NAPLPS to" 0.020 0.031
move 0.53 0.33
text "DOS dial-up BBSes." 0.020 0.031

color cyan
move 0.53 0.25
text "ALT+F9 -> NAPLPS MODE" 0.0195 0.032

color silver
move 0.53 0.19
text "Callers saw full vector" 0.0195 0.030
move 0.53 0.14
text "menus & live art over" 0.0195 0.030
move 0.53 0.095
text "ordinary phone modems." 0.0195 0.030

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
// TOPIC 5 (SLIDE 2/3): BBS EVANGELISTS — DAVE HUGHES & ONE BBSCON 1993
// =====================================================================

clear_screen black
repeat 1 {
  chapter_header forest green
}

color white
move 0.04 0.72
text "1993: BBS NAPLPS RENAISSANCE" 0.028 0.050
color yellow
move 0.89 0.725
text "2/3" 0.024 0.040

// Left visual: ONE BBSCON 1993 showcase card with vector art & math plot
color navy
rect-set 0.04 0.11 0.45 0.50
color green
rect-set-outline 0.04 0.11 0.45 0.50

color yellow
move 0.075 0.555
text "ONE BBSCON 1993" 0.020 0.030

// Mini vector art gallery (3 frames)
// Frame 1: Geometric diamond/motif art
color black
rect-set 0.07 0.34 0.18 0.18
color cyan
rect-set-outline 0.07 0.34 0.18 0.18
color orange
polygon-set 0.16 0.50  0.22 0.43  0.16 0.36  0.10 0.43
color yellow
polygon-set 0.16 0.47  0.19 0.43  0.16 0.39  0.13 0.43

// Frame 2: Math/science coordinate plot
color black
rect-set 0.28 0.34 0.18 0.18
color cyan
rect-set-outline 0.28 0.34 0.18 0.18
color silver
move 0.30 0.36
line 0.30 0.50
move 0.30 0.36
line 0.44 0.36
color green
move 0.30 0.37
line 0.33 0.43  0.36 0.47  0.39 0.42  0.42 0.49  0.44 0.46

// Bottom banner inside card
color black
rect-set 0.07 0.14 0.39 0.16
color yellow
rect-set-outline 0.07 0.14 0.39 0.16
color white
move 0.095 0.245
text "ART + MATH + SYMBOLS" 0.0165 0.026
color green
move 0.095 0.195
text "Two-way interactive" 0.016 0.024
color cyan
move 0.095 0.155
text "vector graphics!" 0.016 0.024

// Right column: Dave Hughes & 1993 BBS movement
color green
move 0.52 0.56
text "DAVE HUGHES & BBS ART" 0.020 0.034

color white
move 0.52 0.49
text "At ONE BBSCON 1993," 0.020 0.031
move 0.52 0.44
text "Dave Hughes promoted" 0.020 0.031
move 0.52 0.39
text "NAPLPS beyond one-way" 0.020 0.031
move 0.52 0.34
text "Prodigy & Hawaii FYI." 0.020 0.031

color cyan
move 0.52 0.26
text "SIGGRAPH & EDUCATION" 0.0195 0.032

color silver
move 0.52 0.20
text "Used for Native American" 0.0185 0.030
move 0.52 0.15
text "art (SIGGRAPH / Omni)," 0.0185 0.030
move 0.52 0.105
text "math & foreign scripts." 0.0185 0.030

color navy
move 0 0
rect 0.996 0.058
color green
move 0.025 0.015
text "Low-cost DOS editors turned hobbyists into vector artists" 0.0155 0.027

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 5 (SLIDE 3/3): AMATEUR PACKET RADIO (AX.25) & THE WEB ERA
// =====================================================================

clear_screen black
repeat 1 {
  chapter_header forest green
}

color white
move 0.04 0.72
text "1990s: AX.25 PACKET RADIO" 0.030 0.050
color yellow
move 0.89 0.725
text "3/3" 0.024 0.040

// Left visual: VHF radio tower -> RF waves -> TNC -> Weather Map CRT
color navy
rect-set 0.04 0.11 0.45 0.50
color green
rect-set-outline 0.04 0.11 0.45 0.50

// Radio tower lattice on left
color silver
move 0.11 0.34
line 0.14 0.55
move 0.17 0.34
line 0.14 0.55
move 0.12 0.41
line 0.16 0.41
move 0.13 0.48
line 0.15 0.48
// RF beacon & waves
color yellow
rect-set 0.132 0.55 0.016 0.016
color cyan
move 0.17 0.57
line 0.20 0.55  0.17 0.53
move 0.21 0.585
line 0.25 0.55  0.21 0.515

// TNC box
color slate
rect-set 0.07 0.24 0.16 0.08
color white
move 0.085 0.265
text "AX.25 TNC" 0.0145 0.024

// Link from TNC to Weather CRT
color green
move 0.23 0.28
line 0.28 0.28

// Weather CRT showing NAPLPS radar contour
color black
rect-set 0.28 0.21 0.18 0.26
color cyan
rect-set-outline 0.28 0.21 0.18 0.26
color forest
polygon-set 0.30 0.24  0.35 0.36  0.43 0.33  0.44 0.24
color yellow
polygon-set 0.33 0.38  0.39 0.43  0.44 0.39  0.38 0.35
color red
rect-set 0.37 0.38 0.03 0.025
color white
move 0.295 0.435
text "WX MAP" 0.014 0.022

color yellow
move 0.075 0.14
text "1200 BPS AFSK VHF RF" 0.0165 0.026

// Right column: Packet radio & transition to Web
color green
move 0.52 0.56
text "VECTOR GRAPHICS ON RF" 0.020 0.034

color white
move 0.52 0.49
text "Hams sent NAPLPS maps" 0.020 0.031
move 0.52 0.44
text "& art over 1,200 bps" 0.020 0.031
move 0.52 0.39
text "AFSK AX.25 packet radio" 0.0195 0.031
move 0.52 0.34
text "using TNC modems." 0.020 0.031

color cyan
move 0.52 0.26
text "ECLIPSED BY THE WEB" 0.020 0.032

color silver
move 0.52 0.20
text "Late 1990s HTTP, GIF &" 0.019 0.030
move 0.52 0.15
text "JPEG replaced videotex," 0.019 0.030
move 0.52 0.105
text "leaving 1000s of .NAPs." 0.019 0.030

color navy
move 0 0
rect 0.996 0.058
color green
move 0.025 0.015
text "Archives survived via DOSBox & PP3 -- until modern native tools" 0.0148 0.026

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 6 (SLIDE 1/3): 2014-2020s — UNIVERSITIES & TELIDON ARCHIVES
// =====================================================================

clear_screen black
repeat 1 {
  chapter_header crimson yellow
}

color white
move 0.04 0.72
text "2015+: ARCHIVES & ACADEMIA" 0.029 0.050
color yellow
move 0.89 0.725
text "1/3" 0.024 0.040

// Left visual: Vintage 5.25" floppy disk + rescued Telidon art frame!
color slate
rect-set 0.05 0.14 0.24 0.30
color black
rect-set 0.135 0.255 0.07 0.07
color silver
rect-set-outline 0.135 0.255 0.07 0.07
color black
rect-set 0.155 0.16 0.03 0.07
// Floppy label
color white
rect-set 0.07 0.35 0.20 0.075
color crimson
move 0.08 0.39
text "TELIDON" 0.016 0.025
color black
move 0.085 0.358
text "1983 ART" 0.0145 0.022

// Arrow from floppy to restored gallery frame
color yellow
move 0.295 0.29
line 0.335 0.29

// Restored digital art frame
color navy
rect-set 0.34 0.16 0.14 0.44
color yellow
rect-set-outline 0.34 0.16 0.14 0.44
color cyan
polygon-set 0.41 0.54  0.46 0.42  0.36 0.42
color magenta
polygon-set 0.41 0.44  0.46 0.32  0.36 0.32
color orange
polygon-set 0.41 0.34  0.46 0.22  0.36 0.22
color white
move 0.352 0.175
text "SAVED!" 0.015 0.023

// Title above floppy
color cyan
move 0.05 0.515
text "REMEMBER TOMORROW" 0.0155 0.026
color silver
move 0.05 0.465
text "5.25\" Floppy Rescue" 0.0145 0.023

// Right column: verified university & museum preservation facts
color yellow
move 0.51 0.56
text "UVIC & INTERACCESS" 0.021 0.034

color white
move 0.51 0.49
text "In 2015, John Durno at" 0.0195 0.031
move 0.51 0.44
text "Univ. of Victoria began" 0.0195 0.031
move 0.51 0.39
text "restoring Glenn Howarth" 0.019 0.031
move 0.51 0.34
text "Telidon floppy artworks." 0.019 0.031

color cyan
move 0.51 0.26
text "TORONTO ART ARCHIVES" 0.0195 0.032

color silver
move 0.51 0.20
text "InterAccess (2017-18)," 0.019 0.030
move 0.51 0.15
text "Vtape & Canada Science" 0.019 0.030
move 0.51 0.105
text "& Tech Museum joined in." 0.0185 0.030

color navy
move 0 0
rect 0.996 0.058
color yellow
move 0.03 0.015
text "Rescued using rare Norpak decoders & Microstar MVDI software" 0.0148 0.026

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 6 (SLIDE 2/3): OPEN SOURCE NAPLPS DECODERS & COMMUNITY EFFORTS
// =====================================================================

clear_screen black
repeat 1 {
  chapter_header crimson yellow
}

color white
move 0.04 0.72
text "OPEN SOURCE NAPLPS EFFORTS" 0.028 0.050
color yellow
move 0.89 0.725
text "2/3" 0.024 0.040

// Left visual: 4 community open-source / preservation cards
color navy
rect-set 0.04 0.47 0.44 0.14
color cyan
rect-set-outline 0.04 0.47 0.44 0.14
color yellow
move 0.065 0.56
text "TelidonP5 / naplps.js" 0.0165 0.026
color white
move 0.065 0.505
text "Nick Fox-Gieg (2018) JS/p5" 0.0145 0.023

color navy
rect-set 0.04 0.35 0.44 0.105
color green
rect-set-outline 0.04 0.35 0.44 0.105
color green
move 0.065 0.41
text "ajwm-naplps (Java)" 0.0165 0.025
color silver
move 0.065 0.368
text "Early .nap / .pdi viewer" 0.0145 0.022

color navy
rect-set 0.04 0.23 0.44 0.105
color orange
rect-set-outline 0.04 0.23 0.44 0.105
color orange
move 0.065 0.29
text "JIS TR001 Viewers (JP)" 0.0165 0.025
color silver
move 0.065 0.248
text "Kanji & Nifty-Serve tools" 0.0145 0.022

color navy
rect-set 0.04 0.11 0.44 0.105
color magenta
rect-set-outline 0.04 0.11 0.44 0.105
color magenta
move 0.065 0.17
text "DOSBox + Microstar PP3" 0.0165 0.025
color silver
move 0.065 0.128
text "UVic emulated slideshow" 0.0145 0.022

// Right column: the open-source challenge
color yellow
move 0.51 0.56
text "MANY PASSIONATE ATTEMPTS" 0.0185 0.034

color white
move 0.51 0.49
text "Developers, artists &" 0.020 0.031
move 0.51 0.44
text "historians built JS," 0.020 0.031
move 0.51 0.39
text "Java & DOSBox tools to" 0.020 0.031
move 0.51 0.34
text "keep .NAP art visible." 0.020 0.031

color cyan
move 0.51 0.26
text "THE 1983 SPEC MOUNTAIN" 0.019 0.032

color silver
move 0.51 0.20
text "Full ANSI X3.110 (DRCS," 0.0185 0.030
move 0.51 0.15
text "Macros, Blink, Text &" 0.0185 0.030
move 0.51 0.105
text "Textures) stayed elusive." 0.0185 0.030

color navy
move 0 0
rect 0.996 0.058
color yellow
move 0.03 0.015
text "Every open-source viewer helped pave the road to preservation" 0.0148 0.026

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 6 (SLIDE 3/3): PRODIGY RELOADED (2014-2022+)
// =====================================================================

clear_screen blue
color yellow
move 0 0.695
rect 0.996 0.101
color black
move 0.04 0.72
text "2022: PRODIGY RELOADED" 0.032 0.052
color blue
move 0.89 0.725
text "3/3" 0.024 0.040

// Left visual: Prodigy Reloaded modern server <-> DOS Reception System!
color black
rect-set 0.04 0.11 0.45 0.50
color yellow
rect-set-outline 0.04 0.11 0.45 0.50

// Top banner inside card
color crimson
rect-set 0.055 0.53 0.42 0.065
color yellow
move 0.08 0.548
text "PRODIGY RELOADED!" 0.0195 0.030

// Tool pipeline boxes: STAGE.DAT -> CREDO + GCU -> DOS CLIENT
color navy
rect-set 0.075 0.415 0.38 0.09
color cyan
rect-set-outline 0.075 0.415 0.38 0.09
color yellow
move 0.10 0.465
text "STAGE.DAT EXTRACTOR" 0.016 0.025
color white
move 0.10 0.428
text "FAT-like object archive" 0.0145 0.022

color forest
rect-set 0.075 0.295 0.18 0.095
color green
rect-set-outline 0.075 0.295 0.18 0.095
color yellow
move 0.105 0.35
text "CREDO" 0.018 0.026
color white
move 0.09 0.312
text "Objects" 0.0145 0.022

color forest
rect-set 0.275 0.295 0.18 0.095
color green
rect-set-outline 0.275 0.295 0.18 0.095
color yellow
move 0.32 0.35
text "GCU" 0.018 0.026
color white
move 0.29 0.312
text "NAPLPS Ed" 0.014 0.022

// VCF West 2022 badge
color blue
rect-set 0.075 0.14 0.38 0.125
color white
rect-set-outline 0.075 0.14 0.38 0.125
color yellow
move 0.10 0.215
text "VCF WEST: AUG 6, 2022" 0.0155 0.025
color cyan
move 0.10 0.165
text "Live DOS Client Revival!" 0.0145 0.023

// Right column: verified Prodigy Reloaded facts
color yellow
move 0.52 0.56
text "BACK FROM THE DEAD" 0.020 0.034

color white
move 0.52 0.49
text "2014: Jim Carpenter" 0.020 0.031
move 0.52 0.44
text "cracked STAGE.DAT &" 0.020 0.031
move 0.52 0.39
text "built CREDO + GCU to" 0.020 0.031
move 0.52 0.34
text "edit Prodigy NAPLPS." 0.020 0.031

color cyan
move 0.52 0.26
text "LIVE SERVER REVIVAL" 0.020 0.032

color silver
move 0.52 0.20
text "Phillip Heller rebuilt" 0.019 0.030
move 0.52 0.15
text "the client/server link;" 0.019 0.030
move 0.52 0.105
text "real DOS PCs dial in!" 0.019 0.030

color black
move 0 0
rect 0.996 0.058
color yellow
move 0.03 0.015
text "prodigyreloaded.com -- classic Prodigy & NAPLPS live again!" 0.0148 0.026

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 7 (SLIDE 1/3): TELIDRAW — MODERN TOOLKIT & .td DSL
// =====================================================================

clear_screen navy
repeat 1 {
  chapter_header teal cyan
}

color white
move 0.04 0.72
text "TODAY: TELIDRAW & .TD DSL" 0.030 0.052
color yellow
move 0.89 0.725
text "1/3" 0.024 0.040

// Left visual: .td DSL source code -> .nap binary -> vector render!
color black
rect-set 0.04 0.33 0.44 0.29
color cyan
rect-set-outline 0.04 0.33 0.44 0.29

color yellow
move 0.065 0.57
text "scene.td (Telidraw DSL)" 0.0155 0.025
color green
move 0.065 0.52
text "#coord fractions" 0.015 0.023
color sky
move 0.065 0.475
text "color yellow" 0.015 0.023
color white
move 0.065 0.43
text "polygon-set 0.5 0.7 ..." 0.015 0.023
color magenta
move 0.065 0.385
text "for i in 0..7 { ... }" 0.015 0.023
color silver
move 0.065 0.345
text "// Compiles to .nap!" 0.0145 0.022

// Bidirectional round-trip arrow badge
color yellow
move 0.12 0.28
text "compile  <===>  decompile" 0.0145 0.024

// Bottom binary + vector preview box
color black
rect-set 0.04 0.11 0.44 0.15
color green
rect-set-outline 0.04 0.11 0.44 0.15
color cyan
move 0.065 0.21
text "BYTE-IDENTICAL .NAP" 0.016 0.025
color silver
move 0.065 0.165
text "0E 37 40 5A 64 70 0F" 0.015 0.023
color green
move 0.065 0.125
text "375+ CORPUS FILES VERIFIED" 0.014 0.022

// Right column: Telidraw core architecture
color yellow
move 0.51 0.56
text "BUILT FROM SCRATCH" 0.021 0.034

color white
move 0.51 0.49
text "Modern .NET 10 parser," 0.020 0.031
move 0.51 0.44
text "renderer, encoder &" 0.020 0.031
move 0.51 0.39
text "human-editable .td DSL." 0.0195 0.031

color cyan
move 0.51 0.31
text "SPEC-FOCUSED FIDELITY" 0.0195 0.032

color silver
move 0.51 0.25
text "* 98% ANSI X3.110 coverage" 0.0175 0.029
move 0.51 0.20
text "* 800+ unit & APNG tests" 0.0175 0.029
move 0.51 0.15
text "* Lossless disk-honest I/O" 0.0175 0.029

color black
move 0 0
rect 0.996 0.058
color cyan
move 0.03 0.015
text "decompile(F) -> .td -> compile() == exact original bytes!" 0.0155 0.027

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 6 (SLIDE 2/3): TELIDRAW — MULTI-PLATFORM EDITOR & DESIGNERS
// =====================================================================

clear_screen navy
repeat 1 {
  chapter_header teal cyan
}

color white
move 0.04 0.72
text "TELIDRAW: EDITOR & TOOLS" 0.031 0.052
color yellow
move 0.89 0.725
text "2/3" 0.024 0.040

// Left visual: Stylized Telidraw Avalonia IDE window mockup!
color slate
rect-set 0.04 0.11 0.45 0.51
color cyan
rect-set-outline 0.04 0.11 0.45 0.51

// Title bar
color blue
rect-set 0.045 0.57 0.44 0.045
color white
move 0.065 0.582
text "Telidraw - scene.nap" 0.015 0.024

// Left Toolbox pane
color black
rect-set 0.05 0.24 0.075 0.32
color yellow
for t in 0..5 {
  rect-set 0.065 (0.505 - t * 0.048) 0.045 0.032
}

// Center Canvas with vector artwork
color black
rect-set 0.135 0.24 0.22 0.32
color green
rect-set-outline 0.135 0.24 0.22 0.32
color magenta
polygon-set 0.245 0.51  0.32 0.32  0.17 0.32
color yellow
polygon-set 0.245 0.44  0.28 0.40  0.245 0.36  0.21 0.40

// Right Properties pane
color black
rect-set 0.365 0.24 0.115 0.32
color cyan
rect-set 0.378 0.50 0.09 0.03
color orange
rect-set 0.378 0.44 0.09 0.03
color green
rect-set 0.378 0.38 0.09 0.03
color sky
rect-set 0.378 0.32 0.09 0.03

// Bottom live .td source pane
color black
rect-set 0.05 0.12 0.43 0.11
color sky
rect-set-outline 0.05 0.12 0.43 0.11
color green
move 0.065 0.18
text "polygon-set 0.24 0.51 ..." 0.0145 0.022
color yellow
move 0.065 0.135
text "1200 BAUD PLAYBACK [>]" 0.0145 0.022

// Right column: Editor & Designer capabilities
color yellow
move 0.52 0.56
text "AVALONIA EVERYWHERE" 0.020 0.034

color white
move 0.52 0.49
text "Runs on Windows, macOS," 0.019 0.031
move 0.52 0.44
text "Linux, WebAssembly &" 0.019 0.031
move 0.52 0.39
text "iOS with 11 draw tools." 0.019 0.031

color cyan
move 0.52 0.31
text "BUILT-IN DESIGNERS" 0.020 0.032

color silver
move 0.52 0.25
text "* 8x10 DRCS Font editor" 0.018 0.029
move 0.52 0.20
text "* 8x8 Texture Mask grid" 0.018 0.029
move 0.52 0.15
text "* Macro rec & TCP baud" 0.018 0.029

color black
move 0 0
rect 0.996 0.058
color cyan
move 0.03 0.015
text "Import SVG/Bitmaps; export PNG, GIF, JPEG, BMP & baud APNG" 0.0148 0.026

repeat 1 {
  pause_ticks 18
}

// =====================================================================
// TOPIC 7 (SLIDE 3/3): FOXCOUNCIL — PAW CRAFTED BY A RED FOX!
// =====================================================================

clear_screen black
repeat 1 {
  chapter_header teal cyan
}

color white
move 0.04 0.72
text "TELIDRAW: BY FOXCOUNCIL" 0.031 0.052
color yellow
move 0.89 0.725
text "3/3" 0.024 0.040

// Left visual: 6-stripe Gay Pride Rainbow Flag backdrop + Red Fox portrait!
// Exact 1/256 grid alignment for crisp mirror symmetry!
color red
rect-set 12/256 136/256 104/256 20/256
color orange
rect-set 12/256 116/256 104/256 20/256
color yellow
rect-set 12/256 96/256 104/256 20/256
color green
rect-set 12/256 76/256 104/256 20/256
color blue
rect-set 12/256 56/256 104/256 20/256
color magenta
rect-set 12/256 36/256 104/256 20/256
color white
rect-set-outline 12/256 36/256 104/256 120/256

// Dark navy octagon medallion in center of Pride Flag so the Red Fox pops!
color navy
polygon-set 44/256 150/256  84/256 150/256  108/256 126/256  108/256 72/256  84/256 48/256  44/256 48/256  20/256 72/256  20/256 126/256
color white
move 44/256 150/256
line 84/256 150/256  108/256 126/256  108/256 72/256  84/256 48/256  44/256 48/256  20/256 72/256  20/256 126/256  44/256 150/256

// Fluffy curled red fox tail peeking out on the bottom-right!
color orange
polygon-set 76/256 64/256  96/256 68/256  102/256 84/256  92/256 94/256  78/256 82/256
color white
polygon-set 92/256 94/256  102/256 84/256  98/256 74/256  86/256 84/256

// Red Fox outer ears (exact symmetry around 64/256)
color orange
polygon-set 44/256 116/256  38/256 144/256  56/256 126/256
polygon-set 84/256 116/256  90/256 144/256  72/256 126/256

// Dark ear tips
color black
polygon-set 39/256 136/256  38/256 144/256  44/256 138/256
polygon-set 89/256 136/256  90/256 144/256  84/256 138/256

// White inner ears
color white
polygon-set 46/256 119/256  42/256 136/256  53/256 125/256
polygon-set 82/256 119/256  86/256 136/256  75/256 125/256

// Red Fox head (warm orange-red polygon, symmetric around 64/256)
color orange
polygon-set 44/256 116/256  56/256 126/256  72/256 126/256  84/256 116/256  90/256 98/256  76/256 78/256  64/256 70/256  52/256 78/256  38/256 98/256

// Rich crimson forehead crest accent
color red
polygon-set 52/256 122/256  64/256 126/256  76/256 122/256  70/256 106/256  64/256 102/256  58/256 106/256

// Fluffy white cheeks & chin
color white
polygon-set 38/256 98/256  52/256 95/256  60/256 80/256  64/256 70/256  50/256 78/256
polygon-set 90/256 98/256  76/256 95/256  68/256 80/256  64/256 70/256  78/256 78/256

// Cute sparkling eyes
color black
rect-set 50/256 100/256 5/256 6/256
rect-set 73/256 100/256 5/256 6/256
color white
rect-set 51/256 104/256 2/256 2/256
rect-set 74/256 104/256 2/256 2/256

// Cute black fox nose
color black
polygon-set 60/256 78/256  68/256 78/256  64/256 70/256

// Cute fox paw print tucked cleanly inside bottom-left of medallion!
color orange
rect-set 35/256 60/256 8/256 6/256
rect-set 33/256 68/256 3/256 3/256
rect-set 38/256 70/256 3/256 3/256
rect-set 43/256 68/256 3/256 3/256

// Cute little heart next to the fox!
color red
polygon-set 30/256 122/256  26/256 126/256  24/256 122/256  30/256 114/256  36/256 122/256  34/256 126/256

// Right column: All about FoxCouncil!
color orange
move 0.51 0.56
text "FOXCOUNCIL" 0.028 0.044

color white
move 0.51 0.485
text "Paw crafted lovingly" 0.0195 0.032
color yellow
move 0.51 0.435
text "by a red fox  <3" 0.021 0.034

// Mini pride stripe divider under the tagline
color red
rect-set 0.51 0.39 0.07 0.014
color orange
rect-set 0.58 0.39 0.07 0.014
color yellow
rect-set 0.65 0.39 0.07 0.014
color green
rect-set 0.72 0.39 0.07 0.014
color blue
rect-set 0.79 0.39 0.07 0.014
color magenta
rect-set 0.86 0.39 0.07 0.014

color cyan
move 0.51 0.32
text "TELIDRAW ECOSYSTEM:" 0.0195 0.032

color silver
move 0.51 0.26
text "* CLI & macOS QuickLook" 0.018 0.029
move 0.51 0.21
text "* Native AOT (10 langs)" 0.018 0.029
move 0.51 0.16
text "* telidraw.com gallery" 0.018 0.029
color sky
move 0.51 0.105
text "github.com/FoxCouncil" 0.018 0.029

color navy
move 0 0
rect 0.996 0.058
color yellow
move 0.03 0.015
text "Open-source MIT -- keeping 1983 vector videotex alive & proud!" 0.0148 0.026

repeat 1 {
  pause_ticks 20
}

// =====================================================================
// FINAL CARD: CLASSIC CLOSING — 40+ YEARS OF NAPLPS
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
