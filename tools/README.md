# Windows Software Tools for ViewSonic VA220-FHD (`VSCE840`)

All tools compile directly with Windows' built-in .NET Framework 4.x compiler (`csc.exe`)—no Visual Studio install required.

---

## 1. `DdcScanner.cs` — Standalone DDC/CI Scanner & `1ms Mode` Detector

Zero external dependencies. Reads the raw DDC/CI capabilities string, scans all non-destructive VCP codes (`0x00–0xFF`), decodes Realtek `0xAC` (H-Freq) and `0xAE` (V-Freq), and probes whether `1ms Mode <MPRT>` is currently active via the `VCP 0x10` Brightness hardware lock.

```powershell
# Compile
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /optimize+ /out:DdcScanner.exe DdcScanner.cs

# Run full 0x00-0xFF scan + capabilities string
.\DdcScanner.exe

# Quick live 1ms Mode hardware lock & conflict check
.\DdcScanner.exe --check-1ms
```

---

## 2. `DisplayGuard.cs` — Zero-CPU Event-Driven Refresh Rate & `1ms Mode` Guard

Runs silently in the background (`0%` idle CPU) listening to Windows `WM_DISPLAYCHANGE` and `WM_POWERBROADCAST` events. If any app, driver reload, or display wake leaves `1920×1080` below your target refresh rate, it automatically restores your target mode (`100 Hz` or `110 Hz`), ensures ViewSonic Advanced DCR (`VCP 0xE1`) stays `0` (Off), and optionally keeps NVIDIA HDMI dithering disabled—without ever writing `VCP 0x10` (Brightness).

```powershell
# Compile (zero external DLL dependencies)
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /target:winexe /optimize+ /reference:System.Windows.Forms.dll /out:DisplayGuard.exe DisplayGuard.cs

# Run guarding native 100 Hz (default) or verified 110 Hz
.\DisplayGuard.exe --hz 100
.\DisplayGuard.exe --hz 110
```

---

## 3. `ViewSonicTuner.cs` — Native GUI Tuner (NVAPI + DDC/CI + Visual Testers)

Requires [`NvAPIWrapper.dll`](https://github.com/falahati/NvAPIWrapper) in the same folder. Provides:
- 10-second auto-reverting NVAPI custom timing/QFT tester
- VBlank-synced Frame-Skipping & VA Overdrive/Ghosting full-screen visual testers
- Live DDC/CI hardware sliders + Live `1ms Mode` lock checker + Live OSD VCP Spy
- Direct NVIDIA HDMI Dithering toggle

```powershell
# Compile (place NvAPIWrapper.dll next to ViewSonicTuner.cs)
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /target:winexe /optimize+ /reference:netstandard.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:NvAPIWrapper.dll /out:ViewSonicTuner.exe ViewSonicTuner.cs
```

---

## 4. `build_clean_edid.py` — Checksum-Verified `EDID_OVERRIDE` Generator

Auto-detects your local `VSCE840` monitor's factory Block 0 EDID from Windows Registry (preserving your own monitor's serial/metadata locally) and builds a checksum-verified Block 0 + CEA-861 Block 1 `EDID_OVERRIDE` with:
- High-refresh timing (`100 Hz` or `110 Hz`) promoted to **Block 0 Preferred Timing (`DTD#0`)**
- `1080p60` (`VIC 16`) & `1080p50` (`VIC 31`) native flags cleared
- Unused HDMI AMD FreeSync VSDB stripped

```powershell
# Dry run (inspect generated hex & timings without modifying registry)
python build_clean_edid.py --hz 100
python build_clean_edid.py --hz 110

# Apply to Windows Registry (requires Administrator; reboot or reload GPU after)
python build_clean_edid.py --hz 100 --apply
python build_clean_edid.py --hz 110 --apply
```
