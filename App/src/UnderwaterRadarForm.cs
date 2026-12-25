using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace FisherLogger
{
    // RADAR-01: live report for the last cast. Never invents substrate or fish presence.
    public sealed class UnderwaterRadarForm : Form
    {
        private readonly PacketDeepParser _parser;
        private readonly string _dbPath;
        private readonly Label _heading, _coords, _depth, _relief, _ground, _fish, _verdict;
        private readonly SonarPanel _sonar;
        private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

        public UnderwaterRadarForm(PacketDeepParser parser, string dbPath)
        {
            _parser = parser; _dbPath = dbPath;
            Text = "Подводный радар · Fisher Online";
            StartPosition = FormStartPosition.Manual;
            Size = new Size(590, 650); MinimumSize = new Size(500, 570);
            BackColor = Color.FromArgb(17, 25, 34); ForeColor = Color.White;
            Font = new Font("Segoe UI", 9.5f);
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(14), BackColor = BackColor };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 48));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 52));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            Controls.Add(root);
            _heading = Label("ПОДВОДНЫЙ РАДАР", 15, true, Color.FromArgb(112, 210, 235)); root.Controls.Add(_heading, 0, 0);
            _coords = Label("Ожидание координат заброса", 9, false, Color.Silver); root.Controls.Add(_coords, 0, 1);
            _sonar = new SonarPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 8) }; root.Controls.Add(_sonar, 0, 2);
            var metrics = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, BackColor = Color.FromArgb(25, 38, 51), Padding = new Padding(10) };
            metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            _depth = Label("Глубина: —", 12, true, Color.White); _relief = Label("Рельеф: —", 12, true, Color.White);
            _ground = Label("Грунт: нет достоверных данных", 10, false, Color.Khaki);
            metrics.Controls.Add(_depth, 0, 0); metrics.Controls.Add(_relief, 1, 0); metrics.Controls.Add(_ground, 0, 1); metrics.SetColumnSpan(_ground, 2);
            root.Controls.Add(metrics, 0, 3);
            _fish = Label("Рыба рядом: анализ собственных уловов…", 10, false, Color.White); _fish.Padding = new Padding(4, 8, 4, 4); root.Controls.Add(_fish, 0, 4);
            _verdict = Label("Оценка точки появится после анализа истории забросов.", 11, true, Color.LightGreen); _verdict.Padding = new Padding(4, 8, 4, 4); root.Controls.Add(_verdict, 0, 5);
            var note = Label("Грунт, трава и коряги пока не извлекаются из подтверждённых игровых данных. Рыба — только по вашим уловам.", 8, false, Color.FromArgb(160, 174, 188)); note.Padding = new Padding(2, 8, 2, 0); root.Controls.Add(note, 0, 6);
        }

        private static Label Label(string text, float size, bool bold, Color color) =>
            new Label { Text = text, AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular), ForeColor = color, BackColor = Color.Transparent };

        public void UpdatePoint(uint locationId, double x, double z)
        {
            var map = MapRegistry.Get(locationId);
            double? d = Bathymetry.DepthAt(locationId, x, z);
            double?[] samples = { Bathymetry.DepthAt(locationId, x + 3, z), Bathymetry.DepthAt(locationId, x - 3, z),
                                  Bathymetry.DepthAt(locationId, x, z + 3), Bathymetry.DepthAt(locationId, x, z - 3) };
            var valid = samples.Where(v => v.HasValue).Select(v => v!.Value).ToArray();
            double delta = d.HasValue && valid.Length > 0 ? valid.Max(v => Math.Abs(v - d.Value)) : 0;
            string relief = !d.HasValue ? "нет карты глубин" : valid.Length < 2 ? "мало данных" :
                delta < 0.35 ? "ровное дно" : delta < 1.2 ? "пологий склон / бровка" : "крутой свал / обрыв";
            _heading.Text = "ПОДВОДНЫЙ РАДАР · " + (map?.Name ?? ("водоём " + locationId));
            _coords.Text = string.Format(Ru, "Заброс X {0:0.0} · Z {1:0.0} · {2:HH:mm:ss}", x, z, DateTime.Now);
            _depth.Text = "Глубина: " + (d.HasValue ? d.Value.ToString("0.0", Ru) + " м" : "нет данных");
            _relief.Text = "Рельеф: " + relief;
            _ground.Text = "Грунт: пока не определён по игровым данным";
            // The profile is drawn left-to-right: X-3 m is left, X+3 m is right.
            _sonar.SetReading(d, samples[1], samples[0]);
            try
            {
                var loaded = MapDataLoader.Load(new[] { ("live", _dbPath) }, _parser);
                var nearby = loaded.catches.Where(c => c.LocationId == locationId && c.X.HasValue && c.Z.HasValue &&
                    Math.Sqrt(Math.Pow(c.X.Value - x, 2) + Math.Pow(c.Z.Value - z, 2)) <= 25).ToList();
                var groups = nearby.GroupBy(c => c.Fish).OrderByDescending(g => g.Count()).Take(6).ToList();
                _fish.Text = groups.Count == 0 ? "В радиусе 25 м ваших подтверждённых уловов пока нет." :
                    "Ваши уловы в радиусе 25 м:\r\n" + string.Join("\r\n", groups.Select(g => "• " + g.Key + " — " + g.Count() + " ул." +
                    (g.Any(c => c.Bait.Length > 0) ? "; насадка: " + g.Where(c => c.Bait.Length > 0).GroupBy(c => c.Bait).OrderByDescending(b => b.Count()).First().Key : "")));
                _verdict.Text = nearby.Count >= 3 ? "Перспективная точка: здесь уже есть несколько ваших уловов." :
                    nearby.Count > 0 ? "Есть уловы, но статистики пока мало." :
                    "Пока неизвестно: сделайте несколько пробных забросов вокруг точки.";
                _verdict.ForeColor = nearby.Count >= 3 ? Color.LightGreen : nearby.Count > 0 ? Color.Khaki : Color.LightSteelBlue;
            }
            catch (Exception ex) { _fish.Text = "Не удалось прочитать историю уловов: " + ex.Message; _verdict.Text = "Оценка точки недоступна."; }
        }

        private sealed class SonarPanel : Panel
        {
            private double? _center, _left, _right;
            public SonarPanel() { DoubleBuffered = true; BackColor = Color.FromArgb(5, 18, 29); BorderStyle = BorderStyle.FixedSingle; }
            public void SetReading(double? center, double? left, double? right) { _center = center; _left = left; _right = right; Invalidate(); }
            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e); var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                using var grid = new Pen(Color.FromArgb(35, 83, 102));
                for (int i = 1; i < 6; i++) g.DrawLine(grid, 0, Height * i / 6, Width, Height * i / 6);
                using var water = new SolidBrush(Color.FromArgb(35, 106, 145)); g.FillRectangle(water, 0, 0, Width, Height * 2 / 3);
                int baseY = Height - 34;
                using var font = new Font("Segoe UI", 9, FontStyle.Bold);
                using var brush = new SolidBrush(Color.White);
                string text = _center.HasValue
                    ? _center.Value.ToString("0.0", CultureInfo.GetCultureInfo("ru-RU")) + " м"
                    : "ГЛУБИНА НЕТ ДАННЫХ";
                g.DrawString(text, font, brush, 12, 10);

                // Never draw a synthetic 2 m bottom when the verified depth grid has no sample.
                // A cross-section is shown only when the center and both side samples exist.
                if (_center.HasValue && _left.HasValue && _right.HasValue)
                {
                    double[] vals = { _left.Value, _center.Value, _right.Value };
                    double max = Math.Max(0.1, vals.Max());
                    var pts = new PointF[3];
                    for (int i = 0; i < 3; i++)
                    {
                        float y = (float)(baseY - (max - vals[i]) / max * (Height * 0.38));
                        pts[i] = new PointF(Width * (i / 2f), y);
                    }
                    using var fill = new SolidBrush(Color.FromArgb(75, 186, 139, 73));
                    g.FillPolygon(fill, new[] { pts[0], pts[1], pts[2], new PointF(Width, Height), new PointF(0, Height) });
                    using var bottom = new Pen(Color.FromArgb(234, 178, 92), 5);
                    g.DrawLines(bottom, pts);
                    using var marker = new Pen(Color.White, 2);
                    float mx = Width / 2f;
                    g.DrawLine(marker, mx, 12, mx, Height - 8);
                    g.DrawEllipse(marker, mx - 5, pts[1].Y - 5, 10, 10);
                    g.DrawString("ПРОФИЛЬ ПО ПРОВЕРЕННЫМ ЗАМЕРАМ", new Font("Segoe UI", 8), brush, 12, Height - 24);
                }
                else
                {
                    string note = _center.HasValue ? "НЕДОСТАТОЧНО ЗАМЕРОВ ДЛЯ ПРОФИЛЯ" : "НЕТ ПРОВЕРЕННЫХ ДАННЫХ ГЛУБИНЫ";
                    g.DrawString(note, new Font("Segoe UI", 8, FontStyle.Bold), brush, 12, Height - 24);
                }
            }
        }
    }
}