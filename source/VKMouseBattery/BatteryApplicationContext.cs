using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace VkMouseBattery
{
    internal sealed class BatteryApplicationContext : ApplicationContext
    {
        private readonly BatteryMonitor _monitor;
        private readonly MainForm _mainForm;
        private readonly NotifyIcon _tray;
        private readonly string _showSignalName;
        private readonly System.Windows.Forms.Timer _showSignalTimer;
        private Icon _currentIcon;
        private bool _isExiting;

        public BatteryApplicationContext(bool showPanel, string showSignalName)
        {
            _showSignalName = showSignalName ?? throw new ArgumentNullException("showSignalName");
            _showSignalTimer = new System.Windows.Forms.Timer { Interval = 250 };
            _showSignalTimer.Tick += CheckShowPanelSignal;
            _showSignalTimer.Start();
            string dataDirectory = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VKMouseBattery");
            var history = new BatteryHistoryStore(System.IO.Path.Combine(dataDirectory, "battery-history.csv"));
            var alertStore = new LowBatteryAlertStateStore(System.IO.Path.Combine(dataDirectory, "low-alert.state"));
            _monitor = new BatteryMonitor(new VkHidBatteryReader(), history, alertStore);
            _mainForm = new MainForm(_monitor, dataDirectory);
            IntPtr handle = _mainForm.Handle; // Ensure BeginInvoke is available while the panel is hidden.

            var menu = new ContextMenuStrip();
            menu.Items.Add("打开主面板", null, (s, e) => ShowPanel());
            menu.Items.Add("立即刷新", null, async (s, e) => await _monitor.RefreshNowAsync());
            menu.Items.Add(new ToolStripSeparator());
            var startup = new ToolStripMenuItem("登录 Windows 时启动") { Checked = StartupManager.IsEnabled(), CheckOnClick = true };
            startup.Click += (s, e) =>
            {
                try { StartupManager.SetEnabled(startup.Checked); }
                catch (Exception ex)
                {
                    startup.Checked = !startup.Checked;
                    MessageBox.Show(_mainForm, "无法更改开机启动设置：\r\n" + ex.Message,
                        "VK 鼠标电量", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            menu.Items.Add(startup);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, (s, e) => ExitApplication());

            _currentIcon = TrayIconFactory.Create(null, null, false);
            _tray = new NotifyIcon
            {
                Visible = true,
                Icon = _currentIcon,
                Text = "VK M5 PRO · 正在读取",
                ContextMenuStrip = menu
            };
            _tray.MouseDoubleClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowPanel(); };
            _monitor.SnapshotChanged += OnSnapshotChanged;
            _monitor.LowBattery += OnLowBattery;
            _monitor.Start();
            if (showPanel) ShowPanel();
        }

        private void CheckShowPanelSignal(object sender, EventArgs args)
        {
            if (_isExiting) return;
            try
            {
                using (EventWaitHandle signal = EventWaitHandle.OpenExisting(_showSignalName))
                    if (signal.WaitOne(0)) ShowPanel();
            }
            catch (WaitHandleCannotBeOpenedException) { }
            catch (ObjectDisposedException) { _showSignalTimer.Stop(); }
            catch (UnauthorizedAccessException) { }
        }

        private void OnSnapshotChanged(BatterySnapshot snapshot)
        {
            if (_isExiting) return;
            try
            {
                _mainForm.BeginInvoke(new Action(() =>
                {
                    if (_isExiting) return;
                    Icon next = TrayIconFactory.Create(snapshot.BatteryPercent, snapshot.IsOnline, snapshot.BatteryIsFresh);
                    Icon old = _currentIcon;
                    _currentIcon = next;
                    _tray.Icon = next;
                    _tray.Text = TrayIconFactory.BuildTooltip(snapshot);
                    if (old != null) old.Dispose();
                    _mainForm.SnapshotChanged(snapshot);
                }));
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        private void OnLowBattery(BatterySnapshot snapshot)
        {
            if (_isExiting) return;
            try
            {
                _mainForm.BeginInvoke(new Action(() =>
                {
                    if (_isExiting) return;
                    _tray.BalloonTipTitle = "VK M5 PRO 电量偏低";
                    _tray.BalloonTipText = "当前电量 " + snapshot.BatteryPercent.Value + "%。请及时充电。";
                    _tray.BalloonTipIcon = ToolTipIcon.Warning;
                    _tray.ShowBalloonTip(6000);
                }));
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        private void ShowPanel()
        {
            if (_isExiting) return;
            if (!_mainForm.Visible) _mainForm.Show();
            if (_mainForm.WindowState == FormWindowState.Minimized) _mainForm.WindowState = FormWindowState.Normal;
            _mainForm.Activate();
        }

        private void ExitApplication()
        {
            if (_isExiting) return;
            _isExiting = true;
            _showSignalTimer.Stop();
            _showSignalTimer.Dispose();
            _monitor.SnapshotChanged -= OnSnapshotChanged;
            _monitor.LowBattery -= OnLowBattery;
            _monitor.Dispose();
            _mainForm.AllowClose();
            _mainForm.Close();
            _tray.Visible = false;
            _tray.Dispose();
            if (_currentIcon != null) _currentIcon.Dispose();
            ExitThread();
        }

        protected override void ExitThreadCore()
        {
            if (!_isExiting) ExitApplication();
            base.ExitThreadCore();
        }
    }
}
