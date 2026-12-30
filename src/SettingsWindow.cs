// Hallow Paint - Settings: look, accent, undo memory, JPEG quality; keyboard shortcuts; about / updates / crash reports;
// "Open images with Hallow Paint" (Windows' own Default apps page - Hallow Paint never changes file associations itself).
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace HallowPaint
{
    public class SettingsWindow : Window
    {
        readonly Controller c; readonly StackPanel page = new StackPanel(); readonly StackPanel nav = new StackPanel { Margin = new Thickness(10, 14, 10, 10) };
        string current = "general";
        public SettingsWindow(Controller ctl, string section)
        {
            c = ctl; Ui.Prepare(this); Title = "Hallow Paint settings"; Width = 760; Height = 600; MinWidth = 600; MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Build(); Go(section ?? "general");
        }
        public void Build()
        {
            Ui.Prepare(this);
            var dp = new DockPanel();
            var left = new Border { Width = 190, Background = Ui.Res("Bg"), Child = nav };
            DockPanel.SetDock(left, Dock.Left); dp.Children.Add(left);
            dp.Children.Add(new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(22, 18, 22, 18) });
            Content = dp;
        }
        public void Go(string section)
        {
            current = section;
            nav.Children.Clear();
            foreach (var s in new[] { new[] { "general", "General", "gear" }, new[] { "keys", "Keyboard shortcuts", "keyboard" }, new[] { "about", "About and updates", "circle-info" } })
            {
                var id = s[0]; var b = new SwitchToggle { Content = Icons.WithText(s[2], s[1], 13, Ui.Res("Text")), Style = Ui.St("FlatToggle"), HorizontalContentAlignment = HorizontalAlignment.Left, IsChecked = id == current, Margin = new Thickness(0, 0, 0, 3), Padding = new Thickness(10, 8, 10, 8) };
                b.Click += (o, e) => Go(id); nav.Children.Add(b);
            }
            page.Children.Clear();
            if (section == "keys") Keys(); else if (section == "about") About(); else General();
        }
        void General()
        {
            var S = c.S;
            var look = new StackPanel();
            look.Children.Add(Ui.Heading("Look"));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 6) };
            foreach (var o in new[] { new[] { "follow", "Follow Hallow" }, new[] { "dark", "Dark" }, new[] { "light", "Light" } })
            {
                var v = o[0]; var t = new SwitchToggle { Content = o[1], Style = Ui.St("Pill"), IsChecked = S.Look == v, Margin = new Thickness(0, 0, 6, 0) };
                t.Click += (s, e) => { S.Look = v; S.Save(); c.ApplyLook(true); Go("general"); };
                row.Children.Add(t);
            }
            look.Children.Add(row);
            look.Children.Add(Ui.Small("\"Follow Hallow\" uses the mode chosen in Hallow Toolkit: dark, light or Windows' own setting."));
            look.Children.Add(Ui.Switch("Use the Hallow accent colour (from Hallow Toolkit)", S.UseHallowAccent, on => { S.UseHallowAccent = on; S.Save(); c.ApplyLook(true); }));
            page.Children.Add(Ui.Card(look));

            var mem = new StackPanel();
            mem.Children.Add(Ui.Heading("Undo"));
            mem.Children.Add(Ui.Small("Undo has no step limit - only a memory limit. Past it, the oldest steps are forgotten first. Automatic = a quarter of this PC's memory (" + Sizes.Mb(new PaintSettings().UndoCapBytes) + ")."));
            var opts = new[] { 0, 512, 1024, 2048, 4096, 8192 };
            var cb = Dlg.Combo(opts.Select(o => o == 0 ? "Automatic" : Sizes.Mb(o * 1024L * 1024)).ToArray(), Math.Max(0, Array.IndexOf(opts, S.UndoMemoryMB)), 200);
            cb.Margin = new Thickness(0, 8, 0, 0); cb.HorizontalAlignment = HorizontalAlignment.Left;
            cb.SelectionChanged += (s, e) => { S.UndoMemoryMB = opts[Math.Max(0, cb.SelectedIndex)]; S.Save(); foreach (var d in c.AllDocs) d.History.SetCap(S.UndoCapBytes); };
            mem.Children.Add(cb);
            page.Children.Add(Ui.Card(mem));

            var files = new StackPanel();
            files.Children.Add(Ui.Heading("Saving"));
            files.Children.Add(Dlg.Row("JPEG quality", MainWindow.SliderRow("", 10, 100, S.JpegQuality, v => { S.JpegQuality = (int)v; c.SaveSettingsSoon(); }, false), null));
            files.Children.Add(Ui.Small("PNG, BMP, GIF and TIFF are saved without quality loss. Layers are kept only in .hpaint files; other formats save the visible picture."));
            files.Children.Add(Ui.Switch("Keep photo details when saving (camera, date taken, location - EXIF)", S.KeepMetadata, on => { S.KeepMetadata = on; c.SaveSettingsSoon(); }));
            files.Children.Add(Ui.Small("Kept when a JPEG, TIFF or PNG is saved in its own format, or between JPEG and TIFF (not in WebP / HEIC / AVIF, BMP, GIF or .hpaint). Turn it off to strip them, e.g. before sharing a photo online."));
            page.Children.Add(Ui.Card(files));

            var open = new StackPanel();
            open.Children.Add(Ui.Heading("Open images with Hallow Paint"));
            open.Children.Add(Ui.Small("Hallow Paint never changes which app opens your pictures by itself. To choose it: right-click a picture > Open with > Choose another app > Hallow Paint (or \"Choose an app on your PC\" and pick HallowPaint.exe), and tick \"Always\". Or Windows Settings > Apps > Default apps."));
            var b = Ui.Btn("Open Windows' Default apps", null, () => { if (!c.SnapMode && !Paths.TestMode) try { Process.Start(new ProcessStartInfo("ms-settings:defaultapps") { UseShellExecute = true }); } catch { } });
            b.Margin = new Thickness(0, 10, 0, 0); b.HorizontalAlignment = HorizontalAlignment.Left;
            open.Children.Add(b);
            page.Children.Add(Ui.Card(open));
        }
        void Keys()
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Heading("Keyboard shortcuts"));
            var rows = new[] {
                "Tools", "S|Rectangle / ellipse / lasso select (press again to cycle)", "W|Magic wand", "M|Move selection", "B|Brush", "P|Pencil", "E|Eraser", "F|Fill",
                "O|Line / arrow", "U|Rectangle / ellipse", "T|Text", "K|Colour picker", "L|Clone stamp (Alt+click sets the source)", "R|Blur / smudge / pixelate brush",
                "G|Gradient", "C|Recolour", "Arrow keys|Move tool: nudge 1 px (Shift = 10)",
                "[  ]|Brush size smaller / bigger", "X|Swap colours", "D|Black and white", "Space + drag|Pan (or the middle button)",
                "View", "Ctrl+wheel|Zoom at the pointer", "Ctrl+=  Ctrl+-|Zoom in / out", "Ctrl+0|Fit in window", "Ctrl+1|Actual pixels (100%)", "Ctrl+Alt+R|Rulers", "Ctrl+'|Pixel grid (800% and up)",
                "Edit", "Ctrl+Z  Ctrl+Y|Undo / redo", "Ctrl+X  Ctrl+C  Ctrl+V|Cut / copy / paste as a new layer", "Ctrl+Shift+C|Copy merged", "Ctrl+Alt+V|Paste into a new image",
                "Ctrl+A  Ctrl+D  Ctrl+I|Select all / deselect / invert", "Delete  Backspace|Erase / fill the selection", "Esc|Deselect (or cancel the text)", "Ctrl+Alt+D|Feather the selection",
                "Free transform","Ctrl+T|Free transform (the selection, or the layer)", "Ctrl+Alt+T|Transform the selection outline only",
                "Drag a handle|Scale (Shift keeps the ratio, Alt from the centre)", "Drag outside the box|Turn (Shift: 15 degree steps)",
                "Arrow keys|Nudge 1 px (Shift = 10)", "Enter  Esc|Apply / cancel",
                "Scale  Skew  Perspective  Warp|The bar picks how the handles work: slant an edge, pull each corner, or bend with a 4 x 4 grid",
                "Text", "Click words|Edit a text layer again (Shift+click starts new text)", "Enter|Edit the picked text layer", "Ctrl+Enter  Esc|Finish typing / cancel", "Ctrl+B  Ctrl+I|Bold / italic while typing",
                "Image and layers", "Ctrl+Shift+X|Crop to selection", "Ctrl+R  Ctrl+Shift+R|Resize / canvas size", "Ctrl+H  Ctrl+G  Ctrl+J|Rotate right / left / 180",
                "Ctrl+Shift+N  Ctrl+Shift+D|New / duplicate layer", "Ctrl+M|Merge down", "Ctrl+]  Ctrl+[|Layer up / down", "Ctrl+Shift+F|Flatten", "F4|Layer properties", "Shift+click a mask|Turn the mask off / on",
                "Adjustments", "Ctrl+L|Levels", "Ctrl+Shift+M|Curves", "Ctrl+Shift+U|Hue / saturation", "Ctrl+Shift+I|Invert colours", "Ctrl+Shift+G|Black and white",
                "Files and tabs", "Ctrl+N  Ctrl+O|New / open (as a tab)", "Ctrl+S  Ctrl+Shift+S|Save / save as", "Ctrl+P|Print", "Ctrl+Tab  Ctrl+Shift+Tab|Next / previous tab (or Ctrl+PageDown / PageUp)",
                "Ctrl+W|Close the picture (its tab); middle-click a tab closes it too", "Ctrl+Shift+PageUp / PageDown|Move the tab left / right (or drag it)", "Esc|Start page: back to your picture" };
            foreach (var r in rows)
            {
                if (!r.Contains("|")) { var h = Ui.Label(r.ToUpperInvariant()); h.Margin = new Thickness(0, 12, 0, 4); sp.Children.Add(h); continue; }
                var p = r.Split('|'); var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(222) }); g.ColumnDefinitions.Add(new ColumnDefinition());
                g.Children.Add(new TextBlock { Text = p[0], FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12, Foreground = Ui.Res("Text") });
                var t = new TextBlock { Text = p[1], Foreground = Ui.Res("Muted"), TextWrapping = TextWrapping.Wrap }; Grid.SetColumn(t, 1); g.Children.Add(t);
                sp.Children.Add(g);
            }
            page.Children.Add(Ui.Card(sp));
        }
        void About()
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Heading("Hallow Paint " + Program.Version));
            sp.Children.Add(Ui.Small("A quick, gamer-friendly picture editor for Windows 11: layers, brushes, selections, adjustments, and big pictures that stay smooth. Part of the Hallow family."));
            var up = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            up.Children.Add(Ui.Btn(c.HasUpdate ? "Update now" : "Check for updates", null, () => { if (c.HasUpdate) c.InstallUpdate(this); else c.CheckForUpdate(true); Go("about"); }));
            var ut = Ui.Muted(c.UpdateText ?? ""); ut.Margin = new Thickness(12, 0, 0, 0); up.Children.Add(ut);
            sp.Children.Add(up);
            page.Children.Add(Ui.Card(sp));
            // v1.4: which of the optional picture formats this PC has (asked from Windows, nothing installed by Hallow Paint)
            var fm = new StackPanel();
            fm.Children.Add(Ui.Heading("Picture formats on this PC"));
            fm.Children.Add(Ui.Small("PNG, JPEG, BMP, GIF, TIFF and ICO are built into Windows. WebP, HEIC and AVIF come from Microsoft's free extensions in the Microsoft Store:"));
            foreach (var line in Codecs.Summary(Codecs.Live)) { var t = Ui.Small("\u2022  " + line); t.Margin = new Thickness(0, 4, 0, 0); fm.Children.Add(t); }
            page.Children.Add(Ui.Card(fm));
            var cr = new StackPanel();
            cr.Children.Add(Ui.Heading("Crash reports"));
            var last = Crash.Last();
            cr.Children.Add(Ui.Small(last.HasValue ? "Last one: " + last.Value.ToString("d MMM yyyy HH:mm") + ". They stay on this PC (no file names or folders in them)." : "None. If Hallow Paint ever closes unexpectedly, a report is kept on this PC (no file names or folders in it)."));
            var b = Ui.Btn("Crash reports", null, () => { if (!c.SnapMode) try { Directory.CreateDirectory(Crash.Dir); Process.Start("explorer.exe", "\"" + Crash.Dir + "\""); } catch { } });
            b.Margin = new Thickness(0, 10, 0, 0); b.HorizontalAlignment = HorizontalAlignment.Left; cr.Children.Add(b);
            page.Children.Add(Ui.Card(cr));
            var priv = new StackPanel();
            priv.Children.Add(Ui.Heading("Privacy"));
            priv.Children.Add(Ui.Small("Everything stays on this PC. Other Hallow apps only see counts (windows, pictures, layers, unsaved pictures) - never a file name, folder or path. The only network use is the update check, which asks before installing."));
            page.Children.Add(Ui.Card(priv));
            // 1.3.1: the one place that names everything Hallow Paint is built on (everyday screens use Hallow's own words)
            var pw = new StackPanel();
            pw.Children.Add(Ui.Label("What powers Hallow Paint"));
            foreach (var part in PoweredBy) { var t = Ui.Small("\u2022  " + part); t.Margin = new Thickness(0, 3, 0, 0); pw.Children.Add(t); }
            page.Children.Add(Ui.Card(pw));
        }
        public static readonly string[] PoweredBy = {
            "Windows and .NET Framework 4.8 (WPF): the window, drawing, text, printing and picture files (PNG, JPEG, BMP, GIF, TIFF, ICO), all built into Windows.",
            "WebP, HEIC and AVIF: the Windows Imaging Component codecs from Microsoft's Store extensions, when they're installed (Hallow Paint asks Windows which ones are there).",
            "Updates: GitHub releases of Dom428/hallow-paint - checked at most once a day, installed only when you say so, and matched against the release's SHA-256 checksum.",
            "Icons: Font Awesome Free by Fonticons, Inc. (CC BY 4.0) - licence in FontAwesome-LICENSE.txt." };
    }
}
