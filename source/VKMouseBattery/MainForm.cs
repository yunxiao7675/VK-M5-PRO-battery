using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace VkMouseBattery
{
    internal sealed class MainForm : Form
    {
        private readonly BatteryMonitor _monitor;
        private readonly BatteryHistoryStore _history;
        private readonly Label _percent = new Label();
        private readonly Label _percentUnit = new Label();
        private readonly Label _batteryCaption = new Label();
        private readonly Label _device = new Label();
        private readonly Label _updated = new Label();
        private readonly Label _historySummary = new Label();
        private readonly StatusBadge _status = new StatusBadge();
        private readonly Button _refreshIcon = new Button();
        private readonly BatteryLevelGlyph _batteryGlyph = new BatteryLevelGlyph();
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
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            ClientSize = new Size(820, 608);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = true;
            ShowInTaskbar = true;
            BackColor = Color.FromArgb(247, 248, 250);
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
                Padding = new Padding(30, 22, 30, 16),
                ColumnCount = 1,
                RowCount = 6,
                BackColor = BackColor
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 16));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 130));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 14));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));

            var heading = new Panel { Dock = DockStyle.Fill, BackColor = BackColor };
            var title = new Label
            {
                Text = "VK 鼠标电量",
                Font = new Font("Segoe UI", 21f, FontStyle.Bold),
                ForeColor = Color.FromArgb(32, 43, 59),
                AutoSize = true,
                Location = new Point(0, 0)
            };
            var subtitle = new Label
            {
                Text = "VK M5 PRO  ·  2.4G 接收器",
                Font = new Font("Segoe UI", 9f),
                ForeColor = Color.FromArgb(122, 134, 151),
                AutoSize = true,
                Location = new Point(2, 0)
            };
            _status.Size = new Size(190, 30);
            _status.Location = new Point(0, 17);
            // Positioned with the refresh button in PositionHeaderActions.
            _refreshIcon.Text = "刷新";
            _refreshIcon.FlatStyle = FlatStyle.Flat;
            _refreshIcon.FlatAppearance.BorderSize = 1;
            _refreshIcon.FlatAppearance.BorderColor = Color.FromArgb(224, 229, 236);
            _refreshIcon.BackColor = Color.White;
            _refreshIcon.ForeColor = Color.FromArgb(101, 115, 135);
            _refreshIcon.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _refreshIcon.Size = new Size(78, 34);
            _refreshIcon.Location = new Point(0, 15);
            // Positioned with the status badge in PositionHeaderActions.
            _refreshIcon.Cursor = Cursors.Hand;
            _refreshIcon.Click += (sender, args) => _refresh.PerformClick();
            heading.Controls.Add(title);
            heading.Controls.Add(subtitle);
            heading.Controls.Add(_status);
            heading.Controls.Add(_refreshIcon);
            subtitle.BringToFront();
            heading.Resize += (sender, args) =>
            {
                PositionHeaderText(heading, title, subtitle);
                PositionHeaderActions(heading);
            };
            layout.Controls.Add(heading, 0, 0);
            layout.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent }, 0, 1);

            var batteryCard = new RoundedSurfacePanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(22, 15, 22, 15)
            };
            _batteryCaption.Text = "当前电量";
            _batteryCaption.AutoSize = true;
            _batteryCaption.Font = new Font("Segoe UI", 9f);
            _batteryCaption.ForeColor = Color.FromArgb(137, 147, 162);
            _batteryCaption.Location = new Point(22, 11);

            _percent.Font = new Font("Segoe UI", 38f, FontStyle.Bold);
            _percent.ForeColor = Color.FromArgb(32, 43, 59);
            _percent.AutoSize = true;
            _percent.Location = new Point(20, 22);

            _percentUnit.Text = "%";
            _percentUnit.Font = new Font("Segoe UI", 18f);
            _percentUnit.ForeColor = Color.FromArgb(100, 114, 133);
            _percentUnit.AutoSize = true;
            _percentUnit.Location = new Point(0, 56);

            _batteryGlyph.Location = new Point(188, 25);
            _batteryGlyph.Size = new Size(31, 18);

            var divider = new Panel
            {
                BackColor = Color.FromArgb(237, 240, 244),
                Location = new Point(255, 20),
                Size = new Size(1, 90),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left
            };

            _device.Text = "VK M5 PRO · 2.4G";
            _device.AutoSize = true;
            _device.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            _device.ForeColor = Color.FromArgb(52, 65, 86);
            _device.Location = new Point(282, 41);

            _updated.AutoSize = true;
            _updated.Font = new Font("Segoe UI", 8.5f);
            _updated.ForeColor = Color.FromArgb(126, 138, 154);
            _updated.Location = new Point(282, 68);

            batteryCard.Controls.Add(_batteryCaption);
            batteryCard.Controls.Add(_percent);
            batteryCard.Controls.Add(_percentUnit);
            batteryCard.Controls.Add(_batteryGlyph);
            batteryCard.Controls.Add(divider);
            batteryCard.Controls.Add(_device);
            batteryCard.Controls.Add(_updated);
            layout.Controls.Add(batteryCard, 0, 2);
            layout.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent }, 0, 3);

            var chartCard = new RoundedSurfacePanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16, 13, 16, 10)
            };
            var chartLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Color.White,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            chartLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            chartLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            chartLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var chartHeader = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
            var historyTitle = new Label
            {
                Text = "电量历史",
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                ForeColor = Color.FromArgb(52, 65, 86),
                AutoSize = true,
                Location = new Point(1, 0)
            };
            _historySummary.Text = "7 天";
            _historySummary.Font = new Font("Segoe UI", 8.5f);
            _historySummary.ForeColor = Color.FromArgb(104, 117, 137);
            _historySummary.BackColor = Color.FromArgb(247, 249, 252);
            _historySummary.TextAlign = ContentAlignment.MiddleCenter;
            _historySummary.Size = new Size(44, 25);
            _historySummary.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _historySummary.Location = new Point(0, 0);
            chartHeader.Controls.Add(historyTitle);
            chartHeader.Controls.Add(_historySummary);
            chartHeader.Resize += (sender, args) =>
            {
                historyTitle.Top = Math.Max(0, (chartHeader.ClientSize.Height - historyTitle.Height) / 2);
                _historySummary.Left = chartHeader.ClientSize.Width - _historySummary.Width;
                _historySummary.Top = Math.Max(0, (chartHeader.ClientSize.Height - _historySummary.Height) / 2);
            };
            chartLayout.Controls.Add(chartHeader, 0, 0);

            _chart.Dock = DockStyle.Fill;
            chartLayout.Controls.Add(_chart, 0, 1);
            chartCard.Controls.Add(chartLayout);
            layout.Controls.Add(chartCard, 0, 4);

            var footer = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            _startup.Text = "登录 Windows 时启动";
            _startup.AutoSize = true;
            _startup.ForeColor = Color.FromArgb(82, 96, 117);
            _startup.Location = new Point(0, 15);
            _startup.Anchor = AnchorStyles.Left | AnchorStyles.Top;

            _refresh.Text = "立即刷新";
            StyleButton(_refresh, true);
            var folder = new Button { Text = "打开数据目录" };
            StyleButton(folder, false);
            folder.Click += (sender, args) => OpenDataDirectory(dataDirectory);

            footer.Controls.Add(_startup);
            footer.Controls.Add(folder);
            footer.Controls.Add(_refresh);
            footer.Resize += (sender, args) => PositionFooterActions(footer, folder);
            PositionFooterActions(footer, folder);
            layout.Controls.Add(footer, 0, 5);
            Controls.Add(layout);
            PositionHeaderText(heading, title, subtitle);
            PositionHeaderActions(heading);

            _toolTip.SetToolTip(_startup, "开机启动仅写入当前 Windows 用户的启动项，不需要管理员权限。");
            _toolTip.SetToolTip(folder, dataDirectory);
            _toolTip.SetToolTip(_status, "设备连接状态");
        }

        private static void PositionHeaderText(Panel heading, Label title, Label subtitle)
        {
            int dpi = heading.DeviceDpi > 0 ? heading.DeviceDpi : 96;
            int inset = Math.Max(1, (int)Math.Round(2f * dpi / 96f));
            int gap = Math.Max(1, (int)Math.Round(3f * dpi / 96f));
            title.Location = new Point(0, inset);
            subtitle.Location = new Point(inset, title.Bottom + gap);
        }

        private void PositionHeaderActions(Panel heading)
        {
            _refreshIcon.Left = heading.ClientSize.Width - _refreshIcon.Width;
            _refreshIcon.Top = Math.Max(0, (heading.ClientSize.Height - _refreshIcon.Height) / 2);
            _status.Left = _refreshIcon.Left - 8 - _status.Width;
            _status.Top = Math.Max(0, (heading.ClientSize.Height - _status.Height) / 2);
        }

        private void PositionFooterActions(Panel footer, Button folder)
        {
            _refresh.Left = footer.ClientSize.Width - _refresh.Width;
            _refresh.Top = Math.Max(0, (footer.ClientSize.Height - _refresh.Height) / 2);
            folder.Left = _refresh.Left - 8 - folder.Width;
            folder.Top = _refresh.Top;
        }

        private static void StyleButton(Button button, bool primary)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            button.FlatAppearance.BorderColor = Color.FromArgb(220, 226, 234);
            button.BackColor = primary ? Color.FromArgb(52, 127, 206) : Color.White;
            button.ForeColor = primary ? Color.White : Color.FromArgb(82, 96, 117);
            button.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            button.Size = new Size(primary ? 100 : 112, 34);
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

            _percent.Text = snapshot.BatteryPercent.HasValue ? snapshot.BatteryPercent.Value.ToString() : "—";
            _percent.ForeColor = !snapshot.BatteryPercent.HasValue ? Color.FromArgb(139, 149, 165) :
                snapshot.BatteryPercent.Value <= LowBatteryAlertGate.ThresholdPercent ? Color.FromArgb(198, 76, 74) :
                Color.FromArgb(32, 43, 59);
            _percentUnit.Visible = snapshot.BatteryPercent.HasValue;
            _percentUnit.Left = _percent.Left + _percent.Width - 1;

            Color glyphColor = !snapshot.BatteryPercent.HasValue ? Color.FromArgb(155, 165, 178) :
                snapshot.BatteryPercent.Value <= LowBatteryAlertGate.ThresholdPercent ? Color.FromArgb(198, 76, 74) :
                Color.FromArgb(57, 166, 118);
            _batteryGlyph.BatteryPercent = snapshot.BatteryPercent;
            _batteryGlyph.AccentColor = glyphColor;
            _batteryGlyph.Invalidate();

            string state;
            Color stateColor;
            Color stateFill;
            if (snapshot.IsOnline == true && snapshot.BatteryIsFresh)
            {
                state = "在线";
                stateColor = Color.FromArgb(37, 130, 94);
                stateFill = Color.FromArgb(239, 248, 243);
            }
            else if (snapshot.IsOnline == false)
            {
                state = "离线 / 休眠";
                stateColor = Color.FromArgb(190, 79, 72);
                stateFill = Color.FromArgb(253, 241, 239);
            }
            else
            {
                state = snapshot.Status;
                stateColor = Color.FromArgb(105, 117, 136);
                stateFill = Color.FromArgb(242, 244, 247);
            }
            _status.Text = state;
            _status.AccentColor = stateColor;
            _status.FillColor = stateFill;
            _status.Invalidate();
            _toolTip.SetToolTip(_status, snapshot.Status);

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
                _startup.Checked = !_startup.Checked;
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

    internal sealed class RoundedSurfacePanel : Panel
    {
        public RoundedSurfacePanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Color.White;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color outside = Parent == null ? SystemColors.Control : Parent.BackColor;
            e.Graphics.Clear(outside);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = ClientRectangle;
            bounds.Width = Math.Max(1, bounds.Width - 1);
            bounds.Height = Math.Max(1, bounds.Height - 1);
            using (GraphicsPath path = CreateRoundedPath(bounds, 11f))
            using (var fill = new SolidBrush(Color.White))
            using (var border = new Pen(Color.FromArgb(231, 234, 240), 1f))
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(border, path);
            }
        }

        private static GraphicsPath CreateRoundedPath(Rectangle bounds, float radius)
        {
            float diameter = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
            var path = new GraphicsPath();
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class StatusBadge : Control
    {
        public Color AccentColor { get; set; } = Color.FromArgb(37, 130, 94);
        public Color FillColor { get; set; } = Color.FromArgb(239, 248, 243);

        public StatusBadge()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            BackColor = Color.FromArgb(247, 248, 250);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (Parent != null) e.Graphics.Clear(Parent.BackColor);
            else e.Graphics.Clear(SystemColors.Control);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = ClientRectangle;
            bounds.Width = Math.Max(1, bounds.Width - 1);
            bounds.Height = Math.Max(1, bounds.Height - 1);
            using (GraphicsPath path = CreateRoundedPath(bounds))
            using (var fill = new SolidBrush(FillColor))
            using (var border = new Pen(Color.FromArgb(55, AccentColor), 1f))
            using (var dot = new SolidBrush(AccentColor))
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(border, path);
                float dotSize = Math.Max(6f, Height * 0.24f);
                e.Graphics.FillEllipse(dot, 11f, (Height - dotSize) / 2f, dotSize, dotSize);
            }
            TextRenderer.DrawText(e.Graphics, Text, Font,
                new Rectangle(25, 0, Math.Max(0, Width - 31), Height), AccentColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        private static GraphicsPath CreateRoundedPath(Rectangle bounds)
        {
            float diameter = Math.Min(bounds.Height, Math.Min(bounds.Width, bounds.Height));
            var path = new GraphicsPath();
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class BatteryLevelGlyph : Control
    {
        public int? BatteryPercent { get; set; }
        public Color AccentColor { get; set; } = Color.FromArgb(57, 166, 118);

        public BatteryLevelGlyph()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Color.White;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (Parent != null) e.Graphics.Clear(Parent.BackColor);
            else e.Graphics.Clear(SystemColors.Control);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float bodyWidth = Math.Max(10, Width - 5);
            float bodyHeight = Math.Max(8, Height - 3);
            var body = new RectangleF(0.5f, 1.5f, bodyWidth, bodyHeight);
            using (var outline = new Pen(AccentColor, 1.2f))
            using (var fill = new SolidBrush(AccentColor))
            {
                e.Graphics.DrawRoundedRectangle(body, 3f, outline);
                if (BatteryPercent.HasValue)
                {
                    float available = Math.Max(0f, bodyWidth - 6f);
                    float fillWidth = available * Math.Max(0, Math.Min(100, BatteryPercent.Value)) / 100f;
                    if (fillWidth > 0f)
                        e.Graphics.FillRectangle(fill, 3f, body.Y + 3f, fillWidth, Math.Max(1f, bodyHeight - 6f));
                }
                e.Graphics.FillRectangle(fill, body.Right + 1f, body.Y + bodyHeight * 0.31f, 3f, bodyHeight * 0.38f);
            }
        }
    }

    internal static class GraphicsExtensions
    {
        public static void DrawRoundedRectangle(this Graphics graphics, RectangleF bounds, float radius, Pen pen)
        {
            float diameter = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
            using (var path = new GraphicsPath())
            {
                path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
                path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
                path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
                path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
                path.CloseFigure();
                graphics.DrawPath(pen, path);
            }
        }
    }
}
