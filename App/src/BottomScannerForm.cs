using System;
using System.Drawing;
using System.Globalization;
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
        }

        private readonly object _gate = new();
        private readonly Reading?[] _readings = new Reading?[3];
        private readonly Label[] _status = new Label[3];
        private readonly Label[] _bottom = new Label[3];
        private readonly Label[] _above = new Label[3];
        private readonly Label[] _age = new Label[3];
        private readonly System.Windows.Forms.Timer _refresh;

        private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

        public BottomScannerForm()
        {
            Text = "Fisher Online — Сканер дна";
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = true;
            MinimizeBox = true;
            MaximizeBox = false;
            BackColor = Theme.Background;
            ForeColor = Theme.Text;
            Font = Theme.Ui;
            ClientSize = new Size(520, 232);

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
            header.Controls.Add(title);
            header.Controls.Add(live);
            header.Resize += (s, e) => live.Location = new Point(Math.Max(0, header.ClientSize.Width - live.Width), 8);
            root.Controls.Add(header, 0, 0);

            var columns = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 5,
                RowCount = 1,
                BackColor = Theme.Surface,
                Padding = new Padding(8, 3, 8, 3),
                Margin = new Padding(0)
            };
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 23));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 23));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
            AddHeader(columns, "УДОЧКА", 0);
            AddHeader(columns, "СОСТОЯНИЕ", 1);
            AddHeader(columns, "ГЛУБИНА ДНА", 2);
            AddHeader(columns, "НАД ДНОМ", 3);
            AddHeader(columns, "ОБНОВЛЕНО", 4);
            root.Controls.Add(columns, 0, 1);

            var rows = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 5,
                RowCount = 3,
                BackColor = Theme.Background,
                Margin = new Padding(0),
                Padding = new Padding(0, 2, 0, 0)
            };
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 23));
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 23));
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
            for (int i = 0; i < 3; i++)
            {
                rows.RowStyles.Add(new RowStyle(SizeType.Percent, 33.333f));
                AddValue(rows, "УД. " + (i + 1), i, 0, Theme.Accent);
                _status[i] = AddValue(rows, "Нет данных", i, 1, Theme.TextMuted);
                _bottom[i] = AddValue(rows, "—", i, 2, Theme.Text);
                _above[i] = AddValue(rows, "—", i, 3, Theme.Text);
                _age[i] = AddValue(rows, "—", i, 4, Theme.TextMuted);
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
                Text = "ГРУНТ / РЕЛЬЕФ: игра не передала отдельные значения",
                Dock = DockStyle.Fill,
                AutoSize = false,
                ForeColor = Theme.Warning,
                Font = Theme.GridHeader,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 0);
            footer.Controls.Add(new Label
            {
                Text = "Глубина: Depth2 / 100 · высота: (Depth2 − Depth1) / 100; сверить с глубиномером",
                Dock = DockStyle.Fill,
                AutoSize = false,
                ForeColor = Theme.TextMuted,
                Font = new Font(Theme.Ui.FontFamily, 7.5f),
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 1);
            root.Controls.Add(footer, 0, 3);

            Controls.Add(root);
            var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
            Location = new Point(Math.Max(0, wa.Right - Width - 24), Math.Max(0, wa.Top + 48));

            var tip = new ToolTip();
            tip.SetToolTip(footer, "Пакет 1120 содержит on_ground и ground_event, а также две глубинные величины. Поля типа грунта и рельефа в текущем разборе не обнаружены. Показания глубины пересчитаны по формуле, используемой в текущем SessionCoach.");
            _refresh = new System.Windows.Forms.Timer { Interval = 500 };
            _refresh.Tick += (s, e) => RefreshRows();
            _refresh.Start();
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
        public void Publish(ServerCheck check)
        {
            if (check == null || check.Rod < 0 || check.Rod > 2 || IsDisposed) return;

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
                    Moving = moving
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
                    _age[i].Text = "—";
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
                _above[i].Text = r.AboveBottomMetres is double h ? h.ToString("0.00", Ru) + " м" : "—";
                _age[i].Text = age < 60 ? ((int)age).ToString(Ru) + " с" : ((int)(age / 60)).ToString(Ru) + " м";
                if (stale)
                {
                    _bottom[i].ForeColor = Theme.TextMuted;
                    _above[i].ForeColor = Theme.TextMuted;
                }
                else
                {
                    _bottom[i].ForeColor = Theme.Text;
                    _above[i].ForeColor = Theme.Text;
                }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _refresh.Stop();
            _refresh.Dispose();
            base.OnFormClosed(e);
        }
    }
}
