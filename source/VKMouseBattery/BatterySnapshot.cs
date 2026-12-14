using System;

namespace VkMouseBattery
{
    internal sealed class DeviceReading
    {
        public int? BatteryPercent { get; private set; }
        public bool? IsOnline { get; private set; }
        public bool BatteryIsFresh { get; private set; }
        public string Status { get; private set; }

        public DeviceReading(int? batteryPercent, bool? isOnline, bool batteryIsFresh, string status)
        {
            BatteryPercent = batteryPercent;
            IsOnline = isOnline;
            BatteryIsFresh = batteryIsFresh;
            Status = status ?? "状态未知";
        }

        public static DeviceReading Unavailable(string status)
        {
            return new DeviceReading(null, null, false, status);
        }
    }

    internal sealed class BatterySnapshot
    {
        public DateTimeOffset SampledAtUtc { get; private set; }
        public DateTimeOffset? LastBatteryUpdateUtc { get; private set; }
        public int? BatteryPercent { get; private set; }
        public bool? IsOnline { get; private set; }
        public bool BatteryIsFresh { get; private set; }
        public string Status { get; private set; }

        public BatterySnapshot(DateTimeOffset sampledAtUtc, DateTimeOffset? lastBatteryUpdateUtc,
            int? batteryPercent, bool? isOnline, bool batteryIsFresh, string status)
        {
            if (batteryPercent.HasValue && (batteryPercent.Value < 0 || batteryPercent.Value > 100))
                throw new ArgumentOutOfRangeException("batteryPercent");
            SampledAtUtc = sampledAtUtc.ToUniversalTime();
            LastBatteryUpdateUtc = lastBatteryUpdateUtc.HasValue ? lastBatteryUpdateUtc.Value.ToUniversalTime() : (DateTimeOffset?)null;
            BatteryPercent = batteryPercent;
            IsOnline = isOnline;
            BatteryIsFresh = batteryIsFresh;
            Status = status ?? "状态未知";
        }

        public static BatterySnapshot Initial(DateTimeOffset now)
        {
            return new BatterySnapshot(now, null, null, null, false, "正在连接接收器…");
        }
    }

    internal sealed class BatteryHistoryPoint
    {
        public DateTimeOffset SampledAtUtc { get; private set; }
        public int? BatteryPercent { get; private set; }
        public bool? IsOnline { get; private set; }
        public bool BatteryIsFresh { get; private set; }

        public BatteryHistoryPoint(DateTimeOffset sampledAtUtc, int? batteryPercent, bool? isOnline, bool batteryIsFresh)
        {
            SampledAtUtc = sampledAtUtc.ToUniversalTime();
            BatteryPercent = batteryPercent;
            IsOnline = isOnline;
            BatteryIsFresh = batteryIsFresh;
        }
    }
}
