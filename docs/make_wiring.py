#!/usr/bin/env python3
"""Generates docs/wiring.svg: 8-bit pixel-art wiring diagram for the IC-R3
clone cable.   Run: python3 docs/make_wiring.py
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from pixelart import *  # noqa: E402,F401,F403

start(960, 640)

text(32, 30, "CLONE CABLE WIRING", 4, YELLOW, shadow=PURPLE)
text(32, 74, "USB-TTL ADAPTER -> 3.5MM STEREO (TRS) PLUG -> [SP] JACK ON TOP OF RADIO", 2, LGREY)

# ---------------------------------------------------------------- adapter
bx, by, bw, bh = 56, 124, 212, 300
px(bx - 32, by + 116, 36, 64, LGREY); px(bx - 26, by + 128, 22, 40, DGREY)   # USB plug
box(bx, by, bw, bh, LGREY, DGREEN)
text(bx + 24, by + 18, "USB-TTL", 3, WHITE, shadow=BLACK)
text(bx + 24, by + 46, "CH340/CP2102", 2, LGREY)
px(bx + 24, by + 76, 64, 56, BLACK)                                           # chip
for i in range(6):
    px(bx + 28 + i * 10, by + 70, 4, 6, LGREY); px(bx + 28 + i * 10, by + 132, 4, 6, LGREY)
for i in range(3):                                                            # board traces
    px(bx + 96, by + 90 + i * 16, 60 + i * 12, 4, "#00a864")

PIN_X = bx + bw - 4
pins = {"VCC": by + 150, "RXD": by + 196, "TXD": by + 238, "GND": by + 284}
for name, py in pins.items():
    text(PIN_X - 72, py - 7, name, 2, WHITE if name != "VCC" else LGREY)
    px(PIN_X - 8, py - 8, 16, 16, BLACK)
    px(PIN_X - 4, py - 4, 8, 8, ORANGE if name != "VCC" else DGREY)
text(PIN_X + 20, pins["VCC"] - 7, "NOT USED", 2, LGREY)

# ---------------------------------------------------------------- plug (tip to the right)
cy = 260                      # plug centre line
px(600, cy - 32, 120, 64, BLACK); px(604, cy - 28, 112, 56, DGREY)           # handle
px(612, cy - 20, 96, 4, "#6f6760")
SLEEVE = (720, 800); RING = (808, 852); TIP = (860, 896)
px(SLEEVE[0], cy - 20, SLEEVE[1] - SLEEVE[0], 40, LGREY)
px(800, cy - 20, 8, 40, BLACK)                                                # insulator
px(RING[0], cy - 20, RING[1] - RING[0], 40, LGREY)
px(852, cy - 20, 8, 40, BLACK)                                                # insulator
px(TIP[0], cy - 20, TIP[1] - TIP[0], 40, LGREY)
for i, h in enumerate((16, 12, 8, 4)):                                        # rounded tip
    px(TIP[1] + i * 4, cy - h, 4, 2 * h, LGREY)
for x0, x1 in (SLEEVE, RING, TIP):                                            # shine
    px(x0 + 4, cy - 16, x1 - x0 - 8, 4, WHITE)

ring_x = (RING[0] + RING[1]) // 2
sleeve_x = (SLEEVE[0] + SLEEVE[1]) // 2
tip_x = (TIP[0] + TIP[1]) // 2

# ---------------------------------------------------------------- wires
JX = 420                       # junction where TXD (via resistor) meets RXD
WIRE_RX, WIRE_TX, WIRE_GND = GREEN, ORANGE, BLUE
# RXD -> junction -> up and over -> down onto the ring
hline(PIN_X + 8, JX + 4, pins["RXD"], WIRE_RX)
vline(JX, pins["RXD"] + 4, 160, WIRE_RX)
hline(JX - 4, ring_x + 4, 164, WIRE_RX)
vline(ring_x, 160, cy - 20, WIRE_RX)
px(JX - 8, pins["RXD"] - 8, 16, 16, WIRE_RX)                                  # solder blob
# TXD -> 1k resistor -> up into the junction
RX0, RX1 = 312, 392
hline(PIN_X + 8, RX0, pins["TXD"], WIRE_TX)
px(RX0, pins["TXD"] - 14, RX1 - RX0, 28, "#d9b38c")                            # resistor body
px(RX0 + 4, pins["TXD"] - 18, RX1 - RX0 - 8, 36, "#d9b38c")
for i, col in enumerate(("#7a4a1c", BLACK, RED)):                             # brown-black-red = 1k
    px(RX0 + 14 + i * 14, pins["TXD"] - 18, 8, 36, col)
px(RX1 - 18, pins["TXD"] - 18, 6, 36, "#c8a032")                              # gold band
hline(RX1, JX + 4, pins["TXD"], WIRE_TX)
vline(JX, pins["TXD"] + 4, pins["RXD"] + 8, WIRE_TX)
text(RX0 + 4, pins["TXD"] + 24, "1K OHM", 2, YELLOW)
# GND -> along the bottom -> up onto the sleeve
hline(PIN_X + 8, sleeve_x + 4, pins["GND"], WIRE_GND)
vline(sleeve_x, pins["GND"] + 4, cy + 20, WIRE_GND)

# ---------------------------------------------------------------- labels
text(ring_x - 96, 120, "RING = DATA", 3, GREEN, shadow=BLACK)
text(sleeve_x - 104, pins["GND"] + 22, "SLEEVE = GND", 3, BLUE, shadow=BLACK)
px(tip_x + 2, cy + 20, 4, 12, LGREY)                                          # pointer to the tip
text(784, cy + 36, "TIP = AUDIO", 2, LGREY)
text(784, cy + 56, "NOT USED", 2, LGREY)

# ---------------------------------------------------------------- notes
fy = 478
box(32, fy - 16, 896, 140, LAV, NAVY)
text(52, fy + 4, "PLUG INTO THE [SP] JACK ON TOP OF THE RADIO - NOT [A/V OUT].", 2, WHITE)
text(52, fy + 32, "1K RESISTOR WORKS (470 TO 2.2K). A 1N4148 / 1N4150 DIODE DOES NOT:", 2, WHITE)
text(52, fy + 52, "THE RADIO CAN'T SEE THE DATA.", 2, WHITE)
text(52, fy + 80, "ADAPTER AT 3.3V IF IT HAS A JUMPER. ONE-WIRE SERIAL, 9600 BAUD.", 2, ORANGE)

save("wiring.svg", "Clone cable wiring: adapter GND to the plug sleeve; RXD to the ring; TXD through a 1 kilohm "
     "resistor to the ring; the adapter's VCC and the plug's tip are not connected. Plug into the [SP] jack "
     "on top of the radio.")
