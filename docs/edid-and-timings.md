# EDID, CEA-861 & Realtek Scaler Timing Limits — ViewSonic VA220-FHD (`VSCE840`)

## 1. Factory EDID Breakdown

### Block 0 (EDID v1.3, 128 Bytes)
- **Manufacturer / Product:** `VSC` (`0x5A63`), Product Code `0xE840` (`VA220-FHD`)
- **Physical Size:** `48 × 27 cm` (`476 × 268 mm` in DTDs)
- **Factory Preferred Timing (`DTD#0`, offset `54..71`):**
  - `1920×1080 @ 60.000 Hz` (`2200×1125`, `148.50 MHz`, `67.50 kHz`, `+H/+V`)
  - Raw bytes: `02 3A 80 18 71 38 2D 40 58 2C 45 00 DC 0C 11 00 00 1E`
- **Factory Range Limits (`0xFD`, offset `72..89`):**
  - Vertical: **`48–100 Hz`** (`0x30`, `0x64`)
  - Horizontal: **`30–120 kHz`** (`0x1E`, `0x78`)
  - Max Pixel Clock: **`300 MHz`** (`0x1E × 10`)

### Block 1 (CEA-861 Rev 3, 128 Bytes)
- **Header:** `02 03 21 B2` (`dtdStart = 33`, `2` native DTDs, Underscan + YCbCr 4:4:4 + YCbCr 4:2:2)
- **Video Data Block (`47 01 03 04 90 12 13 9F`):**
  - VIC `1`, `3`, `4`, **`16` (1080p60, native bit set `0x90`)**, `18`, `19`, **`31` (1080p50, native bit set `0x9F`)**
- **Speaker Allocation Data Block (`83 01 00 00`)**
- **HDMI 1.4 VSDB (`67 03 0C 00 10 00 38 3C`):**
  - IEEE OUI `00-0C-03`, Deep Color 30/36-bit, Max TMDS Clock = `0x3C × 5 = 300 MHz`
- **AMD FreeSync VSDB (`68 1A 00 00 01 01 30 64 E6`):**
  - IEEE OUI `00-00-1A`, VRR range `48–100 Hz` (`0x30–0x64`)
- **Factory CEA-861 Detailed Timing Descriptors:**
  - `DTD#0` (offset `33`): **`1920×1080 @ 74.973 Hz`** (`2080×1119`, `174.50 MHz`, `83.89 kHz`, `+H/-V`)
    - Raw: `2A 44 80 A0 70 38 27 40 30 20 35 00 00 00 00 00 00 1A`
  - `DTD#1` (offset `51`): **`1920×1080 @ 99.998 Hz`** (`2080×1108`, `230.46 MHz`, `110.80 kHz`, `+H/-V`)
    - Raw: `06 5A 80 A0 70 38 1C 40 30 20 35 00 00 00 00 00 00 1A`

---

## 2. Empirically Measured Realtek Scaler Ceiling

The VA220-FHD uses a `300 MHz` TMDS Realtek scaler (`0xC8=9, v2.02`), leaving `~70 MHz` of nominal pixel-clock headroom above native `100 Hz` (`230.46 MHz`). Live hardware sweeps (GTX 1070 over HDMI + visual + high-shutter camera frame-skipping validation) measured the following exact limits on a production unit:

| Mode | Active | Total (`H×V`) | Pixel Clock | H-Freq | Scanout Time | Result |
| :--- | :---: | :---: | :---: | :---: | :---: | :--- |
| **Factory Native 100 Hz** | `1920×1080` | `2080×1108` | `230.46 MHz` | `110.80 kHz` | `9.75 ms` | **Rock-solid baseline (100% in-spec)** |
| QFT 100 Hz (`VT=1180`) | `1920×1080` | `2080×1180` | `245.44 MHz` | `118.00 kHz` | `9.15 ms` | Clean image, scaler locked (`≤120 kHz`) |
| QFT 100 Hz (`VT=1230`) | `1920×1080` | `2080×1230` | `255.84 MHz` | `123.00 kHz` | `8.78 ms` | Clean image (`-0.97 ms` scanout), above 120 kHz spec |
| QFT 100 Hz (`2000×1255`) | `1920×1080` | `2000×1255` | `251.00 MHz` | `125.50 kHz` | `8.60 ms` | **Panel blanks out** *(Note: DDC `0xAE` still falsely reports `100.20 Hz`!)* |
| **Overclock `110.000 Hz`** | `1920×1080` | `2080×1108` | **`253.51 MHz`** | **`121.88 kHz`** | **`8.86 ms` (`9.09 ms/frame`)** | **Clean image, camera-verified ZERO frame-skipping** |
| Overclock `115.000 Hz` | `1920×1080` | `2080×1095` | `261.92 MHz` | `125.92 kHz` | `8.58 ms` | Displayed on test unit, tight margin near ceiling |
| Overclock `120.000 Hz` | `1920×1080` | `2000×1100` | `264.00 MHz` | `132.00 kHz` | `8.18 ms` | **Panel blanks out / unstable** |

### Practical Hardware Ceiling
- **Safe daily overclock ceiling:** **`110.000 Hz`** (`2080×1108 @ 253.51 MHz`, `+H/-V` — keeping the exact native horizontal/vertical blanking geometry `FP=48/3, Sync=32/5`).
- **Strict factory spec ceiling (if maximizing MPRT / compatibility):** **`99.998 Hz`** (`2080×1108 @ 230.46 MHz / 110.80 kHz`).
- **Important Pitfall When Editing `EDID_OVERRIDE` on Windows:**
  - `WmiGetMonitorRawEEdidV1Block` returns the **currently overridden** EDID if `EDID_OVERRIDE` already exists—not the raw monitor EEPROM. Always read the base Block 0 from `HKLM\SYSTEM\CurrentControlSet\Enum\DISPLAY\VSCE840\<instance>\Device Parameters\EDID` (or build from known factory DTDs) when reconstructing an override.

---

## 3. Clean `EDID_OVERRIDE` Design (`tools/build_clean_edid.py`)

Our [`tools/build_clean_edid.py`](../tools/build_clean_edid.py) script supports both profiles (`--hz 100` and `--hz 110`) and fixes three factory EDID quirks at once:

1. **Promotes `100 Hz` or `110 Hz` to Block 0 `DTD#0` (Preferred Timing)** — eliminates accidental `60 Hz` fallbacks.
2. **Clears the `native` flag (`0x80`) on CEA-861 `VIC 16` (`1080p60`) and `VIC 31` (`1080p50`)** (`0x90 -> 0x10`, `0x9F -> 0x1F`).
3. **Removes the unused AMD FreeSync VSDB** (`68 1A 00 00 01 01 30 64 E6`), shifting `dtdStart` cleanly from `33` (`0x21`) to `24` (`0x18`) and recalculating both 128-byte EDID checksums (`sum % 256 == 0`).

### Reverting `EDID_OVERRIDE`
Delete the registry key below and reboot (or disable/re-enable the GPU in Device Manager) to restore the raw factory EDID instantly:
```text
HKLM\SYSTEM\CurrentControlSet\Enum\DISPLAY\VSCE840\<instance>\Device Parameters\EDID_OVERRIDE
```
