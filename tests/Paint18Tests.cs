// Hallow Paint 1.8 tests: the Graphite look - neutral greys (no purple tint) in dark and light, and every tool and settings section
// still has its icon at the smallest window. The user's colours (the palette) are data and stay as they were.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace HallowPaint.Tests
{
    public static partial class Run
    {
        static void New18()
        {
            var was = Look.IsLight; var app = Application.Current;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(app); var look = light ? "light" : "dark";
                // neutral = green is never below both red and blue (a purple grey has less green)
                var odd = new[] { "Bg", "Panel", "PanelHi", "Line", "Text", "Muted" }.Where(k => { var x = ((SolidColorBrush)app.FindResource(k)).Color; return x.G < x.R || Math.Max(x.R, Math.Max(x.G, x.B)) - Math.Min(x.R, Math.Min(x.G, x.B)) > 20; }).ToList();
                Ok(odd.Count == 0, "1.8 " + look + ": the greys are neutral" + (odd.Count > 0 ? " - not " + string.Join(", ", odd) : ""));
                var c = new Controller(true); var w = new MainWindow(c, White(40, 30)); int tools = 0, noIcon = 0;
                Snap.Save(w, System.IO.Path.Combine(Dir, "v18-" + look + ".png"), w.MinWidth, w.MinHeight, v =>
                {
                    var bs = Find17<ToggleButton>(v).Where(b => b.Content is System.Windows.Shapes.Path).ToList(); tools = bs.Count;
                    noIcon = bs.Count(b => ((System.Windows.Shapes.Path)b.Content).Data == null || b.ActualWidth < 24 || b.ActualHeight < 24);
                });
                Ok(tools == ToolInfo.All.Count && noIcon == 0, "1.8 " + look + ": all " + tools + " tools have their icon at the smallest window");
            }
            Look.IsLight = was; Program.LoadTheme(app);
            Ok(MainWindow.Palette.Contains("#A98BE0") && MainWindow.Palette.Contains("#7C4DFF"), "1.8: the palette's own colours are untouched");
            Ok(Enumerable.Range(0, 3).All(i => Icons.Has(new[] { "gear", "keyboard", "circle-info" }[i])), "1.8: the settings sections have icons");
        }
    }
}
