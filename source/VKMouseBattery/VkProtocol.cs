using System;
using System.Linq;

namespace VkMouseBattery
{
    internal sealed class VkMouseStatus
    {
        public bool IsOnline { get; private set; }
        public int? BatteryPercent { get; private set; }
        public bool CanRead { get; private set; }
        public bool CanSend { get; private set; }
        public bool IsRfBoot { get; private set; }

        public VkMouseStatus(bool isOnline, int? batteryPercent, bool canRead, bool canSend, bool isRfBoot)
        {
            IsOnline = isOnline;
            BatteryPercent = batteryPercent;
            CanRead = canRead;
            CanSend = canSend;
            IsRfBoot = isRfBoot;
        }
    }

    internal static class VkProtocol
    {
        public const int VendorId = 0x374A;
        public const int ProductId = 0xA329;
        public const int UsagePage = 0xFFFF;
        public const int Usage = 0x0002;
        public const int FeatureReportLength = 65;
        public const byte StatusCommand = 0xF7;
        public const byte SelectDeviceCommand = 0xF6;
        public const byte MouseDeviceSelector = 0x05;
        public const byte ReadReadyCommand = 0xFC;

        public static byte[] BuildFeatureCommand(byte command, params byte[] arguments)
        {
            int payloadLength = FeatureReportLength - 1;
            byte[] report = new byte[FeatureReportLength];
            report[0] = 0; // HID feature report ID.
            report[1] = command;
            if (arguments != null)
            {
                int count = Math.Min(arguments.Length, payloadLength - 1);
                Array.Copy(arguments, 0, report, 2, count);
            }
            return report;
        }

        // HidD_GetFeature returns the Windows report-ID prefix at byte 0. VK's
        // WebHID/protocol parser receives the payload without that prefix.
        public static byte[] NormalizeWindowsFeatureReport(byte[] report)
        {
            if (report == null || report.Length < 2 || report[0] != 0)
                return new byte[0];
            return report.Skip(1).ToArray();
        }

        public static bool TryParseMouseStatus(byte[] normalizedPayload, out VkMouseStatus status)
        {
            status = null;
            if (normalizedPayload == null || normalizedPayload.Length < 9)
                return false;

            int deviceType = normalizedPayload[6];
            if (deviceType != 2 && deviceType != 3)
                return false; // Type 1 contains keyboard data only.

            bool online = normalizedPayload[4] == 0;
            int rawBattery = normalizedPayload[2];
            int? battery = online && rawBattery <= 100 ? (int?)rawBattery : null;
            status = new VkMouseStatus(
                online,
                battery,
                normalizedPayload[0] == 1,
                normalizedPayload[5] == 1,
                normalizedPayload[8] == 1);
            return true;
        }

        public static DeviceReading ToReading(VkMouseStatus status)
        {
            if (status == null)
                return DeviceReading.Unavailable("等待鼠标状态");
            if (status.IsRfBoot)
                return DeviceReading.Unavailable("接收器处于引导模式");
            if (!status.IsOnline)
                return new DeviceReading(null, false, false, "鼠标离线或休眠");
            if (!status.BatteryPercent.HasValue)
                return new DeviceReading(null, true, false, "已连接，接收器未提供有效电量");
            return new DeviceReading(status.BatteryPercent, true, true, "在线");
        }
    }
}
