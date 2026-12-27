using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace FisherLogger
{
    /// <summary>
    /// Отдельное, самостоятельное окно звука для облегчённой сборки.
    /// Не зависит от общей страницы SettingsForm/NuShell.
    /// </summary>
    internal sealed class AlertsOnlySoundSettingsForm : Form
    {
        private readonly NotifySettings _work;
        private readonly CheckBox _soundEnabled = new() { Text = "Включить звуковые сигналы", AutoSize = true };
        private readonly TrackBar _volume = new() { Minimum = 0, Maximum = 100, TickFrequency = 10, Width = 300, Height = 42 };
        private readonly Label _volumeValue = new() { AutoSize = true, Padding = new Padding(0, 9, 0, 0), ForeColor = Theme.TextMuted };
        private readonly NumericUpDown _maxSeconds = new() { Minimum = 1, Maximum = 15, Width = 70 };
        private readonly ComboBox[] _sounds = Enumerable.Range(0, 4)
            .Select(_ => new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 250 })
            .ToArray();
        private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(620, 0), ForeColor = Theme.TextMuted };

        public NotifySettings Result => _work.Clone();

        public AlertsOnlySoundSettingsForm(NotifySettings current)
        {
            _work = (current ?? new NotifySettings()).Clone();
            _work.Normalize();
            SoundBank.EnsureDefaults();

            Text = "Настройки звука — Fisher Online";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(720, 470);
            MinimumSize = new Size(720, 470);
            BackColor = Theme.Background;
            ForeColor = Theme.Text;
            Font = Theme.Ui;
            if (Theme.AppIcon != null) Icon = Theme.AppIcon;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Background,
                Padding = new Padding(18),
                ColumnCount = 1,
                RowCount = 4
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));

            var heading = new Label
            {
                Text = "Звук поклёвок по классам рыбы",
                Dock = DockStyle.Fill,
                Font = Theme.Title,
                ForeColor = Theme.Text,
                TextAlign = ContentAlignment.MiddleLeft
            };
            root.Controls.Add(heading, 0, 0);

            var global = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Surface,
                Padding = new Padding(12),
                ColumnCount = 1,
                RowCount = 3,
                Margin = new Padding(0, 4, 0, 8)
            };
            global.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            global.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            global.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            global.Controls.Add(_soundEnabled, 0, 0);

            var volumeRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0)
            };
            volumeRow.Controls.Add(new Label
            {
                Text = "Общая громкость:",
                AutoSize = true,
                ForeColor = Theme.Text,
                Padding = new Padding(0, 10, 4, 0)
            });
            volumeRow.Controls.Add(_volume);
            volumeRow.Controls.Add(_volumeValue);
            global.Controls.Add(volumeRow, 0, 1);

            var maxRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0)
            };
            maxRow.Controls.Add(new Label
            {
                Text = "Максимальная длительность сигнала:",
                AutoSize = true,
                ForeColor = Theme.Text,
                Padding = new Padding(0, 5, 5, 0)
            });
            maxRow.Controls.Add(_maxSeconds);
            maxRow.Controls.Add(new Label
            {
                Text = "сек.",
                AutoSize = true,
                ForeColor = Theme.TextMuted,
                Padding = new Padding(0, 5, 0, 0)
            });
            global.Controls.Add(maxRow, 0, 2);
            root.Controls.Add(global, 0, 1);

            var classPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Background,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(0, 4, 0, 4)
            };
            classPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            for (int i = 0; i < 4; i++) classPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 25));

            var note = new Label
            {
                Text = "Для каждого класса можно выбрать свой файл:",
                Dock = DockStyle.Fill,
                ForeColor = Theme.TextMuted,
                TextAlign = ContentAlignment.MiddleLeft
            };
            classPanel.Controls.Add(note, 0, 0);

            for (int i = 0; i < 4; i++)
            {
                int cls = i;
                var row = new FlowLayoutPanel
                {
                    Dock = DockStyle.Fill,
                    FlowDirection = FlowDirection.LeftToRight,
                    WrapContents = false,
                    Padding = new Padding(0, 7, 0, 0),
                    Margin = new Padding(0)
                };
                row.Controls.Add(new Label
                {
                    Text = SoundBank.ClassNames[cls] + ":",
                    Width = 100,
                    Height = 30,
                    ForeColor = Theme.Text,
                    TextAlign = ContentAlignment.MiddleLeft
                });
                row.Controls.Add(_sounds[cls]);

                var preview = new Button { Text = "▶ Проверить", Width = 100, Height = 30, Margin = new Padding(6, 0, 0, 0) };
                Theme.StyleButton(preview, Theme.ButtonNeutral);
                preview.Click += (s, e) => PreviewSound(cls);
                row.Controls.Add(preview);

                var choose = new Button { Text = "Загрузить…", Width = 105, Height = 30, Margin = new Padding(6, 0, 0, 0) };
                Theme.StyleButton(choose, Theme.ButtonSecondary);
                choose.Click += (s, e) => ChooseSound(cls);
                row.Controls.Add(choose);

                classPanel.Controls.Add(row, 0, cls + 1);
            }
            root.Controls.Add(classPanel, 0, 2);

            var footer = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Theme.Background,
                Padding = new Padding(0, 8, 0, 0)
            };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.Controls.Add(_status, 0, 0);

            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                AutoSize = true
            };
            var cancel = new Button { Text = "Отмена", Width = 100, Height = 34, DialogResult = DialogResult.Cancel };
            Theme.StyleButton(cancel, Theme.ButtonNeutral);
            var save = new Button { Text = "Сохранить", Width = 125, Height = 34 };
            Theme.StyleButton(save, Theme.ButtonPrimary);
            save.Click += (s, e) =>
            {
                Collect();
                DialogResult = DialogResult.OK;
                Close();
            };
            actions.Controls.Add(save);
            actions.Controls.Add(cancel);
            footer.Controls.Add(actions, 1, 0);
            root.Controls.Add(footer, 0, 3);

            Controls.Add(root);
            AcceptButton = save;
            CancelButton = cancel;

            _soundEnabled.Checked = _work.SoundEnabled;
            _volume.Value = _work.Volume;
            _volumeValue.Text = _volume.Value + "%";
            _volume.ValueChanged += (s, e) => _volumeValue.Text = _volume.Value + "%";
            _maxSeconds.Value = _work.MaxSoundSec;
            for (int i = 0; i < 4; i++) FillSounds(i, _work.Sounds[i]);
            Shown += (s, e) => Theme.ApplyInputs(this);
        }

        private void FillSounds(int cls, string? selected)
        {
            var combo = _sounds[cls];
            combo.BeginUpdate();
            combo.Items.Clear();
            combo.Items.Add("По умолчанию — " + SoundBank.DefaultName(cls));
            combo.Items.Add("Без звука");
            foreach (string file in SoundBank.List()) combo.Items.Add(file);
            int index = selected == null || selected == "default" ? 0
                : selected == "none" ? 1 : combo.Items.IndexOf(selected);
            combo.SelectedIndex = index >= 0 ? index : 0;
            combo.EndUpdate();
        }

        private static string SoundValue(ComboBox combo)
            => combo.SelectedIndex <= 0 ? "default"
                : combo.SelectedIndex == 1 ? "none"
                : combo.SelectedItem?.ToString() ?? "default";

        private void PreviewSound(int cls)
        {
            try
            {
                string setting = SoundValue(_sounds[cls]);
                string? path = SoundBank.Resolve(cls, setting);
                if (path == null)
                {
                    _status.Text = "Для класса «" + SoundBank.ClassNames[cls] + "» выбран вариант «Без звука».";
                    return;
                }
                _status.Text = "Проверка сигнала: " + Path.GetFileName(path);
                _ = MciAudio.PlayAsync(path, _volume.Value, (int)_maxSeconds.Value * 1000);
            }
            catch (Exception ex)
            {
                _status.Text = "Не удалось воспроизвести звук: " + ex.Message;
            }
        }

        private void ChooseSound(int cls)
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Выбрать звук для класса «" + SoundBank.ClassNames[cls] + "»",
                Filter = "Звуковые файлы (*.wav;*.mp3;*.wma;*.m4a)|*.wav;*.mp3;*.wma;*.m4a"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                string imported = SoundBank.Import(dialog.FileName);
                FillSounds(cls, imported);
                _status.Text = "Файл загружен для класса «" + SoundBank.ClassNames[cls] + "». Нажмите «Сохранить».";
            }
            catch (Exception ex)
            {
                _status.Text = "Не удалось загрузить файл: " + ex.Message;
            }
        }

        private void Collect()
        {
            _work.SoundEnabled = _soundEnabled.Checked;
            _work.Volume = _volume.Value;
            _work.MaxSoundSec = (int)_maxSeconds.Value;
            for (int i = 0; i < 4; i++) _work.Sounds[i] = SoundValue(_sounds[i]);
            _work.Normalize();
        }
    }
}
