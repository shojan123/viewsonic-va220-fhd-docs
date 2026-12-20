using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ViewSonicDisplayGuard {
    class GuardWindow : NativeWindow {
        const int WM_DISPLAYCHANGE = 0x007E;
        const int WM_POWERBROADCAST = 0x0218;
        const int PBT_APMRESUMEAUTOMATIC = 0x0012;
        const int PBT_POWERSETTINGCHANGE = 0x8013;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        public struct DEVMODE {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct PHYSICAL_MONITOR {
            public IntPtr hPhysicalMonitor;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szPhysicalMonitorDescription;
        }

        [DllImport("user32.dll", CharSet = CharSet.Ansi)] static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);
        [DllImport("user32.dll", CharSet = CharSet.Ansi)] static extern int ChangeDisplaySettingsEx(string dev, ref DEVMODE dm, IntPtr hwnd, uint flags, IntPtr lparam);
        [DllImport("user32.dll")] static extern IntPtr RegisterPowerSettingNotification(IntPtr hRecipient, ref Guid PowerSettingGuid, int Flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);
        [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMon, out uint count);
        [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMon, uint size, [Out] PHYSICAL_MONITOR[] arr);
        [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr pm, byte code, out int pvct, out uint cur, out uint max);
        [DllImport("dxva2.dll")] static extern bool SetVCPFeature(IntPtr pm, byte code, uint newVal);
        [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(uint size, PHYSICAL_MONITOR[] arr);

        private readonly int _targetHz;
        private readonly System.Windows.Forms.Timer _debounce;
        private readonly string _logPath;
        private static Guid GUID_CONSOLE_DISPLAY_STATE = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");

        public GuardWindow(int targetHz) {
            _targetHz = targetHz;
            _logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "display_guard.log");

            var cp = new CreateParams { Caption = "ViewSonicVA220_DisplayGuard" };
            CreateHandle(cp);
            RegisterPowerSettingNotification(Handle, ref GUID_CONSOLE_DISPLAY_STATE, 0);

            _debounce = new System.Windows.Forms.Timer { Interval = 750 };
            _debounce.Tick += (s, e) => {
                _debounce.Stop();
                EnforceTargetHz("event");
            };

            EnforceTargetHz("startup");
        }

        private void Log(string msg) {
            try {
                File.AppendAllText(_logPath, string.Format("[{0:yyyy-MM-dd HH:mm:ss}] {1}\r\n", DateTime.Now, msg));
            } catch {}
        }

        private void EnforceTargetHz(string reason) {
            try {
                var cur = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                if (EnumDisplaySettings(null, -1, ref cur)) {
                    if (cur.dmPelsWidth == 1920 && cur.dmPelsHeight == 1080 && cur.dmDisplayFrequency != _targetHz) {
                        var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                        for (int i = 0; EnumDisplaySettings(null, i, ref dm); i++) {
                            if (dm.dmPelsWidth == 1920 && dm.dmPelsHeight == 1080 && dm.dmBitsPerPel == 32 &&
                                dm.dmDisplayFrequency == _targetHz && dm.dmDisplayFixedOutput == 0) {
                                int rc = ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, 1, IntPtr.Zero);
                                Log(string.Format("({0}) Restored 1920x1080 from {1} Hz -> {2} Hz (rc={3})", reason, cur.dmDisplayFrequency, _targetHz, rc));
                                break;
                            }
                        }
                    } else if (reason == "startup") {
                        Log(string.Format("(startup) Verified 1920x1080 @ {0} Hz (guard target={1} Hz)", cur.dmDisplayFrequency, _targetHz));
                    }
                }

                // Keep ViewSonic Advanced DCR (VCP 0xE1) OFF without ever writing VCP 0x10 (Brightness)
                IntPtr hMon = MonitorFromWindow(IntPtr.Zero, 1);
                uint count;
                if (GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out count) && count > 0) {
                    var arr = new PHYSICAL_MONITOR[count];
                    if (GetPhysicalMonitorsFromHMONITOR(hMon, count, arr)) {
                        try {
                            int t; uint val, max;
                            if (GetVCPFeatureAndVCPFeatureReply(arr[0].hPhysicalMonitor, 0xE1, out t, out val, out max) && val != 0) {
                                SetVCPFeature(arr[0].hPhysicalMonitor, 0xE1, 0);
                                Log(string.Format("({0}) Reset conflicting VCP 0xE1 (Advanced DCR) {1} -> 0", reason, val));
                            }
                        } finally {
                            DestroyPhysicalMonitors(count, arr);
                        }
                    }
                }
            } catch (Exception ex) {
                Log("Guard error: " + ex.Message);
            }
        }

        protected override void WndProc(ref Message m) {
            if (m.Msg == WM_DISPLAYCHANGE ||
                (m.Msg == WM_POWERBROADCAST && (m.WParam.ToInt32() == PBT_APMRESUMEAUTOMATIC || m.WParam.ToInt32() == PBT_POWERSETTINGCHANGE))) {
                _debounce.Stop();
                _debounce.Start();
            }
            base.WndProc(ref m);
        }
    }

    class Program {
        [STAThread]
        static void Main(string[] args) {
            int targetHz = 100;
            for (int i = 0; i < args.Length - 1; i++) {
                if (args[i] == "--hz") int.TryParse(args[i + 1], out targetHz);
            }

            bool createdNew;
            using (var mtx = new Mutex(true, "Global\\ViewSonicVA220_DisplayGuard", out createdNew)) {
                if (!createdNew) return;
                using (var ctx = new ApplicationContext()) {
                    var guard = new GuardWindow(targetHz);
                    Application.Run(ctx);
                    GC.KeepAlive(guard);
                }
            }
        }
    }
}
