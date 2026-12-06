// PomoBlock - A Pomodoro timer that locks the screen when the work period ends.
// MIT License. To build: build.ps1 (only needs the .NET Framework 4 that ships with Windows).
// Note: this file is written in C# 5 so it compiles with the csc.exe bundled with Windows.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PomoBlock
{
    internal static class Program
    {
        public static bool TestMode;

        [STAThread]
        private static void Main(string[] args)
        {
            foreach (string a in args)
            {
                if (string.Equals(a, "--test", StringComparison.OrdinalIgnoreCase)) TestMode = true;
            }

            // Allow only a single instance.
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "PomoBlock_SingleInstance_Mutex", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("PomoBlock is already running.", "PomoBlock", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                // If a previous run crashed during a lock, restore the settings.
                PolicyGuard.RestoreAll();

                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                {
                    LockController.EmergencyRelease();
                    MessageBox.Show("Unexpected error: " + e.Exception.Message, "PomoBlock", MessageBoxButtons.OK, MessageBoxIcon.Error);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
                {
                    LockController.EmergencyRelease();
                };
                Application.ApplicationExit += delegate { LockController.EmergencyRelease(); };

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try
                {
                    Application.Run(new MainForm());
                }
                finally
                {
                    LockController.EmergencyRelease();
                }
            }
        }
    }

    // ------------------------------------------------------------------
    // Main window: work timer
    // ------------------------------------------------------------------
    internal sealed class MainForm : Form
    {
        private readonly Label timeLabel;
        private readonly Label statusLabel;
        private readonly NumericUpDown workMinutes;
        private readonly NumericUpDown lockSeconds;
        private readonly CheckBox autoRepeat;
        private readonly Button startButton;
        private readonly Button resetButton;
        private readonly System.Windows.Forms.Timer tick;
        private readonly NotifyIcon tray;

        private bool running;
        private DateTime workEndUtc;
        private TimeSpan remaining;
        private bool warned;
        private int completedCount;

        private static readonly int WarnSeconds = 30;

        public MainForm()
        {
            Text = "PomoBlock";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(380, 300);
            BackColor = Color.FromArgb(20, 20, 20);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 10f);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            timeLabel = new Label();
            timeLabel.Font = new Font("Segoe UI", 54f, FontStyle.Bold);
            timeLabel.TextAlign = ContentAlignment.MiddleCenter;
            timeLabel.SetBounds(0, 10, 380, 100);
            Controls.Add(timeLabel);

            statusLabel = new Label();
            statusLabel.TextAlign = ContentAlignment.MiddleCenter;
            statusLabel.ForeColor = Color.FromArgb(170, 170, 170);
            statusLabel.SetBounds(0, 110, 380, 24);
            Controls.Add(statusLabel);

            Label l1 = new Label();
            l1.Text = "Work time (min):";
            l1.SetBounds(40, 148, 180, 24);
            Controls.Add(l1);
            workMinutes = new NumericUpDown();
            workMinutes.Minimum = 1; workMinutes.Maximum = 180; workMinutes.Value = 20;
            workMinutes.SetBounds(240, 146, 100, 24);
            workMinutes.ValueChanged += delegate { if (!running) ResetTimer(); };
            Controls.Add(workMinutes);

            Label l2 = new Label();
            l2.Text = "Lock time (sec):";
            l2.SetBounds(40, 180, 180, 24);
            Controls.Add(l2);
            lockSeconds = new NumericUpDown();
            lockSeconds.Minimum = 10; lockSeconds.Maximum = 900; lockSeconds.Value = 60;
            lockSeconds.SetBounds(240, 178, 100, 24);
            Controls.Add(lockSeconds);

            autoRepeat = new CheckBox();
            autoRepeat.Text = "Automatically restart after the lock";
            autoRepeat.Checked = true;
            autoRepeat.SetBounds(40, 210, 300, 24);
            Controls.Add(autoRepeat);

            startButton = MakeButton("Start", 40, 246);
            startButton.Click += delegate { if (running) Pause(); else Start(); };
            resetButton = MakeButton("Reset", 200, 246);
            resetButton.Click += delegate { Pause(); ResetTimer(); };

            tray = new NotifyIcon();
            tray.Icon = Icon ?? SystemIcons.Application;
            tray.Text = "PomoBlock";
            tray.Visible = true;
            tray.DoubleClick += delegate { Show(); WindowState = FormWindowState.Normal; Activate(); };

            tick = new System.Windows.Forms.Timer();
            tick.Interval = 250;
            tick.Tick += OnTick;

            if (Program.TestMode)
            {
                statusLabel.Text = "TEST MODE: 5 s work, 10 s lock";
                autoRepeat.Checked = false;
                Shown += delegate { Start(); };
            }
            ResetTimer();
        }

        private Button MakeButton(string text, int x, int y)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = Color.FromArgb(45, 45, 45);
            b.ForeColor = Color.White;
            b.SetBounds(x, y, 140, 36);
            Controls.Add(b);
            return b;
        }

        private TimeSpan WorkDuration
        {
            get { return Program.TestMode ? TimeSpan.FromSeconds(5) : TimeSpan.FromMinutes((double)workMinutes.Value); }
        }

        private TimeSpan LockDuration
        {
            get { return Program.TestMode ? TimeSpan.FromSeconds(10) : TimeSpan.FromSeconds((double)lockSeconds.Value); }
        }

        private void ResetTimer()
        {
            remaining = WorkDuration;
            warned = false;
            UpdateLabel();
            if (!Program.TestMode) statusLabel.Text = completedCount > 0 ? ("Completed: " + completedCount) : "Ready";
        }

        private void Start()
        {
            if (remaining <= TimeSpan.Zero) remaining = WorkDuration;
            workEndUtc = DateTime.UtcNow + remaining;
            running = true;
            tick.Start();
            startButton.Text = "Pause";
            workMinutes.Enabled = lockSeconds.Enabled = false;
            if (!Program.TestMode) statusLabel.Text = "Focus time";
        }

        private void Pause()
        {
            if (!running) return;
            remaining = workEndUtc - DateTime.UtcNow;
            if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
            running = false;
            tick.Stop();
            startButton.Text = "Resume";
            workMinutes.Enabled = lockSeconds.Enabled = true;
            if (!Program.TestMode) statusLabel.Text = "Paused";
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (!running) return;
            remaining = workEndUtc - DateTime.UtcNow;
            if (!warned && remaining.TotalSeconds <= WarnSeconds && WorkDuration.TotalSeconds > WarnSeconds)
            {
                warned = true;
                tray.ShowBalloonTip(5000, "PomoBlock", WarnSeconds + " seconds until the screen locks. Save your work!", ToolTipIcon.Warning);
            }
            if (remaining <= TimeSpan.Zero)
            {
                remaining = TimeSpan.Zero;
                UpdateLabel();
                running = false;
                tick.Stop();
                BeginLock();
                return;
            }
            UpdateLabel();
        }

        private void BeginLock()
        {
            statusLabel.Text = "Break!";
            LockController.Run(LockDuration);   // blocks here until the lock ends (modal)
            completedCount++;
            startButton.Text = "Start";
            workMinutes.Enabled = lockSeconds.Enabled = true;
            ResetTimer();
            if (Program.TestMode) { Close(); return; }
            if (autoRepeat.Checked) Start();
            else
            {
                Show();
                WindowState = FormWindowState.Normal;
                Activate();
            }
        }

        private void UpdateLabel()
        {
            TimeSpan t = remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining;
            int totalSec = (int)Math.Ceiling(t.TotalSeconds);
            timeLabel.Text = string.Format("{0:00}:{1:00}", totalSec / 60, totalSec % 60);
            tray.Text = "PomoBlock - " + timeLabel.Text;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (LockController.IsLocked && e.CloseReason != CloseReason.WindowsShutDown)
            {
                e.Cancel = true;
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            tray.Visible = false;
            tray.Dispose();
            base.OnFormClosed(e);
        }
    }

    // ------------------------------------------------------------------
    // Lock screen management
    // ------------------------------------------------------------------
    internal static class LockController
    {
        private static volatile bool locked;
        private static readonly object releaseSync = new object();
        private static List<LockForm> forms = new List<LockForm>();
        private static DateTime endUtc;
        private static System.Threading.Timer failsafe;
        private static System.Windows.Forms.Timer uiTimer;

        public static bool IsLocked { get { return locked; } }

        public static void Run(TimeSpan duration)
        {
            if (locked) return;
            endUtc = DateTime.UtcNow + duration;
            locked = true;

            PolicyGuard.Apply();
            InputBlocker.Install();
            KillTaskManager();

            // Safety net independent of the countdown logic: always unlock at duration + 5 s.
            failsafe = new System.Threading.Timer(FailsafeCallback, null, duration + TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(-1));

            Cursor.Hide();
            forms = new List<LockForm>();
            foreach (Screen s in Screen.AllScreens)
            {
                LockForm f = new LockForm(s.Bounds, s.Primary);
                forms.Add(f);
                f.Show();
            }

            uiTimer = new System.Windows.Forms.Timer();
            uiTimer.Interval = 100;
            uiTimer.Tick += OnUiTick;
            uiTimer.Start();
            OnUiTick(null, EventArgs.Empty);

            // Pump messages until the lock ends.
            try
            {
                while (locked)
                {
                    Application.DoEvents();
                    Thread.Sleep(15);
                }
            }
            finally
            {
                Finish();
            }
        }

        private static void OnUiTick(object sender, EventArgs e)
        {
            TimeSpan left = endUtc - DateTime.UtcNow;
            if (left <= TimeSpan.Zero)
            {
                locked = false;
                return;
            }
            int sec = (int)Math.Ceiling(left.TotalSeconds);
            string text = string.Format("{0:00}:{1:00}", sec / 60, sec % 60);
            for (int i = 0; i < forms.Count; i++)
            {
                forms[i].SetTime(text);
                forms[i].KeepOnTop();
            }
            if (forms.Count > 0) forms[0].ForceForeground();
            KillTaskManager();
        }

        private static void Finish()
        {
            locked = false;
            if (uiTimer != null) { uiTimer.Stop(); uiTimer.Dispose(); uiTimer = null; }
            if (failsafe != null) { failsafe.Dispose(); failsafe = null; }
            foreach (LockForm f in forms)
            {
                try { f.AllowClose(); f.Close(); f.Dispose(); } catch { }
            }
            forms.Clear();
            InputBlocker.Uninstall();
            PolicyGuard.RestoreAll();
            Cursor.Show();
        }

        private static void FailsafeCallback(object state)
        {
            // Background thread: give input back no matter what the UI is doing.
            locked = false;
            InputBlocker.Disable();
            try { PolicyGuard.RestoreAll(); } catch { }
            // If the UI does not recover within 10 s, kill the process (never leave the user locked).
            Thread.Sleep(10000);
            if (forms.Count > 0)
            {
                try { PolicyGuard.RestoreAll(); } catch { }
                Process.GetCurrentProcess().Kill();
            }
        }

        public static void EmergencyRelease()
        {
            lock (releaseSync)
            {
                locked = false;
                try { InputBlocker.Disable(); } catch { }
                try { PolicyGuard.RestoreAll(); } catch { }
            }
        }

        private static void KillTaskManager()
        {
            try
            {
                foreach (Process p in Process.GetProcessesByName("Taskmgr"))
                {
                    try { p.Kill(); } catch { }
                }
            }
            catch { }
        }
    }

    internal sealed class LockForm : Form
    {
        private readonly Label time;
        private bool allowClose;

        public LockForm(Rectangle bounds, bool primary)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            BackColor = Color.Black;
            ForeColor = Color.White;
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            Cursor = Cursors.Default;

            time = new Label();
            time.Dock = DockStyle.Fill;
            time.TextAlign = ContentAlignment.MiddleCenter;
            time.BackColor = Color.Black;
            time.ForeColor = Color.White;
            float size = Math.Max(48f, bounds.Height / 5f);
            time.Font = new Font("Segoe UI", size, FontStyle.Bold, GraphicsUnit.Pixel);
            Controls.Add(time);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00000008; // WS_EX_TOPMOST
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW (hidden from the Alt+Tab list)
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            KeepOnTop();
        }

        public void SetTime(string text)
        {
            if (time.Text != text) time.Text = text;
        }

        public void KeepOnTop()
        {
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height, Native.SWP_SHOWWINDOW);
        }

        public void ForceForeground()
        {
            if (Native.GetForegroundWindow() == Handle) return;
            IntPtr fg = Native.GetForegroundWindow();
            uint dummy;
            uint fgThread = Native.GetWindowThreadProcessId(fg, out dummy);
            uint myThread = Native.GetCurrentThreadId();
            if (fgThread != myThread && fgThread != 0)
            {
                Native.AttachThreadInput(myThread, fgThread, true);
                Native.SetForegroundWindow(Handle);
                Native.AttachThreadInput(myThread, fgThread, false);
            }
            else
            {
                Native.SetForegroundWindow(Handle);
            }
            Activate();
        }

        public void AllowClose() { allowClose = true; }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!allowClose && e.CloseReason != CloseReason.WindowsShutDown)
            {
                e.Cancel = true;
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_SYSCOMMAND = 0x0112;
            const int SC_CLOSE = 0xF060, SC_MINIMIZE = 0xF020, SC_MOVE = 0xF010;
            if (m.Msg == WM_SYSCOMMAND && !allowClose)
            {
                int cmd = m.WParam.ToInt32() & 0xFFF0;
                if (cmd == SC_CLOSE || cmd == SC_MINIMIZE || cmd == SC_MOVE) return;
            }
            base.WndProc(ref m);
        }
    }

    // ------------------------------------------------------------------
    // Keyboard and mouse blocking (low-level hooks)
    // ------------------------------------------------------------------
    internal static class InputBlocker
    {
        // Delegates must live in static fields, otherwise the GC collects them and the hook crashes.
        private static readonly Native.LowLevelProc keyboardProc = KeyboardHook;
        private static readonly Native.LowLevelProc mouseProc = MouseHook;
        private static IntPtr keyboardHook = IntPtr.Zero;
        private static IntPtr mouseHook = IntPtr.Zero;
        private static volatile bool active;

        public static void Install()
        {
            active = true;
            IntPtr hMod = Native.GetModuleHandle(null);
            if (keyboardHook == IntPtr.Zero) keyboardHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, keyboardProc, hMod, 0);
            if (mouseHook == IntPtr.Zero) mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, mouseProc, hMod, 0);
        }

        public static void Disable() { active = false; }

        public static void Uninstall()
        {
            active = false;
            if (keyboardHook != IntPtr.Zero) { Native.UnhookWindowsHookEx(keyboardHook); keyboardHook = IntPtr.Zero; }
            if (mouseHook != IntPtr.Zero) { Native.UnhookWindowsHookEx(mouseHook); mouseHook = IntPtr.Zero; }
        }

        private static IntPtr KeyboardHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && active) return (IntPtr)1;   // swallow every key
            return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }

        private static IntPtr MouseHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && active) return (IntPtr)1;   // swallow every mouse event
            return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }
    }

    // ------------------------------------------------------------------
    // Temporarily disables the escape routes in the Ctrl+Alt+Del menu.
    // Backs up only the values it changes and restores them exactly.
    // Silently skipped when not running as administrator.
    // ------------------------------------------------------------------
    internal static class PolicyGuard
    {
        private const string SystemKey = @"Software\Microsoft\Windows\CurrentVersion\Policies\System";
        private const string ExplorerKey = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
        private const string BackupKey = @"Software\PomoBlock\PolicyBackup";
        private const string Absent = "<absent>";

        private static readonly string[][] Targets = new string[][]
        {
            new string[] { SystemKey, "DisableTaskMgr" },
            new string[] { SystemKey, "DisableLockWorkstation" },
            new string[] { SystemKey, "DisableChangePassword" },
            new string[] { ExplorerKey, "NoLogoff" },
        };

        public static void Apply()
        {
            foreach (string[] t in Targets)
            {
                try { ApplyOne(t[0], t[1]); } catch { }
            }
        }

        private static void ApplyOne(string keyPath, string name)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(keyPath))
            using (RegistryKey backup = Registry.CurrentUser.CreateSubKey(BackupKey))
            {
                if (key == null || backup == null) return;
                string id = keyPath + "|" + name;
                if (backup.GetValue(id) == null)
                {
                    object original = key.GetValue(name);
                    backup.SetValue(id, original == null ? Absent : Convert.ToString(original));
                }
                key.SetValue(name, 1, RegistryValueKind.DWord);
            }
        }

        public static void RestoreAll()
        {
            RegistryKey backup = null;
            try
            {
                backup = Registry.CurrentUser.OpenSubKey(BackupKey, true);
                if (backup == null) return;
                foreach (string id in backup.GetValueNames())
                {
                    try
                    {
                        string[] parts = id.Split('|');
                        if (parts.Length != 2) { backup.DeleteValue(id, false); continue; }
                        string original = Convert.ToString(backup.GetValue(id));
                        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(parts[0], true))
                        {
                            if (key != null)
                            {
                                if (original == Absent) key.DeleteValue(parts[1], false);
                                else
                                {
                                    int v;
                                    if (int.TryParse(original, out v)) key.SetValue(parts[1], v, RegistryValueKind.DWord);
                                    else key.SetValue(parts[1], original);
                                }
                            }
                        }
                        backup.DeleteValue(id, false);
                    }
                    catch { }
                }
            }
            catch { }
            finally
            {
                if (backup != null) backup.Dispose();
            }
        }
    }

    internal static class Native
    {
        public const int WH_KEYBOARD_LL = 13;
        public const int WH_MOUSE_LL = 14;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint SWP_SHOWWINDOW = 0x0040;

        public delegate IntPtr LowLevelProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    }
}
