# IC-R3 Clone

A Windows tool to back up, edit, restore and copy the memory of an Icom IC-R3 receiver, using a homemade USB-to-TTL clone cable plugged into the radio's **[SP]** jack.

> [!CAUTION]
> ## ⚠️ DISCLAIMER: USE AT YOUR OWN RISK ⚠️
>
> **This is unofficial, hobbyist software. It is not made, supported or endorsed by Icom.** "Icom" and "IC-R3" are trademarks of Icom Inc. and are used here only to describe the radio this tool works with.
>
> - **No warranty of any kind.** The software, the cable design and all documentation are provided **as is**. You alone are responsible for anything that happens to your radio, your computer or your data.
> - **Writing can erase or corrupt your radio's memory.** All 400 channels, scan edges and settings are overwritten on every write. **Always read and save a backup before writing.**
> - **The memory format was reverse engineered** and is only partly decoded. Some fields (duplex direction, tone squelch, skip) are not understood yet, and the tone column is a best guess.
> - **A homemade cable can damage your radio or adapter if it is wired wrongly.** Follow the diagram exactly, never connect the adapter's VCC pin, and plug into the **[SP]** jack only, never [A/V OUT].
> - **Obey the law where you live.** Receiving some transmissions is restricted in many countries, and modifying a receiver to tune blocked bands (for example U.S. cellular frequencies) can be illegal. This project does not and will not help with that.
>
> If the radio stops working properly after a write, a full reset restores factory settings: hold **[FUNC] + [V/M] + [MODE]** while turning the power on (this erases all channels), then write your backup back.

## Plug into the [SP] jack on top of the radio

![Drawing of the radio: plug the clone cable into the [SP] jack on top, between the antenna and the dial, not the [A/V OUT] or [DC 6V] jacks on the right side](docs/sp-jack.svg)

**The cable goes in the [SP] (speaker/earphone) jack: the small hole on the top of the radio, between the antenna and the tuning dial.** The [A/V OUT] and [DC 6V] jacks on the right side are not for cloning.

## Download

- **Releases (recommended):** download `ICR3Clone.exe` from the [latest release](../../releases/latest). No GitHub account needed.
- **Latest build:** open the [Actions](../../actions) tab, choose the newest successful *Build* run, and download the **ICR3Clone** artifact (a zip containing the .exe). You need to be signed in to GitHub.

Run **ICR3Clone.exe**. You don't need to install anything on Windows 10 or 11, because it uses the .NET Framework 4 that comes with Windows.

- Windows may show a SmartScreen warning because the file isn't signed. Click **More info → Run anyway**.
- To open a file straight away, drag an `.r3img`, `.tr3` or `.bin` file onto the .exe.

## Building from source

- **Windows:** double-click `build.bat`. It uses the C# compiler included with Windows, so you don't need to install Visual Studio.
- **Tests:** run `tests\run-tests.bat`. They use synthetic data and a simulated radio, so no radio is needed.
- **Mono (Linux/macOS):**
  ```
  mcs -target:winexe -r:System.Windows.Forms.dll -r:System.Drawing.dll -out:ICR3Clone.exe src/*.cs
  ```
- **Automatic builds:** every push to `main` is built and tested on Windows by GitHub Actions.
- **Publishing a release:** on GitHub, go to *Releases → Draft a new release*, create a tag such as `v1.2` on `main`, and click *Publish release*. The build then runs the tests and attaches `ICR3Clone.exe` to the release automatically (it takes about a minute).

| File | Contents |
|---|---|
| `src/R3Proto.cs` | Clone protocol: frames, read, write, test |
| `src/R3Memory.cs` | Memory layout and channel encoding |
| `src/MainForm.cs` | Windows user interface |
| `tests/Tests.cs` | Test suite |
| `docs/make_*.py`, `docs/pixelart.py` | Generate the pixel-art README pictures (`python3 docs/make_sp_jack.py`, `python3 docs/make_wiring.py`) |

## Cable

![Wiring diagram: adapter GND to plug sleeve; RXD to ring; TXD through a 1 kΩ resistor to ring; tip and VCC not connected](docs/wiring.svg)

| Plug contact | Adapter |
|---|---|
| Sleeve | GND |
| Ring (data) | RXD directly, and TXD through a **1 kΩ resistor** (tested and working). A silicon diode such as the 1N4150 is not enough: the radio does not see the data. |
| Tip (audio) | not connected |

## Using it

- **Clone mode:** radio off, hold **[MODE] + [UP]**, press **[POWER]** for 2 s. The display shows **CLonE**.
- **Read:** click **Read**, then press **[SQL]** on the radio. Save the result.
  - *Radio → Read – PC requests it (experimental)* asks the radio to send its memory without pressing [SQL]. This may not be supported.
