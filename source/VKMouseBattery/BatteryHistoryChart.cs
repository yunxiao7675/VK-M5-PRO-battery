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
            RenderChart(e.Graphics, ClientRectangle, DeviceDpi);
        }

        internal void RenderChart(Graphics g, Rectangle bounds, int dpi)
        {
            float scale = dpi > 0 ? dpi / 96f : 1f;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.Clear(BackColor);

            int outerPadding = Scale(6, scale);
            int axisGap = Scale(8, scale);
            int textPadding = Scale(2, scale);
            var measureFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

            using (var labelFont = new Font("Segoe UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point))
            using (var grid = new Pen(GridColor, Math.Max(1f, scale)))
            using (var verticalGrid = new Pen(VerticalGridColor, Math.Max(1f, scale)))
            using (var line = new Pen(LineColor, 1.6f * scale))
            {
                Size yText = MeasureText(g, "100%", labelFont, measureFlags, textPadding);
                string[] dayLabels = { "7 天前", "6 天前", "4 天前", "2 天前", "现在" };
                Size[] dayLabelSizes = dayLabels
                    .Select(label => MeasureText(g, label, labelFont, measureFlags, textPadding))
                    .ToArray();
                int xLabelHeight = dayLabelSizes.Max(size => size.Height);

                int leftMargin = outerPadding + yText.Width + axisGap;
                int topMargin = outerPadding + (yText.Height + 1) / 2;
                int rightMargin = outerPadding;
                int bottomMargin = outerPadding + axisGap + xLabelHeight;
                int plotWidth = Math.Max(1, bounds.Width - leftMargin - rightMargin);
                int plotHeight = Math.Max(1, bounds.Height - topMargin - bottomMargin);
                var plot = new Rectangle(bounds.Left + leftMargin, bounds.Top + topMargin, plotWidth, plotHeight);

                DateTimeOffset end = DateTimeOffset.UtcNow;
                DateTimeOffset start = end - BatteryHistoryStore.Retention;
                line.StartCap = LineCap.Round;
                line.EndCap = LineCap.Round;
                line.LineJoin = LineJoin.Round;

                for (int percent = 0; percent <= 100; percent += 25)
                {
                    float y = plot.Bottom - (percent / 100f) * plot.Height;
                    g.DrawLine(grid, plot.Left, y, plot.Right, y);
                    int labelTop = (int)Math.Round(y - yText.Height / 2f);
                    var labelBounds = new Rectangle(bounds.Left + outerPadding, labelTop, yText.Width, yText.Height);
                    TextRenderer.DrawText(g, percent + "%", labelFont, labelBounds, TextColor,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | measureFlags);
                }

                int[] dayMarks = { 0, 1, 3, 5, 7 };
                for (int i = 0; i < dayMarks.Length; i++)
                {
                    float x = plot.Left + plot.Width * dayMarks[i] / 7f;
                    g.DrawLine(verticalGrid, x, plot.Top, x, plot.Bottom);
                    int labelWidth = dayLabelSizes[i].Width;
                    int labelLeft = i == 0 ? (int)Math.Round(x) :
                        i == dayMarks.Length - 1 ? (int)Math.Round(x) - labelWidth :
                        (int)Math.Round(x - labelWidth / 2f);
                    var labelBounds = new Rectangle(labelLeft, plot.Bottom + axisGap, labelWidth, dayLabelSizes[i].Height);
                    TextFormatFlags alignment = i == 0 ? TextFormatFlags.Left :
                        i == dayMarks.Length - 1 ? TextFormatFlags.Right : TextFormatFlags.HorizontalCenter;
                    TextRenderer.DrawText(g, dayLabels[i], labelFont, labelBounds, TextColor,
                        alignment | TextFormatFlags.VerticalCenter | measureFlags);
                }

                List<BatteryHistoryPoint> valid = _points
                    .Where(p => p.BatteryPercent.HasValue && p.BatteryIsFresh && p.SampledAtUtc >= start && p.SampledAtUtc <= end)
                    .OrderBy(p => p.SampledAtUtc)
                    .ToList();

                if (valid.Count == 0)
                {
                    const string empty = "暂时没有可绘制的电量记录";
                    Size emptySize = MeasureText(g, empty, labelFont, measureFlags, textPadding);
                    var emptyBounds = new Rectangle(
                        plot.Left + (plot.Width - emptySize.Width) / 2,
                        plot.Top + (plot.Height - emptySize.Height) / 2,
                        emptySize.Width,
                        emptySize.Height);
                    TextRenderer.DrawText(g, empty, labelFont, emptyBounds, TextColor,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | measureFlags);
                    return;
                }

                PointF? previous = null;
                DateTimeOffset previousTime = DateTimeOffset.MinValue;
                GraphicsState clipState = g.Save();
                try
                {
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
                }
                finally
                {
                    g.Restore(clipState);
                }
            }
        }

        private static Size MeasureText(Graphics g, string text, Font font, TextFormatFlags flags, int padding)
        {
            Size measured = TextRenderer.MeasureText(g, text, font, Size.Empty, flags);
            return new Size(measured.Width + padding * 2, measured.Height + padding * 2);
        }

        private static int Scale(int value, float scale)
        {
            return Math.Max(1, (int)Math.Round(value * scale, MidpointRounding.AwayFromZero));
        }
    }
}
