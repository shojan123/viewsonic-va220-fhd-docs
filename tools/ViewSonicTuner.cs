using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using NvAPIWrapper.Display;
using NvAPIWrapper.Native;
using NvAPIWrapper.Native.Display;
using NvAPIWrapper.Native.Display.Structures;

namespace ViewSonicTuner {
    static class Native {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct PHYSICAL_MONITOR {
            public IntPtr hPhysicalMonitor;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szPhysicalMonitorDescription;
        }

        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);
        [DllImport("dxva2.dll", SetLastError = true)] public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMon, out uint count);
        [DllImport("dxva2.dll", SetLastError = true)] public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMon, uint size, [Out] PHYSICAL_MONITOR[] arr);
        [DllImport("dxva2.dll", SetLastError = true)] public static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr pm, byte code, out int pvct, out uint cur, out uint max);
        [DllImport("dxva2.dll", SetLastError = true)] public static extern bool SetVCPFeature(IntPtr pm, byte code, uint newVal);
        [DllImport("dxva2.dll", SetLastError = true)] public static extern bool DestroyPhysicalMonitors(uint size, PHYSICAL_MONITOR[] arr);
        [DllImport("user32.dll", CharSet = CharSet.Ansi)] public static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);
        [DllImport("user32.dll", CharSet = CharSet.Ansi)] public static extern int ChangeDisplaySettingsEx(string dev, ref DEVMODE dm, IntPtr hwnd, uint flags, IntPtr lparam);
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
        public static void SwitchHz(int hz) {
            var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
            for (int i = 0; EnumDisplaySettings(null, i, ref dm); i++) {
                if (dm.dmPelsWidth == 1920 && dm.dmPelsHeight == 1080 && dm.dmBitsPerPel == 32 && dm.dmDisplayFrequency == hz) {
                    ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, 1, IntPtr.Zero);
                    return;
                }
            }
        }
        [DllImport("dwmapi.dll")] public static extern int DwmFlush();

        [StructLayout(LayoutKind.Sequential)]
        public struct DitherControl { public int state, bits, mode; public uint bitsCaps, modeCaps; }
        [StructLayout(LayoutKind.Sequential)]
        public struct Dither { public uint version; public DitherControl dc; }

        [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr QI(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DInit();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DGetDither(uint dispId, ref Dither d);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DSetDither(uint gpuId, uint outId, int state, int bits, int mode);

        static bool _nvInited;
        static void EnsureNv() {
            if (_nvInited) return;
            var fn = Marshal.GetDelegateForFunctionPointer<DInit>(QI(0x0150E828));
            fn();
            _nvInited = true;
        }

        public static string GetDitherStatus(uint dispId, out int state) {
            EnsureNv();
            var d = new Dither { version = 0x10018 };
            var fn = Marshal.GetDelegateForFunctionPointer<DGetDither>(QI(0x932AC8FB));
            int rc = fn(dispId, ref d);
            state = d.dc.state;
            if (rc != 0) return "Error rc=" + rc;
            if (d.dc.state == 2) return "Disabled (Forced)";
            if (d.dc.state == 0 && d.dc.bits == 0 && d.dc.mode == 0) return "Disabled (Default)";
            return string.Format("Active (state={0}, bits={1}, mode={2})", d.dc.state, 6 + 2 * d.dc.bits, d.dc.mode);
        }

        public static int SetDitherDisabled(uint gpuId, uint outId, bool disable) {
            EnsureNv();
            var fn = Marshal.GetDelegateForFunctionPointer<DSetDither>(QI(0xDF0DFCDD));
            return fn(gpuId, outId, disable ? 2 : 0, 0, 0);
        }
    }

    class DdcMonitor : IDisposable {
        private Native.PHYSICAL_MONITOR[] _arr;
        public bool HasMonitor { get { return _arr != null && _arr.Length > 0; } }
        public IntPtr Handle { get { return HasMonitor ? _arr[0].hPhysicalMonitor : IntPtr.Zero; } }
        public string Description { get { return HasMonitor ? _arr[0].szPhysicalMonitorDescription : "Unknown"; } }

        public DdcMonitor() {
            IntPtr hMon = Native.MonitorFromWindow(IntPtr.Zero, 1);
            uint c;
            if (Native.GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out c) && c > 0) {
                _arr = new Native.PHYSICAL_MONITOR[c];
                if (!Native.GetPhysicalMonitorsFromHMONITOR(hMon, c, _arr)) _arr = null;
            }
        }

        public bool TryGetVcp(byte code, out uint cur, out uint max) {
            cur = 0; max = 0;
            if (!HasMonitor) return false;
            int t;
            for (int attempt = 0; attempt < 3; attempt++) {
                if (Native.GetVCPFeatureAndVCPFeatureReply(Handle, code, out t, out cur, out max) && (max > 0 || cur > 0))
                    return true;
                Thread.Sleep(45);
            }
            return Native.GetVCPFeatureAndVCPFeatureReply(Handle, code, out t, out cur, out max);
        }

        public bool SetVcp(byte code, uint val) {
            if (!HasMonitor) return false;
            return Native.SetVCPFeature(Handle, code, val);
        }

        public void Dispose() {
            if (_arr != null) {
                Native.DestroyPhysicalMonitors((uint)_arr.Length, _arr);
                _arr = null;
            }
        }
    }

    class VisualTestForm : Form {
        private readonly bool _isGhostingMode;
        private volatile bool _running = true;
        private int _frame = 0;
        private double _measuredHz = 0;
        private Thread _renderThread;

        public VisualTestForm(bool ghostingMode) {
            _isGhostingMode = ghostingMode;
            Text = ghostingMode ? "ViewSonic VA220 — VA Overdrive / Ghosting Test (ESC to close)" : "ViewSonic VA220 — Frame Skipping Test (ESC to close)";
            BackColor = Color.Black;
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
            DoubleBuffered = true;
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
            FormClosing += (s, e) => { _running = false; };
            Shown += (s, e) => StartLoop();
        }

        private void StartLoop() {
            _renderThread = new Thread(() => {
                var sw = Stopwatch.StartNew();
                long lastTicks = sw.ElapsedTicks;
                int framesInSec = 0;
                double secAccum = 0;
                while (_running && !IsDisposed) {
                    Native.DwmFlush();
                    long now = sw.ElapsedTicks;
                    double dt = (double)(now - lastTicks) / Stopwatch.Frequency;
                    lastTicks = now;
                    framesInSec++;
                    secAccum += dt;
                    if (secAccum >= 0.5) {
                        _measuredHz = framesInSec / secAccum;
                        framesInSec = 0;
                        secAccum = 0;
                    }
                    _frame++;
                    try { BeginInvoke((Action)Invalidate); } catch { break; }
                }
            });
            _renderThread.IsBackground = true;
            _renderThread.Start();
        }

        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            g.Clear(_isGhostingMode ? Color.FromArgb(18, 18, 18) : Color.Black);
            using (var font = new Font("Consolas", 14, FontStyle.Bold))
            using (var bigFont = new Font("Consolas", 20, FontStyle.Bold))
            using (var brush = new SolidBrush(Color.LightGreen)) {
                if (!_isGhostingMode) {
                    g.DrawString(string.Format("FRAME SKIPPING TEST — Measured VBlank: {0:F2} Hz | Take a 1/10s photo with your phone: boxes must be continuous with NO dark gaps! (ESC to exit)", _measuredHz), font, brush, 24, 24);
                    int cols = 6, rows = 4;
                    int cellW = Math.Min(160, (Width - 120) / cols);
                    int cellH = Math.Min(140, (Height - 160) / rows);
                    int startX = (Width - cols * cellW) / 2;
                    int startY = (Height - rows * cellH) / 2 + 20;
                    int activeIdx = _frame % (cols * rows);
                    for (int i = 0; i < cols * rows; i++) {
                        int r = i / cols, c = i % cols;
                        var rect = new Rectangle(startX + c * cellW + 6, startY + r * cellH + 6, cellW - 12, cellH - 12);
                        bool active = (i == activeIdx);
                        using (var fill = new SolidBrush(active ? Color.White : Color.FromArgb(24, 24, 24)))
                            g.FillRectangle(fill, rect);
                        using (var pen = new Pen(Color.FromArgb(70, 70, 70), 2))
                            g.DrawRectangle(pen, rect);
                        using (var tb = new SolidBrush(active ? Color.Black : Color.Gray))
                            g.DrawString((i + 1).ToString(), bigFont, tb, rect.X + 12, rect.Y + 10);
                    }
                } else {
                    g.DrawString(string.Format("VA OVERDRIVE / DARK-SMEAR TEST — Measured: {0:F2} Hz | Tune OSD Response Time (Standard / Advanced / Ultra Fast) for sharpest edges & least dark trail! (ESC to exit)", _measuredHz), font, brush, 24, 24);
                    int speedPx = 12;
                    int x = (_frame * speedPx) % Math.Max(1, Width);
                    // 3 bands: Dark-on-Black (VA stress!), MidGray-on-Dark, White-on-MidGray
                    int bandH = (Height - 120) / 3;
                    Color[] bgs = { Color.FromArgb(12, 12, 12), Color.FromArgb(35, 35, 35), Color.FromArgb(95, 95, 95) };
                    Color[] fgs = { Color.FromArgb(70, 70, 70), Color.FromArgb(180, 180, 180), Color.FromArgb(245, 245, 245) };
                    string[] labels = { "VA Dark-Level Smear (Gray 70 on 12)", "Mid-Contrast Transition (180 on 35)", "Inverse Ghosting / Overshoot Check (245 on 95)" };
                    for (int b = 0; b < 3; b++) {
                        int y = 80 + b * bandH;
                        using (var bg = new SolidBrush(bgs[b])) g.FillRectangle(bg, 0, y, Width, bandH - 8);
                        g.DrawString(labels[b], font, Brushes.Silver, 24, y + 10);
                        for (int k = 0; k < 4; k++) {
                            int bx = (x + k * (Width / 4)) % Width;
                            using (var fg = new SolidBrush(fgs[b])) g.FillRectangle(fg, bx, y + 48, 36, bandH - 72);
                        }
                    }
                }
            }
        }
    }

    public class MainForm : Form {
        private Display _display;
        private uint _dispId, _gpuId, _outId;
        private Label _lblTelemetry;
        private Label _lblDither;
        private NumericUpDown _numHz, _numVTotal;
        private Label _lblCalc;
        private TextBox _txtLog;
        private DdcMonitor _ddc;
        private System.Windows.Forms.Timer _spyTimer;
        private Dictionary<byte, uint> _spySnap = new Dictionary<byte, uint>();
        private Button _btnSpy;

        // Sliders
        private Dictionary<byte, TrackBar> _sliders = new Dictionary<byte, TrackBar>();
        private Dictionary<byte, Label> _sliderVals = new Dictionary<byte, Label>();

        public MainForm() {
            Text = "ViewSonic VA220-FHD Hardware Tuner (NVAPI + DDC/CI)";
            Size = new Size(860, 680);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(24, 24, 28);
            ForeColor = Color.FromArgb(235, 235, 240);
            Font = new Font("Segoe UI", 9.5f);

            _display = Display.GetDisplays()[0];
            _dispId = _display.DisplayDevice.DisplayId;
            _gpuId = (uint)_display.Output.PhysicalGPU.GPUId;
            _outId = (uint)_display.Output.OutputId;
            _ddc = new DdcMonitor();

            BuildUi();
            RefreshTelemetry();
            RefreshDdcValues();
            FormClosing += (s, e) => { if (_spyTimer != null) _spyTimer.Stop(); if (_ddc != null) _ddc.Dispose(); };
        }

        private Button MakeBtn(string text, int x, int y, int w, int h, Color bg) {
            var b = new Button { Text = text, Location = new Point(x, y), Size = new Size(w, h), FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = Color.White, Cursor = Cursors.Hand };
            b.FlatAppearance.BorderColor = Color.FromArgb(70, 75, 85);
            return b;
        }

        private void BuildUi() {
            var tabs = new TabControl { Dock = DockStyle.Fill };

            // === TAB 1: OVERCLOCK & QFT ===
            var tabOc = new TabPage("Refresh Rate & QFT") { BackColor = Color.FromArgb(28, 28, 34), ForeColor = Color.White, Padding = new Padding(12) };
            _lblTelemetry = new Label { Location = new Point(16, 14), Size = new Size(790, 92), Font = new Font("Consolas", 10f), BackColor = Color.FromArgb(18, 18, 22), ForeColor = Color.FromArgb(130, 230, 170), Padding = new Padding(10), BorderStyle = BorderStyle.FixedSingle };
            tabOc.Controls.Add(_lblTelemetry);

            var lblP = new Label { Text = "Safe Presets (10-second auto-revert if your monitor rejects the timing!):", Location = new Point(16, 118), AutoSize = true, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
            tabOc.Controls.Add(lblP);

            var presets = new[] {
                new { Name = "Factory Native 100 Hz (1ms Safe)\n2080x1108 @ 230.5 MHz / 110.8 kHz", Hz = 100.0, VT = 1108, HT = 2080, HFP = 48, C = Color.FromArgb(30, 125, 80) },
                new { Name = "QFT 100 Hz Safe (-0.35ms)\n2080x1150 @ 239.2 MHz / 115.0 kHz", Hz = 100.0, VT = 1150, HT = 2080, HFP = 48, C = Color.FromArgb(30, 95, 110) },
                new { Name = "QFT 100 Hz Medium (-0.60ms)\n2080x1180 @ 245.4 MHz / 118.0 kHz", Hz = 100.0, VT = 1180, HT = 2080, HFP = 48, C = Color.FromArgb(45, 75, 125) },
                new { Name = "QFT 100 Hz High (-0.75ms)\n2080x1200 @ 249.6 MHz / 120.0 kHz", Hz = 100.0, VT = 1200, HT = 2080, HFP = 48, C = Color.FromArgb(45, 75, 125) },
                new { Name = "QFT 100 Hz TightH (-0.75ms)\n2000x1200 @ 240.0 MHz / 120.0 kHz", Hz = 100.0, VT = 1200, HT = 2000, HFP = 8, C = Color.FromArgb(85, 65, 130) },
                new { Name = "Reset to Native 100 Hz\nDelete Custom Modes", Hz = 100.0, VT = 1108, HT = 2080, HFP = 48, C = Color.FromArgb(65, 75, 85) }
            };
            for (int i = 0; i < presets.Length; i++) {
                var pr = presets[i];
                int col = i % 3, row = i / 3;
                var btn = MakeBtn(pr.Name, 16 + col * 266, 148 + row * 68, 254, 58, pr.C);
                btn.Click += (s, e) => TryTimingWithAutoRevert(pr.Hz, pr.VT, pr.HT, pr.HFP);
                tabOc.Controls.Add(btn);
            }

            // Custom manual row
            var grpCustom = new GroupBox { Text = "Custom Timing (1920x1080, CVT-RB2 H-Total=2000, EDID Max=300 MHz)", Location = new Point(16, 294), Size = new Size(790, 92), ForeColor = Color.LightGray };
            grpCustom.Controls.Add(new Label { Text = "Refresh (Hz):", Location = new Point(14, 34), AutoSize = true });
            _numHz = new NumericUpDown { Location = new Point(108, 30), Size = new Size(76, 26), Minimum = 60, Maximum = 110, Value = 110, DecimalPlaces = 0, BackColor = Color.FromArgb(40, 40, 48), ForeColor = Color.White };
            grpCustom.Controls.Add(_numHz);

            grpCustom.Controls.Add(new Label { Text = "V-Total (lines):", Location = new Point(202, 34), AutoSize = true });
            _numVTotal = new NumericUpDown { Location = new Point(304, 30), Size = new Size(86, 26), Minimum = 1100, Maximum = 1600, Value = 1108, BackColor = Color.FromArgb(40, 40, 48), ForeColor = Color.White };
            grpCustom.Controls.Add(_numVTotal);

            _lblCalc = new Label { Location = new Point(404, 34), Size = new Size(235, 44), ForeColor = Color.Gold };
            grpCustom.Controls.Add(_lblCalc);

            var btnTryCustom = MakeBtn("Test Custom\n(10s Auto-Revert)", 646, 22, 132, 54, Color.FromArgb(140, 85, 30));
            btnTryCustom.Click += (s, e) => TryTimingWithAutoRevert((double)_numHz.Value, (int)_numVTotal.Value, 2080, 48);
            grpCustom.Controls.Add(btnTryCustom);

            EventHandler recalc = (s, e) => {
                double hz = (double)_numHz.Value;
                int vt = (int)_numVTotal.Value;
                double pclk = 2000.0 * vt * hz / 1e6;
                double scanMs = (1080.0 / vt) * (1000.0 / hz);
                _lblCalc.Text = string.Format("Pixel Clock: {0:F2} MHz {1}\nScanout: {2:F2} ms", pclk, pclk > 300 ? "(>300 MHz!)" : "(OK)", scanMs);
                _lblCalc.ForeColor = pclk > 300 ? Color.Salmon : Color.LightGreen;
            };
            _numHz.ValueChanged += recalc;
            _numVTotal.ValueChanged += recalc;
            recalc(null, null);
            tabOc.Controls.Add(grpCustom);

            var btnRefresh = MakeBtn("Check 1ms Mode & Telemetry", 16, 400, 195, 36, Color.FromArgb(35, 115, 75));
            btnRefresh.Click += (s, e) => { RefreshTelemetry(); Check1msModeLive(); };
            tabOc.Controls.Add(btnRefresh);

            var btnDelCustom = MakeBtn("Reset Native 100 Hz (1ms Safe)", 220, 400, 238, 36, Color.FromArgb(135, 45, 45));
            btnDelCustom.Click += (s, e) => DeleteCustomModes();
            tabOc.Controls.Add(btnDelCustom);

            var btnSkipTest = MakeBtn("Launch Frame-Skipping Test", 472, 400, 165, 36, Color.FromArgb(40, 95, 130));
            btnSkipTest.Click += (s, e) => { using (var f = new VisualTestForm(false)) f.ShowDialog(this); };
            tabOc.Controls.Add(btnSkipTest);

            var btnGhostTest = MakeBtn("Launch Overdrive Test", 648, 400, 158, 36, Color.FromArgb(85, 65, 125));
            btnGhostTest.Click += (s, e) => { using (var f = new VisualTestForm(true)) f.ShowDialog(this); };
            tabOc.Controls.Add(btnGhostTest);

            _txtLog = new TextBox { Location = new Point(16, 448), Size = new Size(790, 145), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.FromArgb(16, 16, 20), ForeColor = Color.Silver, Font = new Font("Consolas", 9f) };
            tabOc.Controls.Add(_txtLog);
            tabs.TabPages.Add(tabOc);

            // === TAB 2: DDC/CI & OSD SPY + DITHERING ===
            var tabDdc = new TabPage("DDC/CI, OSD Spy & Dithering") { BackColor = Color.FromArgb(28, 28, 34), ForeColor = Color.White, Padding = new Padding(12) };
            var lblDdcHdr = new Label { Text = "Direct ViewSonic VA220-FHD Hardware Controls (HDMI I2C DDC/CI):", Location = new Point(16, 14), AutoSize = true, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
            tabDdc.Controls.Add(lblDdcHdr);

            var controls = new[] {
                new { Code = (byte)0x10, Name = "Brightness (0x10)", Min = 0, Max = 100 },
                new { Code = (byte)0x12, Name = "Contrast (0x12)", Min = 0, Max = 100 },
                new { Code = (byte)0x87, Name = "Sharpness (0x87, 50=neutral)", Min = 0, Max = 100 },
                new { Code = (byte)0x72, Name = "Gamma (0x72, 120=2.20)", Min = 80, Max = 160 },
                new { Code = (byte)0x16, Name = "Red Gain (0x16)", Min = 0, Max = 100 },
                new { Code = (byte)0x18, Name = "Green Gain (0x18)", Min = 0, Max = 100 },
                new { Code = (byte)0x1A, Name = "Blue Gain (0x1A)", Min = 0, Max = 100 }
            };
            for (int i = 0; i < controls.Length; i++) {
                var item = controls[i];
                int y = 48 + i * 44;
                tabDdc.Controls.Add(new Label { Text = item.Name, Location = new Point(16, y + 6), Size = new Size(215, 24) });
                var tb = new TrackBar { Location = new Point(236, y), Size = new Size(420, 36), Minimum = item.Min, Maximum = item.Max, TickFrequency = 10 };
                var lv = new Label { Text = "?", Location = new Point(668, y + 6), Size = new Size(120, 24), Font = new Font("Consolas", 10f), ForeColor = Color.LightGreen };
                byte code = item.Code;
                tb.MouseUp += (s, e) => { _ddc.SetVcp(code, (uint)tb.Value); lv.Text = tb.Value.ToString(); Log(string.Format("DDC Set VCP 0x{0:X2} -> {1}", code, tb.Value)); };
                tb.ValueChanged += (s, e) => { lv.Text = tb.Value.ToString(); };
                tabDdc.Controls.Add(tb);
                tabDdc.Controls.Add(lv);
                _sliders[code] = tb;
                _sliderVals[code] = lv;
            }

            // NVIDIA Dithering panel
            var grpDith = new GroupBox { Text = "NVIDIA GPU HDMI Dithering Control (novideo_srgb NVAPI)", Location = new Point(16, 366), Size = new Size(790, 72), ForeColor = Color.LightGray };
            _lblDither = new Label { Location = new Point(14, 30), Size = new Size(400, 24), Font = new Font("Consolas", 10f), ForeColor = Color.LightGreen };
            var btnDithOff = MakeBtn("Force Disable Dithering", 430, 22, 175, 36, Color.FromArgb(35, 115, 75));
            btnDithOff.Click += (s, e) => { Native.SetDitherDisabled(_gpuId, _outId, true); RefreshTelemetry(); };
            var btnDithAuto = MakeBtn("Reset Auto Dithering", 616, 22, 160, 36, Color.FromArgb(65, 70, 82));
            btnDithAuto.Click += (s, e) => { Native.SetDitherDisabled(_gpuId, _outId, false); RefreshTelemetry(); };
            grpDith.Controls.AddRange(new Control[] { _lblDither, btnDithOff, btnDithAuto });
            tabDdc.Controls.Add(grpDith);

            // OSD VCP Spy
            var grpSpy = new GroupBox { Text = "Live ViewSonic OSD VCP Spy (toggle physical monitor OSD settings to discover hidden Realtek VCP registers!)", Location = new Point(16, 448), Size = new Size(790, 145), ForeColor = Color.LightGray };
            _btnSpy = MakeBtn("Start OSD VCP Spy", 14, 24, 170, 34, Color.FromArgb(45, 85, 130));
            var txtSpy = new TextBox { Location = new Point(14, 64), Size = new Size(762, 70), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.FromArgb(16, 16, 20), ForeColor = Color.Gold, Font = new Font("Consolas", 9f) };
            byte[] watchCodes = { 0x10, 0x12, 0x14, 0x52, 0x72, 0x86, 0x87, 0xE1, 0xE6, 0xE9, 0xEB };
            _spyTimer = new System.Windows.Forms.Timer { Interval = 750 };
            _spyTimer.Tick += (s, e) => {
                foreach (byte c in watchCodes) {
                    uint cur, max;
                    if (_ddc.TryGetVcp(c, out cur, out max)) {
                        if (_spySnap.ContainsKey(c) && _spySnap[c] != cur) {
                            txtSpy.AppendText(string.Format("[{0:HH:mm:ss}] VCP 0x{1:X2} CHANGED: {2} -> {3} (max={4})\r\n", DateTime.Now, c, _spySnap[c], cur, max));
                        }
                        _spySnap[c] = cur;
                    }
                }
            };
            _btnSpy.Click += (s, e) => {
                if (_spyTimer.Enabled) {
                    _spyTimer.Stop();
                    _btnSpy.Text = "Start OSD VCP Spy";
                } else {
                    _spySnap.Clear();
                    foreach (byte c in watchCodes) { uint cur, max; if (_ddc.TryGetVcp(c, out cur, out max)) _spySnap[c] = cur; }
                    txtSpy.AppendText("Spy active — toggle Response Time, ViewMode, or FreeSync in your monitor's physical OSD...\r\n");
                    _spyTimer.Start();
                    _btnSpy.Text = "Stop OSD VCP Spy";
                }
            };
            grpSpy.Controls.AddRange(new Control[] { _btnSpy, txtSpy });
            tabDdc.Controls.Add(grpSpy);
            tabs.TabPages.Add(tabDdc);

            Controls.Add(tabs);
        }

        private void Log(string msg) {
            if (_txtLog != null) _txtLog.AppendText(string.Format("[{0:HH:mm:ss}] {1}\r\n", DateTime.Now, msg));
        }

        private void RefreshTelemetry() {
            try {
                _display = Display.GetDisplays()[0];
                var t = _display.DisplayDevice.CurrentTiming;
                double pclkMHz = t.PixelClockIn10KHertz / 100.0;
                double exactHz = (pclkMHz * 1e6) / ((double)t.HorizontalTotal * t.VerticalTotal);
                double hFreqKHz = (pclkMHz * 1000.0) / t.HorizontalTotal;
                double frameMs = 1000.0 / exactHz;
                double scanMs = ((double)t.VerticalVisible / t.VerticalTotal) * frameMs;
                double vblankMs = frameMs - scanMs;
                int dState;
                string dStr = Native.GetDitherStatus(_dispId, out dState);
                bool specOk = (exactHz >= 99.5);
                _lblTelemetry.Text = string.Format(
                    "Monitor: {0} (HDMI) | Mode: {1}x{2} @ {3:F3} Hz ({4:F2} ms/frame) | 1ms Gate: {15}\n" +
                    "Timing : H={5}xV={8} | PClk: {11:F2}/300 MHz | H-Freq: {14:F2} kHz\n" +
                    "Latency: Scanout={12:F2}ms | VBlank={13:F2}ms | NVIDIA Dithering: {16}",
                    _ddc.Description, t.HorizontalVisible, t.VerticalVisible, exactHz, frameMs,
                    t.HorizontalTotal, t.HorizontalFrontPorch, t.HorizontalSyncWidth,
                    t.VerticalTotal, t.VerticalFrontPorch, t.VerticalSyncWidth, pclkMHz, scanMs, vblankMs,
                    hFreqKHz, specOk ? "ELIGIBLE (>=100 Hz)" : "BLOCKED (<100 Hz!)", dStr);
                if (_lblDither != null) _lblDither.Text = "Current NVIDIA Dithering: " + dStr;
            } catch (Exception ex) {
                Log("Telemetry error: " + ex.Message);
            }
        }

        private void Check1msModeLive() {
            try {
                uint br, brm, dcr, dcrm, ctp, ctpm;
                _ddc.TryGetVcp(0xE1, out dcr, out dcrm);
                _ddc.TryGetVcp(0x14, out ctp, out ctpm);
                if (_ddc.TryGetVcp(0x10, out br, out brm)) {
                    uint probe = (br > 0) ? br - 1 : br + 1;
                    _ddc.SetVcp(0x10, probe);
                    Thread.Sleep(180);
                    uint br2, m2;
                    _ddc.TryGetVcp(0x10, out br2, out m2);
                    bool locked = (br2 == br);
                    if (!locked) { _ddc.SetVcp(0x10, br); Thread.Sleep(120); }
                    Log(string.Format("1ms Mode Probe: {0} | Brightness(0x10)={1} | AdvancedDCR(0xE1)={2} ({3}) | ColorPreset(0x14)={4} ({5})",
                        locked ? "ACTIVE (DDC Brightness Locked)" : "OFF (DDC Brightness Unlocked)",
                        br, dcr, dcr == 0 ? "OK-Off" : "CONFLICT!", ctp, ctp == 1 ? "CONFLICT-sRGB!" : "OK"));
                }
            } catch (Exception ex) {
                Log("1ms probe error: " + ex.Message);
            }
        }

        private void RefreshDdcValues() {
            foreach (var kv in _sliders) {
                uint cur, max;
                if (_ddc.TryGetVcp(kv.Key, out cur, out max)) {
                    int v = (int)Math.Max(kv.Value.Minimum, Math.Min(kv.Value.Maximum, (int)cur));
                    kv.Value.Value = v;
                    _sliderVals[kv.Key].Text = cur + " / " + max;
                }
            }
        }

        private void TryTimingWithAutoRevert(double hz, int vTotal, int hTotal, int hFP) {
            double pclk = (double)hTotal * vTotal * hz / 1e6;
            Log(string.Format("Trying 1920x1080 @ {0:F2} Hz ({1}x{2}, {3:F2} MHz)...", hz, hTotal, vTotal, pclk));
            try {
                var timing = new Timing(
                    1920, 1080, 0, 0,
                    (ushort)hFP, 3, 32, 5,
                    (ushort)hTotal, (ushort)vTotal,
                    TimingHorizontalSyncPolarity.Positive,
                    TimingVerticalSyncPolarity.Negative,
                    TimingScanMode.Progressive,
                    hz, 0
                );
                var cd = new CustomDisplay(1920, 1080, 32, ColorFormat.A8R8G8B8, 1.0f, 1.0f, timing, false);
                var dict = new Dictionary<uint, CustomDisplay> { { _dispId, cd } };
                DisplayApi.TryCustomDisplay(dict);

                // Strict 10-second auto-revert confirmation dialog
                bool keep = false;
                using (var dlg = new Form { Text = "Confirm Display Timing", Size = new Size(430, 170), StartPosition = FormStartPosition.CenterScreen, TopMost = true, BackColor = Color.FromArgb(30, 30, 36), ForeColor = Color.White, FormBorderStyle = FormBorderStyle.FixedDialog, ControlBox = false }) {
                    int left = 10;
                    var lbl = new Label { Text = string.Format("Testing 1920x1080 @ {0:F2} Hz ({1:F2} MHz).\nDo you see a clean image? Auto-reverting in {2}s...", hz, pclk, left), Location = new Point(18, 18), Size = new Size(385, 54), Font = new Font("Segoe UI", 10f) };
                    var bKeep = MakeBtn("Keep & Save Permanently", 24, 84, 185, 38, Color.FromArgb(35, 130, 75));
                    var bRev = MakeBtn("Revert Now", 224, 84, 165, 38, Color.FromArgb(145, 50, 50));
                    var tmr = new System.Windows.Forms.Timer { Interval = 1000 };
                    tmr.Tick += (s, e) => {
                        left--;
                        lbl.Text = string.Format("Testing 1920x1080 @ {0:F2} Hz ({1:F2} MHz).\nDo you see a clean image? Auto-reverting in {2}s...", hz, pclk, left);
                        if (left <= 0) { tmr.Stop(); keep = false; dlg.Close(); }
                    };
                    bKeep.Click += (s, e) => { tmr.Stop(); keep = true; dlg.Close(); };
                    bRev.Click += (s, e) => { tmr.Stop(); keep = false; dlg.Close(); };
                    dlg.Controls.AddRange(new Control[] { lbl, bKeep, bRev });
                    tmr.Start();
                    dlg.ShowDialog(this);
                }

                if (keep) {
                    DisplayApi.SaveCustomDisplay(new[] { _dispId }, true, true);
                    Log(string.Format("SAVED 1920x1080 @ {0:F2} Hz (V-Total={1})! Now click 'Launch Frame-Skipping Test' to confirm zero dropped frames.", hz, vTotal));
                } else {
                    DisplayApi.RevertCustomDisplayTrial(new[] { _dispId });
                    Log("Reverted timing cleanly back to previous mode.");
                }
                RefreshTelemetry();
            } catch (Exception ex) {
                try { DisplayApi.RevertCustomDisplayTrial(new[] { _dispId }); } catch {}
                Log("Timing rejected by driver/monitor: " + ex.Message);
            }
        }

        private void DeleteCustomModes() {
            try {
                Native.SwitchHz(60);
                Thread.Sleep(600);
                var list = DisplayApi.EnumCustomDisplays(_dispId).ToList();
                foreach (var c in list) DisplayApi.DeleteCustomDisplay(new[] { _dispId }, c);
                Thread.Sleep(400);
                Native.SwitchHz(100);
                Log("Deleted " + list.Count + " saved custom display mode(s) and restored native 100 Hz.");
                RefreshTelemetry();
            } catch (Exception ex) {
                Log("Delete custom modes note: " + ex.Message);
            }
        }

        [STAThread]
        static void Main(string[] args) {
            if (args.Length > 0 && args[0] == "--skip-test") {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new VisualTestForm(false));
                return;
            }
            if (args.Length > 0 && args[0] == "--diag") {
                var d = Display.GetDisplays()[0];
                var t = d.DisplayDevice.CurrentTiming;
                int st;
                string ds = Native.GetDitherStatus(d.DisplayDevice.DisplayId, out st);
                Thread.Sleep(150);
                using (var ddc = new DdcMonitor()) {
                    uint br, brm;
                    bool ok = ddc.TryGetVcp(0x10, out br, out brm);
                    int err = Marshal.GetLastWin32Error();
                    Console.WriteLine(string.Format("DIAG OK | Monitor={0} | {1}x{2} ({3}x{4}) @ {5:F2} MHz | Dither={6} | DDC Brightness={7}/{8} (ok={9}, err={10})",
                        ddc.Description, t.HorizontalVisible, t.VerticalVisible, t.HorizontalTotal, t.VerticalTotal, t.PixelClockIn10KHertz / 100.0, ds, br, brm, ok, err));
                }
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
