# ViewSonic VA220-H / VA220-FHD (`VSCE840`) — Technical Documentation & Tools

ts lowkey broke my monitor i went back to 100hz this monitor sucks


Hardware-verified technical reference, DDC/CI VCP register map, EDID/timing limits, `1ms Mode <MPRT>` behavior analysis, and Windows C#/Python software tools for the **ViewSonic VA220-H** (EDID model `VA220-FHD`, PnP ID `VSCE840`, Model No. `VS19970`, Realtek `RTK` scaler firmware `v2.02`).

> **Scope & Accuracy Note:** Everything in this repository is derived from live hardware probing over HDMI I²C (full `0x00–0xFF` DDC/CI scan, live EDID/CEA-861 inspection, and empirical NVAPI timing/scaler sweeps), cross-referenced against the official ViewSonic VA220-H User Guide and documented ViewSonic Realtek (`RTK`) MCCS/VCP conventions. No raw SPI flash dump or proprietary ViewSonic binary is redistributed here.

---

## Hardware Profile

| Property | Value |
| :--- | :--- |
| **Marketing / Model No.** | ViewSonic VA220-H (`VS19970`) |
| **EDID / PnP ID** | `VA220-FHD` / `VSCE840` (`VSC`, Product `0xE840`) |
| **Panel** | 21.5" (`478.66 × 260.28 mm`) Full HD (`1920×1080`) VA TFT LCD, RGB vertical stripe |
| **Display Controller (VCP `0xC8`)** | `0x09` — **Realtek (`model(RTK)`)** |
| **Firmware Level (VCP `0xC9`)** | `0x0202` (`v2.02`) |
| **MCCS Version (VCP `0xDF`)** | `0x0202` (`MCCS 2.2`) |
| **Inputs** | HDMI 1.4 (`30–120 kHz` H / `48–100 Hz` V, `300 MHz` max TMDS) + VGA/D-Sub (`24–86 kHz` H / `48–75 Hz` V) |
| **Factory Native High-Refresh Timing** | `1920×1080 @ 99.998 Hz` (`2080×1108`, `230.46 MHz` pixel clock, `110.80 kHz` H-Freq, `+H/-V`) |
| **Blur Reduction** | `1ms Mode <MPRT>` (backlight strobing; requires `≥ 100 Hz`, mutually exclusive with VRR/FreeSync, Brightness, DCR, Eco, Response Time) |
| **Tested Overclock Ceiling** | **`110.000 Hz`** (`2080×1108`, `253.51 MHz`, `121.88 kHz`) verified zero frame-skipping; `120 Hz` (`264 MHz`) blanks out |

---

## Documentation Index

| Document | Contents |
| :--- | :--- |
| **[DDC/CI & VCP Register Map](docs/ddc-ci-vcp-map.md)** | Full `0x00–0xFF` live scan table, raw capabilities string, vendor `0xE0–0xFF` behavior (`0xE1`, `0xE6`, `0xE9`, `0xEB`), comparison with ViewSonic's Realtek gaming/pro VCP map, and `ddccontrol-db` / `ddcutil` notes |
| **[1ms Mode (`MPRT`) Behavior & Software Retention](docs/1ms-mprt-mode.md)** | Exact firmware rules, mutual exclusions, why `1ms Mode` turns itself off (even at 100 Hz), how to detect `1ms Mode` live in software via the `VCP 0x10` Brightness lock, and every Windows/EDID/NVIDIA fix |
| **[EDID, CEA-861 & Realtek Scaler Timing Limits](docs/edid-and-timings.md)** | Factory Block 0 & Block 1 DTD/VSDB breakdown, empirically measured QFT & overclock limits (`100 Hz QFT`, `110 Hz`, `115 Hz`, `120 Hz`), and how to build a clean `100 Hz` or `110 Hz` preferred `EDID_OVERRIDE` |
| **[NVIDIA HDMI Pipeline Tuning](docs/nvidia-hdmi-tuning.md)** | Disabling forced 6-bit HDMI dithering via undocumented NVAPI, locking `Preferred Refresh Rate = Highest Available` via NVAPI DRS, Full RGB 8 bpc verification, and DPMS sleep prevention |

---

## Included Tools (`tools/`)

All tools are standalone, clean, sanitized source code (no hardcoded serial numbers or personal paths). See **[tools/README.md](tools/README.md)** for build and usage instructions.

- **[`DdcScanner.cs`](tools/DdcScanner.cs)** — Read-only `0x00–0xFF` DDC/CI scanner + live `1ms Mode` hardware-lock probe (`--check-1ms`).
- **[`DisplayGuard.cs`](tools/DisplayGuard.cs)** — Zero-CPU event-driven Windows background guard (`WM_DISPLAYCHANGE` + `WM_POWERBROADCAST`) that enforces your target refresh rate (`100` or `110 Hz`), keeps ViewSonic Advanced DCR (`VCP 0xE1`) off, keeps NVIDIA HDMI dithering off, and never writes `VCP 0x10` (Brightness).
- **[`ViewSonicTuner.cs`](tools/ViewSonicTuner.cs)** — Native WinForms utility with 10-second auto-reverting NVAPI custom timing tester, VBlank-synced Frame-Skipping & VA Overdrive testers, live DDC/CI sliders, `1ms Mode` lock checker, and live OSD VCP Spy.
- **[`build_clean_edid.py`](tools/build_clean_edid.py)** — Reads your local VA220-FHD's factory EDID dynamically from Windows Registry and generates a checksum-verified `EDID_OVERRIDE` (`--hz 100` or `--hz 110`) with high-refresh preferred timing (`Block 0 DTD#0`), `1080p60`/`1080p50` native flags cleared, and unused HDMI FreeSync VSDB stripped.
