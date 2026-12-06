// DSH 折叠热键 —— 让 dsh-mini 的小窗能"一键切换 + 跟随鼠标"
//
// 托盘图标：双击 = 切换主窗/小窗；右键菜单 = 设置热键 / 打开配置目录 / 退出。
// 热键与偏移存在同目录 hotkey.ini，改完约 2 秒自动生效，也可在「设置热键…」里改。
//
// 命令行（调试用）：
//   DSH-Hotkey.exe          常驻
//   DSH-Hotkey.exe --status 打印找到的窗口后退出
//   DSH-Hotkey.exe --toggle 执行一次切换后退出
//   DSH-Hotkey.exe --follow 执行一次跟随后退出
//
// 日志在同目录 hotkey.log。

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class Native
{
    public const int WM_HOTKEY = 0x0312;
    public const int SW_HIDE = 0;
    public const int SW_SHOW = 5;
    public const int SW_RESTORE = 9;
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CTRL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_WIN = 0x0008;
    public const uint MOD_NOREPEAT = 0x4000;
    public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_SHOWWINDOW = 0x0040;

    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int index);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hWnd, int index, int newStyle);

    public const int SM_CXCURSOR = 13;
    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_LAYERED = 0x00080000;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_NOACTIVATE = 0x08000000;

    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx; public int cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte BlendOp; public byte BlendFlags; public byte SourceConstantAlpha; public byte AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
        public uint bmiColors;
    }

    [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint usage, out IntPtr bits, IntPtr section, uint offset);

    [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);

    // ---- 鼠标侧键：RegisterHotKey 只管键盘，鼠标必须走低级钩子 ----
    public const int WH_MOUSE_LL = 14;
    public const int WM_XBUTTONDOWN = 0x020B;
    public const int WM_MBUTTONDOWN = 0x0207;
    public delegate IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int idHook, MouseProc callback, IntPtr hMod, uint threadId);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] public static extern IntPtr GetModuleHandle(string moduleName);

    [StructLayout(LayoutKind.Sequential)]
    public struct MSLLHOOKSTRUCT
    {
        public POINT pt;
        public uint mouseData;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    // ---- 进程调度：Windows 11 会把"后台无窗口进程"降频（EcoQoS），
    //      表现就是热键收到了、动作要过好几秒才跑。这里显式关掉节流并抬高优先级 ----
    [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] public static extern bool SetPriorityClass(IntPtr hProcess, uint dwPriorityClass);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool SetProcessInformation(IntPtr hProcess, int infoClass, ref PROCESS_POWER_THROTTLING_STATE info, uint size);

    [StructLayout(LayoutKind.Sequential)]
    public struct PROCESS_POWER_THROTTLING_STATE
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }
}

static class Program
{
    const string MainProcess = "DeepSeek Harness";
    const string MiniProcess = "DSH小窗";

    const string DefaultToggle = "Alt+`";
    const string DefaultFollow = "Ctrl+Alt+`";
    const string DefaultQuit = "Ctrl+Alt+Shift+Q";

    static readonly string BaseDir = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string ConfigPath = Path.Combine(BaseDir, "hotkey.ini");
    static readonly string LogPath = Path.Combine(BaseDir, "hotkey.log");
    static readonly object LogLock = new object();

    static string cfgToggle = DefaultToggle;
    static string cfgFollow = DefaultFollow;
    static string cfgQuit = DefaultQuit;
    static string cfgOpenMini = "XButton2";
    static int cfgOffsetY = 24;

    static NotifyIcon tray;
    static HotkeyWindow window;
    static Native.MouseProc mouseProc;
    static IntPtr mouseHook = IntPtr.Zero;
    static readonly Dictionary<int, string> mouseActions = new Dictionary<int, string>();
    static bool blockMouseButton = true;
    static Control dispatcher;
    static volatile bool opening;

    // ---- 跟随鼠标的鲸鱼 ------------------------------------------------
    static Form whaleForm;
    static System.Windows.Forms.Timer followTimer;
    static volatile bool followActive;
    static int whaleScale = 6;
    static int whaleOffsetX = 16;
    static int whaleOffsetY = 16;
    static string whaleImage = "whale.png";
    static Point lastCursor = Point.Empty;
    static bool collapseArmed;

    static void Post(Action action)
    {
        try
        {
            if (dispatcher != null && dispatcher.IsHandleCreated) dispatcher.BeginInvoke(action);
            else action();
        }
        catch (Exception ex) { Log("post failed: " + ex.Message); }
    }

