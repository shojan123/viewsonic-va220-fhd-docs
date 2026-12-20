# NVIDIA HDMI Pipeline Tuning for the ViewSonic VA220-FHD

Tested on **ASUS NVIDIA GeForce GTX 1070 (Pascal, Driver 582.78)** connected directly via HDMI 1.4 to the **ViewSonic VA220-FHD (`VSCE840`)**.

---

## 1. Disabling Forced 6-bit HDMI Dithering (Undocumented NVAPI)

Over HDMI, NVIDIA drivers default to **Auto / 6-bit SpatialDynamic dithering** (`state=0, bits=0, mode=0`) even on a Full RGB 8 bpc link. Following `ledoge/novideo_srgb`'s documented NVAPI interface IDs, you can query and force-disable HDMI dithering cleanly without any third-party overlay:

- **`NvAPI_Initialize`:** `nvapi_QueryInterface(0x0150E828)`
- **`NvAPI_Disp_GetDitherControl`:** `nvapi_QueryInterface(0x932AC8FB)` (`struct version = 0x10018`)
- **`NvAPI_Disp_SetDitherControl`:** `nvapi_QueryInterface(0xDF0DFCDD)`
  - Pass `state = 2` (`Disabled Forced`), `bits = 0`, `mode = 0` for `(gpuId, outputId)`.
- **Persistence:** Driver reloads and reboots reset dithering back to `state = 0` (`Auto`). Re-applying on logon via [`tools/DisplayGuard.cs`](../tools/DisplayGuard.cs) keeps it locked at `Disabled (Forced)` (`state = 2`).

---

## 2. Locking Global `Preferred Refresh Rate = Highest Available` (NVAPI DRS)

By default, NVIDIA's Base Profile leaves `PREFERRED_REFRESH_RATE` unset (`Application-controlled`), allowing DirectX/OpenGL fullscreen applications to drop the HDMI output to `60 Hz` (`< 100 Hz`), which disables `1ms Mode <MPRT>` on the VA220-FHD.

Setting **DRS Setting ID `0x64B54175` = `1`** (`Highest Available`) in the NVIDIA Global Base Profile forces applications to prefer the highest exposed timing (`100 Hz` or `110 Hz`):

```powershell
Add-Type -Path 'NvAPIWrapper.dll'
$sess = [NvAPIWrapper.DRS.DriverSettingsSession]::CreateAndLoad()
$prof = $sess.FindProfileByName('Base Profile')
if (-not $prof) { $prof = $sess.GetBaseProfile() }
$prof.SetSetting([uint32]0x64B54175, [uint32]1)
$sess.Save()
$sess.Dispose()
```

---

## 3. FreeSync / G-Sync Compatibility Note (Pascal / GTX 10-Series)

Although the VA220-FHD factory EDID includes an **AMD FreeSync VSDB (`48–100 Hz`)** over HDMI 1.4, **NVIDIA Pascal (GTX 10-series) only supports G-Sync Compatible / Adaptive-Sync over DisplayPort**, not HDMI 1.4. Because the VA220-FHD only has HDMI and VGA ports:
- FreeSync/G-Sync cannot function on a GTX 10-series GPU with this monitor anyway.
- Stripping the unused FreeSync VSDB via `EDID_OVERRIDE` avoids unnecessary VRR negotiation and eliminates a known mutual-exclusion conflict with `1ms Mode <MPRT>`.

---

## 4. Full RGB & DPMS Sleep Checklist

- **Color Output:** Verify **Full RGB (0–255), 8 bpc** (`DynamicRange = VESA`, `ColorFormat = RGB`, `ColorDepth = BPC8`).
- **Windows DPMS Sleep (`VIDEOIDLE`):** Set AC display timeout to `0` (`Never`) to prevent periodic HDMI signal loss from resetting `1ms Mode`:
  ```powershell
  powercfg /setacvalueindex SCHEME_CURRENT SUB_VIDEO VIDEOIDLE 0
  powercfg /setactive SCHEME_CURRENT
  ```
