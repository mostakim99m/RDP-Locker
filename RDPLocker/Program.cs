// RDP Locker entry point and controller: first-run setup, lock/unlock flow,
// RDP session watchdog, tray menu (visible only while unlocked), crash restart.
using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using Suite.Shared;

namespace RDPLocker
{
    sealed class LockerContext : ApplicationContext
    {
        readonly LockerConfig cfg;
        readonly LockWindow window;
        readonly NotifyIcon tray;
        readonly ToolStripMenuItem startupItem;
        readonly TrayMenu menu;

        // Catppuccin colours for the shared dark menu
        static readonly Palette MenuPalette = new Palette
        {
            Bg = Theme.Bg, Surface = Theme.Card, Surface2 = Theme.Bg, Border = ColorTranslator.FromHtml("#45475a"),
            Accent = Theme.Accent, AccentStrong = Theme.Accent, AccentDim = ColorTranslator.FromHtml("#313244"),
            Green = Theme.Success, GreenStrong = Theme.Success, Red = Theme.Error, RedStrong = Theme.Error,
            Yellow = ColorTranslator.FromHtml("#f9e2af"), Orange = ColorTranslator.FromHtml("#fab387"),
            Text = Theme.Text, Muted = Theme.Muted, Faint = Theme.Muted,
        };
        readonly System.Threading.Timer sessionTimer;
        readonly uint? sessionId;
        bool exiting;

        public LockerContext(LockerConfig config)
        {
            cfg = config;
            window = new LockWindow(cfg);
            window.UnlockAccepted += Unlock;
            window.PanicAccepted += PanicExit;
            window.CreateControl();
            IntPtr handle = window.Handle;   // so the watchdog can marshal onto the UI thread

            menu = new TrayMenu(MenuPalette);
            menu.Add("Lock Now", "lock", Theme.Accent, () => Lock("Manual lock via tray"));
            startupItem = menu.Add("Start with Windows", cfg.StartWithWindows ? "toggle-on" : "toggle-off",
                                   cfg.StartWithWindows ? Theme.Success : Theme.Muted, ToggleStartup);
            menu.Add("Change Unlock Password…", "key", Palette.Dark.Yellow, ChangePassword);
            menu.Separator();
            menu.Add("About", "info", Theme.Accent, () => DarkDialog.Message($"About {AppInfo.Name}",
                $"{AppInfo.Name} {AppInfo.Version} (native)\n\nDeveloped by {AppInfo.Developer}\n\n" +
                "A secure RDP / local session lock screen with Task Manager lockdown, hotkey blocking and an RDP-disconnect watchdog.", "info", TrayImage()));
            menu.Add("Exit (panic password)", "close", Theme.Error, ExitRequest);
            tray = new NotifyIcon { Icon = AppIcons.ToIcon(TrayImage()), Text = $"{AppInfo.Name} (unlocked)", ContextMenuStrip = menu.Strip, Visible = false };

            // Keep the startup entry pointing at this exe (also replaces a Python entry).
            if (cfg.StartWithWindows && !CrashRestart.IsRestart)
                new Thread(() => Startup.Set(true)) { IsBackground = true }.Start();

            sessionId = SessionState.CurrentSessionId();
            sessionTimer = new System.Threading.Timer(state => CheckSession(), null, 250, 250);

            Lock("Application startup");
        }