- **Write:** put the radio in CLonE mode and click **Write**.
- **Test:** *Radio → Test cable & identify radio*. It checks that the cable echoes correctly, then asks the radio for its model ID. An IC-R3 should answer `23 04 00 01`, if it supports the request.
- **Files:**
  - `.r3img` is this program's own format: the memory plus the clone header and end frames.
  - `.tr3` / `.bin` are raw 8064-byte memory images, the same format as the other program's `.tr3` files. Open them with *File → Open*, and save them with *File → Export raw image*.
  - *Compare with file* lists every changed byte, labelled with its channel.

## Channel editor (Channels tab)

- All 400 channels (A00–H49) and the 25 scan-edge pairs (00A/00b–24A/24b).
- **Editable:** frequency, mode (FM/WFM/AM), tuning step, duplex offset, name (6 characters) and the 16-character comment.
- **Tone frequency is editable but unverified:** it's a best guess until confirmed with a test dump.
- **Kept as-is (not decoded yet):** duplex direction, tone squelch on/off, skip and PSKIP.
- To create a channel, type a frequency into an empty row. To delete one, clear its frequency.
- **U.S. radios: never store 816–902 MHz.** The U.S. version only covers 0.495–815.995 and 902–2450.095 MHz. If a channel in that gap is written to it, the radio resets its whole memory at the next power-on and shows **CLEAR** (confirmed on a real radio). The editor warns when you enter such a frequency, and *Write* asks before sending an image that contains one. Non-U.S. versions cover the full 0.495–2450.095 MHz.
- Values the editor doesn't recognise are shown as `raw N` and left unchanged.

## Memory layout (decoded so far)

| Address | Contents |
|---|---|
| 0000–18FF | 400 channels × 16 bytes (A00…A49, B00…, H49) |
| 1900–1C1F | 50 scan edges × 16 bytes |
| 1C20–1C8D | VFO settings for each band (10-byte records) |
| 1C9C–1DAB | TV channel frequency table |
| 1F20–1F5F | set-mode settings (not decoded) |
| 1F60–1F6F | comment (16 ASCII characters) |
| 1F70–1F7F | `IcomCloneFormat3` |

**Channel record (16 bytes):**

| Byte(s) | Meaning |
|---|---|
| 0–4 | Frequency in Hz, decimal digits (BCD). Bits 0–1 of the top digit are the thousands digit; bit 2 (`0x40`) is a 6.25 kHz-grid flag. Byte 0 = `FF` means the channel is empty. |
| 5–7 | Duplex offset, 6 BCD digits in units of 100 Hz |
| 8 | Bits 6–7: mode (0 FM, 1 WFM, 2 AM). Bits 0–5: tone index (unverified; 8 = 88.5 Hz) |
| 9 | Bits 0–3: step (5, 6.25, 10, 12.5, 15, 20, 25, 30, 50, 100 kHz; 10 = unknown). Bits 4–7: unknown (probably duplex, tone squelch and skip) |
| 10–15 | Name in ASCII, space padded; `FF` × 6 = no name |

## Serial protocol (Icom clone protocol)

9600 baud, 8N1, one wire, half duplex. Every frame is:

`FE FE <to> <from> <cmd> <payload…> FD`

| Cmd | Direction | Payload | Meaning | Seen from the IC-R3? |
|---|---|---|---|---|
| `E0` | PC → radio | `00 00 00 00` | "Send your model ID" | no answer so far (try *Test*) |
| `E1` | radio → PC | model ID | Reply to E0 | not yet |
| `E2` | PC → radio | model ID | "Send me your memory" (clone out) | not yet (experimental read) |
| `E3` | sender → receiver | model `23 04 00 01` | Start of clone: "memory follows" | **yes** |
| `E4` | sender → receiver | ASCII hex: address (2 bytes), length, data, checksum | One block of memory (the R3 uses 16-byte blocks) | **yes** |
| `E5` | sender → receiver | `Icom Inc.` | End of clone | **yes** |
| `E6` | receiver → sender | `00` = OK, other = error | Result after a write | not yet |

- The IC-R3 sends with `<to>` = `<from>` = `EE`.
- The E4 checksum makes the sum of the address, length, data and checksum bytes equal 0 (mod 256).
- The IC-R3 has **no CI-V remote control**, so there are no commands for tuning, scanning or reading signal strength.

## Limitations

- **Reading and writing work on a real IC-R3** with the 1 kΩ resistor cable. Always read and save a backup before writing.
- **The editor is partial:** see the list above of fields that aren't decoded yet.
- **"CLEAR" at power-on** means the radio rejected its memory and reset to factory settings. Nothing is damaged: write your backup back. The known cause is a channel in the U.S. 816–902 MHz gap (see above).
