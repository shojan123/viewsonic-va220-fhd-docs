"""
ViewSonic VA220-FHD (VSCE840) Clean EDID_OVERRIDE Generator
-----------------------------------------------------------
Reads your local VA220-FHD's factory Block 0 EDID from Windows Registry
(preserving your unit's serial number & manufacturing date locally) and
builds a checksum-verified Block 0 + CEA-861 Block 1 EDID_OVERRIDE that:

  1. Promotes 100 Hz (factory native) or 110 Hz (verified zero-skipping OC)
     to Block 0 DTD#0 (Preferred Timing), eliminating 60 Hz fallbacks.
  2. Clears the "native" bit on CEA-861 VIC 16 (1080p60) & VIC 31 (1080p50).
  3. Strips the unused HDMI AMD FreeSync VSDB to avoid 1ms Mode conflicts.

Usage:
  python build_clean_edid.py --hz 100            # Dry run (default)
  python build_clean_edid.py --hz 110            # Dry run (110 Hz profile)
  python build_clean_edid.py --hz 100 --apply    # Write EDID_OVERRIDE (Admin)
"""

import argparse
import sys
import winreg

# Exact factory / verified DTDs for ViewSonic VA220-FHD (VSCE840, 476x268 mm):
DTD_110 = bytes.fromhex('07 63 80 A0 70 38 1C 40 30 20 35 00 DC 0C 11 00 00 1A')  # 2080x1108 @ 253.51 MHz -> 110.000 Hz
DTD_100 = bytes.fromhex('06 5A 80 A0 70 38 1C 40 30 20 35 00 DC 0C 11 00 00 1A')  # 2080x1108 @ 230.46 MHz ->  99.998 Hz
DTD_75  = bytes.fromhex('2A 44 80 A0 70 38 27 40 30 20 35 00 DC 0C 11 00 00 1A')  # 2080x1119 @ 174.50 MHz ->  74.973 Hz
DTD_60  = bytes.fromhex('02 3A 80 18 71 38 2D 40 58 2C 45 00 DC 0C 11 00 00 1E')  # 2200x1125 @ 148.50 MHz ->  60.000 Hz


def find_vsce840_device_params():
    base = r'SYSTEM\CurrentControlSet\Enum\DISPLAY\VSCE840'
    candidates = []
    with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, base) as root:
        i = 0
        while True:
            try:
                inst = winreg.EnumKey(root, i)
                i += 1
            except OSError:
                break
            dp_path = f'{base}\\{inst}\\Device Parameters'
            try:
                with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, dp_path) as dp:
                    edid, _ = winreg.QueryValueEx(dp, 'EDID')
                    if len(edid) >= 128:
                        candidates.append((dp_path, bytes(edid[:128])))
            except OSError:
                pass
    if not candidates:
        raise RuntimeError('No VSCE840 monitor EDID found in HKLM\\SYSTEM\\CurrentControlSet\\Enum\\DISPLAY\\VSCE840')
    # Prefer active UID instance (non-UID0) when multiple entries exist
    candidates.sort(key=lambda x: ('UID0' in x[0].upper(), x[0]))
    return candidates[0]


def decode_dtd(d, label):
    pclk = (d[0] | (d[1] << 8)) * 10000
    h_act = d[2] | ((d[4] & 0xF0) << 4)
    h_blk = d[3] | ((d[4] & 0x0F) << 8)
    v_act = d[5] | ((d[7] & 0xF0) << 4)
    v_blk = d[6] | ((d[7] & 0x0F) << 8)
    ht, vt = h_act + h_blk, v_act + v_blk
    hf = pclk / ht / 1000.0
    vf = pclk / (ht * vt)
    print(f'  {label}: {h_act}x{v_act} ({ht}x{vt}) PClk={pclk/1e6:.2f} MHz, H={hf:.2f} kHz, V={vf:.3f} Hz')


