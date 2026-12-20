# DDC/CI & VCP Register Map — ViewSonic VA220-FHD (`VSCE840`, Firmware `v2.02`)

This document catalogs every VESA MCCS and manufacturer-specific VCP register verified on a **ViewSonic VA220-H / VA220-FHD** over HDMI 1.4 via Windows `dxva2.dll` (`GetVCPFeatureAndVCPFeatureReply` / `SetVCPFeature`).

---

## 1. Raw DDC/CI Capabilities String (`F3` / `E3`)

```text
(prot(monitor)type(LCD)model(RTK)cmds(01 02 03 07 0C E3 F3)vcp(02 04 05 06 08 0B 0C 10 12 14(01 02 04 05 06 08 0B) 16 18 1A 52 60(01 03 04 0F 10 11 12) 87 AC AE B2 B6 C6 C8 CA CC(01 02 03 04 06 0A 0D) D6(01 04 05) DF FD FF)mswhql(1)asset_eep(40)mccs_ver(2.2))
```

### Supported DDC/CI Command Opcodes (`cmds`)
- `01` — Get VCP Feature
- `02` — VCP Feature Reply
- `03` — Set VCP Feature
- `07` — Get Timing Report
- `0C` — Save Current Settings
- `E3` — Capabilities Reply
- `F3` — Capabilities Request

> **Note:** Notice that `FD` and `FF` appear in the advertised `vcp(...)` string, but return `Unsupported` (`FALSE`) to standard `GetVCPFeature` reads. Conversely, several registers (`0x1E`, `0x1F`, `0x6C`, `0x6E`, `0x70`, `0x72`, `0x86`, `0xC0`, `0xC9`, `0xE1`, `0xE6`, `0xE9`, `0xEB`) are **not** listed in the capabilities string yet respond to `GetVCPFeature`.

---

## 2. Complete `0x00–0xFF` Live VCP Scan Results

Write-only factory/color reset codes (`0x04`, `0x05`, `0x06`, `0x08`, `0x0A`) were skipped during read scans. All other `251` codes (`0x00–0xFF`) were probed at both native `100 Hz` and overclocked `110 Hz`. Identical registers responded in both modes.

| VCP Code | Meaning (MCCS 2.2 / ViewSonic) | Sample Cur | Max | Access / Behavior | Notes |
| :---: | :--- | :---: | :---: | :--- | :--- |
| `0x02` | New Control Value | `2` | `2` | R/W | `2` = some control value changed |
| `0x04` | Restore Factory Defaults | — | — | WO | Standard MCCS reset (skipped in scan) |
| `0x05` | Restore Brightness/Contrast | — | — | WO | Standard MCCS reset |
| `0x06` | Restore Geometry | — | — | WO | Standard MCCS reset |
| `0x08` | Restore Color Defaults | — | — | WO | Standard MCCS reset |
| `0x0B` | Color Temperature Increment | `100` | `0` | RO | `100 K` step |
| `0x0C` | Color Temperature Request | `35` | `63` | R/W | `3000 + 35 × 100 = 6500 K` |
| `0x10` | **Brightness (Luminance)** | `75` / `100` | `100` | **R/W (Locked when 1ms Mode ON)** | Locked by scaler firmware whenever `1ms Mode <MPRT>` is active (User Guide p. 33) |
| `0x12` | Contrast | `70` | `100` | R/W | — |
| `0x14` | **Select Color Preset** | `5` | `11` | R/W | `0x01`=sRGB, `0x04`=Warm (5000K), `0x05`=Native (6500K), `0x06`=Cool (7500K), `0x08`=Bluish (9300K), `0x0B`=User Color |
| `0x16` | Red Gain | `100` | `100` | R/W | — |
| `0x18` | Green Gain | `100` | `100` | R/W | — |
| `0x1A` | Blue Gain | `100` | `100` | R/W | — |
| `0x1E` | Auto Setup | `0` | `1` | R/W | VGA/D-Sub only |
| `0x1F` | Auto Color Setup | `1` | `1` | R/W | VGA/D-Sub only |
| `0x52` | Active Control | `2` | `255` | RO | Last changed control / status |
| `0x60` | Input Source | `17` (`0x11`) | `255` | R/W | `0x01`=VGA (D-Sub), `0x11`=HDMI 1 |
| `0x6C` | Video Black Level: Red | `128` | `100` | R/W | Realtek internal black-level offset |
| `0x6E` | Video Black Level: Green | `128` | `100` | R/W | — |
| `0x70` | Video Black Level: Blue | `128` | `100` | R/W | — |
| `0x72` | **Gamma** | `120` (`0x78`) | `160` | R/W | `0x50`=1.8, `0x64`=2.0, `0x78`=2.2, `0x8C`=2.4, `0xA0`=2.6 |
| `0x86` | Display Scaling | `8` | `8` | RO | — |
| `0x87` | Sharpness | `50` | `100` | R/W | OSD steps: `0 / 25 / 50 / 75 / 100` (`50` = neutral) |
| `0xAC` | **Horizontal Frequency** | `1` (hi) | `45364` / `56464` (lo) | RO | Realtek packs 32-bit Hz across `(cur << 16) | max`: `110.90 kHz` at 100 Hz; `122.00 kHz` at 110 Hz |
| `0xAE` | **Vertical Frequency** | `10010` / `11010` | `65535` | RO | Units of `0.01 Hz`: `10010` = `100.10 Hz`, `11010` = `110.10 Hz` |
| `0xB2` | Flat Panel Sub-Pixel Layout | `1` | `1` | RO | `1` = RGB vertical stripe |
| `0xB6` | Display Technology Type | `3` | `5` | RO | `3` = LCD (Active Matrix) |
| `0xC0` | Display Usage Time | `9180` | `65535` | RO | Active power-on counter |
| `0xC6` | Application Enable Key | `255` | `65535` | RO | — |
| `0xC8` | **Display Controller ID** | `9` (`0x09`) | `0` | RO | `0x09` = **Realtek Semiconductor** |
| `0xC9` | **Display Firmware Level** | `514` (`0x0202`) | `65535` | RO | Firmware `v2.02` |
| `0xCA` | OSD Enable/Disable | `2` | `2` | R/W | `1` = Disable OSD, `2` = Enable OSD |
| `0xCC` | OSD Language | `2` | `22` | R/W | `2` = English |
| `0xD6` | Power Mode (DPMS) | `1` | `5` | R/W | `1` = On, `4` = Standby, `5` = Off |
| `0xDF` | VCP Version | `514` (`0x0202`) | `65535` | RO | MCCS `2.2` |
| `0xE1` | **ViewSonic Advanced DCR** | `0` | `1` | R/W | `0` = Off (must be `0` to avoid conflicting with `1ms Mode`) |
| `0xE6` | Vendor Status / Power Flag | `0` | `0` | RO | Ignored on write (`Set(1)` reads back `0`) |
| `0xE9` | ViewSonic Uniformity / Vendor RO | `2` | `2` | RO | Ignored on write (`Set(1)` reads back `2`) |
| `0xEB` | **ViewSonicCustom1** | `0` / `1` | `1` | **R/W** | Writable binary register (`1 -> 0 -> 1`). Resets `1 -> 0` on GPU reload/signal loss, accepts `Set(1)` immediately without HPD drop or `0x10` Brightness lock (not VRR and not `1ms Mode`) |

