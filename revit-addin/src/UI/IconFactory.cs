using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AreaCalculationQA.UI
{
    internal static class IconFactory
    {
        public static BitmapSource CreateAreaAuditIcon(int size)
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                double s = size;
                Brush navy = new SolidColorBrush(Color.FromRgb(15, 23, 42));
                Brush sky = new SolidColorBrush(Color.FromRgb(14, 165, 233));
                Brush mint = new SolidColorBrush(Color.FromRgb(16, 185, 129));
                Brush light = new SolidColorBrush(Color.FromRgb(224, 242, 254));
                Brush white = Brushes.White;

                dc.DrawRoundedRectangle(light, new Pen(navy, Math.Max(1.0, s * 0.05)), new Rect(s * 0.10, s * 0.10, s * 0.72, s * 0.72), s * 0.08, s * 0.08);
                dc.DrawRectangle(sky, new Pen(navy, Math.Max(0.8, s * 0.04)), new Rect(s * 0.18, s * 0.18, s * 0.34, s * 0.28));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(253, 230, 138)), new Pen(navy, Math.Max(0.8, s * 0.04)), new Rect(s * 0.52, s * 0.18, s * 0.22, s * 0.28));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(167, 243, 208)), new Pen(navy, Math.Max(0.8, s * 0.04)), new Rect(s * 0.18, s * 0.46, s * 0.56, s * 0.26));

                Point center = new Point(s * 0.73, s * 0.73);
                double r = s * 0.21;
                dc.DrawEllipse(mint, new Pen(white, Math.Max(1.0, s * 0.06)), center, r, r);

                Pen checkPen = new Pen(white, Math.Max(1.2, s * 0.075))
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                    LineJoin = PenLineJoin.Round
                };
                StreamGeometry check = new StreamGeometry();
                using (StreamGeometryContext ctx = check.Open())
                {
                    ctx.BeginFigure(new Point(center.X - r * 0.44, center.Y + r * 0.02), false, false);
                    ctx.LineTo(new Point(center.X - r * 0.10, center.Y + r * 0.36), true, false);
                    ctx.LineTo(new Point(center.X + r * 0.46, center.Y - r * 0.30), true, false);
                }
                check.Freeze();
                dc.DrawGeometry(null, checkPen, check);
            }

            RenderTargetBitmap bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }

        public static BitmapSource CreateSetupWizardIcon(int size)
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                double s = size;
                Brush slate = new SolidColorBrush(Color.FromRgb(30, 41, 59));
                Brush c1 = new SolidColorBrush(Color.FromRgb(186, 230, 253));
                Brush c2 = new SolidColorBrush(Color.FromRgb(253, 230, 138));
                Brush c3 = new SolidColorBrush(Color.FromRgb(167, 243, 208));
                Brush accent = new SolidColorBrush(Color.FromRgb(2, 132, 199));

                dc.DrawRoundedRectangle(c1, new Pen(slate, Math.Max(1.0, s * 0.05)), new Rect(s * 0.12, s * 0.14, s * 0.58, s * 0.22), s * 0.04, s * 0.04);
                dc.DrawRoundedRectangle(c2, new Pen(slate, Math.Max(1.0, s * 0.05)), new Rect(s * 0.18, s * 0.36, s * 0.58, s * 0.22), s * 0.04, s * 0.04);
                dc.DrawRoundedRectangle(c3, new Pen(slate, Math.Max(1.0, s * 0.05)), new Rect(s * 0.24, s * 0.58, s * 0.58, s * 0.22), s * 0.04, s * 0.04);

                Point center = new Point(s * 0.74, s * 0.72);
                double r = s * 0.21;
                dc.DrawEllipse(accent, new Pen(Brushes.White, Math.Max(1.0, s * 0.06)), center, r, r);
                Pen plusPen = new Pen(Brushes.White, Math.Max(1.2, s * 0.08))
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round
                };
                dc.DrawLine(plusPen, new Point(center.X - r * 0.46, center.Y), new Point(center.X + r * 0.46, center.Y));
                dc.DrawLine(plusPen, new Point(center.X, center.Y - r * 0.46), new Point(center.X, center.Y + r * 0.46));
            }

            RenderTargetBitmap bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }

        public static BitmapSource CreateRulesFolderIcon(int size)
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                double s = size;
                Brush amber = new SolidColorBrush(Color.FromRgb(245, 158, 11));
                Brush amberDark = new SolidColorBrush(Color.FromRgb(180, 83, 9));
                Brush tab = new SolidColorBrush(Color.FromRgb(251, 191, 36));

                dc.DrawRoundedRectangle(tab, new Pen(amberDark, Math.Max(1.0, s * 0.05)), new Rect(s * 0.10, s * 0.18, s * 0.36, s * 0.20), s * 0.04, s * 0.04);
                dc.DrawRoundedRectangle(amber, new Pen(amberDark, Math.Max(1.0, s * 0.05)), new Rect(s * 0.10, s * 0.28, s * 0.80, s * 0.56), s * 0.06, s * 0.06);
                dc.DrawLine(new Pen(Brushes.White, Math.Max(1.0, s * 0.06)), new Point(s * 0.24, s * 0.50), new Point(s * 0.76, s * 0.50));
                dc.DrawLine(new Pen(Brushes.White, Math.Max(1.0, s * 0.06)), new Point(s * 0.24, s * 0.66), new Point(s * 0.62, s * 0.66));
            }

            RenderTargetBitmap bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }

        public static BitmapSource CreateReportIcon(int size)
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                double s = size;
                Brush blue = new SolidColorBrush(Color.FromRgb(37, 99, 235));
                Brush darkBlue = new SolidColorBrush(Color.FromRgb(30, 64, 175));
                Brush paper = Brushes.White;

                dc.DrawRoundedRectangle(paper, new Pen(darkBlue, Math.Max(1.0, s * 0.06)), new Rect(s * 0.16, s * 0.10, s * 0.68, s * 0.80), s * 0.05, s * 0.05);
                dc.DrawRectangle(blue, null, new Rect(s * 0.26, s * 0.54, s * 0.12, s * 0.24));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(16, 185, 129)), null, new Rect(s * 0.44, s * 0.40, s * 0.12, s * 0.38));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(245, 158, 11)), null, new Rect(s * 0.62, s * 0.28, s * 0.12, s * 0.50));
            }

            RenderTargetBitmap bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }
    }
}