def build_edid(orig_b0: bytes, target_hz: int):
    if target_hz not in (100, 110):
        raise ValueError('Supported --hz profiles are 100 (factory spec) or 110 (verified OC).')

    b0 = bytearray(orig_b0)
    b0[54:72] = DTD_110 if target_hz == 110 else DTD_100

    # Patch Range Limits descriptor (0xFD)
    found_fd = False
    for off in (54, 72, 90, 108):
        if b0[off] == 0 and b0[off + 1] == 0 and b0[off + 3] == 0xFD:
            b0[off + 5] = 48                               # Min V = 48 Hz
            b0[off + 6] = 110 if target_hz == 110 else 100 # Max V
            b0[off + 7] = 30                               # Min H = 30 kHz
            b0[off + 8] = 125 if target_hz == 110 else 120 # Max H
            b0[off + 9] = 30                               # Max PClk = 300 MHz
            found_fd = True
    if not found_fd:
        raise RuntimeError('Expected 0xFD Range Limits descriptor not found in Block 0.')

    b0[127] = (256 - (sum(b0[:127]) % 256)) % 256
    assert sum(b0) % 256 == 0

    # Clean CEA-861 Block 1: FreeSync VSDB removed, 1080p60/50 native bits cleared
    vdb  = bytes([0x47, 0x01, 0x03, 0x04, 0x10, 0x12, 0x13, 0x1F])
    sadb = bytes([0x83, 0x01, 0x00, 0x00])
    hdmi = bytes([0x67, 0x03, 0x0C, 0x00, 0x10, 0x00, 0x38, 0x3C])
    data_blocks = vdb + sadb + hdmi  # 20 bytes -> dtdStart = 24

    b1 = bytearray(128)
    b1[0] = 0x02
    b1[1] = 0x03
    b1[2] = 4 + len(data_blocks)  # 24
    b1[3] = 0xB1                  # Underscan | YCbCr444 | YCbCr422 | 1 native DTD
    b1[4:4 + len(data_blocks)] = data_blocks

    dtds = (DTD_110, DTD_100, DTD_75, DTD_60) if target_hz == 110 else (DTD_100, DTD_75, DTD_60)
    pos = b1[2]
    for dtd in dtds:
        b1[pos:pos + 18] = dtd
        pos += 18

    b1[127] = (256 - (sum(b1[:127]) % 256)) % 256
    assert sum(b1) % 256 == 0
    return bytes(b0), bytes(b1)


def main():
    ap = argparse.ArgumentParser(description='Generate clean EDID_OVERRIDE for ViewSonic VA220-FHD (VSCE840)')
    ap.add_argument('--hz', type=int, choices=[100, 110], default=100, help='Preferred timing profile (100 or 110 Hz)')
    ap.add_argument('--apply', action='store_true', help='Write EDID_OVERRIDE to HKLM (requires Administrator)')
    args = ap.parse_args()

    dp_path, orig_b0 = find_vsce840_device_params()
    b0, b1 = build_edid(orig_b0, args.hz)

    print(f'Target Registry Path : HKLM\\{dp_path}\\EDID_OVERRIDE')
    print(f'Profile              : {args.hz} Hz preferred (FreeSync VSDB stripped, 60/50Hz native bits cleared)')
    print(f'Checksums            : Block0={sum(b0) % 256}, Block1={sum(b1) % 256}')
    decode_dtd(b0[54:72], 'Block 0 Preferred DTD#0')
    pos = b1[2]
    idx = 0
    while pos + 18 <= 127 and not (b1[pos] == 0 and b1[pos + 1] == 0):
        decode_dtd(b1[pos:pos + 18], f'Block 1 DTD#{idx}')
        pos += 18
        idx += 1

    if args.apply:
        ov_path = f'{dp_path}\\EDID_OVERRIDE'
        with winreg.CreateKey(winreg.HKEY_LOCAL_MACHINE, ov_path) as k:
            winreg.SetValueEx(k, '0', 0, winreg.REG_BINARY, b0)
            winreg.SetValueEx(k, '1', 0, winreg.REG_BINARY, b1)
        print('Applied EDID_OVERRIDE cleanly. Reboot or restart your display driver to activate.')
    else:
        print('\nDry run complete (no registry changes made). Pass --apply as Administrator to install.')


if __name__ == '__main__':
    main()
