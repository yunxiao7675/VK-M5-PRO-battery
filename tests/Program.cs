using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using VkMouseBattery;

namespace VkMouseBattery.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main(string[] args)
        {
            if (args != null && Array.Exists(args, a => String.Equals(a, "--hardware", StringComparison.OrdinalIgnoreCase)))
                return HardwareProbe();

            Run("Windows HID Report ID normalization", TestReportNormalization);
            Run("VK M5 PRO online mouse battery decoding", TestMouseDecoding);
            Run("Keyboard-only and malformed payload rejection", TestInvalidPayloads);
            Run("Offline status never fabricates a zero battery", TestOfflineDoesNotBecomeZero);
            Run("Feature report command construction", TestCommands);
            Run("Tray number formatting", TestTrayFormatting);
            Run("Low-battery notification episode and re-arm", TestLowBatteryGate);
            Run("Low-battery alert persistence", TestAlertStatePersistence);
            Run("History sampling, change capture, retention and reload", TestHistoryStore);
            Run("Monitor preserves last good battery on busy reader", TestMonitorRetention);
            Console.WriteLine();
            Console.WriteLine("结果：{0} 通过，{1} 失败。", _passed, _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static int HardwareProbe()
        {
            DeviceReading reading = new VkHidBatteryReader().Read();
            Console.WriteLine("hardware.status=" + reading.Status);
            Console.WriteLine("hardware.online=" + (reading.IsOnline.HasValue ? reading.IsOnline.Value.ToString() : "unknown"));
            Console.WriteLine("hardware.battery=" + (reading.BatteryPercent.HasValue ? reading.BatteryPercent.Value.ToString(CultureInfo.InvariantCulture) : "unknown"));
            return reading.BatteryPercent.HasValue && reading.IsOnline == true ? 0 : 2;
        }

        private static void Run(string name, Action test)
        {
            try { test(); _passed++; Console.WriteLine("[通过] " + name); }
            catch (Exception ex) { _failed++; Console.WriteLine("[失败] " + name + "：" + ex.Message); }
        }

        private static void TestReportNormalization()
        {
            byte[] raw = new byte[] { 0, 0, 0, 54, 1, 0, 1, 2, 0, 0 };
            byte[] payload = VkProtocol.NormalizeWindowsFeatureReport(raw);
            Equal(9, payload.Length, "Report ID should be stripped");
            Equal((byte)54, payload[2], "VK payload battery offset");
            Equal((byte)2, payload[6], "VK payload device type offset");
            Equal(0, VkProtocol.NormalizeWindowsFeatureReport(new byte[] { 1, 2, 3 }).Length, "nonzero report ID rejected");
        }

        private static void TestMouseDecoding()
        {
            byte[] payload = new byte[] { 0, 0, 54, 1, 0, 1, 2, 0, 0 };
            VkMouseStatus status;
            True(VkProtocol.TryParseMouseStatus(payload, out status), "mouse report recognized");
            True(status.IsOnline, "mouse online");
            Equal(54, status.BatteryPercent.Value, "battery percent");
            DeviceReading reading = VkProtocol.ToReading(status);
            Equal(54, reading.BatteryPercent.Value, "reading percent");
            True(reading.BatteryIsFresh, "fresh status");

            byte[] both = new byte[] { 0, 10, 21, 1, 0, 1, 3, 0, 0 };
            True(VkProtocol.TryParseMouseStatus(both, out status), "combined report recognized");
            Equal(21, status.BatteryPercent.Value, "mouse field selected, not keyboard field");
        }

        private static void TestInvalidPayloads()
        {
            VkMouseStatus status;
            True(!VkProtocol.TryParseMouseStatus(null, out status), "null rejected");
            True(!VkProtocol.TryParseMouseStatus(new byte[8], out status), "short report rejected");
            True(!VkProtocol.TryParseMouseStatus(new byte[] { 0, 0, 77, 0, 0, 1, 1, 0, 0 }, out status), "keyboard-only report rejected");
            True(VkProtocol.TryParseMouseStatus(new byte[] { 0, 0, 101, 1, 0, 1, 2, 0, 0 }, out status), "mouse state still available");
            True(!status.BatteryPercent.HasValue, "out-of-range battery ignored");
            True(status.IsOnline, "online state is independent from battery validity");
        }

        private static void TestOfflineDoesNotBecomeZero()
        {
            VkMouseStatus status;
            True(VkProtocol.TryParseMouseStatus(new byte[] { 0, 0, 0, 1, 1, 0, 2, 0, 0 }, out status), "offline report recognized");
            True(!status.IsOnline, "offline state");
            True(!status.BatteryPercent.HasValue, "offline cached value is not considered fresh battery");
            DeviceReading reading = VkProtocol.ToReading(status);
            True(!reading.BatteryPercent.HasValue, "offline reading has no new battery");
            True(reading.IsOnline == false, "offline state retained");
        }

        private static void TestCommands()
        {
            byte[] status = VkProtocol.BuildFeatureCommand(VkProtocol.StatusCommand);
            Equal(VkProtocol.FeatureReportLength, status.Length, "report length");
            Equal((byte)0, status[0], "report ID");
            Equal((byte)0xF7, status[1], "status command");
            byte[] select = VkProtocol.BuildFeatureCommand(VkProtocol.SelectDeviceCommand, VkProtocol.MouseDeviceSelector);
            Equal((byte)0xF6, select[1], "select command");
            Equal((byte)5, select[2], "mouse selector");
        }

        private static void TestTrayFormatting()
        {
            Equal("—", TrayIconFactory.FormatTrayText(null), "unknown battery");
            Equal("00", TrayIconFactory.FormatTrayText(0), "zero");
            Equal("07", TrayIconFactory.FormatTrayText(7), "single digit");
            Equal("54", TrayIconFactory.FormatTrayText(54), "two digit");
            Equal("100", TrayIconFactory.FormatTrayText(100), "three digit");
            Equal("100", TrayIconFactory.FormatTrayText(120), "upper clamp");
        }

        private static void TestLowBatteryGate()
        {
            var gate = new LowBatteryAlertGate(true);
            DateTimeOffset now = DateTimeOffset.UtcNow;
            True(!gate.Observe(Snapshot(now, 18, false, false)), "offline should not alert");
            True(gate.IsArmed, "offline does not consume alert");
            True(gate.Observe(Snapshot(now.AddSeconds(2), 18, true, true)), "first online low reading alerts");
            True(!gate.Observe(Snapshot(now.AddSeconds(4), 17, true, true)), "same episode only alerts once");
            True(!gate.Observe(Snapshot(now.AddSeconds(6), 22, true, true)), "recovery does not alert");
            True(gate.IsArmed, "recovery re-arms");
            True(gate.Observe(Snapshot(now.AddSeconds(8), 20, true, true)), "new low episode alerts");
        }

        private static void TestAlertStatePersistence()
        {
            string directory = MakeTempDirectory();
            try
            {
                string path = Path.Combine(directory, "low-alert.state");
                var store = new LowBatteryAlertStateStore(path);
                True(store.LoadArmed(), "new state starts armed");
                store.SaveArmed(false);
                True(!new LowBatteryAlertStateStore(path).LoadArmed(), "disarmed state persists");
                store.SaveArmed(true);
                True(new LowBatteryAlertStateStore(path).LoadArmed(), "re-armed state persists");
            }
            finally { SafeDeleteTemp(directory); }
        }

        private static void TestHistoryStore()
        {
            string directory = MakeTempDirectory();
            try
            {
                string path = Path.Combine(directory, "history.csv");
                var store = new BatteryHistoryStore(path);
                DateTimeOffset t0 = DateTimeOffset.UtcNow.AddMinutes(-5);
                True(store.Record(Snapshot(t0, 54, true, true)), "first sample stored");
                True(!store.Record(Snapshot(t0.AddSeconds(2), 54, true, true)), "unchanged rapid sample skipped");
                True(store.Record(Snapshot(t0.AddSeconds(3), 53, true, true)), "battery change stored immediately");
                True(store.Record(Snapshot(t0.AddSeconds(4), 53, false, false)), "connection change stored immediately");
                True(store.Record(Snapshot(t0.AddMinutes(1).AddSeconds(4), 53, false, false)), "minute sample stored");
                Equal(4, store.GetRecent(t0.AddMinutes(1).AddSeconds(4)).Count, "expected sample count");

                var reloaded = new BatteryHistoryStore(path);
                Equal(4, reloaded.GetRecent(t0.AddMinutes(1).AddSeconds(4)).Count, "CSV reload");
                DateTimeOffset later = t0.AddDays(8);
                True(reloaded.Record(Snapshot(later, 48, true, true)), "new sample after retention window");
                IList<BatteryHistoryPoint> recent = reloaded.GetRecent(later);
                Equal(1, recent.Count, "older than seven days pruned");
                Equal(48, recent[0].BatteryPercent.Value, "new retained value");
                string[] lines = File.ReadAllLines(path);
                Equal(2, lines.Length, "pruned file rewritten atomically with header");
            }
            finally { SafeDeleteTemp(directory); }
        }

        private static void TestMonitorRetention()
        {
            string directory = MakeTempDirectory();
            try
            {
                var fake = new FakeReader();
                fake.Readings.Enqueue(new DeviceReading(54, true, true, "在线"));
                fake.Readings.Enqueue(DeviceReading.Unavailable("接收器正被其他软件占用"));
                fake.Readings.Enqueue(new DeviceReading(null, false, false, "鼠标离线或休眠"));
                var history = new BatteryHistoryStore(Path.Combine(directory, "history.csv"));
                var monitor = new BatteryMonitor(fake, history,
                    new LowBatteryAlertStateStore(Path.Combine(directory, "low-alert.state")));
                monitor.RefreshNowAsync().GetAwaiter().GetResult();
                Equal(54, monitor.Current.BatteryPercent.Value, "initial valid reading");
                monitor.RefreshNowAsync().GetAwaiter().GetResult();
                Equal(54, monitor.Current.BatteryPercent.Value, "busy state preserves last battery");
                True(!monitor.Current.BatteryIsFresh, "busy state marked stale");
                monitor.RefreshNowAsync().GetAwaiter().GetResult();
                Equal(54, monitor.Current.BatteryPercent.Value, "offline preserves last battery");
                True(monitor.Current.IsOnline == false, "offline state replaces online flag");
                monitor.Dispose();
            }
            finally { SafeDeleteTemp(directory); }
        }

        private static BatterySnapshot Snapshot(DateTimeOffset timestamp, int? battery, bool? online, bool fresh)
        {
            return new BatterySnapshot(timestamp, battery.HasValue ? (DateTimeOffset?)timestamp : null,
                battery, online, fresh, "测试");
        }

        private static string MakeTempDirectory()
        {
            string path = Path.Combine(Path.GetTempPath(), "VKMouseBattery.Tests." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return Path.GetFullPath(path);
        }

        private static void SafeDeleteTemp(string path)
        {
            string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
            string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (full.StartsWith(temp, StringComparison.OrdinalIgnoreCase) && Directory.Exists(full))
                Directory.Delete(full, true);
        }

        private static void True(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException(message + "; expected=" + expected + ", actual=" + actual);
        }

        private sealed class FakeReader : IVkBatteryReader
        {
            public readonly Queue<DeviceReading> Readings = new Queue<DeviceReading>();
            public DeviceReading Read()
            {
                return Readings.Count == 0 ? DeviceReading.Unavailable("无测试样本") : Readings.Dequeue();
            }
        }
    }
}

