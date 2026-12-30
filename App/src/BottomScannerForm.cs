using System;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FisherLogger
{
    /// <summary>
    /// Lightweight live bottom readout for the alerts-only build.
    /// Uses only the per-rod c2s 1120 observations already decoded by the game parser.
    /// It does not create a database, map, radar, or historical scan.
    /// </summary>
    public sealed class BottomScannerForm : Form
    {
        private sealed class Reading
        {
            public DateTime At;
            public double? BottomMetres;
            public double? AboveBottomMetres;
            public bool OnGround;
            public bool GroundEvent;
            public bool Moving;
            public string Relief = "—";
            public bool HasRelief;
        }

        private readonly object _gate = new();
        private readonly Reading?[] _readings = new Reading?[3];
        private readonly Label[] _status = new Label[3];
        private readonly Label[] _bottom = new Label[3];
        private readonly Label[] _above = new Label[3];
        private readonly Label[] _relief = new Label[3];
        private readonly Label[] _age = new Label[3];
        private readonly DepthGauge[] _gauge = new DepthGauge[3];
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        private const int VkF12 = 0x7B;
        private readonly System.Windows.Forms.Timer _refresh;
        private readonly System.Windows.Forms.Timer _hotkeyPoll;
        private bool _f12WasDown;
        private readonly NotifyIcon _trayIcon;
        private readonly ContextMenuStrip _trayMenu;
        private bool _trayDisposed;

        private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

        public BottomScannerForm()
        {
            Text = "Fisher Online — Сканер дна";
            FormBorderStyle = FormBorderStyle.SizableToolWindow;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = true;
            MinimizeBox = true;
            MaximizeBox = false;
            MinimumSize = new Size(430, 220);
            BackColor = Theme.Background;
            ForeColor = Theme.Text;
            Font = Theme.Ui;
            ClientSize = new Size(580, 260);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Background,
                Padding = new Padding(12),
                ColumnCount = 1,
                RowCount = 4,
                Margin = new Padding(0)
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));

            var header = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background };
            var title = new Label
            {
                Text = "СКАНЕР ДНА",
                Font = Theme.Title,
                ForeColor = Theme.Accent,
                AutoSize = true,
                Location = new Point(0, 0)
            };
            var live = new Label
            {
                Text = "LIVE · 3 УДОЧКИ",
                Font = Theme.GridHeader,
                ForeColor = Theme.TextMuted,
                AutoSize = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            var hideButton = new Button
            {
                Text = "В трей",
                Font = Theme.GridHeader,
                ForeColor = Theme.Text,
                BackColor = Theme.SurfaceAlt,
                FlatStyle = FlatStyle.Flat,
                Size = new Size(76, 25),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                TabStop = false
            };
            hideButton.FlatAppearance.BorderColor = Theme.Border;
            hideButton.Click += (s, e) => HideToTray();
            header.Controls.Add(title);
            header.Controls.Add(live);
            header.Controls.Add(hideButton);
            header.Resize += (s, e) =>
            {
                hideButton.Location = new Point(Math.Max(0, header.ClientSize.Width - hideButton.Width), 2);
                live.Location = new Point(Math.Max(0, hideButton.Left - live.Width - 12), 8);
            };
            hideButton.Location = new Point(Math.Max(0, header.ClientSize.Width - hideButton.Width), 2);
            live.Location = new Point(Math.Max(0, hideButton.Left - live.Width - 12), 8);
            root.Controls.Add(header, 0, 0);

            var columns = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 7,
                RowCount = 1,
                BackColor = Theme.Surface,
                Padding = new Padding(8, 3, 8, 3),
                Margin = new Padding(0)
            };
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 17));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 12));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
            AddHeader(columns, "УДОЧКА", 0);
            AddHeader(columns, "СОСТОЯНИЕ", 1);
            AddHeader(columns, "ГЛУБИНА", 2);
            AddHeader(columns, "ОТ ПОВЕРХ. / ДО ДНА", 3);
            AddHeader(columns, "РЕЛЬЕФ", 4);
            AddHeader(columns, "ОБНОВЛЕНО", 5);
            AddHeader(columns, "ГЛУБИНА", 6);
            root.Controls.Add(columns, 0, 1);

            var rows = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 7,
                RowCount = 3,
                BackColor = Theme.Background,
                Margin = new Padding(0),
                Padding = new Padding(0, 2, 0, 0)
            };
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58));
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 17));
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16));
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15));
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 12));
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
            for (int i = 0; i < 3; i++)
            {
                rows.RowStyles.Add(new RowStyle(SizeType.Percent, 33.333f));
                AddValue(rows, "УД. " + (i + 1), i, 0, Theme.Accent);
                _status[i] = AddValue(rows, "Нет данных", i, 1, Theme.TextMuted);
                _bottom[i] = AddValue(rows, "—", i, 2, Theme.Text);
                _above[i] = AddValue(rows, "—", i, 3, Theme.Text);
                _relief[i] = AddValue(rows, "—", i, 4, Theme.TextMuted);
                _age[i] = AddValue(rows, "—", i, 5, Theme.TextMuted);
                _gauge[i] = new DepthGauge { Dock = DockStyle.Fill, Margin = new Padding(2, 1, 2, 1) };
                rows.Controls.Add(_gauge[i], 6, i);
            }
            root.Controls.Add(rows, 0, 2);

            var footer = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Theme.Surface,
                Padding = new Padding(8, 4, 8, 3),
                Margin = new Padding(0, 3, 0, 0)
            };
            footer.RowStyles.Add(new RowStyle(SizeType.Absolute, 17));
            footer.RowStyles.Add(new RowStyle(SizeType.Absolute, 17));
            footer.Controls.Add(new Label
            {
                Text = "РЕЛЬЕФ: расчёт по TerrainData — стол, склон, бровка, яма, отмель, банка",
                Dock = DockStyle.Fill,
                AutoSize = false,
                ForeColor = Theme.Warning,
                Font = Theme.GridHeader,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 0);
            footer.Controls.Add(new Label
            {
                Text = "ГРУНТ: материал (ил/песок/глина/камень) пока не получен из TerrainLayer/пакетов игры",
                Dock = DockStyle.Fill,
                AutoSize = false,
                ForeColor = Theme.TextMuted,
                Font = new Font(Theme.Ui.FontFamily, 7.5f),
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 1);
            root.Controls.Add(footer, 0, 3);

            Controls.Add(root);

            // The scanner is a separate window from the main alerts-only process.
            // Keep it available from its own tray icon when minimized or closed with X.
            _trayMenu = new ContextMenuStrip();
            var openTrayItem = new ToolStripMenuItem("Открыть сканер");
            openTrayItem.Click += (s, e) => ShowFromTray();
            var hideTrayItem = new ToolStripMenuItem("Скрыть в трей");
            hideTrayItem.Click += (s, e) => HideToTray();
            _trayMenu.Items.Add(openTrayItem);
            _trayMenu.Items.Add(hideTrayItem);

            Icon trayImage = Theme.AppIcon != null
                ? (Icon)Theme.AppIcon.Clone()
                : (Icon)SystemIcons.Application.Clone();
            _trayIcon = new NotifyIcon
            {
                Icon = trayImage,
                Text = "Fisher Online — сканер дна",
                ContextMenuStrip = _trayMenu,
                Visible = true
            };
            _trayIcon.MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) ShowFromTray();
            };
            _trayIcon.DoubleClick += (s, e) => ShowFromTray();
            Resize += (s, e) =>
            {
                if (WindowState == FormWindowState.Minimized) HideToTray();
            };

            var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
            Location = new Point(Math.Max(0, wa.Right - Width - 24), Math.Max(0, wa.Top + 48));

            var tip = new ToolTip();
            tip.SetToolTip(footer, "Рельеф вычисляется заранее по высотам игрового TerrainData в сетке 512×512 и показывается по координатам наживки. Это расчёт формы дна, а не отдельный код грунта от сервера. Материал дна будет определён отдельно по TerrainLayer/Alphamap или игровому полю ground_type. Показания живой глубины требуют сверки с игровым глубиномером.");
            _refresh = new System.Windows.Forms.Timer { Interval = 200 };
            _refresh.Tick += (s, e) => RefreshRows();
            _refresh.Start();

            // F12 is polled globally because Windows reserves it from RegisterHotKey.
            // Hiding the form does not stop this timer or packet collection.
            _hotkeyPoll = new System.Windows.Forms.Timer { Interval = 50 };
            _hotkeyPoll.Tick += (s, e) =>
            {
                bool down = (GetAsyncKeyState(VkF12) & 0x8000) != 0;
                if (down && !_f12WasDown)
                {
                    if (Visible) HideToTray();
                    else ShowFromTray();
                }
                _f12WasDown = down;
            };
            _hotkeyPoll.Start();
            RefreshRows();
        }

        private static void AddHeader(TableLayoutPanel panel, string text, int col)
        {
            panel.Controls.Add(new Label
            {
                Text = text,
                Dock = DockStyle.Fill,
                AutoSize = false,
                ForeColor = Theme.TextMuted,
                Font = Theme.GridHeader,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(2, 0, 2, 0)
            }, col, 0);
        }

        private static Label AddValue(TableLayoutPanel panel, string text, int row, int col, Color color)
        {
            var label = new Label
            {
                Text = text,
                Dock = DockStyle.Fill,
                AutoSize = false,
                ForeColor = color,
                Font = col is 2 or 3 ? Theme.NumericLarge : Theme.UiBold,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = row % 2 == 0 ? Theme.SurfaceAlt : Theme.Background,
                Margin = new Padding(0, 1, 0, 1),
                Padding = new Padding(5, 0, 2, 0)
            };
            panel.Controls.Add(label, col, row);
            return label;
        }

        /// <summary>Called from the packet parser thread; updates only this in-memory snapshot.</summary>
        public void Publish(ServerCheck check, uint? waterbodyId)
        {
            if (check == null || check.Rod < 0 || check.Rod > 2 || IsDisposed) return;

            bool hasRelief = BottomRelief.TryAt(waterbodyId, check.BaitX, check.BaitZ,
                out var relief, out string reliefStatus);
            double? depth2 = ToMetres(check.Depth2);
            double? height = ToMetres(check.Depth2 - check.Depth1);
            bool onGround = check.Flags.Length > 1 && check.Flags[1] == 1;
            bool groundEvent = check.Flags.Length > 5 && check.Flags[5] == 1;
            bool moving = check.Flags.Length > 0 && check.Flags[0] == 1;

            lock (_gate)
            {
                _readings[check.Rod] = new Reading
                {
                    At = check.Timestamp == default ? DateTime.Now : check.Timestamp,
                    BottomMetres = depth2,
                    AboveBottomMetres = height.HasValue ? Math.Max(0, height.Value) : null,
                    OnGround = onGround,
                    GroundEvent = groundEvent,
                    Moving = moving,
                    Relief = hasRelief && relief != null
                        ? relief.Name
                        : (waterbodyId.HasValue ? reliefStatus : "нет ID водоёма"),
                    HasRelief = hasRelief
                };
            }
        }

        // Keep the existing Analyzer conversion: raw depth values are treated as centimetres.
        // The footer explicitly identifies this conversion as provisional until checked in-game.
        private static double? ToMetres(float raw)
        {
            if (!float.IsFinite(raw) || raw < 0 || raw > 100_000) return null;
            double value = raw / 100.0;
            return value <= 1000 ? value : null;
        }

        private void RefreshRows()
        {
            if (IsDisposed || Disposing) return;
            Reading?[] copy;
            lock (_gate) copy = (Reading?[])_readings.Clone();

            DateTime now = DateTime.Now;
            for (int i = 0; i < 3; i++)
            {
                var r = copy[i];
                if (r == null)
                {
                    _status[i].Text = "Нет сигнала";
                    _status[i].ForeColor = Theme.TextMuted;
                    _bottom[i].Text = "—";
                    _above[i].Text = "—";
                    _relief[i].Text = "—";
                    _age[i].Text = "—";
                    _gauge[i].SetReading(null, null, true);
                    continue;
                }

                double age = Math.Max(0, (now - r.At).TotalSeconds);
                bool stale = age > 30;
                if (stale)
                {
                    _status[i].Text = "Нет обновления";
                    _status[i].ForeColor = Theme.TextMuted;
                }
                else if (r.GroundEvent)
                {
                    _status[i].Text = "Событие дна";
                    _status[i].ForeColor = Theme.Warning;
                }
                else if (r.OnGround)
                {
                    _status[i].Text = "На дне";
                    _status[i].ForeColor = Theme.AccentGreen;
                }
                else if (r.Moving)
                {
                    _status[i].Text = "Движется";
                    _status[i].ForeColor = Theme.Others;
                }
                else
                {
                    _status[i].Text = "Нет сигнала дна";
                    _status[i].ForeColor = Theme.TextMuted;
                }

                _bottom[i].Text = r.BottomMetres is double b ? b.ToString("0.00", Ru) + " м" : "—";
                _gauge[i].SetReading(r.BottomMetres, r.AboveBottomMetres, stale);
                _above[i].Text = r.BottomMetres is double b2 && r.AboveBottomMetres is double h2 && h2 <= b2
                    ? (b2 - h2).ToString("0.00", Ru) + " м / " + h2.ToString("0.00", Ru) + " м"
                    : (r.AboveBottomMetres is double h ? "— / " + h.ToString("0.00", Ru) + " м" : "—");
                _relief[i].Text = r.Relief;
                _age[i].Text = age < 60 ? ((int)age).ToString(Ru) + " с" : ((int)(age / 60)).ToString(Ru) + " м";
                _relief[i].ForeColor = r.HasRelief ? Theme.AccentGreen : Theme.TextMuted;
                if (stale)
                {
                    _bottom[i].ForeColor = Theme.TextMuted;
                    _above[i].ForeColor = Theme.TextMuted;
                    _relief[i].ForeColor = Theme.TextMuted;
                }
                else
                {
                    _bottom[i].ForeColor = Theme.Text;
                    _above[i].ForeColor = Theme.Text;
                    if (r.HasRelief) _relief[i].ForeColor = Theme.AccentGreen;
                }
            }
        }

        private void HideToTray()
        {
            if (IsDisposed || Disposing) return;

            // Do this on the UI thread. Changing ShowInTaskbar after Hide()
            // can recreate the native window handle and make the form visible again.
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(HideToTray)); } catch { }
                return;
            }

            // Restore first, then remove the taskbar entry, and hide last.
            // This keeps the scanner alive while ensuring it is not left onscreen.
            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            ShowInTaskbar = false;
            Hide();
        }

        private void ShowFromTray()
        {
            if (IsDisposed) return;
            ShowInTaskbar = true;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _refresh.Stop();
            _hotkeyPoll.Stop();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_trayDisposed)
            {
                _trayDisposed = true;
                try { _refresh.Stop(); _refresh.Dispose(); } catch { }
                try { _hotkeyPoll.Stop(); _hotkeyPoll.Dispose(); } catch { }
                try
                {
                    _trayIcon.Visible = false;
                    Icon? trayImage = _trayIcon.Icon;
                    _trayIcon.Dispose();
                    trayImage?.Dispose();
                }
                catch { }
                try { _trayMenu.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>Compact adaptive depth ruler: zero at the surface, measured depth marked in the scale.</summary>
    internal sealed class DepthGauge : Control
    {
        private double? _depth;
        private double? _aboveBottom;
        private bool _stale = true;

        public DepthGauge()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface;
            ForeColor = Theme.Text;
            MinimumSize = new Size(80, 48);
        }

        public void SetReading(double? depth, double? aboveBottom, bool stale)
        {
            _depth = depth;
            _aboveBottom = aboveBottom;
            _stale = stale;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.Clear(BackColor);
            int top = 8, bottom = Math.Max(top + 10, Height - 9);
            int x = 17;
            using var track = new Pen(Color.FromArgb(95, 125, 145), 3);
            using var tick = new Pen(Color.FromArgb(125, 145, 160), 1);
            using var textBrush = new SolidBrush(Theme.TextMuted);
            using var bottomBrush = new SolidBrush(_stale ? Theme.TextMuted : Theme.AccentGreen);
            using var baitBrush = new SolidBrush(_stale ? Theme.TextMuted : Color.FromArgb(245, 190, 55));
            using var font = new Font(Font.FontFamily, 7f, FontStyle.Regular);
            using var valueFont = new Font(Font.FontFamily, 7.5f, FontStyle.Bold);

            if (!_depth.HasValue || !double.IsFinite(_depth.Value) || _depth.Value <= 0)
            {
                g.DrawString("Нет данных", font, textBrush, 2, Math.Max(0, Height / 2 - 7));
                return;
            }

            double d = _depth.Value;
            // Scale follows the actual depth at this rod, rounded up to a readable whole metre.
            // It is not a fixed 5 m water column.
            double max = Math.Max(1, Math.Ceiling(d));
            double step = max <= 5 ? 1 : max <= 10 ? 2 : max <= 20 ? 5 : max <= 50 ? 10 : Math.Max(10, Math.Ceiling(max / 5 / 10) * 10);
            g.DrawLine(track, x, top, x, bottom);
            for (double v = 0; v <= max + 0.001; v += step)
            {
                int y = bottom - (int)Math.Round((v / max) * (bottom - top));
                g.DrawLine(tick, x - 4, y, x + 4, y);
            }
            g.DrawString("0", font, textBrush, x + 6, Math.Max(0, top - 4));
            g.DrawString(d.ToString("0.0", CultureInfo.GetCultureInfo("ru-RU")) + " м", valueFont, bottomBrush, x + 6, Math.Max(0, bottom - 10));

            // AboveBottomMetres is the existing parser-derived distance from bait/tackle to bottom.
            // Mark bait only when both values are present and physically consistent.
            if (_aboveBottom.HasValue && double.IsFinite(_aboveBottom.Value) &&
                _aboveBottom.Value >= 0 && _aboveBottom.Value <= d)
            {
                double baitDepth = d - _aboveBottom.Value;
                int baitY = top + (int)Math.Round((baitDepth / max) * (bottom - top));
                using var baitPen = new Pen(_stale ? Theme.TextMuted : Color.FromArgb(245, 190, 55), 2);
                g.DrawLine(baitPen, 2, baitY, x + 5, baitY);
                g.FillEllipse(baitBrush, x - 4, baitY - 4, 8, 8);
                g.DrawString("Наживка " + baitDepth.ToString("0.0", CultureInfo.GetCultureInfo("ru-RU")) + " м",
                    font, baitBrush, x + 6, Math.Max(0, Math.Min(Height - 14, baitY - 7)));
            }
        }
    }
}

// Build trigger: adaptive depth ruler for the bottom scanner.
