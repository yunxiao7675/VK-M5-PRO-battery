using System;
using System.Threading;
using System.Windows.Forms;

namespace VkMouseBattery
{
    internal static class Program
    {
        private static string ShowPanelEventName
        {
            get { return "Local\\VKMouseBattery.ShowPanel." + Environment.UserName; }
        }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args != null && Array.Exists(args, a => String.Equals(a, "--probe-once", StringComparison.OrdinalIgnoreCase)))
            {
                DeviceReading reading = new VkHidBatteryReader().Read();
                string percent = reading.BatteryPercent.HasValue ? reading.BatteryPercent.Value + "%" : "暂无有效电量";
                string online = reading.IsOnline == true ? "在线" : reading.IsOnline == false ? "离线" : "状态未知";
                MessageBox.Show("设备：VK M5 PRO · 2.4G\r\n电量：" + percent + "\r\n状态：" + online + "\r\n\r\n" + reading.Status,
                    "硬件探测", MessageBoxButtons.OK, reading.BatteryPercent.HasValue ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                return;
            }

            bool startHidden = args != null && Array.Exists(args, a => String.Equals(a, "--autostart", StringComparison.OrdinalIgnoreCase));
            bool showSignalCreated;
            using (var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowPanelEventName, out showSignalCreated))
            {
                bool createdNew;
                using (var mutex = new Mutex(true, "Local\\VKMouseBattery.SingleInstance." + Environment.UserName, out createdNew))
                {
                    if (!createdNew)
                    {
                        if (!showSignalCreated) showSignal.Set();
                        else MessageBox.Show("VK 鼠标电量监控进程已启动，但当前版本无法唤醒它。请在任务栏通知区域检查隐藏图标。", "VK 鼠标电量",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }

                    Application.Run(new BatteryApplicationContext(!startHidden, showSignal));
                }
            }
        }
    }
}
