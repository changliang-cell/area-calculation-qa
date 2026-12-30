using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AreaCalculationQA.UI
{
    internal static class IconFactory
    {
        private const string AccentQA = "#10B981";
        private const string AccentTool = "#38BDF8";
        private const string AccentUtil = "#9CA3AF";

        private static BitmapSource Render(int size, string accentHex, Action<DrawingContext, double, Pen, Brush> draw)
        {
            double s = size;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                var bg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1A1D21"));
                var border = new Pen(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4B5563")), 1.0);
                var accent = new SolidColorBrush((Color)ColorConverter.ConvertFromString(accentHex));
                var pen = new Pen(Brushes.White, s >= 24 ? 1.5 : 1.1) { LineJoin = PenLineJoin.Miter };
                dc.DrawRectangle(bg, border, new Rect(0.5, 0.5, s - 1.0, s - 1.0));
                double barH = s >= 24 ? 2.5 : 1.6;
                dc.DrawRectangle(accent, null, new Rect(1.0, s - barH - 0.5, s - 2.0, barH));
                draw(dc, s, pen, Brushes.White);
            }
            var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        // Architectural area plan box with diagonal hatch
        public static BitmapSource CreateAreaAuditIcon(int size) => Render(size, AccentQA, (dc, s, pen, br) =>
        {
            dc.DrawRectangle(null, pen, new Rect(s * 0.22, s * 0.18, s * 0.56, s * 0.54));
            dc.DrawLine(pen, new Point(s * 0.22, s * 0.45), new Point(s * 0.49, s * 0.18));
            dc.DrawLine(pen, new Point(s * 0.22, s * 0.72), new Point(s * 0.76, s * 0.18));
            dc.DrawLine(pen, new Point(s * 0.50, s * 0.72), new Point(s * 0.78, s * 0.44));
        });

        // Stacked area planes + plus
        public static BitmapSource CreateSetupWizardIcon(int size) => Render(size, AccentTool, (dc, s, pen, br) =>
        {
            dc.DrawRectangle(null, pen, new Rect(s * 0.20, s * 0.20, s * 0.44, s * 0.42));
            dc.DrawLine(pen, new Point(s * 0.30, s * 0.68), new Point(s * 0.72, s * 0.68));
            dc.DrawLine(pen, new Point(s * 0.72, s * 0.68), new Point(s * 0.72, s * 0.32));
            dc.DrawLine(pen, new Point(s * 0.70, s * 0.22), new Point(s * 0.84, s * 0.22));
            dc.DrawLine(pen, new Point(s * 0.77, s * 0.15), new Point(s * 0.77, s * 0.29));
        });

        public static BitmapSource CreateRulesFolderIcon(int size) => Render(size, AccentUtil, (dc, s, pen, br) =>
        {
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(new Point(s * 0.20, s * 0.24), false, true);
                ctx.LineTo(new Point(s * 0.42, s * 0.24), true, false);
                ctx.LineTo(new Point(s * 0.48, s * 0.32), true, false);
                ctx.LineTo(new Point(s * 0.80, s * 0.32), true, false);
                ctx.LineTo(new Point(s * 0.80, s * 0.68), true, false);
                ctx.LineTo(new Point(s * 0.20, s * 0.68), true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);
        });

        public static BitmapSource CreateReportIcon(int size) => Render(size, AccentUtil, (dc, s, pen, br) =>
        {
            dc.DrawRectangle(null, pen, new Rect(s * 0.25, s * 0.16, s * 0.50, s * 0.58));
            dc.DrawLine(pen, new Point(s * 0.35, s * 0.32), new Point(s * 0.65, s * 0.32));
            dc.DrawLine(pen, new Point(s * 0.35, s * 0.45), new Point(s * 0.65, s * 0.45));
            dc.DrawLine(pen, new Point(s * 0.35, s * 0.58), new Point(s * 0.55, s * 0.58));
        });
    }
}
