// RDP Locker UI: the full-screen lock overlay (covers every monitor) and the
// small dark dialogs (setup wizard, password prompts, messages).
using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Suite.Shared;

namespace RDPLocker
{
    static class Theme
    {
        static Color H(string h) => ColorTranslator.FromHtml(h);
        // Catppuccin Mocha inspired, as in the Python version
        public static readonly Color Bg = H("#11111b"), Card = H("#1e1e2e"), Accent = H("#89b4fa"), AccentHover = H("#74c7ec"),
                                     Error = H("#f38ba8"), Success = H("#a6e3a1"), Text = H("#cdd6f4"), Muted = H("#6c7086");

        public static Button Primary(string text)
        {
            var b = new Button
            {
                Text = text, BackColor = Accent, ForeColor = Bg, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                Font = Fonts.Ui(10.5f, FontStyle.Bold), UseVisualStyleBackColor = false,
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = AccentHover;
            return b;
        }

        public static Button Secondary(string text)
        {
            var b = Primary(text);
            b.BackColor = Bg;
            b.ForeColor = Text;
            b.FlatAppearance.MouseOverBackColor = Muted;
            return b;
        }

        public static TextBox PasswordBox(float size)
        {
            return new TextBox
            {
                UseSystemPasswordChar = true, TextAlign = HorizontalAlignment.Center, BorderStyle = BorderStyle.FixedSingle,
                BackColor = Bg, ForeColor = Text, Font = Fonts.Ui(size),
            };
        }
    }

    /// <summary>Borderless, always-on-top dark popup with a 1 px accent edge.</summary>
    sealed class DarkDialog : Form
    {
        readonly Panel card;
        readonly FlowLayoutPanel body;
        readonly FlowLayoutPanel buttons;
        TextBox input;
        public string Result;

        DarkDialog(string title)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ShowInTaskbar = true;
            BackColor = Theme.Accent;              // shows as the 1 px border
            Padding = new Padding(1);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            KeyPreview = true;
            card = new Panel { BackColor = Theme.Card, Padding = new Padding(28, 22, 28, 22), AutoSize = true, Dock = DockStyle.Fill };
            body = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Theme.Card,
                                         Location = new Point(28, 22) };
            buttons = new FlowLayoutPanel { AutoSize = true, BackColor = Theme.Card, Margin = new Padding(0, 18, 0, 0), Anchor = AnchorStyles.None };
            card.Controls.Add(body);
            Controls.Add(card);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Win32.DarkTitleBar(Handle);
            // Windows 11: real rounded corners + accent border drawn by DWM (no 1 px padding needed).
            if (Win32.IsWindows11 && Win32.RoundCorners(Handle, Theme.Accent))
            {
                Padding = Padding.Empty;
                BackColor = Theme.Card;
                roundedByDwm = true;
            }
        }

        bool roundedByDwm;

