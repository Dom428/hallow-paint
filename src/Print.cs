// Hallow Paint 1.4 - File > Print (Ctrl+P): fit to page (turned when that prints bigger) or actual size (the picture's own
// resolution; a picture bigger than the page prints its middle). The page maths is pure (PrintLayout) and tested; the printing itself
// is Windows' own print dialog. Tests and --snap never open it and never touch a printer.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowPaint
{
    // where the picture goes on the page, in page units (1/96 inch)
    public class PrintPlan
    {
        public double X, Y, W, H;            // the picture's box on the page (after any turn)
        public bool Rotate;                  // turned a quarter clockwise
        public double Scale;                 // 1 = the picture's own size
        public bool Clipped;                 // bigger than the printable area (actual size only)
        public double Shown = 1;             // the part of the picture that lands on the page (0..1)
        public Rect Area;                    // the printable area inside the margins
    }

    public static class PrintLayout
    {
        public const double Margin = 48;     // half an inch all round (most printers can't print to the edge)
        public static Size Paper(bool metric) { return metric ? new Size(210 / 25.4 * 96, 297 / 25.4 * 96) : new Size(8.5 * 96, 11 * 96); }   // A4 / Letter
        public static PrintPlan Compute(int imgW, int imgH, double dpiX, double dpiY, double pageW, double pageH, double margin, bool fit, bool allowRotate)
        {
            if (dpiX <= 1 || double.IsNaN(dpiX)) dpiX = 96; if (dpiY <= 1 || double.IsNaN(dpiY)) dpiY = 96;
            imgW = Math.Max(1, imgW); imgH = Math.Max(1, imgH);
            margin = Math.Max(0, Math.Min(margin, Math.Min(pageW, pageH) / 4));
            double aw = Math.Max(1, pageW - 2 * margin), ah = Math.Max(1, pageH - 2 * margin);
            double nw = imgW * 96.0 / dpiX, nh = imgH * 96.0 / dpiY;   // the picture's own size on paper
            var p = new PrintPlan { Area = new Rect(margin, margin, aw, ah) };
            if (fit)
            {
                double s = Math.Min(aw / nw, ah / nh), sr = Math.Min(aw / nh, ah / nw);
                if (allowRotate && sr > s * 1.0001) { p.Rotate = true; s = sr; }
                p.Scale = s;
            }
            else p.Scale = 1;
            p.W = (p.Rotate ? nh : nw) * p.Scale; p.H = (p.Rotate ? nw : nh) * p.Scale;
            p.X = margin + (aw - p.W) / 2; p.Y = margin + (ah - p.H) / 2;
            p.Clipped = p.W > aw + 0.5 || p.H > ah + 0.5;
            p.Shown = Math.Min(1, aw / p.W) * Math.Min(1, ah / p.H);
            return p;
        }
        // picture pixels -> page (draw the picture at (0,0, imgW, imgH) under this)
        public static Matrix ImageToPage(PrintPlan p, int imgW, int imgH)
        {
            if (!p.Rotate) return new Matrix(p.W / imgW, 0, 0, p.H / imgH, p.X, p.Y);
            return new Matrix(0, p.H / imgW, -p.W / imgH, 0, p.X + p.W, p.Y);
        }
        public static string Measure(double dips, bool metric)
        {
            return metric ? (dips / 96 * 2.54).ToString("0.0", CultureInfo.CurrentCulture) + " cm" : (dips / 96).ToString("0.0", CultureInfo.CurrentCulture) + " in";
        }
        // the line under the preview
        public static string Describe(PrintPlan p, bool fit, bool metric, double dpiX)
        {
            var size = Measure(p.W, metric) + " x " + Measure(p.H, metric);
            if (fit) return size + " - " + Math.Round(p.Scale * 100) + "% of its own size" + (p.Rotate ? ", turned to fit the page" : "");
            var s = size + " - the picture's own size (" + Math.Round(dpiX) + " dpi)";
            if (p.Clipped) s += ". It's bigger than the page: only the middle " + Math.Max(1, Math.Round(p.Shown * 100)) + "% prints.";
            return s;
        }
        public static DrawingVisual Visual(BitmapSource picture, PrintPlan p)
        {
            var dv = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
            using (var dc = dv.RenderOpen())
            {
                dc.PushClip(new RectangleGeometry(p.Area));
                dc.PushTransform(new MatrixTransform(ImageToPage(p, picture.PixelWidth, picture.PixelHeight)));
                dc.DrawImage(picture, new Rect(0, 0, picture.PixelWidth, picture.PixelHeight));
                dc.Pop(); dc.Pop();
            }
            return dv;
        }
    }

    // ---- the little dialog before Windows' print dialog: fit / actual size, with a page preview
    public class PrintSetupDialog : Dlg
    {
        readonly MainWindow win; readonly Canvas page = new Canvas(); readonly TextBlock info = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
        readonly System.Windows.Controls.Primitives.ToggleButton fitB, actualB; readonly BitmapSource thumb; readonly bool metric;
        public bool Fit;
        public const double PreviewH = 260;
        public PrintSetupDialog(MainWindow w) : base(w, "Print", 440)
        {
            win = w; Fit = w.C.S.PrintSize != "actual"; metric = RegionInfo.CurrentRegion.IsMetric;
            thumb = MainWindow.Thumb(new Surface(w.Doc.W, w.Doc.H, w.Doc.Comp), 640, 640);
            Body.Children.Add(Ui.Heading("Print"));
            Body.Children.Add(Ui.Small("\"" + w.Doc.Name + "\" - the visible layers. Pick the printer, paper and copies in the next step."));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 12) };
            fitB = new System.Windows.Controls.Primitives.ToggleButton { Content = "Fit to page", Style = Ui.St("Pill"), Margin = new Thickness(0, 0, 6, 0) };
            actualB = new System.Windows.Controls.Primitives.ToggleButton { Content = "Actual size", Style = Ui.St("Pill") };
            fitB.Click += (s, e) => { Fit = true; Update(); }; actualB.Click += (s, e) => { Fit = false; Update(); };
            row.Children.Add(fitB); row.Children.Add(actualB); Body.Children.Add(row);
            var paper = PrintLayout.Paper(metric); double k = PreviewH / paper.Height;
            page.Width = paper.Width * k; page.Height = PreviewH; page.ClipToBounds = true; page.Background = Brushes.White;
            Body.Children.Add(new Border { Child = page, HorizontalAlignment = HorizontalAlignment.Center, BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2) });
            info.Foreground = Ui.Res("Muted"); info.FontSize = 11.5; Body.Children.Add(info);
            var note = Ui.Small("Preview on " + (metric ? "A4" : "Letter") + " paper with half-inch margins; the real page comes from the printer you pick."); note.Margin = new Thickness(0, 6, 0, 0); Body.Children.Add(note);
            AddOkCancel("Print...", () => { w.C.S.PrintSize = Fit ? "fit" : "actual"; w.C.SaveSettingsSoon(); return true; });
            Update();
        }
        public string InfoText { get { return info.Text; } }
        public void RefreshPreview() { Update(); }
        void Update()
        {
            fitB.IsChecked = Fit; actualB.IsChecked = !Fit;
            var paper = PrintLayout.Paper(metric); double k = PreviewH / paper.Height;
            var d = win.Doc; var p = PrintLayout.Compute(d.W, d.H, d.DpiX, d.DpiY, paper.Width, paper.Height, PrintLayout.Margin, Fit, true);
            page.Children.Clear();
            var img = new Image { Source = thumb, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            // the preview draws the same matrix as the printout, scaled to the little page
            var m = PrintLayout.ImageToPage(p, thumb.PixelWidth, thumb.PixelHeight); m.Scale(k, k);
            img.Width = thumb.PixelWidth; img.Height = thumb.PixelHeight; img.RenderTransform = new MatrixTransform(m);
            var clip = new Canvas { Width = page.Width, Height = page.Height, Clip = new RectangleGeometry(new Rect(p.Area.X * k, p.Area.Y * k, p.Area.Width * k, p.Area.Height * k)) };
            clip.Children.Add(img); page.Children.Add(clip);
            var margin = new System.Windows.Shapes.Rectangle { Width = p.Area.Width * k, Height = p.Area.Height * k, Stroke = new SolidColorBrush(Color.FromArgb(0x50, 0x60, 0x60, 0x70)), StrokeDashArray = new DoubleCollection { 3, 3 }, StrokeThickness = 1 };
            Canvas.SetLeft(margin, p.Area.X * k); Canvas.SetTop(margin, p.Area.Y * k); page.Children.Add(margin);
            info.Text = PrintLayout.Describe(p, Fit, metric, d.DpiX);
        }
    }
}
