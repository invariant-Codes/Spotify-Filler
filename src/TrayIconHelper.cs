using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SpotHush
{
    public sealed class TrayIconHelper : IDisposable
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _statusItem;
        private readonly ToolStripMenuItem _pauseItem;
        private readonly ToolStripMenuItem _testItem;
        private readonly ToolStripMenuItem _autoStartItem;

        private readonly Icon _iconStandby;
        private readonly Icon _iconListening;
        private readonly Icon _iconMuted;
        private readonly Icon _iconPaused;

        private bool _disposed;

        public event EventHandler OpenRequested;
        public event EventHandler ToggleProtectionRequested;
        public event EventHandler TestMuteRequested;
        public event EventHandler ToggleAutoStartRequested;
        public event EventHandler ExitRequested;

        public TrayIconHelper()
        {
            _iconStandby = CreateTrayIcon(Color.FromArgb(107, 114, 128), false, false);
            _iconListening = CreateTrayIcon(Color.FromArgb(29, 185, 84), false, true);
            _iconMuted = CreateTrayIcon(Color.FromArgb(245, 158, 11), true, false);
            _iconPaused = CreateTrayIcon(Color.FromArgb(75, 85, 99), false, false);

            _menu = new ContextMenuStrip();
            _menu.Renderer = new DarkMenuRenderer();
            _menu.ShowImageMargin = true;
            _menu.BackColor = Color.FromArgb(23, 26, 33);
            _menu.ForeColor = Color.FromArgb(243, 244, 246);
            _menu.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

            _statusItem = new ToolStripMenuItem("SpotHush — Waiting for Spotify");
            _statusItem.Enabled = false;
            _statusItem.ForeColor = Color.FromArgb(156, 163, 175);

            ToolStripMenuItem openItem = new ToolStripMenuItem("Open Dashboard");
            openItem.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            openItem.Click += delegate { Raise(OpenRequested); };

            _pauseItem = new ToolStripMenuItem("Pause Protection");
            _pauseItem.Click += delegate { Raise(ToggleProtectionRequested); };

            _testItem = new ToolStripMenuItem("Test Mute (3s)");
            _testItem.Click += delegate { Raise(TestMuteRequested); };

            _autoStartItem = new ToolStripMenuItem("Automatic Mode (Run with Windows)");
            _autoStartItem.CheckOnClick = false;
            _autoStartItem.Checked = StartupManager.HasActiveStartupEntry();
            _autoStartItem.Click += delegate { Raise(ToggleAutoStartRequested); };

            ToolStripMenuItem quitItem = new ToolStripMenuItem("Quit SpotHush");
            quitItem.Click += delegate { Raise(ExitRequested); };

            _menu.Items.Add(_statusItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(openItem);
            _menu.Items.Add(_pauseItem);
            _menu.Items.Add(_testItem);
            _menu.Items.Add(_autoStartItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(quitItem);

            _notifyIcon = new NotifyIcon();
            _notifyIcon.Icon = _iconStandby;
            _notifyIcon.Text = "SpotHush — Waiting for Spotify";
            _notifyIcon.ContextMenuStrip = _menu;
            _notifyIcon.Visible = true;
            _notifyIcon.DoubleClick += delegate { Raise(OpenRequested); };
        }

        public void UpdateStatus(GuardStatusEventArgs status, bool autoStartEnabled)
        {
            if (_disposed || status == null) return;

            switch (status.State)
            {
                case GuardState.Listening:
                    _notifyIcon.Icon = _iconListening;
                    break;
                case GuardState.AdMuted:
                case GuardState.TestingMute:
                    _notifyIcon.Icon = _iconMuted;
                    break;
                case GuardState.ProtectionPaused:
                case GuardState.Paused:
                    _notifyIcon.Icon = _iconPaused;
                    break;
                default:
                    _notifyIcon.Icon = _iconStandby;
                    break;
            }

            string tip = "SpotHush — " + status.Headline;
            if (tip.Length > 63) tip = tip.Substring(0, 60) + "...";
            _notifyIcon.Text = tip;

            _statusItem.Text = status.Headline;
            _pauseItem.Text = status.ProtectionEnabled ? "Pause Protection" : "Resume Protection";
            _testItem.Text = (status.ActiveMuteMode == MuteMode.PlayLocalAudio && status.ConfiguredLocalTrackCount > 0)
                ? "Test Ad Break (3s)"
                : "Test Mute (3s)";
            _autoStartItem.Checked = autoStartEnabled;
        }

        public void UpdateAutoStartChecked(bool enabled)
        {
            if (_disposed) return;
            _autoStartItem.Checked = enabled;
        }

        public void ShowBalloon(string title, string message)
        {
            if (_disposed) return;
            try
            {
                _notifyIcon.BalloonTipTitle = title;
                _notifyIcon.BalloonTipText = message;
                _notifyIcon.BalloonTipIcon = ToolTipIcon.None;
                _notifyIcon.ShowBalloonTip(2500);
            }
            catch
            {
            }
        }

        private static void Raise(EventHandler handler)
        {
            if (handler != null) handler(null, EventArgs.Empty);
        }

        public static Icon CreateTrayIcon(Color accentColor, bool showSlash, bool showActiveRing)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                // Dark rounded circle base for crisp visibility on both light and dark taskbars.
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(18, 21, 27)))
                {
                    g.FillEllipse(bg, 1, 1, 30, 30);
                }

                float ringWidth = showActiveRing ? 2.8f : 2.0f;
                using (Pen ring = new Pen(accentColor, ringWidth))
                {
                    g.DrawEllipse(ring, 2.5f, 2.5f, 27, 27);
                }

                // Minimalist speaker cone + wave bars in center.
                PointF[] cone = new PointF[]
                {
                    new PointF(8.5f, 13.0f),
                    new PointF(12.2f, 13.0f),
                    new PointF(16.8f, 9.2f),
                    new PointF(16.8f, 22.8f),
                    new PointF(12.2f, 19.0f),
                    new PointF(8.5f, 19.0f)
                };
                using (SolidBrush speakerBrush = new SolidBrush(Color.White))
                {
                    g.FillPolygon(speakerBrush, cone);
                }

                if (showSlash)
                {
                    using (Pen slash = new Pen(accentColor, 2.8f))
                    {
                        slash.StartCap = LineCap.Round;
                        slash.EndCap = LineCap.Round;
                        g.DrawLine(slash, 19.5f, 12.2f, 24.5f, 19.8f);
                        g.DrawLine(slash, 24.5f, 12.2f, 19.5f, 19.8f);
                    }
                }
                else
                {
                    using (Pen wave = new Pen(accentColor, 2.2f))
                    {
                        wave.StartCap = LineCap.Round;
                        wave.EndCap = LineCap.Round;
                        g.DrawArc(wave, 17.5f, 12.2f, 4.4f, 7.6f, -55, 110);
                        g.DrawArc(wave, 19.2f, 9.8f, 6.2f, 12.4f, -55, 110);
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
                _menu.Dispose();
                _iconStandby.Dispose();
                _iconListening.Dispose();
                _iconMuted.Dispose();
                _iconPaused.Dispose();
            }
            catch
            {
            }
        }

        private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
        {
            public DarkMenuRenderer() : base(new DarkColorTable()) { }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                if (!e.Item.Enabled)
                {
                    e.TextColor = Color.FromArgb(156, 163, 175);
                }
                else
                {
                    e.TextColor = Color.FromArgb(243, 244, 246);
                }
                base.OnRenderItemText(e);
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                Rectangle rect = e.ImageRectangle;
                rect.Inflate(-2, -2);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(29, 185, 84)))
                {
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    e.Graphics.FillEllipse(b, rect.X + 2, rect.Y + 2, rect.Width - 4, rect.Height - 4);
                }
            }
        }

        private sealed class DarkColorTable : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Color.FromArgb(23, 26, 33); } }
            public override Color ImageMarginGradientBegin { get { return Color.FromArgb(23, 26, 33); } }
            public override Color ImageMarginGradientMiddle { get { return Color.FromArgb(23, 26, 33); } }
            public override Color ImageMarginGradientEnd { get { return Color.FromArgb(23, 26, 33); } }
            public override Color MenuBorder { get { return Color.FromArgb(46, 52, 64); } }
            public override Color MenuItemBorder { get { return Color.Transparent; } }
            public override Color MenuItemSelected { get { return Color.FromArgb(37, 43, 54); } }
            public override Color SeparatorDark { get { return Color.FromArgb(46, 52, 64); } }
            public override Color SeparatorLight { get { return Color.FromArgb(46, 52, 64); } }
        }
    }
}