        // Windows 10 fallback: clip the window to a rounded shape.
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (roundedByDwm || Width <= 0 || Height <= 0) return;
            using (var path = Ui.RoundRect(new RectangleF(0, 0, Width, Height), 10))
            {
                var old = Region;
                Region = new Region(path);
                old?.Dispose();
            }
        }

        Label AddLabel(string text, Font font, Color color, int top = 0)
        {
            var l = new Label
            {
                Text = text, Font = font, ForeColor = color, AutoSize = true, MaximumSize = new Size(340, 0),
                TextAlign = ContentAlignment.MiddleCenter, Anchor = AnchorStyles.None, Margin = new Padding(0, top, 0, 0),
            };
            body.Controls.Add(l);
            return l;
        }

        DialogResult ShowCentered()
        {
            body.Controls.Add(buttons);
            Shown += (s, e) => { Activate(); (input ?? (Control)buttons.Controls[buttons.Controls.Count - 1]).Focus(); };
            return ShowDialog();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Result = null; DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>kind: info | success | warning | error</summary>
        public static void Message(string title, string message, string kind = "info", Image appIcon = null)
        {
            using (var d = new DarkDialog(title))
            {
                if (appIcon != null)
                    d.body.Controls.Add(new PictureBox { Image = appIcon, SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(56, 56),
                                                         BackColor = Theme.Card, Anchor = AnchorStyles.None, Margin = new Padding(0, 0, 0, 6) });
                else
                {
                    string icon = kind == "success" ? "✓" : kind == "info" ? "ℹ" : "⚠";
                    Color c = kind == "success" ? Theme.Success : kind == "info" ? Theme.Accent : Theme.Error;
                    d.AddLabel(icon, Fonts.Ui(22f), c);
                }
                d.AddLabel(title, Fonts.Ui(13f, FontStyle.Bold), Theme.Text, 4);
                d.AddLabel(message, Fonts.Ui(10.5f), Theme.Muted, 8);
                var ok = Theme.Primary("OK");
                ok.Size = new Size(120, 36);
                ok.Click += (s, e) => { d.DialogResult = DialogResult.OK; d.Close(); };
                d.buttons.Controls.Add(ok);
                d.AcceptButton = ok;
                d.ShowCentered();
            }
        }

        /// <summary>Password prompt. Returns the text, or null when cancelled.</summary>
        public static string Ask(string title, string prompt, string error = null)
        {
            using (var d = new DarkDialog(title))
            {
                d.AddLabel(title, Fonts.Ui(13f, FontStyle.Bold), Theme.Text);
                d.AddLabel(prompt, Fonts.Ui(10.5f), Theme.Muted, 8);
                if (error != null) d.AddLabel(error, Fonts.Ui(10.5f), Theme.Error, 4);
                d.input = Theme.PasswordBox(13f);
                d.input.Width = 300;
                d.input.Anchor = AnchorStyles.None;
                d.input.Margin = new Padding(0, 10, 0, 0);
                d.body.Controls.Add(d.input);
                var cancel = Theme.Secondary("Cancel");
                cancel.Size = new Size(120, 36);
                cancel.Click += (s, e) => { d.Result = null; d.DialogResult = DialogResult.Cancel; d.Close(); };
                var ok = Theme.Primary("OK");
                ok.Size = new Size(120, 36);
                ok.Click += (s, e) => { d.Result = d.input.Text; d.DialogResult = DialogResult.OK; d.Close(); };
                d.buttons.Controls.Add(cancel);
                d.buttons.Controls.Add(ok);
                d.AcceptButton = ok;
                return d.ShowCentered() == DialogResult.OK ? d.Result : null;
            }
        }
    }

    /// <summary>The lock overlay. Spans the whole virtual screen (all monitors); the card sits on the primary one.</summary>
    sealed class LockWindow : Form
    {
        readonly LockerConfig cfg;
        readonly Panel card;
        readonly TextBox pw;
        readonly Button unlockBtn;
        readonly Label error, clock, footer;
        readonly Timer enforcer = new Timer { Interval = 50 };
        readonly Timer clockTimer = new Timer { Interval = 1000 };
        readonly Timer lockoutTimer = new Timer { Interval = 1000 };
        Rectangle lastGeometry;
        int failed;
        DateTime lockoutUntil = DateTime.MinValue;
        bool verifying, allowClose;

        public bool Locked { get; private set; }
        public event Action UnlockAccepted;
        public event Action PanicAccepted;

        public LockWindow(LockerConfig config)
        {
            cfg = config;
            Text = "Session Locked";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Theme.Bg;
            KeyPreview = true;
            DoubleBuffered = true;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;

            card = new Panel { BackColor = Theme.Card, Size = new Size(440, 400) };
            card.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var path = Ui.RoundRect(new RectangleF(0.5f, 0.5f, card.Width - 1.5f, card.Height - 1.5f), 14))
                using (var p = new Pen(Theme.Accent)) e.Graphics.DrawPath(p, path);
            };
            EventHandler roundCard = (s, e) =>
            {
                using (var path = Ui.RoundRect(new RectangleF(0, 0, card.Width, card.Height), 14)) card.Region = new Region(path);
            };
            card.SizeChanged += roundCard;
            roundCard(null, EventArgs.Empty);
            Label CardLabel(string t, Font f, Color c, int y, int h)
            {
                var l = new Label { Text = t, Font = f, ForeColor = c, AutoSize = false, TextAlign = ContentAlignment.MiddleCenter,
                                    Bounds = new Rectangle(6, y, 428, h) };   // inset so labels never paint over the 1 px border
                card.Controls.Add(l);
                return l;
            }
            CardLabel("🔒", new Font("Segoe UI Emoji", 34f), Theme.Accent, 34, 70);
            CardLabel("SESSION LOCKED", Fonts.Ui(20f, FontStyle.Bold), Theme.Text, 108, 44);
            CardLabel($"{Environment.UserName} @ {Environment.MachineName}", Fonts.Ui(10.5f), Theme.Muted, 152, 26);
            pw = Theme.PasswordBox(15f);
            pw.SetBounds(60, 198, 320, 34);
            pw.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; TryUnlock(); } };
            card.Controls.Add(pw);
            unlockBtn = Theme.Primary("UNLOCK");
            unlockBtn.SetBounds(60, 252, 320, 42);
            unlockBtn.Click += (s, e) => TryUnlock();
            card.Controls.Add(unlockBtn);
            error = CardLabel("", Fonts.Ui(10.5f), Theme.Error, 304, 50);

            clock = new Label { ForeColor = Theme.Muted, Font = Fonts.Ui(12f), AutoSize = true, BackColor = Theme.Bg };
            footer = new Label { Text = "This session is protected. Contact your administrator for access.", ForeColor = Theme.Muted,
                                 Font = Fonts.Ui(10.5f), AutoSize = true, BackColor = Theme.Bg };
            Controls.Add(card);
            Controls.Add(clock);
            Controls.Add(footer);

            enforcer.Tick += (s, e) => Enforce();
            clockTimer.Tick += (s, e) => UpdateClock();
            lockoutTimer.Tick += (s, e) => TickLockout();
            UpdateClock();
        }

        // ── geometry ─────────────────────────────────────────────────────
        void Fit(bool force = false)
        {
            var geo = SystemInformation.VirtualScreen;
            if (!force && geo == lastGeometry) return;
            lastGeometry = geo;
            Bounds = geo;
            var primary = Screen.PrimaryScreen.Bounds;
            var area = new Rectangle(primary.X - geo.X, primary.Y - geo.Y, primary.Width, primary.Height);   // primary in client coords
            card.Location = new Point(area.X + (area.Width - card.Width) / 2, area.Y + (int)(area.Height * 0.46) - card.Height / 2);
            clock.Location = new Point(area.Right - clock.PreferredWidth - (int)(area.Width * 0.02), area.Y + (int)(area.Height * 0.03));
            footer.Location = new Point(area.X + (area.Width - footer.PreferredWidth) / 2, area.Y + (int)(area.Height * 0.94) - footer.PreferredHeight / 2);
            Log.Info($"Overlay sized to {geo.Width}x{geo.Height} at ({geo.X},{geo.Y}).");
        }

        void UpdateClock()
        {
            clock.Text = DateTime.Now.ToString("HH:mm:ss  |  dddd, dd MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
            if (lastGeometry.Width > 0)
            {
                var primary = Screen.PrimaryScreen.Bounds;
                clock.Left = primary.Right - lastGeometry.X - clock.PreferredWidth - (int)(primary.Width * 0.02);
            }
        }

        void Enforce()
        {
            if (!Locked) return;
            try
            {
                Fit();
                Win32.ForceTopmost(Handle);
                // Only pull focus back when it left our window — moving it to the
                // password box while the Unlock button is being clicked cancels the click.
                if (!ContainsFocus && Control.MouseButtons == MouseButtons.None)
                {
                    Activate();
                    Win32.SetForegroundWindow(Handle);
                    if (pw.Enabled) pw.Focus();
                }
            }
            catch { }
        }

        // ── lock / unlock ────────────────────────────────────────────────
        public void ShowLocked()
        {
            Locked = true;
            failed = 0;
            lockoutUntil = DateTime.MinValue;
            lockoutTimer.Stop();
            verifying = false;
            pw.Clear();
            pw.Enabled = true;
            unlockBtn.Enabled = true;
            unlockBtn.Text = "UNLOCK";
            error.Text = "";
            Fit(true);
            Show();
            TopMost = true;
            Activate();
            pw.Focus();
            enforcer.Start();
            clockTimer.Start();
        }

        public void HideUnlocked()
        {
            Locked = false;
            enforcer.Stop();
            clockTimer.Stop();
            error.ForeColor = Theme.Success;
            error.Text = "Unlocked.";
            Hide();
        }

        public void CloseForExit()
        {
            allowClose = true;
            enforcer.Stop();
            Close();
        }

        // ── password check (off the UI thread — PBKDF2 is slow on purpose) ──
        async void TryUnlock()
        {
            if (verifying || DateTime.Now < lockoutUntil) return;
            string entered = pw.Text;
            if (entered.Length == 0) return;
            verifying = true;
            unlockBtn.Enabled = false;
            unlockBtn.Text = "CHECKING...";
            pw.Enabled = false;
            error.ForeColor = Theme.Muted;
            error.Text = "Checking password...";
            string result = await Task.Run(() => cfg.CheckUnlock(entered) ? "unlock" : cfg.CheckPanic(entered) ? "panic" : "fail");
            verifying = false;
            if (result == "unlock") { Log.Info("UNLOCK: Correct password accepted."); UnlockAccepted?.Invoke(); return; }
            if (result == "panic") { Log.Info("PANIC: Panic password entered - restoring system & exiting."); PanicAccepted?.Invoke(); return; }

            unlockBtn.Text = "UNLOCK";
            unlockBtn.Enabled = true;
            pw.Enabled = true;
            pw.Clear();
            failed++;
            int remaining = AppInfo.MaxAttempts - failed;
            if (remaining <= 0)
            {
                lockoutUntil = DateTime.Now.AddSeconds(AppInfo.LockoutSeconds);
                failed = 0;
                pw.Enabled = false;
                unlockBtn.Enabled = false;
                TickLockout();
                lockoutTimer.Start();
            }
            else
            {
                ShowError($"Incorrect password. {remaining} attempt(s) remaining.");
                pw.Focus();
            }
            Shake();
        }

        void TickLockout()
        {
            double left = (lockoutUntil - DateTime.Now).TotalSeconds;
            if (left <= 0)
            {
                lockoutTimer.Stop();
                pw.Enabled = true;
                unlockBtn.Enabled = true;
                ShowError("");
                pw.Focus();
                return;
            }
            ShowError($"Too many attempts. Try again in {(int)left + 1}s.");
        }

        void ShowError(string msg) { error.ForeColor = Theme.Error; error.Text = msg; }

        void Shake()
        {
            int[] offsets = { 0, -12, 10, -8, 6, -4, 0 };
            int baseX = card.Left, step = 0;
            var t = new Timer { Interval = 30 };
            t.Tick += (s, e) =>
            {
                if (step >= offsets.Length) { card.Left = baseX; t.Stop(); t.Dispose(); return; }
                card.Left = baseX + offsets[step++];
            };
            t.Start();
        }

        // ── block closing ────────────────────────────────────────────────
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Alt | Keys.F4) || keyData == Keys.Escape) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!allowClose && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; return; }
            base.OnFormClosing(e);
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= Win32.WS_EX_TOOLWINDOW; return cp; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { enforcer.Dispose(); clockTimer.Dispose(); lockoutTimer.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