    static void Log(string message)
    {
        try
        {
            lock (LogLock)
                File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + Environment.NewLine, Encoding.UTF8);
        }
        catch { }
    }

    // ---------------------------------------------------------------- config

    static void EnsureConfig()
    {
        try
        {
            if (File.Exists(ConfigPath)) return;
            File.WriteAllText(ConfigPath, BuildConfigText(), Encoding.UTF8);
            Log("wrote default config: " + ConfigPath);
        }
        catch (Exception ex) { Log("config write failed: " + ex.Message); }
    }

    static string BuildConfigText()
    {
        var text = new StringBuilder();
        text.AppendLine("# DSH 折叠热键配置。改完保存，约 2 秒内自动生效。");
        text.AppendLine("# 写法：修饰键（Ctrl/Alt/Shift/Win，可组合）+ 一个按键，至少带一个修饰键。");
        text.AppendLine("# 按键：A-Z 0-9 F1-F24 ` - = [ ] \\ ; ' , . / Space Enter Esc Tab Delete Home End PageUp PageDown Up Down Left Right PrintScreen");
        text.AppendLine("# 鼠标侧键：写 XButton1 / XButton2（或 Mouse4 / Mouse5 / Middle），不能和键盘修饰键混写。");
        text.AppendLine("# 留空 = 关掉这个热键。");
        text.AppendLine();
        text.AppendLine("toggle = " + cfgToggle);
        text.AppendLine("follow = " + cfgFollow);
        text.AppendLine("quit = " + cfgQuit);
        text.AppendLine("openMini = " + cfgOpenMini);
        text.AppendLine();
        text.AppendLine("# 鼠标侧键被绑定时，是否吞掉它原本的「后退/前进」动作（true = 只给 DSH 用）");
        text.AppendLine("blockMouseButton = " + (blockMouseButton ? "true" : "false"));
        text.AppendLine();
        text.AppendLine("# 跟随鼠标的鲸鱼：宽度 = 系统指针宽度 × whaleScale；位置相对光标右下");
        text.AppendLine("whaleScale = " + whaleScale);
        text.AppendLine("whaleOffsetX = " + whaleOffsetX);
        text.AppendLine("whaleOffsetY = " + whaleOffsetY);
        text.AppendLine("whaleImage = " + whaleImage);
        text.AppendLine();
        text.AppendLine("# 跟随鼠标时窗口中心相对光标的纵向偏移（正数往下）");
        text.AppendLine("followOffsetY = " + cfgOffsetY);
        return text.ToString();
    }

    static void LoadConfig()
    {
        cfgToggle = DefaultToggle;
        cfgFollow = DefaultFollow;
        cfgQuit = DefaultQuit;
        cfgOpenMini = "XButton2";
        cfgOffsetY = 24;
        try
        {
            if (!File.Exists(ConfigPath)) return;
            foreach (var rawLine in File.ReadAllLines(ConfigPath, Encoding.UTF8))
            {
                var line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                var eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var key = line.Substring(0, eq).Trim().ToLowerInvariant();
                var value = line.Substring(eq + 1).Trim();
                if (key == "toggle") cfgToggle = value;
                else if (key == "follow") cfgFollow = value;
                else if (key == "quit") cfgQuit = value;
                else if (key == "followoffsety")
                {
                    int parsed;
                    if (int.TryParse(value, out parsed)) cfgOffsetY = parsed;
                }
                else if (key == "blockmousebutton")
                {
                    blockMouseButton = value != "false" && value != "0" && value != "no";
                }
                else if (key == "openmini") cfgOpenMini = value;
                else if (key == "whalescale")
                {
                    int parsed;
                    if (int.TryParse(value, out parsed) && parsed >= 2 && parsed <= 20) whaleScale = parsed;
                }
                else if (key == "whaleoffsetx")
                {
                    int parsed;
                    if (int.TryParse(value, out parsed)) whaleOffsetX = parsed;
                }
                else if (key == "whaleoffsety")
                {
                    int parsed;
                    if (int.TryParse(value, out parsed)) whaleOffsetY = parsed;
                }
                else if (key == "whaleimage")
                {
                    if (value.Length > 0) whaleImage = value;
                }
            }
        }
        catch (Exception ex) { Log("config read failed: " + ex.Message); }
    }

    static void SaveConfig(string toggle, string follow, string quit, int offsetY)
    {
        cfgToggle = toggle;
        cfgFollow = follow;
        cfgQuit = quit;
        cfgOffsetY = offsetY;
        File.WriteAllText(ConfigPath, BuildConfigText(), Encoding.UTF8);
        Log("config saved: toggle=" + cfgToggle + ", follow=" + cfgFollow + ", quit=" + cfgQuit);
    }

    // ---------------------------------------------------------------- hotkeys

    static bool TryVk(string key, out uint vk)
    {
        vk = 0;
        if (key.Length == 0) return false;
        if (key.Length == 1)
        {
            var c = char.ToUpperInvariant(key[0]);
            if (c >= 'A' && c <= 'Z') { vk = (uint)c; return true; }
            if (c >= '0' && c <= '9') { vk = (uint)c; return true; }
            switch (c)
            {
                case '`': case '~': vk = 0xC0; return true;
                case '-': case '_': vk = 0xBD; return true;
                case '=': case '+': vk = 0xBB; return true;
                case '[': case '{': vk = 0xDB; return true;
                case ']': case '}': vk = 0xDD; return true;
                case '\\': case '|': vk = 0xDC; return true;
                case ';': case ':': vk = 0xBA; return true;
                case '\'': case '"': vk = 0xDE; return true;
                case ',': case '<': vk = 0xBC; return true;
                case '.': case '>': vk = 0xBE; return true;
                case '/': case '?': vk = 0xBF; return true;
            }
            return false;
        }
        var lower = key.ToLowerInvariant();
        if (lower.Length >= 2 && lower[0] == 'f')
        {
            int num;
            if (int.TryParse(lower.Substring(1), out num) && num >= 1 && num <= 24)
            {
                vk = (uint)(0x70 + num - 1);
                return true;
            }
        }
        switch (lower)
        {
            case "space": vk = 0x20; return true;
            case "enter": case "return": vk = 0x0D; return true;
            case "esc": case "escape": vk = 0x1B; return true;
            case "tab": vk = 0x09; return true;
            case "backspace": vk = 0x08; return true;
            case "delete": case "del": vk = 0x2E; return true;
            case "insert": case "ins": vk = 0x2D; return true;
            case "home": vk = 0x24; return true;
            case "end": vk = 0x23; return true;
            case "pageup": vk = 0x21; return true;
            case "pagedown": vk = 0x22; return true;
            case "up": vk = 0x26; return true;
            case "down": vk = 0x28; return true;
            case "left": vk = 0x25; return true;
            case "right": vk = 0x27; return true;
            case "printscreen": vk = 0x2C; return true;
        }
        return false;
    }

    static bool ValidateText(string raw, out string error)
    {
        error = null;
        var text = raw == null ? "" : raw.Trim();
        if (text.Length == 0) return true;
        int button;
        if (TryParseMouse(text, out button)) return true;
        uint mods, vk;
        return TryParseHotkey(text, out mods, out vk, out error);
    }

    static bool TryParseMouse(string raw, out int button)
    {
        button = 0;
        if (raw == null) return false;
        var s = raw.Trim().ToLowerInvariant();
        switch (s)
        {
            case "xbutton1": case "mouse4": case "mb4": button = 1; return true;
            case "xbutton2": case "mouse5": case "mb5": button = 2; return true;
            case "middle": case "mbutton": case "mouse3": button = 3; return true;
        }
        return false;
    }

    static bool TryParseHotkey(string raw, out uint modifiers, out uint vk, out string error)
    {
        modifiers = 0;
        vk = 0;
        error = null;
        if (raw == null || raw.Trim().Length == 0) { error = "empty"; return false; }
        var parts = raw.Split('+');
        for (int i = 0; i < parts.Length; i++)
        {
            var piece = parts[i].Trim();
            if (piece.Length == 0) { error = "empty part"; return false; }
            if (i < parts.Length - 1)
            {
                var m = piece.ToLowerInvariant();
                if (m == "alt") modifiers |= Native.MOD_ALT;
                else if (m == "ctrl" || m == "control") modifiers |= Native.MOD_CTRL;
                else if (m == "shift") modifiers |= Native.MOD_SHIFT;
                else if (m == "win" || m == "windows") modifiers |= Native.MOD_WIN;
                else { error = "unknown modifier '" + piece + "'"; return false; }
            }
            else
            {
                uint parsed;
                if (!TryVk(piece, out parsed)) { error = "unsupported key '" + piece + "'"; return false; }
                vk = parsed;
            }
        }
        if (modifiers == 0) { error = "needs at least one modifier"; return false; }
        modifiers |= Native.MOD_NOREPEAT;
        return true;
    }

    // ---------------------------------------------------------------- windows

    static string TitleOf(IntPtr hWnd)
    {
        var sb = new StringBuilder(512);
        Native.GetWindowText(hWnd, sb, sb.Capacity);
        return sb.ToString();
    }

    static List<IntPtr> FindByProcess(string processName)
    {
        var found = new List<IntPtr>();
        var pids = new HashSet<uint>();
        try
        {
            foreach (var p in Process.GetProcessesByName(processName))
            {
                pids.Add((uint)p.Id);
                p.Dispose();
            }
        }
        catch (Exception ex) { Log("process lookup failed: " + ex.Message); }
        if (pids.Count == 0) return found;

        Native.EnumWindows(delegate(IntPtr hWnd, IntPtr l)
        {
            uint pid;
            Native.GetWindowThreadProcessId(hWnd, out pid);
            // 只比较 pid，不要对每个窗口调 Process.GetProcessById：那样每个窗口都要开一次进程句柄，
            // 几百个顶层窗口能拖出好几秒（这正是"按了要等很久"的来源）。
            if (pids.Contains(pid)) found.Add(hWnd);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    // 主窗被我们 SW_HIDE 之后就不算 visible 了，只按 visible 找会找不到它 ——
    // 于是"小窗 -> 主窗"那一半就永远切不回去。这里用句柄缓存 + IsWindow（隐藏也算存在）。
    static IntPtr cachedMain = IntPtr.Zero;
    static IntPtr cachedMini = IntPtr.Zero;

    static IntPtr FindMain()
    {
        if (cachedMain != IntPtr.Zero && Native.IsWindow(cachedMain)) return cachedMain;
        cachedMain = IntPtr.Zero;
        IntPtr titled = IntPtr.Zero;
        foreach (var h in FindByProcess(MainProcess))
        {
            var title = TitleOf(h);
            if (title.Length == 0) continue;
            if (Native.IsWindowVisible(h)) { cachedMain = h; return h; }
            if (titled == IntPtr.Zero) titled = h;
        }
        cachedMain = titled;
        return cachedMain;
    }

    static IntPtr FindMini()
    {
        if (cachedMini != IntPtr.Zero && Native.IsWindow(cachedMini)) return cachedMini;
        cachedMini = IntPtr.Zero;
        IntPtr titled = IntPtr.Zero;
        foreach (var h in FindByProcess(MiniProcess))
        {
            var title = TitleOf(h);
            if (!title.StartsWith("DSH 小窗", StringComparison.Ordinal)) continue;
            if (Native.IsWindowVisible(h)) { cachedMini = h; return h; }
            if (titled == IntPtr.Zero) titled = h;
        }
        cachedMini = titled;
        return cachedMini;
    }

    static void Show(IntPtr hWnd)
    {
        if (Native.IsIconic(hWnd)) Native.ShowWindow(hWnd, Native.SW_RESTORE);
        Native.ShowWindow(hWnd, Native.SW_SHOW);
        Native.SetForegroundWindow(hWnd);
    }

    // 窗口操作全部丢到后台线程：SetForegroundWindow/ShowWindow 在 Electron 卡顿时会阻塞，
    // 放在 UI 线程上会把消息队列堵住 —— 那正是"按了没反应、过很久才响应"的原因。
    // 用专用工作线程 + 队列，不用线程池：池被其它东西饿住时延迟能到好几秒。
    static readonly System.Collections.Concurrent.BlockingCollection<string> actionQueue =
        new System.Collections.Concurrent.BlockingCollection<string>();

    static void RaiseProcessPriority()
    {
        try
        {
            var handle = Native.GetCurrentProcess();
            var priority = Native.SetPriorityClass(handle, 0x00008000); // ABOVE_NORMAL_PRIORITY_CLASS
            var state = new Native.PROCESS_POWER_THROTTLING_STATE();
            state.Version = 1;
            state.ControlMask = 0x1; // PROCESS_POWER_THROTTLING_EXECUTION_SPEED
            state.StateMask = 0x0;   // 关闭节流
            var power = Native.SetProcessInformation(handle, 4 /* ProcessPowerThrottling */, ref state,
                (uint)Marshal.SizeOf(typeof(Native.PROCESS_POWER_THROTTLING_STATE)));
            Log(string.Format("priority above_normal={0} no_throttle={1}", priority, power));
        }
        catch (Exception ex) { Log("priority failed: " + ex.Message); }
    }

    static void StartWorker()
    {
        var worker = new Thread(delegate()
        {
            foreach (var action in actionQueue.GetConsumingEnumerable())
            {
                try
                {
                    if (action == "toggle")
                    {
                        if (opening) { Log("toggle ignored: opening in progress"); continue; }
                        ToggleCore();
                    }
                    else if (action == "follow") Post(ForwardToggle);
                    else if (action == "openmini") Post(ForwardToggle);
                    else if (action == "quit") Post(ExitApp);
                }
                catch (Exception ex) { Log("action failed: " + ex.Message); }
            }
        });
        worker.IsBackground = true;
        worker.Name = "dsh-hotkey-worker";
        worker.Start();
    }

    static void RunAction(string action)
    {
        try { actionQueue.Add(action); }
        catch (Exception ex) { Log("enqueue failed: " + ex.Message); }
    }

    /// <summary>
    /// 小窗不在时请求宿主拉起它，然后在后台轮询等待窗口出现。
    /// 全程不占 UI 线程，也不在钩子回调里阻塞。
    /// </summary>
    static void StartOpenMini()
    {
        if (opening) return;
        opening = true;
        Post(delegate { ShowToast("小窗没开，正在拉起…"); });
        var worker = new Thread(delegate()
        {
            try
            {
                var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "dsh-mini", "bin", "data");
                var reqPath = Path.Combine(dataDir, "request.txt");
                if (!File.Exists(reqPath)) { Log("open mini: no request.txt"); return; }
                var url = File.ReadAllText(reqPath, Encoding.UTF8).Trim();
                var u = new Uri(url);
                var target = u.Scheme + "://" + u.Authority + "/dsh-mini/open?" + u.Query.TrimStart('?');
                using (var client = new System.Net.WebClient())
                {
                    client.Headers["content-type"] = "application/json";
                    client.UploadString(target, "POST", "{\"href\":\"\",\"sessionId\":\"\"}");
                }
                Log("open mini: requested");
                for (int i = 0; i < 60; i++)
                {
                    Thread.Sleep(200);
                    var mini = FindMini();
                    if (mini == IntPtr.Zero) continue;
                    var main = FindMain();
                    if (main != IntPtr.Zero) Native.ShowWindow(main, Native.SW_HIDE);
                    Show(mini);
                    Log("-> mini (auto opened)");
                    return;
                }
                Log("open mini: timeout");
                Post(delegate { ShowToast("小窗没拉起来：先点一次主窗的 ▯，或重启 DSH"); });
            }
            catch (Exception ex) { Log("open mini failed: " + ex.Message); }
            finally { opening = false; }
        });
        worker.IsBackground = true;
        worker.Start();
    }

    static void ToggleCore()
    {
        if (opening) { Log("toggle ignored: opening in progress"); return; }
        var main = FindMain();
        var mini = FindMini();
        Log(string.Format("toggle main={0} mini={1}", main, mini));

        if (mini == IntPtr.Zero)
        {
            Log("no mini window: 请求宿主拉起");
            StartOpenMini();
            return;
        }
        if (Native.IsWindowVisible(mini) && (Native.GetForegroundWindow() == mini || main == IntPtr.Zero || !Native.IsWindowVisible(main)))
        {
            Native.ShowWindow(mini, Native.SW_HIDE);
            if (main != IntPtr.Zero) Show(main);
            Log("-> main");
        }
        else
        {
            if (main != IntPtr.Zero) Native.ShowWindow(main, Native.SW_HIDE);
            Show(mini);
            Log("-> mini");
        }
    }

    static void FollowCore()
    {
        var mini = FindMini();
        if (mini == IntPtr.Zero) { Log("follow: no mini window"); return; }
        Native.RECT rect;
        if (!Native.GetWindowRect(mini, out rect)) { Log("follow: no rect"); return; }
        Native.POINT p;
        Native.GetCursorPos(out p);
        int w = rect.Right - rect.Left;
        int x = p.X - w / 2;
        int y = p.Y - cfgOffsetY;
        Native.SetWindowPos(mini, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_SHOWWINDOW);
        Native.SetForegroundWindow(mini);
        Log(string.Format("follow -> {0},{1} (offsetY={2})", x, y, cfgOffsetY));
    }

    // ---------------------------------------------------------------- 鲸鱼跟随

    static Bitmap whaleBitmap;
    static bool whalePainted;

    static void LoadWhaleBitmap()
    {
        if (whaleBitmap != null) return;
        try
        {
            var path = Path.Combine(BaseDir, whaleImage);
            if (File.Exists(path)) whaleBitmap = new Bitmap(path);
            else Log("whale image missing: " + path);
        }
        catch (Exception ex) { Log("whale image failed: " + ex.Message); }
    }

    static Size WhaleSize()
    {
        int cursor = Native.GetSystemMetrics(Native.SM_CXCURSOR);
        if (cursor < 16) cursor = 32;
        int width = Math.Max(60, cursor * whaleScale);
        int height = (int)Math.Round(width * 0.58);
        try
        {
            if (whaleBitmap != null && whaleBitmap.Width > 0)
                height = Math.Max(24, (int)Math.Round(width * (double)whaleBitmap.Height / whaleBitmap.Width));
        }
        catch { }
        return new Size(width, height);
    }

    static void BuildWhale()
    {
        if (whaleForm != null) return;
        LoadWhaleBitmap();
        var form = new Form();
        form.FormBorderStyle = FormBorderStyle.None;
        form.ShowInTaskbar = false;
        form.TopMost = true;
        form.StartPosition = FormStartPosition.Manual;
        form.BackColor = Color.Black;
        form.BackgroundImage = whaleBitmap;
        form.BackgroundImageLayout = ImageLayout.Stretch;
        form.Size = WhaleSize();
        var handle = form.Handle;
        int ex = Native.GetWindowLong(handle, Native.GWL_EXSTYLE);
        Native.SetWindowLong(handle, Native.GWL_EXSTYLE, ex | Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
        whaleForm = form;
        Log("whale ready (colorkey)");
    }

    static Point WhaleTarget(Point p, Size size)
    {
        int x = p.X + whaleOffsetX;
        int y = p.Y + whaleOffsetY;
        var screen = Screen.FromPoint(p).WorkingArea;
        if (x + size.Width > screen.Right) x = p.X - size.Width - whaleOffsetX;
        if (y + size.Height > screen.Bottom) y = p.Y - size.Height - whaleOffsetY;
        if (x < screen.Left) x = screen.Left;
        if (y < screen.Top) y = screen.Top;
        return new Point(x, y);
    }

    static IntPtr CreatePremultipliedDib(Bitmap bitmap)
    {
        int w = bitmap.Width;
        int h = bitmap.Height;
        var info = new Native.BITMAPINFO();
        info.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
        info.bmiHeader.biWidth = w;
        info.bmiHeader.biHeight = -h;
        info.bmiHeader.biPlanes = 1;
        info.bmiHeader.biBitCount = 32;
        info.bmiHeader.biCompression = 0;
        IntPtr bits;
        var handle = Native.CreateDIBSection(IntPtr.Zero, ref info, 0, out bits, IntPtr.Zero, 0);
        if (handle == IntPtr.Zero) return IntPtr.Zero;
        var data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var row = new byte[w * 4];
            for (int y = 0; y < h; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                for (int i = 0; i < row.Length; i += 4)
                {
                    byte a = row[i + 3];
                    if (a == 0) { row[i] = 0; row[i + 1] = 0; row[i + 2] = 0; }
                    else if (a < 255)
                    {
                        row[i] = (byte)(row[i] * a / 255);
                        row[i + 1] = (byte)(row[i + 1] * a / 255);
                        row[i + 2] = (byte)(row[i + 2] * a / 255);
                    }
                }
                Marshal.Copy(row, 0, IntPtr.Add(bits, y * w * 4), row.Length);
            }
        }
        finally { bitmap.UnlockBits(data); }
        return handle;
    }

    /// <summary>per-pixel alpha 贴图：没有键控颜色，边缘不会有红/洋红描边。</summary>
    static bool PaintWhaleAt(int x, int y)
    {
        if (whaleForm == null) return false;
        LoadWhaleBitmap();
        if (whaleBitmap == null) { Log("paint whale: no bitmap"); return false; }
        var size = WhaleSize();
        try
        {
            using (var scaled = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g.Clear(Color.Transparent);
                    g.DrawImage(whaleBitmap, new Rectangle(0, 0, size.Width, size.Height));
                }
                var hBitmap = CreatePremultipliedDib(scaled);
                if (hBitmap == IntPtr.Zero) { Log("dib create failed"); return false; }
                var screenDc = Native.GetDC(IntPtr.Zero);
                var memDc = Native.CreateCompatibleDC(screenDc);
                var previous = Native.SelectObject(memDc, hBitmap);
                var dst = new Native.POINT { X = x, Y = y };
                var src = new Native.POINT { X = 0, Y = 0 };
                var sz = new Native.SIZE { cx = size.Width, cy = size.Height };
                var blend = new Native.BLENDFUNCTION();
                blend.BlendOp = 0;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = 1;
                var ok = Native.UpdateLayeredWindow(whaleForm.Handle, screenDc, ref dst, ref sz, memDc, ref src, 0, ref blend, 2);
                Native.SelectObject(memDc, previous);
                Native.DeleteObject(hBitmap);
                Native.DeleteDC(memDc);
                Native.ReleaseDC(IntPtr.Zero, screenDc);
                whalePainted = ok;
                if (!ok) Log("UpdateLayeredWindow failed");
                return ok;
            }
        }
        catch (Exception ex) { Log("paint whale failed: " + ex.Message); return false; }
    }

    static void PositionWhale()
    {
        if (whaleForm == null) return;
        try
        {
            var size = WhaleSize();
            var target = WhaleTarget(Cursor.Position, size);
            if (whaleForm.Size != size || !whalePainted)
            {
                whaleForm.Size = size;
                PaintWhaleAt(target.X, target.Y);
                return;
            }
            Native.SetWindowPos(whaleForm.Handle, Native.HWND_TOPMOST, target.X, target.Y, 0, 0,
                Native.SWP_NOSIZE | Native.SWP_SHOWWINDOW | 0x0010 /* SWP_NOACTIVATE */);
        }
        catch { }
    }

    static void ShowWhale()
    {
        try
        {
            BuildWhale();
            var size = WhaleSize();
            whaleForm.Size = size;
            var target = WhaleTarget(Cursor.Position, size);
            whaleForm.Location = target;
            whaleForm.Show();
            whalePainted = false;
            PaintWhaleAt(target.X, target.Y);
            followActive = true;
            Log("-> whale " + target.X + "," + target.Y);
        }
        catch (Exception ex) { Log("show whale failed: " + ex.Message); }
    }

    static void HideWhale()
    {
        followActive = false;
        try { if (whaleForm != null) whaleForm.Hide(); } catch { }
    }

    static void CollapseToWhale()
    {
        var mini = FindMini();
        if (mini == IntPtr.Zero) return;
        if (whaleForm == null) BuildWhale();
        Native.ShowWindow(mini, Native.SW_HIDE);
        collapseArmed = false;
        ShowWhale();
    }

    /// <summary>侧键"前进"= 把真正的小窗叫回来（并收起鲸鱼）。</summary>
    static void ShowMiniWindow()
    {
        HideWhale();
        var mini = FindMini();
        if (mini == IntPtr.Zero) { StartOpenMini(); return; }
        var main = FindMain();
        if (main != IntPtr.Zero) Native.ShowWindow(main, Native.SW_HIDE);
        Show(mini);
        collapseArmed = false;
        Log("openmini -> mini");
    }

    /// <summary>前进键：鲸鱼 -> 小窗；小窗 -> 鲸鱼。一个键双向。</summary>
    static void ForwardToggle()
    {
        if (followActive) { ShowMiniWindow(); return; }
        var mini = FindMini();
        if (mini == IntPtr.Zero || !Native.IsWindowVisible(mini)) { ShowMiniWindow(); return; }
        Native.ShowWindow(mini, Native.SW_HIDE);
        collapseArmed = false;
        ShowWhale();
        Log("forward -> whale");
    }

    static void ToggleWhale()    {
        if (followActive)
        {
            HideWhale();
            ShowMiniWindow();
        }
        else
        {
            CollapseToWhale();
        }
    }

    static void FollowTick(object sender, EventArgs e)
    {
        try
        {
            if (followActive)
            {
                PositionWhale();
                return;
            }
            var mini = FindMini();
            if (mini == IntPtr.Zero || !Native.IsWindowVisible(mini)) { collapseArmed = false; return; }
            Native.RECT rect;
            if (!Native.GetWindowRect(mini, out rect)) return;
            var cursor = Cursor.Position;
            bool inside = cursor.X >= rect.Left && cursor.X <= rect.Right && cursor.Y >= rect.Top && cursor.Y <= rect.Bottom;
            if (inside) { collapseArmed = true; lastCursor = cursor; return; }
            // 只有“进过小窗之后再移出去”才收成鲸鱼；
            // 刚用前进键唤出小窗时光标在别处，不能立刻又把它收起来。
            if (collapseArmed) { collapseArmed = false; CollapseToWhale(); }
        }
        catch (Exception ex) { Log("follow tick failed: " + ex.Message); }
    }

    // ---------------------------------------------------------------- mouse hook

    static IntPtr MouseHookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0)
            {
                var msg = wParam.ToInt32();
                if (msg == Native.WM_XBUTTONDOWN || msg == Native.WM_MBUTTONDOWN)
                {
                    var data = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                    int button = msg == Native.WM_MBUTTONDOWN ? 3 : (int)((data.mouseData >> 16) & 0xFFFF);
                    string action;
                    if (mouseActions.TryGetValue(button, out action))
                    {
                        Log("mouse button " + button + " -> " + action);
                        // 钩子回调里只排队，绝不阻塞：低级鼠标钩子超时会被系统摘掉。
                        RunAction(action);
                        if (blockMouseButton) return new IntPtr(1);
                    }
                }
            }
        }
        catch (Exception ex) { Log("mouse hook error: " + ex.Message); }
        return Native.CallNextHookEx(mouseHook, nCode, wParam, lParam);
    }

    static void InstallMouseHook()
    {
        try
        {
            mouseProc = MouseHookProc;
            mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, mouseProc, Native.GetModuleHandle(null), 0);
            Log("mouse hook installed=" + (mouseHook != IntPtr.Zero));
        }
        catch (Exception ex) { Log("mouse hook failed: " + ex.Message); }
    }

    /// <summary>
    /// 只有真的绑了鼠标键才装钩子。低级鼠标钩子会收到每一次鼠标事件（包括移动），
    /// 常驻它会拖慢 UI 线程，让热键看起来"慢半拍"。
    /// </summary>
    static void UpdateMouseHook()
    {
        try
        {
            if (mouseActions.Count > 0)
            {
                if (mouseHook == IntPtr.Zero) InstallMouseHook();
            }
            else if (mouseHook != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(mouseHook);
                mouseHook = IntPtr.Zero;
                Log("mouse hook removed (keyboard only)");
            }
        }
        catch (Exception ex) { Log("mouse hook update failed: " + ex.Message); }
    }

    // ---------------------------------------------------------------- tray

    static void BuildTray()
    {
        tray = new NotifyIcon();
        tray.Icon = SystemIcons.Application;
        tray.Text = "DSH 折叠热键";
        tray.Visible = true;
        tray.DoubleClick += delegate { RunAction("toggle"); };

        var menu = new ContextMenuStrip();
        menu.Items.Add("切换 主窗 / 小窗（" + cfgToggle + "）", null, delegate { RunAction("toggle"); });
        menu.Items.Add("小窗跟到鼠标（" + cfgFollow + "）", null, delegate { RunAction("follow"); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("设置热键…", null, delegate { ShowSettings(); });
        menu.Items.Add("打开程序目录", null, delegate { TryStart("explorer.exe", BaseDir); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出", null, delegate { ExitApp(); });
        tray.ContextMenuStrip = menu;
        Log("tray ready");
    }

    static void ShowSettings()
    {
        using (var form = new SettingsForm())
        {
            if (form.ShowDialog() == DialogResult.OK)
            {
                SaveConfig(form.ToggleText, form.FollowText, form.QuitText, form.OffsetY);
                if (window != null) window.ApplyConfig();
            }
        }
    }

    static void ShowToast(string text)
    {
        try
        {
            if (tray == null) return;
            tray.BalloonTipTitle = "DSH 折叠热键";
            tray.BalloonTipText = text;
            tray.BalloonTipIcon = ToolTipIcon.Info;
            tray.ShowBalloonTip(4000);
        }
        catch { }
    }

    static void ExitApp()
    {
        Log("exit from tray");
        if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
        Application.Exit();
    }

    static void TryStart(string file, string args)
    {
        try { Process.Start(file, args); }
        catch (Exception ex) { Log("start failed: " + ex.Message); }
    }

    // ---------------------------------------------------------------- hotkey window

    sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        public const int IdToggle = 1;
        public const int IdFollow = 2;
        public const int IdQuit = 3;
        public const int IdOpenMini = 4;

        public HotkeyWindow()
        {
            CreateHandle(new CreateParams());
        }

        public void ApplyConfig()
        {
            Native.UnregisterHotKey(Handle, IdToggle);
            Native.UnregisterHotKey(Handle, IdFollow);
            Native.UnregisterHotKey(Handle, IdQuit);
            Native.UnregisterHotKey(Handle, IdOpenMini);
            mouseActions.Clear();
            Bind("toggle", IdToggle, cfgToggle);
            Bind("follow", IdFollow, cfgFollow);
            Bind("quit", IdQuit, cfgQuit);
            Bind("openmini", IdOpenMini, cfgOpenMini);
            UpdateMouseHook();
        }

        void Bind(string action, int id, string raw)
        {
            int button;
            if (TryParseMouse(raw, out button))
            {
                mouseActions[button] = action;
                Log(string.Format("mouse {0}='{1}' bound", action, raw));
                return;
            }
            Register(action, id, raw);
        }

        void Register(string action, int id, string raw)
        {
            uint mods, vk;
            string error;
            if (!TryParseHotkey(raw, out mods, out vk, out error))
            {
                if (error != "empty") Log(string.Format("hotkey {0}='{1}' invalid: {2}", action, raw, error));
                else Log(string.Format("hotkey {0} disabled", action));
                return;
            }
            var ok = Native.RegisterHotKey(Handle, id, mods, vk);
            Log(string.Format("hotkey {0}='{1}' registered={2}", action, raw, ok));
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                try
                {
                    var id = m.WParam.ToInt32();
                    Log("hotkey received id=" + id);
                    if (id == IdToggle) RunAction("toggle");
                    else if (id == IdFollow) RunAction("follow");
                    else if (id == IdQuit) ExitApp();
                    else if (id == IdOpenMini) RunAction("openmini");
                }
                catch (Exception ex) { Log("hotkey error: " + ex.Message); }
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            Native.UnregisterHotKey(Handle, IdToggle);
            Native.UnregisterHotKey(Handle, IdFollow);
            Native.UnregisterHotKey(Handle, IdQuit);
            Native.UnregisterHotKey(Handle, IdOpenMini);
            DestroyHandle();
        }
    }

    // ---------------------------------------------------------------- settings form

    sealed class SettingsForm : Form
    {
        readonly TextBox toggleBox;
        readonly TextBox followBox;
        readonly TextBox quitBox;
        readonly TextBox offsetBox;

        public string ToggleText { get { return toggleBox.Text.Trim(); } }
        public string FollowText { get { return followBox.Text.Trim(); } }
        public string QuitText { get { return quitBox.Text.Trim(); } }
        public int OffsetY
        {
            get
            {
                int value;
                return int.TryParse(offsetBox.Text.Trim(), out value) ? value : 24;
            }
        }

        public SettingsForm()
        {
            Text = "DSH 折叠热键 · 设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(460, 262);
            Font = new Font("Microsoft YaHei UI", 9f);

            AddRow("切换 主窗 / 小窗", 16, out toggleBox, cfgToggle);
            AddRow("小窗跟随鼠标", 56, out followBox, cfgFollow);
            AddRow("退出热键", 96, out quitBox, cfgQuit);

            var offsetLabel = new Label();
            offsetLabel.Text = "跟随纵向偏移";
            offsetLabel.SetBounds(16, 138, 120, 22);
            Controls.Add(offsetLabel);

            offsetBox = new TextBox();
            offsetBox.Text = cfgOffsetY.ToString();
            offsetBox.SetBounds(150, 135, 70, 24);
            Controls.Add(offsetBox);

            var hint = new Label();
            hint.Text = "写法：Ctrl/Alt/Shift/Win + 按键（如 Alt+`、Ctrl+Alt+D、Alt+F9）；鼠标侧键直接写 XButton1 / XButton2。留空 = 关闭该热键。";
            hint.SetBounds(16, 170, 430, 36);
            hint.ForeColor = Color.Gray;
            Controls.Add(hint);

            var save = new Button();
            save.Text = "保存并生效";
            save.SetBounds(210, 214, 110, 30);
            save.Click += delegate
            {
                string error;
                Log(string.Format("settings save: toggle='{0}' follow='{1}' quit='{2}' offset='{3}'",
                    toggleBox.Text, followBox.Text, quitBox.Text, offsetBox.Text));
                if (!Validate(toggleBox.Text, out error)) { Fail("「切换 主窗/小窗」", error); return; }
                if (!Validate(followBox.Text, out error)) { Fail("「小窗跟随鼠标」", error); return; }
                if (!Validate(quitBox.Text, out error)) { Fail("「退出热键」", error); return; }
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(save);
            AcceptButton = save;

            var defaults = new Button();
            defaults.Text = "恢复默认";
            defaults.SetBounds(330, 214, 80, 30);
            defaults.Click += delegate
            {
                toggleBox.Text = DefaultToggle;
                followBox.Text = DefaultFollow;
                quitBox.Text = DefaultQuit;
                offsetBox.Text = "24";
            };
            Controls.Add(defaults);

            var cancel = new Button();
            cancel.Text = "取消";
            cancel.SetBounds(120, 214, 80, 30);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);
            CancelButton = cancel;
        }

        bool Validate(string raw, out string error)
        {
            return ValidateText(raw, out error);
        }

        static void Fail(string field, string error)
        {
            MessageBox.Show(field + "：" + error, "热键写法有问题", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void AddRow(string label, int top, out TextBox box, string value)
        {
            var text = new Label();
            text.Text = label;
            text.SetBounds(16, top + 3, 120, 22);
            Controls.Add(text);
            box = new TextBox();
            box.Text = value;
            box.SetBounds(150, top, 290, 24);
            Controls.Add(box);
        }
    }

    // ---------------------------------------------------------------- main

    [STAThread]
    static void Main(string[] args)
    {
        try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { try { Native.SetProcessDPIAware(); } catch { } }
        EnsureConfig();
        LoadConfig();

        var mode = args.Length > 0 ? args[0].ToLowerInvariant() : "";

        if (mode == "--status")
        {
            var main = FindMain();
            var mini = FindMini();
            Log(string.Format("status: main={0} '{1}' visible={2}; mini={3} '{4}' visible={5}",
                main, main == IntPtr.Zero ? "" : TitleOf(main), main != IntPtr.Zero && Native.IsWindowVisible(main),
                mini, mini == IntPtr.Zero ? "" : TitleOf(mini), mini != IntPtr.Zero && Native.IsWindowVisible(mini)));
            return;
        }
        if (mode == "--selftest")
        {
            using (var probe = new SettingsForm())
            {
                string e1, e2, e3;
                var ok1 = ValidateText(probe.ToggleText, out e1);
                var ok2 = ValidateText(probe.FollowText, out e2);
                var ok3 = ValidateText(probe.QuitText, out e3);
                Log(string.Format("selftest toggle='{0}' ok={1} {2}", probe.ToggleText, ok1, e1));
                Log(string.Format("selftest follow='{0}' ok={1} {2}", probe.FollowText, ok2, e2));
                Log(string.Format("selftest quit='{0}' ok={1} {2}", probe.QuitText, ok3, e3));
            }
            return;
        }
        if (mode == "--toggle")
        {
            ToggleCore();
            for (int i = 0; i < 50 && opening; i++) System.Threading.Thread.Sleep(200);
            return;
        }
        if (mode == "--follow") { FollowCore(); return; }

        bool created;
        using (var mutex = new Mutex(true, "Local\\DshHudHotkey", out created))
        {
            if (!created) return;
            Application.EnableVisualStyles();
            RaiseProcessPriority();
            Log("start; config: toggle=" + cfgToggle + ", follow=" + cfgFollow + ", quit=" + cfgQuit);
            BuildTray();
            dispatcher = new Control();
            StartWorker();
            BuildWhale();
            followTimer = new System.Windows.Forms.Timer();
            followTimer.Interval = 16;
            followTimer.Tick += FollowTick;
            followTimer.Start();
            var dispatcherHandle = dispatcher.Handle;
            using (window = new HotkeyWindow())
            {
                window.ApplyConfig();
                var stamp = File.Exists(ConfigPath) ? File.GetLastWriteTimeUtc(ConfigPath) : DateTime.MinValue;
                var timer = new System.Windows.Forms.Timer();
                timer.Interval = 2000;
                timer.Tick += delegate
                {
                    try
                    {
                        var now = File.Exists(ConfigPath) ? File.GetLastWriteTimeUtc(ConfigPath) : DateTime.MinValue;
                        if (now == stamp) return;
                        stamp = now;
                        LoadConfig();
                        Log("config changed: toggle=" + cfgToggle + ", follow=" + cfgFollow + ", quit=" + cfgQuit);
                        window.ApplyConfig();
                    }
                    catch (Exception ex) { Log("reload failed: " + ex.Message); }
                };
                timer.Start();
                Application.Run(new ApplicationContext());
                timer.Stop();
            }
            if (mouseHook != IntPtr.Zero) { Native.UnhookWindowsHookEx(mouseHook); mouseHook = IntPtr.Zero; }
            Log("stopped");
        }
    }
}
