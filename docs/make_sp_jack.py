#!/usr/bin/env python3
"""Generates docs/sp-jack.svg: an 8-bit style pixel-art picture showing where
the clone cable plugs into the IC-R3 (the [SP] jack on top).

Everything is drawn as square pixels (rects) so it looks the same everywhere,
including the lettering (a built-in 5x7 pixel font: GitHub does not load web
fonts inside README images).

Run:  python3 docs/make_sp_jack.py
"""
import os

# 8-bit palette (PICO-8 style colours)
BLACK, NAVY, PURPLE, DGREEN = "#000000", "#1D2B53", "#7E2553", "#008751"
DGREY, LGREY, WHITE, RED = "#5F574F", "#C2C3C7", "#FFF1E8", "#FF004D"
ORANGE, YELLOW, GREEN, BLUE = "#FFA300", "#FFEC27", "#00E436", "#29ADFF"
LAV = "#83769C"
BG = "#10182e"

W, H = 960, 790
rects = []  # (x, y, w, h, colour)


def px(x, y, w, h, c):
    rects.append((x, y, w, h, c))


# ---------------------------------------------------------------- pixel font
FONT = {
    "A": [".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#"],
    "B": ["####.", "#...#", "#...#", "####.", "#...#", "#...#", "####."],
    "C": [".###.", "#...#", "#....", "#....", "#....", "#...#", ".###."],
    "D": ["####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####."],
    "E": ["#####", "#....", "#....", "####.", "#....", "#....", "#####"],
    "F": ["#####", "#....", "#....", "####.", "#....", "#....", "#...."],
    "G": [".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".####"],
    "H": ["#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#"],
    "I": [".###.", "..#..", "..#..", "..#..", "..#..", "..#..", ".###."],
    "J": ["..###", "...#.", "...#.", "...#.", "...#.", "#..#.", ".##.."],
    "K": ["#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#"],
    "L": ["#....", "#....", "#....", "#....", "#....", "#....", "#####"],
    "M": ["#...#", "##.##", "#.#.#", "#.#.#", "#...#", "#...#", "#...#"],
    "N": ["#...#", "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#"],
    "O": [".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###."],
    "P": ["####.", "#...#", "#...#", "####.", "#....", "#....", "#...."],
    "Q": [".###.", "#...#", "#...#", "#...#", "#.#.#", "#..#.", ".##.#"],
    "R": ["####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#"],
    "S": [".####", "#....", "#....", ".###.", "....#", "....#", "####."],
    "T": ["#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.."],
    "U": ["#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###."],
    "V": ["#...#", "#...#", "#...#", "#...#", "#...#", ".#.#.", "..#.."],
    "W": ["#...#", "#...#", "#...#", "#.#.#", "#.#.#", "#.#.#", ".#.#."],
    "X": ["#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#"],
    "Y": ["#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.."],
    "Z": ["#####", "....#", "...#.", "..#..", ".#...", "#....", "#####"],
    "0": [".###.", "#...#", "#..##", "#.#.#", "##..#", "#...#", ".###."],
    "1": ["..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###."],
    "2": [".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####"],
    "3": ["#####", "...#.", "..#..", "...#.", "....#", "#...#", ".###."],
    "4": ["...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#."],
    "5": ["#####", "#....", "####.", "....#", "....#", "#...#", ".###."],
    "6": ["..##.", ".#...", "#....", "####.", "#...#", "#...#", ".###."],
    "7": ["#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..."],
    "8": [".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###."],
    "9": [".###.", "#...#", "#...#", ".####", "....#", "...#.", ".##.."],
    "[": [".###.", ".#...", ".#...", ".#...", ".#...", ".#...", ".###."],
    "]": [".###.", "...#.", "...#.", "...#.", "...#.", "...#.", ".###."],
    "/": ["....#", "....#", "...#.", "..#..", ".#...", "#....", "#...."],
    ":": [".....", "..#..", "..#..", ".....", "..#..", "..#..", "....."],
    "+": [".....", "..#..", "..#..", "#####", "..#..", "..#..", "....."],
    "-": [".....", ".....", ".....", "#####", ".....", ".....", "....."],
    ">": [".#...", "..#..", "...#.", "....#", "...#.", "..#..", ".#..."],
    ".": [".....", ".....", ".....", ".....", ".....", ".##..", ".##.."],
    ",": [".....", ".....", ".....", ".....", ".##..", "..#..", ".#..."],
    "!": ["..#..", "..#..", "..#..", "..#..", "..#..", ".....", "..#.."],
    " ": [".....", ".....", ".....", ".....", ".....", ".....", "....."],
}


def text(x, y, s, p, c, shadow=None):
    """Draw text with pixel size p; returns the width in px."""
    cx = x
    for ch in s.upper():
        g = FONT[ch]
        for r, row in enumerate(g):
            for k, bit in enumerate(row):
                if bit == "#":
                    if shadow:
                        px(cx + k * p + p, y + r * p + p, p, p, shadow)
                    px(cx + k * p, y + r * p, p, p, c)
        cx += 6 * p
    return cx - x


# ---------------------------------------------------------------- helpers
U = 4  # one "pixel" of the radio drawing


def block(ux, uy, uw, uh, c, ox, oy):
    px(ox + ux * U, oy + uy * U, uw * U, uh * U, c)


def box(x, y, w, h, border, fill, t=4):
    px(x, y, w, h, border)
    px(x + t, y + t, w - 2 * t, h - 2 * t, fill)
    # notch the corners for a chunky 8-bit frame
    for cx, cy in ((x, y), (x + w - t, y), (x, y + h - t), (x + w - t, y + h - t)):
        px(cx, cy, t, t, BG)


def hline(x1, x2, y, c, t=8):
    px(min(x1, x2), y - t // 2, abs(x2 - x1), t, c)


def vline(x, y1, y2, c, t=8):
    px(x - t // 2, min(y1, y2), t, abs(y2 - y1), c)


def head(x, y, d, c, n=4):
    """Stepped pixel arrow head with its tip at (x, y); d in L/R/U/D."""
    for i in range(n + 1):
        s = i * 4  # half width grows away from the tip
        if d == "L":
            px(x + i * 4, y - s - 2, 4, 2 * s + 4, c)
        elif d == "R":
            px(x - i * 4 - 4, y - s - 2, 4, 2 * s + 4, c)
        elif d == "D":
            px(x - s - 2, y - i * 4 - 4, 2 * s + 4, 4, c)
        elif d == "U":
            px(x - s - 2, y + i * 4, 2 * s + 4, 4, c)


# ---------------------------------------------------------------- scene
px(0, 0, W, H, BG)
# chunky outer frame
for t, c in ((0, NAVY), (4, LAV), (8, NAVY)):
    px(t, t, W - 2 * t, 4, c); px(t, H - t - 4, W - 2 * t, 4, c)
    px(t, t, 4, H - 2 * t, c); px(W - t - 4, t, 4, H - 2 * t, c)

text(32, 30, "WHERE TO PLUG IN THE CABLE", 4, YELLOW, shadow=PURPLE)
text(32, 74, "IC-R3 FRONT VIEW - LAYOUT FROM THE MANUAL, PAGE 2", 2, LGREY)

# radio, drawn on a 4px grid with origin (ox, oy)
ox, oy = 280, 132
OUT = BLACK
# antenna: rubber whip + BNC collar
block(11, 0, 6, 13, BLACK, ox, oy); block(12, 1, 1, 11, DGREY, ox, oy)
block(9, 13, 10, 7, LGREY, ox, oy); block(9, 15, 10, 1, DGREY, ox, oy); block(9, 18, 10, 1, DGREY, ox, oy)
# tuning dial
block(45, 11, 11, 9, DGREY, ox, oy)
for k in range(46, 56, 2):
    block(k, 12, 1, 7, LGREY, ox, oy)
# body with stepped (rounded) corners and outline
block(1, 20, 62, 106, OUT, ox, oy); block(0, 22, 64, 102, OUT, ox, oy)
block(2, 21, 60, 104, DGREY, ox, oy); block(1, 23, 62, 100, DGREY, ox, oy)
block(2, 21, 60, 3, LAV, ox, oy)                       # top band
block(1, 24, 1, 98, "#6f6760", ox, oy)                 # left highlight
# [SP] jack: small hole in the top band, with a light rim
block(27, 20, 10, 4, LGREY, ox, oy); block(28, 21, 8, 2, BLACK, ox, oy)
# colour LCD showing "CLONE"
block(6, 28, 52, 38, BLACK, ox, oy); block(8, 30, 48, 34, BLUE, ox, oy)
block(8, 30, 48, 3, "#5fc6ff", ox, oy)
text(ox + 14 * U, oy + 43 * U, "CLONE", 4, YELLOW, shadow=NAVY)
# joystick
block(7, 71, 10, 12, BLACK, ox, oy); block(6, 73, 12, 8, BLACK, ox, oy)
block(8, 72, 8, 10, LGREY, ox, oy); block(7, 74, 10, 6, LGREY, ox, oy); block(11, 76, 2, 2, DGREY, ox, oy)
# sub LCD
block(23, 71, 35, 12, BLACK, ox, oy); block(24, 72, 33, 10, "#9db08a", ox, oy)
# keys
for kx in (6, 20, 34, 48):
    block(kx, 88, 10, 5, BLACK, ox, oy); block(kx + 1, 88, 8, 4, LGREY, ox, oy)
# speaker grille
for r, gy in enumerate(range(98, 120, 4)):
    for gx in range(8 + (r % 2) * 3, 56, 6):
        block(gx, gy, 2, 2, BLACK, ox, oy)
# right-side jack covers: [A/V OUT] (upper), [DC 6V] (lower)
for jy in (70, 82):
    block(64, jy, 3, 9, BLACK, ox, oy); block(64, jy + 1, 2, 7, LGREY, ox, oy)

# clone plug + cable coming down into [SP]
block(29, 2, 6, 11, BLACK, ox, oy); block(30, 3, 1, 9, DGREY, ox, oy)       # plug body
block(31, 13, 2, 4, LGREY, ox, oy); block(31, 17, 2, 1, BLACK, ox, oy); block(31, 18, 2, 2, LGREY, ox, oy)
block(31, -6, 2, 8, BLACK, ox, oy)                                           # cable up
block(-36, -6, 69, 2, BLACK, ox, oy)                                          # cable left
block(-36, -6, 2, 40, BLACK, ox, oy)                                          # cable down
# little USB-TTL stick at the end of the cable
sx, sy = ox - 38 * U - 32, oy + 34 * U
box(sx, sy, 72, 112, LGREY, NAVY)
px(sx + 20, sy + 112, 32, 20, LGREY); px(sx + 26, sy + 118, 20, 8, DGREY)    # USB plug
text(sx + 16, sy + 30, "USB", 2, WHITE); text(sx + 16, sy + 54, "TTL", 2, WHITE)

# ---- green: plug in here
jx, jy = ox + 32 * U, oy + 22 * U          # [SP] hole centre
gx, gy, gw, gh = 610, 104, 320, 96
box(gx, gy, gw, gh, GREEN, DGREEN)
text(gx + 20, gy + 18, "PLUG IN HERE!", 3, WHITE, shadow=BLACK)
text(gx + 20, gy + 54, "THE [SP] JACK ON TOP", 2, YELLOW)
text(gx + 20, gy + 72, "BETWEEN ANTENNA AND DIAL", 2, YELLOW)
ax = ox + 56 * U + 24                      # just right of the tuning dial
hline(gx, ax - 4, gy + 48, GREEN)
vline(ax, gy + 44, jy + 4, GREEN)
hline(ax + 4, jx + 26, jy, GREEN)
head(jx + 18, jy, "L", GREEN, n=3)

# ---- red: not here
for (label, sub, by, jack_y) in (
        ("NOT HERE!", "[A/V OUT] - VIDEO/AUDIO", 300, oy + 74 * U),
        ("NOT HERE!", "[DC 6V] - POWER/CHARGING", 452, oy + 86 * U)):
    box(gx, by, gw, 92, RED, PURPLE)
    text(gx + 20, by + 18, label, 3, WHITE, shadow=BLACK)
    text(gx + 20, by + 56, sub, 2, YELLOW)
    hline(gx, 584, by + 46, RED)
    vline(584, by + 42, jack_y + 4, RED)
    hline(584, ox + 67 * U + 20, jack_y, RED)
    head(ox + 67 * U + 4, jack_y, "L", RED, n=3)

# footer
fy = 668
text(32, fy, "THE [SP] JACK IS THE SMALL HOLE ON TOP,", 3, WHITE)
text(32, fy + 28, "BETWEEN THE ANTENNA AND THE TUNING DIAL.", 3, WHITE)
text(32, fy + 62, "THEN: RADIO OFF, HOLD [MODE]+[UP], PRESS [POWER] 2 SEC -> CLONE", 2, ORANGE)

# scanlines for a CRT feel
scan = "".join('<rect x="0" y="%d" width="%d" height="1" fill="#000" opacity="0.18"/>' % (y, W)
               for y in range(2, H, 4))

out = ['<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 %d %d" width="%d" height="%d" shape-rendering="crispEdges">' % (W, H, W, H),
       "<title>Plug the clone cable into the [SP] jack on the top of the radio, between the antenna and the tuning dial. "
       "Not the [A/V OUT] or [DC 6V] jacks on the right side.</title>"]
out += ['<rect x="%d" y="%d" width="%d" height="%d" fill="%s"/>' % r for r in rects]
out.append(scan)
out.append("</svg>")
path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "sp-jack.svg")
with open(path, "w") as f:
    f.write("\n".join(out) + "\n")
print("wrote", path, len(rects), "pixels")
