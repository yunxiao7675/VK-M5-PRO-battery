using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace VkMouseBattery
{
    internal sealed class MainForm : Form
    {
        private readonly BatteryMonitor _monitor;
        private readonly BatteryHistoryStore _history;
        private readonly Label _percent = new Label();
        private readonly Label _status = new Label();
        private readonly Label _device = new Label();
        private readonly Label _updated = new Label();
        private readonly Label _historySummary = new Label();
        private readonly BatteryHistoryChart _chart = new BatteryHistoryChart();
        private readonly CheckBox _startup = new CheckBox();
        private readonly Button _refresh = new Button();
        private bool _allowClose;
        private readonly ToolTip _toolTip = new ToolTip();

        public MainForm(BatteryMonitor monitor, string dataDirectory)
        {
            _monitor = monitor;
            _history = monitor.History;
            Text = "VK 鼠标电量监控";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(620, 520);
            MinimumSize = new Size(620, 520);
            MaximumSize = new Size(620, 520);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = true;
            ShowInTaskbar = true;
            BackColor = Color.FromArgb(246, 248, 251);
            Font = new Font("Segoe UI", 9f);

            BuildLayout(dataDirectory);
            _startup.Checked = StartupManager.IsEnabled();
            _startup.CheckedChanged += StartupCheckedChanged;
            _refresh.Click += async (sender, args) =>
            {
                _refresh.Enabled = false;
                _refresh.Text = "读取中…";
                try { await _monitor.RefreshNowAsync(); }
                finally { _refresh.Enabled = true; _refresh.Text = "立即刷新"; }
            };

            _monitor.SnapshotChanged += SnapshotChanged;
            _chart.SetPoints(_history.GetRecent(DateTimeOffset.UtcNow));
            SnapshotChanged(_monitor.Current ?? BatterySnapshot.Initial(DateTimeOffset.UtcNow));
        }

        private void BuildLayout(string dataDirectory)
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(24, 20, 24, 18),
                ColumnCount = 1,
                RowCount = 8,
                BackColor = BackColor
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 12));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 102));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 13));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

            var heading = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            var title = new Label
            {
                Text = "VK 鼠标电量",
                Font = new Font("Segoe UI", 17f, FontStyle.Bold),
                ForeColor = Color.FromArgb(34, 45, 64),
                AutoSize = true,
                Location = new Point(0, 0)
            };
            var subtitle = new Label
            {
                Text = "VK M5 PRO · 2.4G 接收器实时状态",
                Font = new Font("Segoe UI", 9f),
                ForeColor = Color.FromArgb(119, 130, 148),
                AutoSize = true,
                Location = new Point(2, 30)
            };
            heading.Controls.Add(title);
            heading.Controls.Add(subtitle);
            layout.Controls.Add(heading, 0, 0);
            layout.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 1);

            var batteryCard = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                Padding = new Padding(18, 9, 18, 9)
            };
            _percent.Font = new Font("Segoe UI", 38f, FontStyle.Bold);
            _percent.ForeColor = Color.FromArgb(37, 147, 111);
            _percent.AutoSize = true;
            _percent.Location = new Point(15, 18);
            _status.AutoSize = false;
            _status.TextAlign = ContentAlignment.MiddleCenter;
            _status.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            _status.Size = new Size(250, 24);
            _status.Location = new Point(204, 20);
            _status.BorderStyle = BorderStyle.None;
            _device.AutoSize = true;
            _device.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            _device.ForeColor = Color.FromArgb(63, 74, 93);
            _device.Location = new Point(207, 50);
            _updated.AutoSize = true;
            _updated.Font = new Font("Segoe UI", 8.5f);
            _updated.ForeColor = Color.FromArgb(125, 135, 151);
            _updated.Location = new Point(207, 72);
            batteryCard.Controls.Add(_percent);
            batteryCard.Controls.Add(_status);
            batteryCard.Controls.Add(_device);
            batteryCard.Controls.Add(_updated);
            layout.Controls.Add(batteryCard, 0, 2);
            layout.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 3);

            var chartHeader = new Panel { Dock = DockStyle.Fill };
            var historyTitle = new Label
            {
                Text = "电量历史",
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                ForeColor = Color.FromArgb(48, 60, 80),
                AutoSize = true,
                Location = new Point(0, 4)
            };
            _historySummary.AutoSize = true;
            _historySummary.Font = new Font("Segoe UI", 8.5f);
            _historySummary.ForeColor = Color.FromArgb(135, 145, 161);
            _historySummary.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _historySummary.Location = new Point(390, 6);
            _historySummary.Text = "最近 7 天";
            chartHeader.Controls.Add(historyTitle);
            chartHeader.Controls.Add(_historySummary);
            chartHeader.Resize += (s, e) => _historySummary.Left = chartHeader.ClientSize.Width - _historySummary.Width;
            layout.Controls.Add(chartHeader, 0, 4);

            var chartCard = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(9) };
            _chart.Dock = DockStyle.Fill;
            chartCard.Controls.Add(_chart);
            layout.Controls.Add(chartCard, 0, 5);
            layout.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 6);

            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Color.Transparent,
                Margin = Padding.Empty
            };
            _startup.Text = "登录 Windows 时启动";
            _startup.AutoSize = true;
            _startup.ForeColor = Color.FromArgb(73, 84, 103);
            _startup.Margin = new Padding(0, 12, 18, 0);
            _refresh.Text = "立即刷新";
            StyleButton(_refresh, true);
            var folder = new Button { Text = "打开数据目录" };
            StyleButton(folder, false);
            folder.Click += (sender, args) => OpenDataDirectory(dataDirectory);
            footer.Controls.Add(_startup);
            footer.Controls.Add(_refresh);
            footer.Controls.Add(folder);
            layout.Controls.Add(footer, 0, 7);
            Controls.Add(layout);

            _toolTip.SetToolTip(_startup, "开机启动仅写入当前 Windows 用户的启动项，不需要管理员权限。");
            _toolTip.SetToolTip(folder, dataDirectory);
        }

        private static void StyleButton(Button button, bool primary)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            button.FlatAppearance.BorderColor = Color.FromArgb(218, 224, 233);
            button.BackColor = primary ? Color.FromArgb(44, 112, 204) : Color.White;
            button.ForeColor = primary ? Color.White : Color.FromArgb(60, 72, 92);
            button.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            button.Size = new Size(primary ? 98 : 112, 34);
            button.Margin = new Padding(0, 4, 8, 0);
            button.Cursor = Cursors.Hand;
        }

        internal void SnapshotChanged(BatterySnapshot snapshot)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action<BatterySnapshot>(SnapshotChanged), snapshot); }
                catch (InvalidOperationException) { }
                return;
            }

            _percent.Text = snapshot.BatteryPercent.HasValue ? snapshot.BatteryPercent.Value + "%" : "—";
            _percent.ForeColor = !snapshot.BatteryPercent.HasValue ? Color.FromArgb(139, 149, 165) :
                snapshot.BatteryPercent.Value <= LowBatteryAlertGate.ThresholdPercent ? Color.FromArgb(210, 77, 77) :
                Color.FromArgb(37, 147, 111);

            string state;
            Color stateColor;
            if (snapshot.IsOnline == true && snapshot.BatteryIsFresh)
            {
                state = "●  在线";
                stateColor = Color.FromArgb(37, 147, 111);
            }
            else if (snapshot.IsOnline == false)
            {
                state = "●  离线 / 休眠";
                stateColor = Color.FromArgb(204, 98, 85);
            }
            else
            {
                state = "●  " + snapshot.Status;
                stateColor = Color.FromArgb(124, 136, 154);
            }
            _status.Text = state;
            _status.ForeColor = stateColor;
            _device.Text = "VK M5 PRO · 2.4G";
            _updated.Text = snapshot.LastBatteryUpdateUtc.HasValue
                ? (snapshot.BatteryIsFresh ? "最近读取 " : "最后有效电量 ") + snapshot.LastBatteryUpdateUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")
                : "等待首次有效电量读取";
            _chart.SetPoints(_history.GetRecent(DateTimeOffset.UtcNow));
        }

        private void StartupCheckedChanged(object sender, EventArgs e)
        {
            try { StartupManager.SetEnabled(_startup.Checked); }
            catch (Exception ex)
            {
                _startup.CheckedChanged -= StartupCheckedChanged;
                _startup.Checked = ! _startup.Checked;
                _startup.CheckedChanged += StartupCheckedChanged;
                MessageBox.Show(this, "无法更改开机启动设置：\r\n" + ex.Message, "VK 鼠标电量",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static void OpenDataDirectory(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法打开数据目录：\r\n" + ex.Message, "VK 鼠标电量",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public void AllowClose() { _allowClose = true; }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Hide(); e.Handled = true; }
            base.OnKeyDown(e);
        }
    }
}

