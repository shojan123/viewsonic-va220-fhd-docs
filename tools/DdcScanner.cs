using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace ViewSonicDdcScanner {
    class Program {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        struct PHYSICAL_MONITOR {
            public IntPtr hPhysicalMonitor;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szPhysicalMonitorDescription;
        }

        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("dxva2.dll", SetLastError = true)] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMon, out uint count);
        [DllImport("dxva2.dll", SetLastError = true)] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMon, uint size, [Out] PHYSICAL_MONITOR[] arr);
        [DllImport("dxva2.dll", SetLastError = true)] static extern bool GetCapabilitiesStringLength(IntPtr pm, out uint len);
        [DllImport("dxva2.dll", SetLastError = true)] static extern bool CapabilitiesRequestAndCapabilitiesReply(IntPtr pm, [Out] StringBuilder sb, uint len);
        [DllImport("dxva2.dll", SetLastError = true)] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr pm, byte code, out int pvct, out uint cur, out uint max);
        [DllImport("dxva2.dll", SetLastError = true)] static extern bool SetVCPFeature(IntPtr pm, byte code, uint val);
        [DllImport("dxva2.dll", SetLastError = true)] static extern bool DestroyPhysicalMonitors(uint size, PHYSICAL_MONITOR[] arr);

        static void Check1msMode(IntPtr h) {
            int t; uint acHi, acLo, aeCur, aeMax, dcr, m2, ctp, br, brMax;
            if (GetVCPFeatureAndVCPFeatureReply(h, 0xAC, out t, out acHi, out acLo))
                Console.WriteLine("H-Freq (0xAC)    : {0:F2} kHz (VA220-H HDMI spec <= 120.00 kHz)", (acHi * 65536.0 + acLo) / 1000.0);
            if (GetVCPFeatureAndVCPFeatureReply(h, 0xAE, out t, out aeCur, out aeMax))
                Console.WriteLine("V-Freq (0xAE)    : {0:F2} Hz (1ms Mode gate >= 100.00 Hz)", aeCur / 100.0);
            if (GetVCPFeatureAndVCPFeatureReply(h, 0xE1, out t, out dcr, out m2))
                Console.WriteLine("Adv. DCR (0xE1)  : {0} ({1})", dcr, dcr == 0 ? "OK - Off" : "CONFLICT - On");
            if (GetVCPFeatureAndVCPFeatureReply(h, 0x14, out t, out ctp, out m2))
                Console.WriteLine("Color Temp (0x14): 0x{0:X2} ({1})", ctp, ctp == 1 ? "CONFLICT - sRGB" : "OK");

            if (GetVCPFeatureAndVCPFeatureReply(h, 0x10, out t, out br, out brMax)) {
                uint probe = (br > 0) ? br - 1 : br + 1;
                SetVCPFeature(h, 0x10, probe);
                Thread.Sleep(180);
                uint brAfter;
                GetVCPFeatureAndVCPFeatureReply(h, 0x10, out t, out brAfter, out m2);
                bool locked = (brAfter == br);
                if (!locked) {
                    SetVCPFeature(h, 0x10, br);
                    Thread.Sleep(120);
                }
                Console.WriteLine("Brightness (0x10): {0}/{1} -> {2}",
                    br, brMax, locked ? "HARDWARE LOCKED (1ms Mode ACTIVE)" : "UNLOCKED (1ms Mode OFF)");
            }
        }

        static void FullScan(IntPtr h) {
            uint capLen;
            if (GetCapabilitiesStringLength(h, out capLen) && capLen > 0) {
                var sb = new StringBuilder((int)capLen);
                if (CapabilitiesRequestAndCapabilitiesReply(h, sb, capLen))
                    Console.WriteLine("CAPS: " + sb.ToString());
            }
            Console.WriteLine("\n=== Read-Only VCP Scan (0x00..0xFF, skipping write-only reset codes) ===");
            for (int i = 0; i <= 255; i++) {
                if (i == 0x04 || i == 0x05 || i == 0x06 || i == 0x08 || i == 0x0A) continue;
                int t; uint cur, max;
                if (GetVCPFeatureAndVCPFeatureReply(h, (byte)i, out t, out cur, out max)) {
                    string extra = "";
                    if (i == 0xAC) extra = string.Format("  [{0:F2} kHz]", (cur * 65536.0 + max) / 1000.0);
                    else if (i == 0xAE) extra = string.Format("  [{0:F2} Hz]", cur / 100.0);
                    else if (i == 0xC8 && cur == 9) extra = "  [Realtek]";
                    else if (i == 0xC9) extra = string.Format("  [FW v{0}.{1:D2}]", cur >> 8, cur & 0xFF);
                    else if (i == 0xDF) extra = string.Format("  [MCCS {0}.{1}]", cur >> 8, cur & 0xFF);
                    Console.WriteLine("VCP 0x{0:X2}: cur={1,-5} (0x{1:X4})  max={2,-5} (0x{2:X4})  type={3}{4}", i, cur, max, t, extra);
                }
            }
        }

        static void Main(string[] args) {
            IntPtr hMon = MonitorFromWindow(IntPtr.Zero, 1);
            uint count;
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out count) || count == 0) {
                Console.Error.WriteLine("No DDC/CI physical monitor found.");
                return;
            }
            var arr = new PHYSICAL_MONITOR[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMon, count, arr)) {
                Console.Error.WriteLine("Failed to open physical monitor handle.");
                return;
            }
            try {
                Console.WriteLine("Monitor: " + arr[0].szPhysicalMonitorDescription);
                if (args.Length > 0 && args[0] == "--check-1ms") {
                    Check1msMode(arr[0].hPhysicalMonitor);
                } else {
                    FullScan(arr[0].hPhysicalMonitor);
                    Console.WriteLine();
                    Check1msMode(arr[0].hPhysicalMonitor);
                }
            } finally {
                DestroyPhysicalMonitors(count, arr);
            }
        }
    }
}
