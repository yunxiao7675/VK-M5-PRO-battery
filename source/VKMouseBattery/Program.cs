using System;
using System.IO;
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

        private static string StartupLogPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "VKMouseBattery", "startup.log");
            }
        }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.ThreadException += (sender, eventArgs) => ShowStartupFailure("界面线程", eventArgs.Exception);
            AppDomain.CurrentDomain.UnhandledException += (sender, eventArgs) =>
                WriteStartupLog("未处理异常", eventArgs.ExceptionObject as Exception);
            try
            {
                Run(args);
            }
            catch (Exception ex)
            {
                ShowStartupFailure("启动流程", ex);
            }
        }

        private static void Run(string[] args)
        {
            WriteStartupLog("进入 Main", null);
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
                    WriteStartupLog("单实例检查：mutexCreated=" + createdNew + ", showSignalCreated=" + showSignalCreated, null);
                    if (!createdNew)
                    {
                        if (!showSignalCreated)
                        {
                            showSignal.Set();
                            WriteStartupLog("已向现有实例发送显示主面板信号", null);
                        }
                        else
                        {
                            WriteStartupLog("检测到不支持唤醒信号的旧版实例", null);
                            MessageBox.Show("VK 鼠标电量监控进程已启动，但当前版本无法唤醒它。请在任务栏通知区域检查隐藏图标。",
                                "VK 鼠标电量", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        return;
                    }

                    WriteStartupLog("创建应用上下文，hidden=" + startHidden, null);
                    Application.Run(new BatteryApplicationContext(!startHidden, ShowPanelEventName));
                    WriteStartupLog("应用消息循环已退出", null);
                }
            }
        }

        private static void ShowStartupFailure(string phase, Exception exception)
        {
            WriteStartupLog(phase, exception);
            try
            {
                MessageBox.Show("VK 鼠标电量监控启动失败。\r\n\r\n" + exception +
                    "\r\n\r\n诊断日志：" + StartupLogPath, "VK 鼠标电量监控",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }

        private static void WriteStartupLog(string message, Exception exception)
        {
            try
            {
                string directory = Path.GetDirectoryName(StartupLogPath);
                if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
                File.AppendAllText(StartupLogPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message +
                    (exception == null ? Environment.NewLine : Environment.NewLine + exception + Environment.NewLine),
                    System.Text.Encoding.UTF8);
            }
            catch { }
        }
    }
}
