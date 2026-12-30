using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Numerics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
public class MfcDashboard : Form {
    public delegate IntPtr AdlMalloc(int size);
    public static IntPtr Malloc(int size) { return Marshal.AllocHGlobal(size); }
    public static AdlMalloc AdlCb = new AdlMalloc(Malloc);
    [DllImport("atiadlxx.dll")] public static extern int ADL2_Main_Control_Create(AdlMalloc cb, int enumConnected, out IntPtr ctx);
    [DllImport("atiadlxx.dll")] public static extern int ADL2_New_QueryPMLogData_Get(IntPtr ctx, int idx, IntPtr dataOut);
    [DllImport("atiadlxx.dll")] public static extern int ADL2_Main_Control_Destroy(IntPtr ctx);
    [DllImport("kernel32.dll")] public static extern bool SetProcessWorkingSetSize(IntPtr p, int min, int max);
    void SetCpu(int x){try{Process.Start(new ProcessStartInfo("cmd.exe","/c powercfg /setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMAX "+x+" && powercfg /setactive SCHEME_CURRENT"){CreateNoWindow=true,UseShellExecute=false});}catch{}}
    void TrimMem(){try{GC.Collect();SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle,-1,-1);}catch{}}
    Label lblHash, lblGpuSub, lblBlock, lblNodeSub, lblDiff, lblEst, lblWon, lblMfc, lblWd, lblUp;
    Label gpuBox, nodeBox;
    PictureBox chartBox;
    Image freemanImg = null;
    NotifyIcon trayIcon;
    DateTime startTime = DateTime.Now;
    Button btnGame = null, btnDay = null, btnNight = null, btnWd = null;
    string activeMode = File.Exists(@"C:\mfcoin-gpu\game_mode.flag") ? "game" : "night";
    void UpdateModeButtons() {
        if (btnGame == null || btnDay == null || btnNight == null) return;
        btnGame.BackColor  = (activeMode == "game")  ? Color.FromArgb(180, 110, 20) : Color.FromArgb(30, 41, 59);
        btnDay.BackColor   = (activeMode == "day")   ? Color.FromArgb(22, 135, 80)  : Color.FromArgb(30, 41, 59);
        btnNight.BackColor = (activeMode == "night") ? Color.FromArgb(45, 95, 195)  : Color.FromArgb(30, 41, 59);
        btnGame.Text  = (activeMode == "game")  ? "● Игры"         : "🎮 Игры";
        btnDay.Text   = (activeMode == "day")   ? "● День (Плавный)" : "☀ День (Плавный)";
        btnNight.Text = (activeMode == "night") ? "● Ночь (Макс GPU)": "🌙 Ночь (Макс GPU)";
    }
    DateTime nodeBootTime = DateTime.MinValue;
    double[] hist = new double[60];
    List<string> gpuLines = new List<string>();
    double liveSpeed = 0.0;
    Process gpuProc = null;
    string rpc = "http://" + "127.0.0.1:9944";
    string pauseFlag = @"C:\mfcoin-gpu\game_mode.flag";
    string wdFlag = @"C:\mfcoin-gpu\watchdog_on.flag";
    string blocksLog = @"C:\mfcoin-gpu\blocks.log";
    string wdStatus = "Watchdog инициализирован";
    int tickCount = 0, lastAccepted = -1, vpnFails = 0, nodeDownTicks = 0, gpuZeroTicks = 0; DateTime lastBlockTime = DateTime.Now; double lastBal = -1, sumHash = 0; int cntHash = 0;
    public MfcDashboard() {
        var wa = Screen.PrimaryScreen.WorkingArea;
        int W = wa.Width, H = wa.Height, pad = 24, gap = 16;
        CheckForIllegalCrossThreadCalls = false; this.Text = "MFCoin 2.0 · Solo Mining Command Center";
        this.WindowState = FormWindowState.Maximized;
        this.Size = new Size(W, H);
        this.BackColor = Color.FromArgb(13, 17, 23);
        this.ForeColor = Color.FromArgb(230, 237, 243);
        this.Font = new Font("Segoe UI", 10F);
        this.FormClosing += (s, e) => { if (trayIcon != null) trayIcon.Visible = false; StopGpu(); };
        try { var f = Directory.GetFiles(@"C:\mfcoin-gpu", "freeman.*"); if (f.Length > 0) using (var fs = new FileStream(f[0], FileMode.Open, FileAccess.Read)) freemanImg = Image.FromStream(fs); } catch {}
        trayIcon = new NotifyIcon { Icon = SystemIcons.Shield, Text = "MFCoin 2.0 Miner", Visible = true };
        trayIcon.DoubleClick += (s, e) => { this.Show(); this.WindowState = FormWindowState.Maximized; this.Activate(); };
        var menu = new ContextMenuStrip();
        menu.Items.Add("Развернуть дашборд", null, (s, e) => { this.Show(); this.WindowState = FormWindowState.Maximized; });
        menu.Items.Add("Очистить кэш RAM ноды", null, (s, e) => { RunWsl("sync; echo 1 | sudo tee /proc/sys/vm/drop_caches >/dev/null 2>&1 || true"); TrimMem(); }); menu.Items.Add("Выход (Остановить майнер)", null, (s, e) => this.Close());
        trayIcon.ContextMenuStrip = menu;
        if (!File.Exists(wdFlag)) File.WriteAllText(wdFlag, "1");
        var title = new Label { Text = "MFCOIN 2.0 · SOLO MINING COMMAND CENTER", Font = new Font("Segoe UI", 18F, FontStyle.Bold), ForeColor = Color.FromArgb(0, 245, 160), Location = new Point(pad, 18), AutoSize = true };
        var sub = new Label { Text = "AMD Radeon RX 5700 XT (AMD 4G Precalc + bitselect) · All-in-One Control Panel", ForeColor = Color.Gray, Location = new Point(pad + 2, 52), AutoSize = true };
        lblUp = new Label { Text = "UPTIME: 00:00:00", Font = new Font("Segoe UI", 10F, FontStyle.Bold), ForeColor = Color.FromArgb(0, 217, 245), Location = new Point(W - 430, 27), AutoSize = true };
        lblWd = new Label { Text = "WATCHDOG 24/7: ВКЛ", Font = new Font("Segoe UI", 11F, FontStyle.Bold), ForeColor = Color.FromArgb(0, 245, 160), Location = new Point(W - 235, 26), AutoSize = true };
        UpdateModeButtons();
        this.Controls.AddRange(new Control[] { title, sub, lblUp, lblWd });
        int cardW = (W - pad * 2 - gap * 3) / 4;
        lblHash = MakeCard(pad, 92, cardW, "ХЕШРЕЙТ & ДАТЧИКИ GPU", "0.00 GH/s", Color.FromArgb(0, 245, 160), out lblGpuSub);
        lblBlock = MakeCard(pad + (cardW + gap), 92, cardW, "НОДА & СЕТЬ (WSL2)", "#---", Color.FromArgb(0, 217, 245), out lblNodeSub);
        lblDiff = MakeCard(pad + (cardW + gap) * 2, 92, cardW, "СЛОЖНОСТЬ СЕТИ", "-- TH", Color.White, out lblEst);
        lblWon = MakeCard(pad + (cardW + gap) * 3, 92, cardW, "УЛОВ (ПОДТВЕРЖДЕНО)", "0 блоков", Color.FromArgb(245, 158, 11), out lblMfc);
        lblDiff.Cursor = Cursors.Hand; lblEst.Cursor = Cursors.Hand; EventHandler openRace = (s, e) => { try { Process.Start("https://mf.life"); } catch {} }; lblDiff.Click += openRace; lblEst.Click += openRace;
        lblWon.Cursor = Cursors.Hand; lblMfc.Cursor = Cursors.Hand;
        EventHandler openExp = (s, e) => { try { Process.Start("https://mf.life/mainnet-explorer"); } catch {} };
        lblWon.Click += openExp; lblMfc.Click += openExp;
        int btnW = (W - pad * 2 - gap * 6) / 7, btnY = 228;
        AddBtn("▶ Запустить", pad, btnY, btnW, Color.FromArgb(5, 150, 105), (s, e) => RunCmd("start"));
        AddBtn("■ Стоп", pad + (btnW + gap), btnY, btnW, Color.FromArgb(153, 27, 27), (s, e) => RunCmd("stop"));
        AddBtn("🎮 Игры", pad + (btnW + gap) * 2, btnY, btnW, Color.FromArgb(30, 41, 59), (s, e) => RunCmd("game"));
        AddBtn("☀ День (Плавный)", pad + (btnW + gap) * 3, btnY, btnW, Color.FromArgb(30, 41, 59), (s, e) => RunCmd("day"));
        AddBtn("🌙 Ночь (Макс GPU)", pad + (btnW + gap) * 4, btnY, btnW, Color.FromArgb(30, 41, 59), (s, e) => RunCmd("night"));
        AddBtn("🛡 Watchdog", pad + (btnW + gap) * 5, btnY, btnW, Color.FromArgb(30, 41, 59), (s, e) => {
            if (File.Exists(wdFlag)) File.Delete(wdFlag); else File.WriteAllText(wdFlag, "1");
            System.Threading.ThreadPool.QueueUserWorkItem(_ => RefreshDataAsync());
        });
        AddBtn("🗕 В трей", pad + (btnW + gap) * 6, btnY, btnW, Color.FromArgb(30, 41, 59), (s, e) => {
            this.Hide(); TrimMem();
            trayIcon.ShowBalloonTip(2500, "MFCoin 2.0 Miner", "Ферма работает в трее. Двойной клик по иконке развернёт окно.", ToolTipIcon.Info);
        });
        int topP = 290, panH = H - topP - pad - 35;
        int colW = (W - pad * 2 - gap * 2) / 3;
        var l1 = new Label { Text = "ЖИВОЙ ГРАФИК ХЕШРЕЙТА (GH/s)", Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Color.Gray, Location = new Point(pad, topP), AutoSize = true };
        chartBox = new PictureBox { Location = new Point(pad, topP + 24), Size = new Size(colW, panH), BackColor = Color.Transparent };
        chartBox.Paint += DrawChart;
        var l2 = new Label { Text = "КОНСОЛЬ GPU-МАЙНЕРА & НАХОДКИ", Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Color.Gray, Location = new Point(pad + colW + gap, topP), AutoSize = true };
        gpuBox = new Label { Location = new Point(pad + colW + gap, topP + 24), Size = new Size(colW, panH), BackColor = Color.FromArgb(110, 13, 17, 23), ForeColor = Color.FromArgb(0, 245, 160), BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 9.5F), Padding = new Padding(6) };
        var l3 = new Label { Text = "ЛОГИ НОДЫ (WSL2) & WATCHDOG", Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Color.Gray, Location = new Point(pad + (colW + gap) * 2, topP), AutoSize = true };
        nodeBox = new Label { Location = new Point(pad + (colW + gap) * 2, topP + 24), Size = new Size(colW, panH), BackColor = Color.FromArgb(110, 13, 17, 23), ForeColor = Color.FromArgb(201, 209, 217), BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 9.5F), Padding = new Padding(6) };
        UpdateModeButtons();
                this.DoubleBuffered = true;
        this.Paint += (s, e) => {
            if (freemanImg == null) return;
            try {
                int y0 = 314, h0 = this.ClientSize.Height - y0 - 24;
                var cm = new ColorMatrix { Matrix33 = 0.28f };
                using (var ia = new ImageAttributes()) { ia.SetColorMatrix(cm); e.Graphics.DrawImage(freemanImg, new Rectangle(24, y0, this.ClientSize.Width - 48, h0), 0, 0, freemanImg.Width, freemanImg.Height, GraphicsUnit.Pixel, ia); }
            } catch {}
        };
        this.Controls.AddRange(new Control[] { l1, chartBox, l2, gpuBox, l3, nodeBox });
                try {
            var p = Process.Start(new ProcessStartInfo("wsl.exe", "-d Ubuntu -u YOUR_WSL_USER -e hostname -I") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true });
            string wip = p.StandardOutput.ReadToEnd().Trim().Split(' ')[0];
            if (!string.IsNullOrEmpty(wip)) {
                Process.Start(new ProcessStartInfo("netsh.exe", "interface portproxy delete v4tov4 listenport=30333 listenaddress=0.0.0.0") { CreateNoWindow = true, UseShellExecute = false }).WaitForExit(2000);
                Process.Start(new ProcessStartInfo("netsh.exe", "interface portproxy add v4tov4 listenport=30333 listenaddress=0.0.0.0 connectport=30333 connectaddress=" + wip) { CreateNoWindow = true, UseShellExecute = false }).WaitForExit(2000);
            }
        } catch {}
        if (!File.Exists(pauseFlag)) StartGpu();
        var timer = new Timer { Interval = 2500 };
        bool busy = false; timer.Tick += (s, e) => { if (!busy) { busy = true; System.Threading.ThreadPool.QueueUserWorkItem(_ => { try { RefreshDataAsync(); } finally { busy = false; } }); } };
        timer.Start();
                System.Threading.ThreadPool.QueueUserWorkItem(_ => RefreshDataAsync());
    }
    Label MakeCard(int x, int y, int w, string title, string val, Color c, out Label subLbl) {
        var p = new Panel { Location = new Point(x, y), Size = new Size(w, 118), BackColor = Color.FromArgb(22, 27, 34) };
        var lt = new Label { Text = title, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Color.Gray, Location = new Point(16, 14), AutoSize = true };
        var lv = new Label { Text = val, Font = new Font("Segoe UI", 20F, FontStyle.Bold), ForeColor = c, Location = new Point(14, 40), AutoSize = true };
        subLbl = new Label { Text = "...", Font = new Font("Segoe UI", 9F), ForeColor = Color.Silver, Location = new Point(16, 84), AutoSize = true };
        p.Controls.AddRange(new Control[] { lt, lv, subLbl });
        this.Controls.Add(p);
        return lv;
    }
    void AddBtn(string text, int x, int y, int w, Color bg, EventHandler onClick) {
        var b = new Button { Text = text, Location = new Point(x, y), Size = new Size(w, 42), BackColor = bg, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 10F, FontStyle.Bold), Cursor = Cursors.Hand };
        b.FlatAppearance.BorderSize = 0; b.Click += onClick; if (text.Contains("Игры")) btnGame = b; if (text.Contains("День")) btnDay = b; if (text.Contains("Ночь")) { btnNight = b; UpdateModeButtons(); } if (text.Contains("Watchdog")) btnWd = b; this.Controls.Add(b);
    }
    void DrawChart(object sender, PaintEventArgs e) {
                var g = e.Graphics; int cw = chartBox.Width, ch = chartBox.Height;
        if (false && freemanImg != null) {
            try {
                float sc = Math.Min((cw * 0.72f) / freemanImg.Width, (ch * 0.72f) / freemanImg.Height);
                int iw = (int)(freemanImg.Width * sc), ih = (int)(freemanImg.Height * sc);
                var cm = new ColorMatrix { Matrix33 = 0.38f };
                using (var ia = new ImageAttributes()) { ia.SetColorMatrix(cm); g.DrawImage(freemanImg, new Rectangle((cw - iw) / 2, (ch - ih) / 2, iw, ih), 0, 0, freemanImg.Width, freemanImg.Height, GraphicsUnit.Pixel, ia); }
            } catch {}
        }
        using (var penGrid = new Pen(Color.FromArgb(35, 42, 54), 1)) { for (int y = 40; y < ch; y += 60) g.DrawLine(penGrid, 0, y, cw, y); }
        using (var penLine = new Pen(Color.FromArgb(0, 245, 160), 2.5F)) {
            for (int i = 1; i < hist.Length; i++) {
                float x1 = (i - 1) * ((float)cw / (hist.Length - 1)), x2 = i * ((float)cw / (hist.Length - 1));
                float y1 = (ch - 20f) - (float)(Math.Min(hist[i - 1], 4.5) / 4.5) * (ch - 40f);
                float y2 = (ch - 20f) - (float)(Math.Min(hist[i], 4.5) / 4.5) * (ch - 40f);
                g.DrawLine(penLine, x1, y1, x2, y2);
            }
        }
    }
    PerformanceCounter cpuCnt = new PerformanceCounter("Processor", "% Processor Time", "_Total");
    int ReadCpuLoad() { try { return (int)Math.Round(cpuCnt.NextValue()); } catch { return 0; } }
    int[] ReadGpuSensors() {
        int[] res = new int[5];
        IntPtr ctx = IntPtr.Zero, buf = IntPtr.Zero;
        try {
            if (ADL2_Main_Control_Create(AdlCb, 1, out ctx) == 0) {
                buf = Marshal.AllocHGlobal(4096);
                for (int b = 0; b < 4096; b += 4) Marshal.WriteInt32(buf, b, 0);
                if (ADL2_New_QueryPMLogData_Get(ctx, 0, buf) == 0) {
                    res[0] = Marshal.ReadInt32(buf, 4 + 9 * 8 + 4);
                    res[1] = Marshal.ReadInt32(buf, 4 + 27 * 8 + 4);
                    res[2] = Marshal.ReadInt32(buf, 4 + 14 * 8 + 4);
                    res[3] = Marshal.ReadInt32(buf, 4 + 19 * 8 + 4);
                }
            }
        } catch {}
        finally { if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf); if (ctx != IntPtr.Zero) try { ADL2_Main_Control_Destroy(ctx); } catch {} }
        return res;
    }
    void SendTelegram(string msg) {
        System.Threading.ThreadPool.QueueUserWorkItem(_ => {
            try {
                string tf = @"C:\mfcoin-gpu\tg.txt";
                if (!File.Exists(tf)) return;
                var p = File.ReadAllText(tf).Trim().Split(':');
                if (p.Length < 3) return;
                string url = "https://api.telegram.org/bot" + p[0] + ":" + p[1] + "/sendMessage?chat_id=" + p[2] + "&text=" + Uri.EscapeDataString(msg);
                Process.Start(new ProcessStartInfo("curl.exe", "-s -m 6 --socks5-hostname 127.0.0.1:10808 \"" + url + "\"") { CreateNoWindow = true, UseShellExecute = false });
            } catch {}
        });
    }
    bool IsGpuRunning() {
        if (gpuProc != null && !gpuProc.HasExited) return true;
        foreach (var p in Process.GetProcesses()) { try { if (p.ProcessName.ToLower().Contains("mfcoin-miner")) return true; } catch {} }
        return false;
    }
    void StartGpu() {
        if (IsGpuRunning()) return;
        var psi = new ProcessStartInfo(@"C:\mfcoin-gpu\mfcoin-miner-mid.exe") {
            Arguments = (activeMode == "day" ? "256" : "512"), WorkingDirectory = @"C:\mfcoin-gpu", UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        gpuProc = new Process { StartInfo = psi };
        gpuProc.OutputDataReceived += (s, e) => {
            if (string.IsNullOrEmpty(e.Data)) return;
            var m = Regex.Match(e.Data, @"Speed:\s*([0-9.]+)\s*GH/s");
            if (m.Success) double.TryParse(m.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out liveSpeed);
            lock (gpuLines) { gpuLines.Add(e.Data); if (gpuLines.Count > 16) gpuLines.RemoveAt(0); }
        };
        gpuProc.Start(); try { gpuProc.PriorityClass = ProcessPriorityClass.AboveNormal; } catch {} gpuProc.BeginOutputReadLine();
    }
    void StopGpu() {
        liveSpeed = 0.0;
        try { if (gpuProc != null && !gpuProc.HasExited) gpuProc.Kill(); } catch {}
        foreach (var p in Process.GetProcesses()) { try { if (p.ProcessName.ToLower().Contains("mfcoin-miner")) p.Kill(); } catch {} }
    }
    void RunWsl(string cmd) { Process.Start(new ProcessStartInfo("wsl.exe", "-d Ubuntu -u YOUR_WSL_USER -e bash -lc \"" + cmd + "\"") { CreateNoWindow = true, UseShellExecute = false }); }
    void RunCmd(string cmd) {
        try {
            if (cmd == "game" || cmd == "day" || cmd == "night") { activeMode = cmd; UpdateModeButtons(); }
            if (cmd == "stop") { activeMode = "none"; UpdateModeButtons(); }
            if (cmd == "start" && activeMode == "none") { activeMode = "night"; UpdateModeButtons(); }
            if (cmd == "start") {
                if (File.Exists(pauseFlag)) File.Delete(pauseFlag);
                nodeBootTime = DateTime.Now;
                System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                    try {
                        RunWsl("pkill -f '[s]tart.sh' 2>/dev/null; rm -f ~/mfcoin-2/mfcoin-miner-data/chains/*/db/full/LOCK; cd ~/mfcoin-2 && ./start_bg.sh; sleep 2");
                        System.Threading.Thread.Sleep(2000);
                        var p = Process.Start(new ProcessStartInfo("wsl.exe", "-d Ubuntu -u YOUR_WSL_USER -e hostname -I") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true });
                        string wip = p.StandardOutput.ReadToEnd().Trim().Split(' ')[0];
                        if (!string.IsNullOrEmpty(wip)) {
                            Process.Start(new ProcessStartInfo("netsh.exe", "interface portproxy delete v4tov4 listenport=30333 listenaddress=0.0.0.0") { CreateNoWindow = true, UseShellExecute = false }).WaitForExit(2000);
                            Process.Start(new ProcessStartInfo("netsh.exe", "interface portproxy add v4tov4 listenport=30333 listenaddress=0.0.0.0 connectport=30333 connectaddress=" + wip) { CreateNoWindow = true, UseShellExecute = false }).WaitForExit(2000);
                        }
                    } catch {}
                });
                StartGpu();
                wdStatus = "[" + DateTime.Now.ToString("HH:mm:ss") + "] [▶] Старт фермы (" + (activeMode == "night" ? "Ночь 4x" : "День 2x") + ")";
            }
            if (cmd == "stop") {
                File.WriteAllText(pauseFlag, "1");
                StopGpu();
                System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                    try {
                        var p = Process.Start(new ProcessStartInfo("wsl.exe", "-d Ubuntu -e bash -lc \"pkill -f '[s]tart.sh' 2>/dev/null; pkill -INT -f '[s]olochain-template-node' 2>/dev/null; sleep 2\"") { CreateNoWindow = true, UseShellExecute = false });
                        p.WaitForExit(4000);
                        Process.Start(new ProcessStartInfo("wsl.exe", "--shutdown") { CreateNoWindow = true, UseShellExecute = false }).WaitForExit(5000);
                    } catch {}
                });
                wdStatus = "[" + DateTime.Now.ToString("HH:mm:ss") + "] [■] Полная остановка фермы";
            }
            if (cmd == "game") {
                File.WriteAllText(pauseFlag, "1");
                StopGpu();
                wdStatus = "[" + DateTime.Now.ToString("HH:mm:ss") + "] [🎮] Режим ИГРЫ включён (GPU на паузе)";
            }
            if (cmd == "day") {
                if (File.Exists(pauseFlag)) File.Delete(pauseFlag);
                StartGpu();
                wdStatus = "[" + DateTime.Now.ToString("HH:mm:ss") + "] [☀] Режим: ДЕНЬ (GPU Активен)";
            }
            if (cmd == "night") {
                if (File.Exists(pauseFlag)) File.Delete(pauseFlag);
                StartGpu();
                wdStatus = "[" + DateTime.Now.ToString("HH:mm:ss") + "] [🌙] Режим: НОЧЬ (GPU Активен)";
            }
        } catch {}
    }

    string RpcParams(string method, string pJson) {
        using (var wc = new WebClient()) { wc.Headers[HttpRequestHeader.ContentType] = "application/json"; return wc.UploadString(rpc, "{\"id\":1,\"jsonrpc\":\"2.0\",\"method\":\"" + method + "\",\"params\":" + pJson + "}"); }
    }

    double ReadOnchainBalance() {
        try {
            string key = "YOUR_SYSTEM_ACCOUNT_STORAGE_KEY";
            string r = RpcParams("state_getStorage", "[\"" + key + "\"]");
            var m = Regex.Match(r, "\"result\":\"0x([0-9a-fA-F]{64,})\"");
            if (m.Success) {
                string hex = m.Groups[1].Value;
                byte[] b = new byte[16];
                for (int i = 0; i < 16; i++) b[i] = Convert.ToByte(hex.Substring(32 + i * 2, 2), 16);
                Array.Reverse(b);
                BigInteger free = BigInteger.Parse("0" + BitConverter.ToString(b).Replace("-", ""), NumberStyles.AllowHexSpecifier);
                return (double)free / 1e12;
            }
        } catch {}
        return -1;
    }

    string Rpc(string method) {
        using (var wc = new WebClient()) { wc.Headers[HttpRequestHeader.ContentType] = "application/json"; return wc.UploadString(rpc, "{\"id\":1,\"jsonrpc\":\"2.0\",\"method\":\"" + method + "\",\"params\":[]}"); }
    }
    bool CheckVpn() {
        try {
            var psi = new ProcessStartInfo("curl.exe", "-s -o NUL -w \"%{http_code}\" --socks5-hostname 127.0.0.1:10808 --max-time 2 https://mf.life") {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true
            };
            using (var p = Process.Start(psi)) { string code = p.StandardOutput.ReadToEnd().Trim(); p.WaitForExit(5000); return code == "200"; }
        } catch { return false; }
    }
    bool RestartHapp() {
        string hpFile = @"C:\mfcoin-gpu\happ_path.txt";
        if (!File.Exists(hpFile)) return false;
        string hp = File.ReadAllText(hpFile).Trim();
        if (!File.Exists(hp)) return false;
        string pname = Path.GetFileNameWithoutExtension(hp);
        foreach (var p in Process.GetProcessesByName(pname)) try { p.Kill(); } catch {}
        System.Threading.Thread.Sleep(2000);
        Process.Start(new ProcessStartInfo(hp) { WorkingDirectory = Path.GetDirectoryName(hp) });
        return true;
    }
    void RefreshDataAsync() {
        var up = DateTime.Now - startTime;
        lblUp.Text = "UPTIME: " + ((int)up.TotalHours).ToString("D2") + ":" + up.Minutes.ToString("D2") + ":" + up.Seconds.ToString("D2");
        bool gpu = IsGpuRunning();
        var sens = ReadGpuSensors();
        double sp = gpu ? (liveSpeed > 0 ? liveSpeed : 3.97) : 0.0;
        if (sp > 0.5) { sumHash += sp; cntHash++; } double avgH = cntHash > 0 ? (sumHash / cntHash) : sp; double eff = (sens[3] > 10 && sp > 0.5) ? (sp * 1000.0 / sens[3]) : 0;         if (!File.Exists(pauseFlag) && activeMode != "stop" && activeMode != "none") {
            if (!IsGpuRunning() || sp < 0.1) {
                if (++gpuZeroTicks >= 2) { gpuZeroTicks = 0; StopGpu(); System.Threading.Thread.Sleep(400); StartGpu(); wdStatus = "[" + DateTime.Now.ToString("HH:mm:ss") + "] [!] GPU Watchdog: перезапуск майнера"; }
            } else { gpuZeroTicks = 0; }
        }
                if (!File.Exists(pauseFlag) && activeMode != "stop" && activeMode != "none") {
            if (!IsGpuRunning() || sp < 0.1) {
                if (++gpuZeroTicks >= 2) { gpuZeroTicks = 0; StopGpu(); System.Threading.Thread.Sleep(400); StartGpu(); wdStatus = "[" + DateTime.Now.ToString("HH:mm:ss") + "] [!] GPU Watchdog: перезапуск майнера"; }
            } else { gpuZeroTicks = 0; }
        }
        lblHash.Text = sp.ToString("F2", CultureInfo.InvariantCulture) + " GH/s (" + eff.ToString("F1", CultureInfo.InvariantCulture) + " MH/Вт)";
        lblHash.ForeColor = gpu ? Color.FromArgb(0, 245, 160) : Color.FromArgb(245, 158, 11);
        trayIcon.Text = "MFCoin 2.0 · " + lblHash.Text;
        if (sens[0] > 0) {
            int cpuL = ReadCpuLoad();
            lblGpuSub.Text = "AVG: " + avgH.ToString("F2", CultureInfo.InvariantCulture) + " | HotSpot: " + sens[1] + "°C (Edge " + sens[0] + "°C) | CPU: " + cpuL + "% | " + sens[3] + "W";
            lblGpuSub.ForeColor = sens[1] >= 88 ? Color.FromArgb(245, 158, 11) : Color.Silver;
            if (sens[1] >= 98 && gpu) { StopGpu(); wdStatus = "[" + DateTime.Now.ToString("HH:mm:ss") + "] [!] Thermal Guard: пауза!"; }
        } else {
            lblGpuSub.Text = File.Exists(pauseFlag) ? "Пауза (Режим Игры)" : (gpu ? "Активен (RX 5700 XT)" : "Остановлен");
        }
        Array.Copy(hist, 1, hist, 0, hist.Length - 1);
        hist[hist.Length - 1] = sp;
                        if (this.Visible) chartBox.Invalidate();
        bool online = false; int peers = 0; int blk = 0; double diffTh = 0;
        try {
            var h = Rpc("system_health"); var hdr = Rpc("chain_getHeader"); var w = Rpc("mfc_powWork");
            var pm = Regex.Match(h, "\"peers\":(\\d+)"); var bm = Regex.Match(hdr, "\"number\":\"0x([0-9a-fA-F]+)\""); var tm = Regex.Match(w, "\"target\":\"0x([0-9a-fA-F]+)\"");
            if (pm.Success && bm.Success) { online = true; peers = int.Parse(pm.Groups[1].Value); blk = Convert.ToInt32(bm.Groups[1].Value, 16); }
            if (tm.Success) {
                BigInteger target = BigInteger.Parse("0" + tm.Groups[1].Value, NumberStyles.AllowHexSpecifier);
                if (target > 0) diffTh = (double)((BigInteger.One << 256) / target) / 1e12;
            }
        } catch {}
        lblBlock.Text = online ? ("#" + blk) : "ОФФЛАЙН";
        lblBlock.ForeColor = online ? Color.FromArgb(0, 217, 245) : Color.FromArgb(239, 68, 68);
        lblNodeSub.Text = online ? ("Пиров: " + peers + " | RPC 127.0.0.1:9944") : "Ожидание ответа ноды...";
        lblDiff.Text = diffTh > 0 ? (diffTh.ToString("F2") + " TH") : "-- TH";
        double estH = diffTh > 0 ? (diffTh * 1000.0 / 3.97 / 3600.0) : 0; double perDay = estH > 0 ? (24.0 / estH * 0.856164) : 0; lblEst.Text = estH > 0 ? ("~" + estH.ToString("F2") + " ч/блок (~" + perDay.ToString("F1") + " MFC/сут)") : "Ожидание расчёта...";
        
        bool wdOn = File.Exists(wdFlag);
        lblWd.Text = wdOn ? "WATCHDOG 24/7: ВКЛ" : "WATCHDOG 24/7: ВЫКЛ"; if (btnWd != null) { btnWd.BackColor = wdOn ? Color.FromArgb(16, 120, 75) : Color.FromArgb(30, 41, 59); btnWd.Text = wdOn ? "● Watchdog" : "🛡 Watchdog"; }
        lblWd.ForeColor = wdOn ? Color.FromArgb(0, 245, 160) : Color.Gray;
                if (++tickCount % 6 == 0 && wdOn && activeMode != "none") {
            try {
                string nl = @"\\wsl$\Ubuntu\home\YOUR_WSL_USER\mfcoin-node.log";
                if (File.Exists(nl) && new FileInfo(nl).Length > 52428800) {
                    RunWsl("tail -n 500 ~/mfcoin-node.log > ~/mfcoin-node.tmp && mv ~/mfcoin-node.tmp ~/mfcoin-node.log"); RunWsl("sync; echo 1 | sudo tee /proc/sys/vm/drop_caches >/dev/null 2>&1 || true");
                }
            } catch {}
            string ts = DateTime.Now.ToString("HH:mm:ss");
            string vpnTxt = "VPN ОК";
            if (!CheckVpn()) {
                vpnFails++;
                if (vpnFails >= 3) { vpnFails = 0; if (RestartHapp()) vpnTxt = "Happ перезапущен!"; }
                else vpnTxt = "VPN сбой (" + vpnFails + "/3)";
            } else { vpnFails = 0; }
            bool starting = (DateTime.Now - nodeBootTime).TotalSeconds < 45;
            if (!online && !starting && activeMode != "none") {
                nodeBootTime = DateTime.Now;
                RunWsl("pkill -INT -f [s]olochain-template-node 2>/dev/null; sleep 4; rm -f ~/mfcoin-2/mfcoin-miner-data/chains/*/db/full/LOCK; rm -f ~/mfcoin-2/mfcoin-miner-data/chains/*/db/full/LOCK; ~/mfcoin-2/start_bg.sh");
                wdStatus = "[" + ts + "] [!] Нода оффлайн - перезапуск WSL2 (" + vpnTxt + ")"; if (++nodeDownTicks == 12) SendTelegram("MFCoin 2.0 ALERT: Нода в WSL2 оффлайн более 3 минут!");
            } else if (!gpu && !File.Exists(pauseFlag)) {
                StartGpu();
                wdStatus = "[" + ts + "] [!] Автоперезапуск GPU-майнера (" + vpnTxt + ")";
            } else {
                nodeDownTicks = 0; string mLbl = activeMode == "night" ? "Ночь 4x" : (activeMode == "game" ? "Игры (GPU пауза)" : "День 2x"); wdStatus = "[" + ts + "] [OK] Режим: " + mLbl + " | Нода (" + peers + " пиров) | " + vpnTxt;
            }
        }
        int acc = 0, stale = 0; string balFile = @"C:\mfcoin-gpu\last_notified_bal.txt"; if (lastBal < 0 && File.Exists(balFile)) double.TryParse(File.ReadAllText(balFile).Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out lastBal);
        var gNew = new List<string>();
        lock (gpuLines) { gNew.AddRange(gpuLines); }
        if (File.Exists(blocksLog)) {
            var lines = File.ReadAllLines(blocksLog);
            foreach (var l in lines) { if (l.Contains("[ACCEPTED]")) acc++; if (l.Contains("[STALE]")) stale++; }
            gNew.Add("--- ПОСЛЕДНИЕ НАХОДКИ ---");
            for (int i = Math.Max(0, lines.Length - 5); i < lines.Length; i++) { string s = lines[i].Split(new[] {" seal="}, StringSplitOptions.None)[0]; gNew.Add(s.Length > 64 ? s.Substring(0, 64) + "..." : s); }
        }
        string gKey = string.Join("\n", gNew); if (gpuBox.Tag == null || gpuBox.Tag.ToString() != gKey) {
            gpuBox.Tag = gKey; gpuBox.Text = gKey;
        }
        var nNew = new List<string> { wdStatus };
        try {
            string nlog = (activeMode == "none") ? "" : @"\\wsl$\Ubuntu\home\YOUR_WSL_USER\mfcoin-node.log";
            if (File.Exists(nlog)) {
                using (var fs = new FileStream(nlog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs)) {
                    if (fs.Length > 4096) fs.Seek(-4096, SeekOrigin.End);
                    var nlines = sr.ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = Math.Max(0, nlines.Length - 18); i < nlines.Length; i++) nNew.Add(Regex.Replace(nlines[i], @"\x1B\[[0-9;]*[mK]", ""));
                }
            }
        } catch {}
        string nKey = string.Join("\n", nNew); if (nodeBox.Text != nKey) nodeBox.Text = nKey;
        double realBal = ReadOnchainBalance();
        int realBlocks = realBal >= 0 ? (int)Math.Round(realBal / 0.856164) : acc;
        if (((lastAccepted != -1 && acc > lastAccepted) || (lastBal >= 0 && realBal > lastBal + 0.1))) { lastBlockTime = DateTime.Now; lastBlockTime = DateTime.Now;
            trayIcon.ShowBalloonTip(5000, "MFCoin 2.0 · Новый блок!", "Пойман блок #" + realBlocks + " (+0.856164 MFC)!", ToolTipIcon.Info);
            SendTelegram("MFCoin 2.0: Пойман новый блок #" + realBlocks + "! Подтверждённый баланс: " + (realBal >= 0 ? realBal.ToString("F6", CultureInfo.InvariantCulture) : (acc * 0.856164).ToString("F6")) + " MFC");
        }
                string repFile = @"C:\mfcoin-gpu\last_morning_rep.txt";
        string todayStr = DateTime.Now.ToString("yyyy-MM-dd");
        if (DateTime.Now.Hour == 9 && (!File.Exists(repFile) || File.ReadAllText(repFile).Trim() != todayStr)) {
            File.WriteAllText(repFile, todayStr);
            string bNow = realBal >= 0 ? realBal.ToString("F6", CultureInfo.InvariantCulture) : "-";
            SendTelegram("MFCoin 2.0 · Утренний отчёт (09:00):\nПодтверждено: " + realBlocks + " блоков (" + bNow + " MFC)\nСкорость: " + lblHash.Text + "\n" + lblGpuSub.Text);
        }
        lastAccepted = acc;
        if (realBal >= 0) { lastBal = realBal; File.WriteAllText(balFile, realBal.ToString("F6", CultureInfo.InvariantCulture)); }
        lblWon.Text = realBlocks + " блоков";
        var ago = DateTime.Now - lastBlockTime; string agoStr = " | Блок: " + (int)ago.TotalHours + "ч " + ago.Minutes + "м назад";         string dFile = @"C:\mfcoin-gpu\daily_base.txt", dStr = DateTime.Now.ToString("yyyy-MM-dd");
        double dBase = realBal >= 0 ? realBal : (acc * 0.856164);
        if (realBal >= 0) {
            if (File.Exists(dFile) && File.ReadAllText(dFile).StartsWith(dStr + "|")) double.TryParse(File.ReadAllText(dFile).Split('|')[1], NumberStyles.Any, CultureInfo.InvariantCulture, out dBase);
            else File.WriteAllText(dFile, dStr + "|" + realBal.ToString("F6", CultureInfo.InvariantCulture));
        }
        int dBlk = (int)Math.Round(Math.Max(0, (realBal >= 0 ? realBal : dBase) - dBase) / 0.856164);
        lblMfc.Text = (realBal >= 0 ? (realBal.ToString("F6", CultureInfo.InvariantCulture) + " MFC") : ("~" + (acc * 0.856164).ToString("F6") + " MFC")) + " | Сегодня: +" + dBlk + " бл." + (stale > 0 ? " | Stale: " + stale : "");
    }
    [STAThread]
    static void Main() { Application.EnableVisualStyles(); Application.Run(new MfcDashboard()); }
}































































