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
        private static readonly Color GridColor = Color.FromArgb(237, 240, 244);
        private static readonly Color VerticalGridColor = Color.FromArgb(242, 244, 247);
        private static readonly Color LineColor = Color.FromArgb(57, 132, 213);
        private static readonly Color TextColor = Color.FromArgb(133, 145, 162);

        public BatteryHistoryChart()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.White;
            ForeColor = TextColor;
            Font = new Font("Segoe UI", 9f);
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
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.Clear(BackColor);

            const int left = 50;
            const int right = 14;
            const int top = 12;
            const int bottom = 37;
            Rectangle plot = new Rectangle(left, top,
                Math.Max(20, Width - left - right), Math.Max(30, Height - top - bottom));
            DateTimeOffset end = DateTimeOffset.UtcNow;
            DateTimeOffset start = end - BatteryHistoryStore.Retention;

            using (var grid = new Pen(GridColor, 1f))
            using (var verticalGrid = new Pen(VerticalGridColor, 1f))
            using (var labelFont = new Font("Segoe UI", 8.5f))
            using (var line = new Pen(LineColor, 1.6f))
            {
                line.StartCap = LineCap.Round;
                line.EndCap = LineCap.Round;
                line.LineJoin = LineJoin.Round;

                for (int percent = 0; percent <= 100; percent += 25)
                {
                    float y = plot.Bottom - (percent / 100f) * plot.Height;
                    g.DrawLine(grid, plot.Left, y, plot.Right, y);
                    TextRenderer.DrawText(g, percent + "%", labelFont,
                        new Rectangle(0, (int)y - 8, left - 10, 16), TextColor,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }

                int[] dayMarks = { 0, 1, 3, 5, 7 };
                for (int i = 0; i < dayMarks.Length; i++)
                {
                    int day = dayMarks[i];
                    float x = plot.Left + plot.Width * day / 7f;
                    g.DrawLine(verticalGrid, x, plot.Top, x, plot.Bottom);
                    string label = day == 7 ? "现在" : (7 - day) + " 天前";
                    Rectangle labelBounds;
                    TextFormatFlags labelFlags;
                    if (i == 0)
                    {
                        labelBounds = new Rectangle((int)x, plot.Bottom + 7, 62, 18);
                        labelFlags = TextFormatFlags.Left;
                    }
                    else if (i == dayMarks.Length - 1)
                    {
                        labelBounds = new Rectangle((int)x - 62, plot.Bottom + 7, 62, 18);
                        labelFlags = TextFormatFlags.Right;
                    }
                    else
                    {
                        labelBounds = new Rectangle((int)x - 31, plot.Bottom + 7, 62, 18);
                        labelFlags = TextFormatFlags.HorizontalCenter;
                    }
                    TextRenderer.DrawText(g, label, labelFont, labelBounds, TextColor,
                        labelFlags | TextFormatFlags.NoPadding);
                }

                List<BatteryHistoryPoint> valid = _points
                    .Where(p => p.BatteryPercent.HasValue && p.BatteryIsFresh && p.SampledAtUtc >= start && p.SampledAtUtc <= end)
                    .OrderBy(p => p.SampledAtUtc)
                    .ToList();

                if (valid.Count == 0)
                {
                    const string empty = "暂时没有可绘制的电量记录";
                    Size size = TextRenderer.MeasureText(g, empty, labelFont);
                    TextRenderer.DrawText(g, empty, labelFont,
                        new Point(plot.Left + (plot.Width - size.Width) / 2, plot.Top + plot.Height / 2 - 10), TextColor);
                    return;
                }

                PointF? previous = null;
                DateTimeOffset previousTime = DateTimeOffset.MinValue;
                System.Drawing.Drawing2D.GraphicsState clipState = g.Save();
                g.SetClip(plot);
                foreach (BatteryHistoryPoint point in valid)
                {
                    float x = plot.Left + (float)((point.SampledAtUtc - start).TotalSeconds /
                        BatteryHistoryStore.Retention.TotalSeconds) * plot.Width;
                    float y = plot.Bottom - point.BatteryPercent.Value / 100f * plot.Height;
                    var current = new PointF(x, y);
                    bool continuous = previous.HasValue && point.SampledAtUtc - previousTime <= TimeSpan.FromMinutes(5);
                    if (continuous)
                        g.DrawLine(line, previous.Value, current);

                    previous = current;
                    previousTime = point.SampledAtUtc;
                }
                g.Restore(clipState);
            }
        }
    }
}
