// Hallow Paint - Font Awesome icons + hand-drawn tool shapes (path data in Icons.g.cs). Styled buttons get their icon from their label.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HallowPaint
{
    public static partial class Icons
    {
        static readonly Dictionary<string, Geometry> cache = new Dictionary<string, Geometry>();
        static readonly Dictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "OK", "check" }, { "Cancel", "xmark" }, { "Close", "xmark" }, { "Apply", "check" }, { "Reset", "rotate-left" }, { "Check for updates", "arrows-rotate" },
            { "Updating...", "spinner" }, { "Crash reports", "folder-open" }, { "Open the data folder", "folder-open" }, { "Save", "floppy-disk" }, { "Don't save", "trash-can" },
            { "Commit", "check" }, { "Open", "folder-open" }, { "New", "file-circle-plus" },
        };
        static readonly string[][] Prefixes = { new[] { "Update", "download" } };
        public static string ForLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            string n; if (Labels.TryGetValue(label.Trim(), out n)) return n;
            foreach (var p in Prefixes) if (label.StartsWith(p[0], StringComparison.OrdinalIgnoreCase)) return p[1];
            return null;
        }
        public static bool Has(string name) { return name != null && Data.ContainsKey(name); }
        public static IEnumerable<string> Names { get { return Data.Keys; } }
        public static Geometry Get(string name)
        {
            if (name == null) return null;
            Geometry g;
            if (!cache.TryGetValue(name, out g))
            {
                string d; if (!Data.TryGetValue(name, out d)) return null;
                g = Geometry.Parse(d); g.Freeze(); cache[name] = g;
            }
            return g;
        }
        public static FrameworkElement Make(string name, double size, Brush fill)
        {
            return new Path { Data = Get(name), Fill = fill, Stretch = Stretch.Uniform, Width = size, Height = size, SnapsToDevicePixels = true };
        }
        public static FrameworkElement WithText(string name, string text, double size, Brush fill)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Make(name, size, fill); ic.Margin = new Thickness(0, 0, 7, 0); ic.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(ic); sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            return sp;
        }
    }

    public class IconConv : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return Icons.Get(Icons.ForLabel(v as string)); }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    public class IconVis : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return Icons.ForLabel(v as string) != null ? Visibility.Visible : Visibility.Collapsed; }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    public class IconGap : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { var s = v as string; return s != null && s.Length > 1 && Icons.ForLabel(s) != null ? new Thickness(0, 0, 7, 0) : new Thickness(0); }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    public class LabelVis : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return Visibility.Visible; }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
}
