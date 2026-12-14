using System;
using System.Globalization;
using System.IO;

namespace VkMouseBattery
{
    internal sealed class LowBatteryAlertGate
    {
        public const int ThresholdPercent = 20;
        public bool IsArmed { get; private set; }

        public LowBatteryAlertGate(bool initiallyArmed)
        {
            IsArmed = initiallyArmed;
        }

        public bool Observe(BatterySnapshot snapshot)
        {
            if (snapshot == null || !snapshot.BatteryPercent.HasValue)
                return false;
            if (snapshot.BatteryPercent.Value > ThresholdPercent)
            {
                IsArmed = true;
                return false;
            }
            if (snapshot.IsOnline != true || !snapshot.BatteryIsFresh || !IsArmed)
                return false;
            IsArmed = false;
            return true;
        }
    }

    internal sealed class LowBatteryAlertStateStore
    {
        private readonly string _path;
        public LowBatteryAlertStateStore(string path) { _path = path; }

        public bool LoadArmed()
        {
            try
            {
                if (!File.Exists(_path)) return true;
                string value = File.ReadAllText(_path).Trim();
                return !String.Equals(value, "0", StringComparison.Ordinal);
            }
            catch { return true; }
        }

        public void SaveArmed(bool armed)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                string temp = _path + ".tmp";
                File.WriteAllText(temp, armed ? "1" : "0", System.Text.Encoding.ASCII);
                if (File.Exists(_path)) File.Replace(temp, _path, null);
                else File.Move(temp, _path);
            }
            catch { /* A notification-state write must never stop battery monitoring. */ }
        }
    }
}
