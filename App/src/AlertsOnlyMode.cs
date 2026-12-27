using System;
using System.Drawing;
using System.Windows.Forms;

namespace FisherLogger
{
    public partial class Form1
    {
        private Label? _alertsOnlyState;

        private void OpenAlertsOnlySoundSettings()
        {
            try
            {
                using var dialog = new AlertsOnlySoundSettingsForm(_appSettings.Notify);
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                var updated = _appSettings.Clone();
                updated.Notify = dialog.Result;
                updated.Save(Log);
                _appSettings = updated;
                Log("[SETTINGS] Настройки звука сохранены: " + AppSettings.FilePath
                    + "; громкость " + updated.Notify.Volume + "%; отдельные сигналы для четырёх классов.");
            }
            catch (Exception ex)
            {
                Log("[SETTINGS] Не удалось открыть или сохранить настройки звука: " + ex);
                MessageBox.Show(this,
                    "Не удалось открыть или сохранить настройки звука.\n\n" + ex.Message,
                    "Настройки звука", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }


        private System.Windows.Forms.Timer? _alertsOnlyTimer;

        private void BuildAlertsOnlyShell()
        {
            Text = "Fisher Online — Оповещения";
            MinimumSize = new Size(460, 220);
            Size = new Size(500, 245);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;

            if (_rootLayout != null)
                _rootLayout.Visible = false;

            var shell = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Background,
                Padding = new Padding(18),
                ColumnCount = 1,
                RowCount = 3
            };
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));

            var title = new Label
            {
                Text = "Оповещения о поклёвке",
                Dock = DockStyle.Fill,
                Font = Theme.Title,
                ForeColor = Theme.Text,
                TextAlign = ContentAlignment.MiddleLeft
            };
            shell.Controls.Add(title, 0, 0);

            _alertsOnlyState = new Label
            {
                Text = "Запускаю захват игровых пакетов…",
                Dock = DockStyle.Fill,
                Font = Theme.Ui,
                ForeColor = Theme.Warning,
                TextAlign = ContentAlignment.MiddleLeft
            };
            shell.Controls.Add(_alertsOnlyState, 0, 1);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Theme.Background,
                Padding = new Padding(0, 5, 0, 0)
            };

            var settings = new Button { Text = "Настройки звука", Width = 150, Height = 34 };
            Theme.StyleButton(settings, Theme.ButtonSecondary);
            settings.Click += (s, e) => OpenAlertsOnlySoundSettings();

            var tray = new Button { Text = "Свернуть в трей", Width = 125, Height = 34 };
            Theme.StyleButton(tray, Theme.ButtonNeutral);
            tray.Click += (s, e) =>
            {
                if (_tray != null) _tray.HideToTray(returnFocus: true);
                else WindowState = FormWindowState.Minimized;
            };

            var exit = new Button { Text = "Выход", Width = 82, Height = 34 };
            Theme.StyleButton(exit, Theme.ButtonWarn);
            exit.Click += (s, e) => ExitApp();

            buttons.Controls.Add(settings);
            buttons.Controls.Add(tray);
            buttons.Controls.Add(exit);
            shell.Controls.Add(buttons, 0, 2);

            Controls.Add(shell);
            shell.BringToFront();

            _alertsOnlyTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _alertsOnlyTimer.Tick += (s, e) =>
            {
                if (_alertsOnlyState == null || _alertsOnlyState.IsDisposed) return;
                int packets = System.Threading.Volatile.Read(ref totalPackets);
                _alertsOnlyState.Text = packets > 0
                    ? "Захват работает. Получено игровых пакетов: " + packets.ToString("N0")
                    : "Ожидаю трафик The Fisher Online. Запусти игру — оповещения включены.";
                _alertsOnlyState.ForeColor = packets > 0 ? Theme.AccentGreen : Theme.Warning;
            };
            _alertsOnlyTimer.Start();
            FormClosed += (s, e) =>
            {
                _alertsOnlyTimer?.Stop();
                _alertsOnlyTimer?.Dispose();
                _alertsOnlyTimer = null;
            };
        }
    }
}