        static Bitmap TrayImage()
        {
            var bmp = new Bitmap(64, 64);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var path = Ui.RoundRect(new RectangleF(2, 2, 59, 59), 14))
                {
                    using (var b = new SolidBrush(Theme.Card)) g.FillPath(b, path);
                    using (var p = new Pen(Theme.Accent, 3)) g.DrawPath(p, path);
                }
                using (var f = Fonts.Ui(20f, FontStyle.Bold)) using (var b = new SolidBrush(Theme.Accent))
                using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString("RL", f, b, new RectangleF(0, 2, 64, 62), fmt);
            }
            return bmp;
        }

        // ── RDP session watchdog (thread-pool timer → UI thread) ────────
        void CheckSession()
        {
            if (exiting || window.Locked || sessionId == null) return;
            if (SessionState.IsActive(sessionId.Value)) return;
            try { window.BeginInvoke((Action)(() => { if (!window.Locked) Lock("RDP session disconnected/changed"); })); } catch { }
        }

        // ── lock / unlock ────────────────────────────────────────────────
        void Lock(string reason)
        {
            if (exiting) return;
            Log.Info("LOCK: " + reason);
            TaskManagerSwitch.SetDisabled(true);
            KeyboardBlocker.Stop();
            KeyboardBlocker.Start();
            tray.Visible = false;
            window.ShowLocked();
        }

        void Unlock()
        {
            TaskManagerSwitch.SetDisabled(false);
            KeyboardBlocker.Stop();
            window.HideUnlocked();
            tray.Visible = true;
        }

        public void RestoreSystem()
        {
            try { TaskManagerSwitch.SetDisabled(false); } catch { }
            try { KeyboardBlocker.Stop(); } catch { }
        }

        void PanicExit()
        {
            exiting = true;
            sessionTimer.Dispose();
            RestoreSystem();
            tray.Visible = false;
            tray.Dispose();
            window.CloseForExit();
            ExitThread();
        }

        // ── tray actions (only reachable while unlocked) ─────────────────
        void ExitRequest()
        {
            string entered = DarkDialog.Ask(AppInfo.Name, "Enter the PANIC password to fully exit the application:");
            if (entered == null) return;
            if (cfg.CheckPanic(entered)) { Log.Info("PANIC: exit via tray."); PanicExit(); }
            else DarkDialog.Message(AppInfo.Name, "Incorrect panic password. Exit cancelled.", "error");
        }

        void ToggleStartup()
        {
            bool on = !cfg.StartWithWindows;
            Startup.Set(on);
            cfg.StartWithWindows = on;
            cfg.Save();
            menu.SetIcon(startupItem, on ? "toggle-on" : "toggle-off", on ? Theme.Success : Theme.Muted);
        }

        void ChangePassword()
        {
            string current = DarkDialog.Ask(AppInfo.Name, "Enter your CURRENT unlock password:");
            if (current == null) return;
            if (!cfg.CheckUnlock(current)) { DarkDialog.Message(AppInfo.Name, "Current password is incorrect.", "error"); return; }
            string error = null;
            while (true)
            {
                string n1 = DarkDialog.Ask(AppInfo.Name, "Enter the NEW unlock password:", error);
                if (n1 == null) return;
                if (n1.Length < AppInfo.MinPasswordLength) { error = $"Password must be at least {AppInfo.MinPasswordLength} characters."; continue; }
                if (cfg.CheckPanic(n1)) { error = "The unlock password must be different from the panic password."; continue; }
                string n2 = DarkDialog.Ask(AppInfo.Name, "Confirm the NEW unlock password:");
                if (n2 == null) return;
                if (n1 != n2) { error = "Passwords did not match."; continue; }
                cfg.SetUnlock(n1);
                cfg.Save();
                DarkDialog.Message(AppInfo.Name, "Unlock password updated.", "success");
                return;
            }
        }
    }

    static class Program
    {
        static LockerContext context;

        /// <summary>Creates the unlock + panic passwords. Null when the user cancels.</summary>
        static LockerConfig FirstRunSetup()
        {
            DarkDialog.Message(AppInfo.Name,
                "First-time setup.\n\nYou will now create:\n" +
                "1) An UNLOCK password (used every time to dismiss the lock screen)\n" +
                "2) A PANIC password (only used to fully quit the program)\n\n" +
                "Keep the panic password private — anyone who knows it can exit the locker.");

            string AskNew(string prompt)
            {
                string error = null;
                while (true)
                {
                    string p1 = DarkDialog.Ask(AppInfo.Name, prompt, error);
                    if (p1 == null) return null;
                    if (p1.Length < AppInfo.MinPasswordLength) { error = $"Password must be at least {AppInfo.MinPasswordLength} characters."; continue; }
                    string p2 = DarkDialog.Ask(AppInfo.Name, "Confirm the same password:");
                    if (p2 == null) return null;
                    if (p1 != p2) { error = "Passwords did not match. Try again."; continue; }
                    return p1;
                }
            }

            string unlock = AskNew("Create your UNLOCK password:");
            if (unlock == null) return null;
            string panic;
            while (true)
            {
                panic = AskNew("Create your PANIC password\n(must be different from the unlock password):");
                if (panic == null) return null;
                if (panic != unlock) break;
                DarkDialog.Message(AppInfo.Name, "The panic password must be different from the unlock password.", "error");
            }
            var cfg = new LockerConfig();
            cfg.SetUnlock(unlock);
            cfg.SetPanic(panic);
            cfg.Save();
            DarkDialog.Message(AppInfo.Name, "Setup complete. The locker will now start.", "success");
            return cfg;
        }

        static void OnCrash(Exception ex)
        {
            Log.Error("Unhandled exception -- restoring system state. " + ex);
            context?.RestoreSystem();
            CrashRestart.Relaunch();
            Environment.Exit(1);
        }

        [STAThread]
        static int Main()
        {
            // After a crash-restart, wait a little for the old process to release the mutex.
            Mutex mutex = null;
            var deadline = DateTime.UtcNow.AddSeconds(CrashRestart.IsRestart ? 8 : 0);
            while (true)
            {
                mutex = new Mutex(true, @"Local\RDPLockerSingleInstance", out bool first);
                if (first) break;
                mutex.Dispose();
                if (DateTime.UtcNow >= deadline) return 0;
                Thread.Sleep(500);
            }

#if NET
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
#endif
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => OnCrash(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => OnCrash(e.ExceptionObject as Exception ?? new Exception("unknown"));

            try
            {
                var cfg = LockerConfig.Load() ?? FirstRunSetup();
                if (cfg == null)
                {
                    DarkDialog.Message(AppInfo.Name, "Setup cancelled — the application will now exit.", "warning");
                    return 0;
                }
                context = new LockerContext(cfg);
                Application.Run(context);
                return 0;
            }
            finally
            {
                context?.RestoreSystem();
                GC.KeepAlive(mutex);
            }
        }
    }
}
