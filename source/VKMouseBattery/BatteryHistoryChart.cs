using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace VkMouseBattery
{
    internal sealed class BatteryHistoryChart : Control
    {
        private IList<BatteryHistoryPoint> _points = new List<BatteryHistoryPoint>();
        private static readonly Color GridColor = Color.FromArgb(230, 234, 241);
        private static readonly Color LineColor = Color.FromArgb(43, 117, 213);
        private static readonly Color TextColor = Color.FromArgb(111, 122, 140);

        public BatteryHistoryChart()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.White;
            ForeColor = TextColor;
            Font = new Font("Segoe UI", 8.5f);
            MinimumSize = new Size(420, 160);
        }

        public void SetPoints(IList<BatteryHistoryPoint> points)
        {
            _points = points ?? new List<BatteryHistoryPoint>();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            Rectangle plot = new Rectangle(42, 12, Math.Max(20, Width - 56), Math.Max(30, Height - 72));
            DateTimeOffset end = DateTimeOffset.UtcNow;
            DateTimeOffset start = end - BatteryHistoryStore.Retention;

            using (var grid = new Pen(GridColor, 1f))
            using (var labelBrush = new SolidBrush(TextColor))
            using (var labelFont = new Font("Segoe UI", 8.2f))
            using (var line = new Pen(LineColor, 2.3f))
            using (var pointBrush = new SolidBrush(LineColor))
            using (var onlineBrush = new SolidBrush(Color.FromArgb(48, 166, 120)))
            using (var offlineBrush = new SolidBrush(Color.FromArgb(223, 91, 88)))
            using (var unknownBrush = new SolidBrush(Color.FromArgb(173, 181, 194)))
            {
                for (int percent = 0; percent <= 100; percent += 25)
                {
                    float y = plot.Bottom - (percent / 100f) * plot.Height;
                    g.DrawLine(grid, plot.Left, y, plot.Right, y);
                    TextRenderer.DrawText(g, percent + "%", labelFont, new Rectangle(0, (int)y - 8, 36, 16),
                        TextColor, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }

                int[] dayMarks = { 0, 1, 3, 5, 7 };
                foreach (int day in dayMarks)
                {
                    float x = plot.Left + plot.Width * day / 7f;
                    g.DrawLine(grid, x, plot.Top, x, plot.Bottom);
                    string label = day == 7 ? "现在" : (7 - day) + "天前";
                    TextRenderer.DrawText(g, label, labelFont,
                        new Rectangle((int)x - 29, plot.Bottom + 7, 58, 16), TextColor,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
                }

                DrawConnectionStrip(g, plot, start, end, onlineBrush, offlineBrush, unknownBrush);
                var valid = _points.Where(p => p.BatteryPercent.HasValue && p.BatteryIsFresh && p.SampledAtUtc >= start && p.SampledAtUtc <= end)
                    .OrderBy(p => p.SampledAtUtc).ToList();
                PointF? previous = null;
                DateTimeOffset previousTime = DateTimeOffset.MinValue;
                foreach (BatteryHistoryPoint p in valid)
                {
                    float x = plot.Left + (float)((p.SampledAtUtc - start).TotalSeconds / BatteryHistoryStore.Retention.TotalSeconds) * plot.Width;
                    float y = plot.Bottom - p.BatteryPercent.Value / 100f * plot.Height;
                    var current = new PointF(x, y);
                    if (previous.HasValue && p.SampledAtUtc - previousTime <= TimeSpan.FromMinutes(5))
                        g.DrawLine(line, previous.Value, current);
                    g.FillEllipse(pointBrush, x - 2.4f, y - 2.4f, 4.8f, 4.8f);
                    previous = current;
                    previousTime = p.SampledAtUtc;
                }

                using (var legendFont = new Font("Segoe UI", 8f))
                {
                    g.DrawLine(line, plot.Left + 8, Height - 10, plot.Left + 25, Height - 10);
                    TextRenderer.DrawText(g, "电量", legendFont, new Point(plot.Left + 29, Height - 18), TextColor);
                    g.FillRectangle(onlineBrush, plot.Left + 86, Height - 14, 10, 8);
                    TextRenderer.DrawText(g, "在线", legendFont, new Point(plot.Left + 100, Height - 18), TextColor);
                    g.FillRectangle(offlineBrush, plot.Left + 141, Height - 14, 10, 8);
                    TextRenderer.DrawText(g, "离线", legendFont, new Point(plot.Left + 155, Height - 18), TextColor);
                }

                if (valid.Count == 0)
                {
                    const string empty = "暂时没有可绘制的电量记录";
                    Size size = TextRenderer.MeasureText(g, empty, labelFont);
                    TextRenderer.DrawText(g, empty, labelFont,
                        new Point(plot.Left + (plot.Width - size.Width) / 2, plot.Top + plot.Height / 2 - 10), TextColor);
                }
            }
        }

        private void DrawConnectionStrip(Graphics g, Rectangle plot, DateTimeOffset start, DateTimeOffset end,
            Brush online, Brush offline, Brush unknown)
        {
            List<BatteryHistoryPoint> points = _points.Where(p => p.SampledAtUtc >= start && p.SampledAtUtc <= end)
                .OrderBy(p => p.SampledAtUtc).ToList();
            if (points.Count == 0) return;
            int y = plot.Bottom + 1;
            int height = 4;
            for (int i = 0; i < points.Count; i++)
            {
                DateTimeOffset leftTime = points[i].SampledAtUtc;
                DateTimeOffset rightTime = i + 1 < points.Count ? points[i + 1].SampledAtUtc : end;
                float left = plot.Left + (float)((leftTime - start).TotalSeconds / BatteryHistoryStore.Retention.TotalSeconds) * plot.Width;
                float right = plot.Left + (float)((rightTime - start).TotalSeconds / BatteryHistoryStore.Retention.TotalSeconds) * plot.Width;
                Brush brush = points[i].IsOnline == true ? online : points[i].IsOnline == false ? offline : unknown;
                g.FillRectangle(brush, left, y, Math.Max(1f, right - left), height);
            }
        }
    }
}
