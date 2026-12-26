using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Diagnostics;
using Timer = System.Windows.Forms.Timer;
using System.Reflection;

[assembly: AssemblyTitle("翻页笔助手")]
[assembly: AssemblyDescription("GalPen · Windows 翻页笔游戏助手")]
[assembly: AssemblyVersion("1.2.0.0")]
class GalPen : NativeWindow, IDisposable
{
    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll")]
    static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    delegate void ForegroundProc(IntPtr hook, uint evt, IntPtr h, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")]
    static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, ForegroundProc fn, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")]
    static extern bool UnhookWinEvent(IntPtr hook);
    [StructLayout(LayoutKind.Sequential)]
    struct RawDevice
    {
        public IntPtr handle;
        public uint type;
    }

    [DllImport("user32.dll")]
    static extern uint GetRawInputDeviceList([Out] RawDevice[] list, ref uint count, uint size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint GetRawInputDeviceInfo(IntPtr h, uint cmd, StringBuilder b, ref uint size);
    [DllImport("user32.dll")]
    static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll")]
    static extern uint SendInput(uint count, Input[] data, int size);
    [StructLayout(LayoutKind.Sequential)]
    struct Input
    {
        public uint type;
        public Payload data;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct Payload
    {
        [FieldOffset(0)]
        public Keyboard kb;
        [FieldOffset(0)]
        public Mouse mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Keyboard
    {
        public ushort vk, scan;
        public uint flags, time;
        public UIntPtr extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Mouse
    {
        public int x, y;
        public uint data, flags, time;
        public UIntPtr extra;
    }

    // These are the virtual keys reported by the presenter in keyboard mode.
    internal static readonly Keys[] source =
    {
        Keys.PageDown,
        Keys.PageUp,
        Keys.Tab
    };
    static readonly string[] label =
    {
        "下一页   ·   Page Down",
        "上一页   ·   Page Up",
        "播放键   ·   Tab"
    };
    internal static readonly Keys[] choices =
    {
        Keys.Enter,
        Keys.Down,
        Keys.Up,
        Keys.Left,
        Keys.Right,
        Keys.Escape,
        Keys.LButton,
        Keys.RButton,
        Keys.Space,
        Keys.None
    };
    internal static readonly string[] names =
    {
        "确认 / 继续    Enter",
        "向下    ↓",
        "向上    ↑",
        "向左    ←",
        "向右    →",
        "返回    Esc",
        "鼠标左键（当前位置）",
        "鼠标右键",
        "空格    Space",
        "保留原键"
    };
    static Preferences settings = new Preferences();
    static int[] preset { get { return settings.Bindings; } }

    bool SavePreferences(Preferences next)
    {
        try { next.Save(Preferences.FileName); }
        catch (Exception ex)
        {
            MessageBox.Show("无法保存设置，请检查文件夹权限。\n" + ex.Message, "GalPen");
            return false;
        }
        settings = next;
        for (int i = 0; i < rows.Length; i++) SetChoice(i, preset[i]);
        UpdateKeys(true);
        return true;
    }
    bool[] bound = new bool[3];
    bool connected, paused, disposed;
    IntPtr target, hook;
    string game = "";
    ForegroundProc watch;
    NotifyIcon tray;
    ToolStripMenuItem status;
    ToolStripMenuItem[] rows = new ToolStripMenuItem[3];
    Timer timer = new Timer
    {
        Interval = 500
    }, release = new Timer
    {
        Interval = 50
    };
    Keys held;
    // Presence gates the hotkeys. RegisterHotKey cannot distinguish keyboards.
    static bool HasPen()
    {
        uint n = 0, size = (uint)Marshal.SizeOf(typeof(RawDevice));
        if (GetRawInputDeviceList(null, ref n, size) != 0 || n == 0)
            return false;
        var list = new RawDevice[n + 4];
        n = (uint)list.Length;
        uint actual = GetRawInputDeviceList(list, ref n, size);
        if (actual == uint.MaxValue)
            return false;
        for (int i = 0; i < actual; i++)
        {
            if (list[i].type != 1)
                continue;
            uint len = 512;
            var b = new StringBuilder(512);
            if (GetRawInputDeviceInfo(list[i].handle, 0x20000007, b, ref len) != uint.MaxValue && b.ToString().IndexOf("VID_1EA7&PID_1066", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }

        return false;
    }

    static string GameOf(IntPtr h)
    {
        uint pid;
        if (h == IntPtr.Zero || GetWindowThreadProcessId(h, out pid) == 0)
            return "";
        try
        {
            using (var p = Process.GetProcessById((int)pid))
            {
                return settings.Games.Match(p.ProcessName, () => p.MainModule.FileName);
            }
        }
        catch (ArgumentException)
        {
        }
        catch (InvalidOperationException)
        {
        }
        catch (System.ComponentModel.Win32Exception)
        {
        }

        return "";
    }

    static bool Send(Keys k, bool up)
    {
        Input x = new Input();
        if (k == Keys.LButton || k == Keys.RButton)
        {
            x.data.mouse.flags = (uint)((k == Keys.LButton ? 2 : 8) * (up ? 2 : 1));
        }
        else
        {
            x.type = 1;
            x.data.kb.vk = (ushort)k;
            x.data.kb.scan = (ushort)MapVirtualKey((uint)k, 0);
            x.data.kb.flags = (uint)((k >= Keys.Left && k <= Keys.Down ? 1 : 0) + (up ? 2 : 0));
        }

        return SendInput(1, new Input[] { x }, Marshal.SizeOf(typeof(Input))) == 1;
    }

    void Release()
    {
        release.Stop();
        if (held != Keys.None)
        {
            Send(held, true);
            held = Keys.None;
        }
    }

    void Tap(int i)
    {
        if (i < 0 || i >= 3 || !bound[i] || target == IntPtr.Zero || target != GetForegroundWindow() || paused || !connected)
            return;
        Keys k = choices[preset[i]];
        if (k == Keys.None)
            return;
        Release();
        if (Send(k, false))
        {
            held = k;
            release.Start();
        }
        else
            tray.ShowBalloonTip(3000, "发送按键失败", "请检查游戏和助手是否以相同权限运行。", ToolTipIcon.Warning);
    }

    void UpdateKeys(bool force)
    {
        if (disposed)
            return;
        IntPtr h = GetForegroundWindow();
        if (force || h != target)
        {
            Release();
            target = h;
            game = GameOf(h);
        }

        bool active = !paused && connected && game != "";
        bool conflict = false;
        for (int i = 0; i < 3; i++)
        {
            bool want = active && choices[preset[i]] != Keys.None;
            if (bound[i] && !want)
            {
                UnregisterHotKey(Handle, 100 + i);
                bound[i] = false;
            }

            // MOD_NOREPEAT prevents holding a button from skipping multiple lines.
            if (!bound[i] && want)
                bound[i] = RegisterHotKey(Handle, 100 + i, 0x4000, (uint)source[i]);
            if (want && !bound[i])
                conflict = true;
        }

        string msg = paused ? "已暂停" : !connected ? "未检测到翻页笔接收器" : !active ? "接收器已连接 · 等待游戏切到前台" : conflict ? "部分按键被其他程序占用" : game + " · 改键已生效";
        if (window != null) window.DeviceStatus(connected, paused);
        status.Text = msg;
        tray.Text = "翻页笔助手  |  " + (msg.Length > 48 ? msg.Substring(0, 47) + "…" : msg);
    }

    void SetChoice(int i, int value)
    {
        preset[i] = value;
        rows[i].Text = label[i] + "    →    " + names[value];
        for (int j = 0; j < choices.Length; j++)
            ((ToolStripMenuItem)rows[i].DropDownItems[j]).Checked = j == value;
    }

    SettingsForm window;
    static EventWaitHandle showRequest;

    void OpenSettings()
    {
        if (window == null)
        {
            window = new SettingsForm(settings, SavePreferences, connected, paused);
            foreach (var row in rows) row.Enabled = false;
            window.FormClosed += (s, e) => {
                window = null;
                foreach (var row in rows) row.Enabled = true;
            };
            window.Show();
        }
        if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
        window.Activate();
    }

    void Help()
    {
        MessageBox.Show("接收器  ·  Wireless Present  " + (connected ? "已连接" : "未连接") + "\n\n仅在已启用的游戏处于前台时改键。键盘的同名键也会生效。\n\n" + rows[0].Text + "\n" + rows[1].Text + "\n" + rows[2].Text + "\n\n在对话画面短按确认键继续，遇到选项时先用方向键移动，再确认。历史记录页需先点「回到游戏」。\n\n右键托盘图标可以更换按键、暂停或退出。按键设置会自动保存。", "翻页笔助手", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    public GalPen()
    {
        CreateHandle(new CreateParams { Caption = "GalPenLocalWindow", Parent = new IntPtr(-3) });
        var menu = new ContextMenuStrip();
        status = new ToolStripMenuItem()
        {
            Enabled = false
        };
        menu.Items.Add(status);
        menu.Items.Add("打开设置", null, (s, e) => OpenSettings());
        menu.Items.Add(new ToolStripSeparator());
        for (int i = 0; i < 3; i++)
        {
            rows[i] = new ToolStripMenuItem();
            for (int j = 0; j < choices.Length; j++)
            {
                int a = i, b = j;
                rows[i].DropDownItems.Add(names[j], null, (s, e) =>
                {
                    var next = settings.Copy();
                    next.Bindings[a] = b;
                    SavePreferences(next);
                });
            }

            menu.Items.Add(rows[i]);
            SetChoice(i, preset[i]);
        }

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("使用说明", null, (s, e) => Help());
        var pause = new ToolStripMenuItem("暂停改键")
        {
            CheckOnClick = true
        };
        pause.CheckedChanged += (s, e) =>
        {
            paused = pause.Checked;
            UpdateKeys(true);
        };
        menu.Items.Add(pause);
        menu.Items.Add("退出助手", null, (s, e) => Application.ExitThread());
        tray = new NotifyIcon
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath),
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.DoubleClick += (s, e) => OpenSettings();
        release.Tick += (s, e) => Release();
        watch = delegate
        {
            UpdateKeys(false);
        };
        hook = SetWinEventHook(3, 3, IntPtr.Zero, watch, 0, 0, 0);
        connected = HasPen();
        UpdateKeys(true);
        timer.Tick += (s, e) =>
        {
            if (showRequest.WaitOne(0)) OpenSettings();
            connected = HasPen();
            UpdateKeys(false);
        };
        timer.Start();
        OpenSettings();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x312)
        {
            Tap((int)m.WParam - 100);
            return;
        }

        base.WndProc(ref m);
    }

    public void Dispose()
    {
        disposed = true;
        if (window != null) window.Close();
        timer.Stop();
        Release();
        if (hook != IntPtr.Zero)
            UnhookWinEvent(hook);
        for (int i = 0; i < 3; i++)
            if (bound[i])
                UnregisterHotKey(Handle, 100 + i);
        tray.Visible = false;
        tray.ContextMenuStrip.Dispose();
        tray.Dispose();
        timer.Dispose();
        release.Dispose();
        DestroyHandle();
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length == 1 && (args[0] == "--check" || args[0] == "--self-test"))
        {
            if (source[0] != Keys.PageDown || choices[preset[0]] != Keys.Down || source[1] != Keys.PageUp || choices[preset[1]] != Keys.Up || source[2] != Keys.Tab || choices[preset[2]] != Keys.Enter)
            {
                Environment.ExitCode = 3;
                return;
            }

            if (Marshal.SizeOf(typeof(Input)) != (IntPtr.Size == 8 ? 40 : 28))
            {
                Environment.ExitCode = 2;
                return;
            }

            if (!Preferences.Test()) { Environment.ExitCode = 4; return; }
            Environment.ExitCode = args[0] == "--check" && !HasPen() ? 1 : 0;
            return;
        }

        bool created;
        using (var mutex = new Mutex(true, @"Local\YuzuGalPen_1EA7_1066", out created))
        {
            Application.EnableVisualStyles();
            bool newEvent;
            using (showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\GalPen_ShowSettings", out newEvent))
            {
                if (!created)
                {
                    if (newEvent)
                        MessageBox.Show("旧版助手正在运行，请右键托盘图标退出旧版，再打开新版。", "GalPen");
                    else
                        showRequest.Set();
                    return;
                }

                try { settings = Preferences.Load(Preferences.FileName); }
                catch (Exception ex) { MessageBox.Show("暂时使用默认设置。\n" + ex.Message, "GalPen"); }
                using (var p = new GalPen())
                    Application.Run();
            }
        }
    }
}
