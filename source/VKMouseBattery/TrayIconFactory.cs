using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace VkMouseBattery
{
    internal static class TrayIconFactory
    {
        public static string FormatTrayText(int? percent)
        {
            if (!percent.HasValue) return "—";
            int value = Math.Max(0, Math.Min(100, percent.Value));
            return value < 10 ? "0" + value : value.ToString();
        }

        public static Icon Create(int? percent, bool? online, bool isFresh)
        {
            int value = percent.HasValue ? Math.Max(0, Math.Min(100, percent.Value)) : -1;
            Color fill = value < 0 ? Color.FromArgb(105, 117, 137) :
                !isFresh ? Color.FromArgb(108, 124, 149) :
                !online.HasValue ? Color.FromArgb(108, 124, 149) :
                !online.Value ? Color.FromArgb(127, 140, 160) :
                value <= LowBatteryAlertGate.ThresholdPercent ? Color.FromArgb(218, 75, 77) :
                Color.FromArgb(35, 151, 116);

            using (var bitmap = new Bitmap(32, 32))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (var path = new GraphicsPath())
            using (var brush = new SolidBrush(fill))
            using (var border = new Pen(Color.FromArgb(240, 255, 255, 255), 1.1f))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.Clear(Color.Transparent);
                path.AddRoundedRectangle(new Rectangle(1, 2, 30, 28), 7);
                graphics.FillPath(brush, path);
                graphics.DrawPath(border, path);
                string text = FormatTrayText(percent);
                float size = text.Length >= 3 ? 12.5f : text.Length == 1 ? 17f : 15.5f;
                using (var font = new Font("Segoe UI", size, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var textBrush = new SolidBrush(Color.White))
                using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    graphics.DrawString(text, font, textBrush, new RectangleF(0, 2, 32, 27), format);

                IntPtr handle = bitmap.GetHicon();
                try
                {
                    using (Icon borrowed = Icon.FromHandle(handle)) return (Icon)borrowed.Clone();
                }
                finally { NativeMethods.DestroyIcon(handle); }
            }
        }

        public static string BuildTooltip(BatterySnapshot snapshot)
        {
            if (snapshot == null) return "VK M5 PRO · 正在读取";
            string percent = snapshot.BatteryPercent.HasValue ? snapshot.BatteryPercent.Value + "%" : "电量未知";
            string state = snapshot.IsOnline == true ? (snapshot.BatteryIsFresh ? "在线" : "状态读取中") :
                snapshot.IsOnline == false ? "离线/休眠" : "连接状态未知";
            string time = snapshot.LastBatteryUpdateUtc.HasValue
                ? " · 更新 " + snapshot.LastBatteryUpdateUtc.Value.ToLocalTime().ToString("HH:mm:ss")
                : "";
            string tooltip = "VK M5 PRO · " + percent + " · " + state + time;
            if (tooltip.Length > 63) tooltip = tooltip.Substring(0, 63);
            return tooltip;
        }

        private static class NativeMethods
        {
            [DllImport("user32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool DestroyIcon(IntPtr icon);
        }
    }

    internal static class GraphicsPathExtensions
    {
        public static void AddRoundedRectangle(this GraphicsPath path, Rectangle bounds, int radius)
        {
            int diameter = radius * 2;
            var arc = new Rectangle(bounds.Location, new Size(diameter, diameter));
            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
        }
    }
}
