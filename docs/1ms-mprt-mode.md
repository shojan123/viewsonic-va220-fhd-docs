# `1ms Mode <MPRT>` — Firmware Behavior, Reset Causes & Software Retention Fixes

## 1. How `1ms Mode <MPRT>` Works on the ViewSonic VA220-FHD

On the ViewSonic VA220-H (`VS19970`), **`1ms Mode`** enables **MPRT (Moving Picture Response Time)**—hardware backlight strobing driven by the Realtek scaler IC in lockstep with the panel's vertical refresh cycle.

Per the official **ViewSonic VA220-H User Guide (p. 33)**:
- **Default state:** `Off`
- **Refresh rate gate:** Input timing detection **must be `≥ 100 Hz`** to enable and maintain `1ms Mode`.
- **Mutual exclusion with VRR / FreeSync:** Turning FreeSync / Variable Refresh Rate on automatically turns `1ms Mode` off (and vice versa).
- **Locked features while `1ms Mode` is active:**
  - Brightness (OSD)
  - **DDC/CI Brightness adjustment (`VCP 0x10`)**
  - Advanced DCR (`VCP 0xE1`)
  - Eco Mode
  - Response Time (pixel overdrive)
  - sRGB (`VCP 0x14 = 0x01`)
- **Brightness reduction:** Because the backlight pulses off between frames to cut sample-and-hold persistence, overall perceived brightness is darker.

---

## 2. Detecting `1ms Mode` Live From Software (`VCP 0x10` Lock Probe)

Even though `v2.02` firmware does not expose a dedicated VCP register (`0xE8`) for `1ms Mode`, the documented **DDC/CI Brightness lock** gives software an exact, non-destructive way to query whether `1ms Mode` is currently active:

1. Read current `VCP 0x10` (`br`).
2. Write `probe = (br > 0) ? br - 1 : br + 1` to `VCP 0x10` and wait `~180 ms`.
3. Read `VCP 0x10` back (`br2`):
   - If **`br2 == br`** → DDC/CI Brightness is **hardware-locked** → **`1ms Mode` is ACTIVE**.
   - If **`br2 == probe`** → DDC/CI Brightness is **unlocked** → **`1ms Mode` is OFF** (immediately restore `VCP 0x10 = br`).

This check is built into both [`tools/DdcScanner.cs`](../tools/DdcScanner.cs) (`--check-1ms`) and [`tools/ViewSonicTuner.cs`](../tools/ViewSonicTuner.cs).

---

## 3. Why `1ms Mode` Doesn't Stay On (Even at Native `100 Hz`)

On ViewSonic VA220-H `v2.02` Realtek firmware, **`1ms Mode` resets to its default `Off` state whenever the monitor detects `< 100 Hz` or an HDMI signal drop/re-handshake**. On a default Windows + NVIDIA system, **five triggers** routinely cause this:

| Trigger | What Happens on the HDMI Link | Fixable in Software? |
| :--- | :--- | :--- |
| **1. Factory EDID Preferred Timing = `60 Hz`** | Block 0 `DTD#0` is `1920×1080 @ 60.000 Hz`, and Block 1 flags `1080p60` (`VIC 16`) & `1080p50` (`VIC 31`) as native. Any mode reset, driver init, or fullscreen fallback briefly drops to `60 Hz` (`< 100 Hz`), tripping the MPRT shutoff. | **Yes** — `EDID_OVERRIDE` with `100 Hz` or `110 Hz` as Block 0 `DTD#0` and `1080p60`/`50` native flags cleared. |
| **2. Windows DPMS Display Sleep (`VIDEOIDLE`)** | Default Windows power plans turn off the display after 10–15 minutes (`0x384` = 900s), cutting HDMI sync (`DPMS Standby`). Waking performs a fresh HDMI handshake that resets `1ms Mode` to `Off`. | **Yes** — Set `VIDEOIDLE = 0` on AC power (`powercfg`). |
| **3. NVIDIA `Preferred Refresh Rate = Application-controlled`** | Fullscreen games/apps can request `60 Hz` even when the Windows desktop is `100 Hz` / `110 Hz`. | **Yes** — Set NVIDIA DRS Global `PREFERRED_REFRESH_RATE (0x64B54175) = 1` (`Highest Available`). |
| **4. Unused HDMI AMD FreeSync VSDB + Conflicting DCR** | The factory EDID advertises an AMD FreeSync block (`48–100 Hz`) over HDMI (unusable on Pascal/GTX 10-series over HDMI and conflicting with `1ms Mode`). Advanced DCR (`VCP 0xE1`) also conflicts. | **Yes** — Strip the AMD FreeSync VSDB in `EDID_OVERRIDE` and enforce `VCP 0xE1 = 0`. |
| **5. Cold PC Reboot / Power-Off (`60 Hz` UEFI/BIOS)** | Before Windows and the GPU driver load, UEFI/BIOS outputs `60 Hz` (`< 100 Hz`) over HDMI, and the VA220-H `v2.02` MCU does not persist `1ms Mode` across hard power-off / `< 100 Hz` boot signals. | **Hardware/firmware limit** — No DDC/CI register exists in `v2.02` firmware to remotely re-enable `1ms Mode` after a cold power cycle. |

### Additional Trigger for Lower-Resolution Fullscreen Games
Looking at the VA220-H supported timings table (User Guide p. 28), **every resolution below `1920×1080` maxes out at `60 Hz` or `75 Hz`**. If a game runs in exclusive fullscreen at a lower resolution (e.g., `1280×960`, `1600×900`) with **Display Scaling**, the GPU sends a `< 100 Hz` HDMI signal and disables `1ms Mode`. Switching to **GPU Scaling** keeps the physical HDMI wire locked at `1920×1080 @ 100/110 Hz` regardless of in-game resolution.

---

## 4. Complete Software Retention Stack

1. **EDID Override ([`tools/build_clean_edid.py`](../tools/build_clean_edid.py)):**
   - Promotes `1920×1080 @ 100 Hz` (or verified `110 Hz`) to **Block 0 Preferred Timing (`DTD#0`)**.
   - Clears the `native` bit (`0x80`) on CEA-861 `VIC 16` (`1080p60`) and `VIC 31` (`1080p50`).
   - Strips the unused AMD FreeSync VSDB (`68 1A 00 00 01 01 30 64 E6`).
2. **Disable AC DPMS Display Sleep:**
   ```powershell
   powercfg /setacvalueindex SCHEME_CURRENT SUB_VIDEO VIDEOIDLE 0
   powercfg /setactive SCHEME_CURRENT
   ```
3. **Lock NVIDIA Global Preferred Refresh Rate (`Highest Available`):**
   - Via NVAPI DRS setting ID `0x64B54175 = 1` (see [nvidia-hdmi-tuning.md](nvidia-hdmi-tuning.md)).
4. **Zero-CPU Event-Driven Display Guard ([`tools/DisplayGuard.cs`](../tools/DisplayGuard.cs)):**
   - Listens on `WM_DISPLAYCHANGE` and `WM_POWERBROADCAST` (`GUID_CONSOLE_DISPLAY_STATE` / resume).
   - Immediately snaps `1920×1080` back to the target refresh rate (`100` or `110 Hz`) if any app/driver leaves it below `100 Hz`.
   - Keeps `VCP 0xE1` (`Advanced DCR`) = `0` and **never writes `VCP 0x10` (Brightness)** so it never fights the MPRT brightness lock.