---

## 3. Comparison With Higher-End ViewSonic Realtek (`RTK`) Models

ViewSonic's Realtek-based gaming and professional monitors share a consistent vendor VCP namespace in `0x20–0x3F` and `0xDA–0xFF`, but **budget VA-series firmware (`v2.02`) omits the gaming OSD hooks**:

| Feature | ViewSonic Realtek VCP (XG / VX / VP / VG) | VA220-FHD (`v2.02`) Live Result |
| :--- | :---: | :--- |
| Low Input Lag | `0x23` | **Unsupported (`FALSE`)** |
| Response Time (Overdrive) | `0x25` or `0xE3` | **Unsupported (`FALSE`)** |
| ViewMode Preset | `0xDC` | **Unsupported (`FALSE`)** |
| Black Stabilization | `0xE0` | **Unsupported (`FALSE`)** |
| Advanced DCR | `0xE1` | **Supported (`cur=0, max=1`)** |
| Blue Light Filter | `0xE2` | **Unsupported (`FALSE`)** |
| ECO Mode | `0xE3` | **Unsupported (`FALSE`)** |
| Hertz Limiter | `0xE5` | **Unsupported (`FALSE`)** |
| HDR | `0xE7` | **Unsupported (`FALSE`)** |
| **PureXP / 1ms Mode (`MPRT`)** | **`0xE8`** | **Unsupported (`FALSE`)** |
| NightView / Uniformity | `0xE9` | **Read-only (`cur=2, max=2`)** |
| ViewSonicCustom1 | `0xEB` | **Writable (`cur=0/1, max=1`)** |
| **Adaptive Sync / FreeSync** | **`0xED`** | **Unsupported (`FALSE`)** |

### Key Implication for Software Control
Because `0xE8`, `0xE3`, `0xED`, `0xDC`, `0x23`, and `0x25` are unimplemented in the VA220-FHD's `v2.02` Realtek MCU firmware, **no DDC/CI command over HDMI can directly toggle `1ms Mode`, `Variable Refresh Rate`, `Response Time`, or `ViewMode`**.

However, **`VCP 0x10` (Brightness)** serves as a reliable live sensor for `1ms Mode`, and software can eliminate every OS/driver/EDID/power trigger that causes the monitor to turn `1ms Mode` off (see [1ms-mprt-mode.md](1ms-mprt-mode.md)).

---

## 4. Realtek Scaler Quirk: `VCP 0xAC` & `0xAE` Still Respond When Panel Blanks

During custom timing sweeps, the Realtek scaler chip (`0xC8=9`) continues replying to DDC/CI `0xAE` over HDMI I²C even when the LCD panel itself has blanked out on an out-of-range timing (e.g., `2000×1255 @ 100 Hz QFT`). **Never treat a valid `0xAE` readback alone as proof of a visible image**—always use a timed auto-revert trial (`RevertCustomDisplayTrial`) with visual confirmation before saving custom timings.
