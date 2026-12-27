// Opens the real window off screen with a scanned library, checks how it behaves and saves pictures of it.
// Check.exe <data folder> <pictures folder> [<library folder> [<SSP folder>]]    Without a library, only what can be checked without one
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace GhostLibrary
{
    static class Check
    {
        static int bad;
        static string pictures;
        static void Is(string what, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); if (!ok) bad++; }
        static void Pump(int ms) { var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (o, e) => { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
        static bool Until(Func<bool> test, int seconds) { for (int i = 0; i < seconds * 10; i++) { if (test()) return true; Pump(100); } return test(); }
        static void Shoot(Window w, string name)
        {
            var c = (FrameworkElement)w.Content;
            var v = new DrawingVisual();
            using (var d = v.RenderOpen()) { d.DrawRectangle(w.Background, null, new Rect(0, 0, c.ActualWidth, c.ActualHeight)); d.DrawRectangle(new VisualBrush(c) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, c.ActualWidth, c.ActualHeight) }, null, new Rect(0, 0, c.ActualWidth, c.ActualHeight)); }
            var b = Pic.Render(v, (int)c.ActualWidth, (int)c.ActualHeight);
            var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(b));
            using (var f = File.Create(Path.Combine(pictures, name + ".png"))) p.Save(f);
        }
        static void Aside(Window w) { w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -20000; w.Top = 0; w.ShowInTaskbar = false; w.ShowActivated = false; }
        static T Named<T>(Main m, string n) where T : class { return ((FrameworkElement)m.Window.Content).FindName(n) as T; }

        [STAThread]
        static int Main(string[] a)
        {
            Store.Home = a[0]; pictures = a[1]; Directory.CreateDirectory(pictures);
            Func<string, bool> refused = x => { try { Text.Argument(x); return false; } catch (Unusable) { return true; } };
            Is("names are written the way SSP reads them", Text.Argument("a[b]\\50%m\r\n,c") == "\"a[b]\\50%m,c\"" && Text.Argument("say \"hi\"") == "\"say \"\"hi\"\"\"");
            Is("names can't act as script", refused("a\"]\\![x]") && refused("a\" ]\\![x]"));
            Is("unsafe names are noticed", !Box.SafeName("../x") && !Box.SafeName("a/../../x") && !Box.SafeName("C:/x") && !Box.SafeName("/x") && !Box.SafeName("a/nul.txt") && Box.SafeName("a/b..c.png"));
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (o, e) => { Is("no errors: " + e.Exception, false); e.Handled = true; };
            Theme.Load();
            Theme.Use(false, Color.FromRgb(0, 103, 192));
            Store.Home = Path.Combine(a[0], "empty");      // a scan without folders forgets everything in the index
            var empty = new Main(new Settings { Ssp = "" });
            Aside(empty.Window); empty.Window.Show();
            Until(() => !empty.Library.Busy, 20); Pump(600);
            Shoot(empty.Window, "0-empty");
            Is("starts without a folder", Named<FrameworkElement>(empty, "Nothing").Visibility == Visibility.Visible || Ssp.Now().Count > 0);       // an open SSP is found by itself
            Named<RadioButton>(empty, "ShellTab").IsChecked = true; Pump(300);
            Is("explains an empty free shells tab", Named<TextBlock>(empty, "NothingTitle").Text == "No free shells yet");
            empty.Window.Close();
            if (a.Length < 3) { Console.WriteLine(bad == 0 ? "all good" : bad + " failed"); return bad; }
            Store.Home = a[0];
            var m = new Main(new Settings { Folders = { a[2] } , Ssp = a.Length > 3 ? a[3] : "" });
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double last = 0, stuck = 0;         // how long the window doesn't answer while it looks through the folders
            var beat = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(50) };
            beat.Tick += (o, e) => { var now = clock.Elapsed.TotalSeconds; stuck = Math.Max(stuck, now - last); last = now; };
            Aside(m.Window); m.Window.Show();
            last = clock.Elapsed.TotalSeconds; beat.Start();
            Pump(700);
            Shoot(m.Window, "1-scanning");
            Is("finishes looking", Until(() => !m.Library.Busy, 900));
            Console.WriteLine("      after " + clock.Elapsed.TotalSeconds.ToString("0.0") + " s");
            Pump(2500);
            beat.Stop();
            Is("answers while looking, stuck for " + stuck.ToString("0.0") + " s at most", stuck < 1.5);
            var tiles = Named<ListBox>(m, "Tiles");
            Console.WriteLine("      " + tiles.Items.Count + " ghosts, " + TilePanel.Find(tiles).Children.Count + " tiles made");
            Is("only makes the tiles on screen", TilePanel.Find(tiles).Children.Count < 60);
            Shoot(m.Window, "2-ghosts");
            // The ghost with the most outfits
            var cards = tiles.Items.Cast<Card>().ToList();
            var bySakura = m.Library.Items.Where(i => i.Kind == "shell" && !i.Free).GroupBy(i => Text.Fold(i.Accepts[0])).OrderByDescending(g => g.Count()).First();
            var c = cards.First(x => x.Versions[0].Accepts.Any(n => Text.Fold(n) == bySakura.Key));
            tiles.SelectedItem = c; tiles.ScrollIntoView(c);
            Pump(3000);
            Is("shows the outfits", Named<ListBox>(m, "Outfits").Items.Count >= bySakura.Count());
            Is("shows the chosen ghost large", Named<Image>(m, "Big").Source != null);
            Shoot(m.Window, "3-outfits");
            var own = cards.First(x => x.Versions[0].Balloons.Count > 0 && x.Versions[0].Programs.Count > 0 && x.Versions[0].Kero != "");
            tiles.SelectedItem = own; tiles.ScrollIntoView(own);
            Pump(2500);
            Is("shows the ghost's own balloon", Named<Image>(m, "BalloonPicture").Source != null);
            Is("warns about programs", Named<FrameworkElement>(m, "Notice").Visibility == Visibility.Visible);
            Shoot(m.Window, "4-own-balloon");
            var careful = cards.First(x => x.Versions.All(i => i.Careful));
            tiles.SelectedItem = careful; Pump(1500);
            Is("won't open anything in Careful", !Named<Button>(m, "Go").IsEnabled && !Named<Button>(m, "Beside").IsEnabled);
            var search = Named<TextBox>(m, "Search");
            search.Text = "さくら"; Pump(1500);
            Is("searches", tiles.Items.Count > 0 && tiles.Items.Count < cards.Count && tiles.Items.Cast<Card>().All(x => x.Find.Contains("さくら")));
            search.Text = "サクラ"; int n1 = tiles.Items.Count; Pump(500);
            Is("katakana finds hiragana", tiles.Items.Count == n1);
            Shoot(m.Window, "5-search");
            search.Text = "no such ghost"; Pump(600); Shoot(m.Window, "6-no-match");
            search.Text = ""; Pump(600);
            Theme.Use(true, Color.FromRgb(0, 103, 192));
            Named<RadioButton>(m, "BalloonTab").IsChecked = true; Pump(1500);
            tiles.SelectedIndex = 7; Pump(1500);
            Is("balloons tab holds only balloons", tiles.Items.Cast<Card>().All(x => x.Versions.All(i => i.Kind == "balloon")) && tiles.Items.Count > 50);
            Shoot(m.Window, "7-balloons-dark");
            Named<RadioButton>(m, "ShellTab").IsChecked = true; Pump(1500);
            int all = m.Library.Items.Count(i => i.Free);
            Console.WriteLine("      " + tiles.Items.Count + " free shells, from " + all + " packages");
            Is("free shells tab holds every free shell and nothing else", all > 0 && tiles.Items.Cast<Card>().Sum(x => x.Versions.Count) == all && tiles.Items.Cast<Card>().All(x => x.Versions.All(i => i.Free)));
            tiles.SelectedIndex = 12; Pump(1500);
            var onto = Named<ComboBox>(m, "Onto");
            Is("asks which ghost it's for", Named<FrameworkElement>(m, "OntoPart").Visibility == Visibility.Visible && Named<FrameworkElement>(m, "BalloonPart").Visibility != Visibility.Visible);
            Is("only goes on installed ghosts", onto.Items.Count == m.Library.Items.Count(i => i.Kind == "ghost" && i.Installed) && Named<Button>(m, "Go").IsEnabled == onto.Items.Count > 0);
            Shoot(m.Window, "13-free-shells-dark");
            Named<RadioButton>(m, "GhostTab").IsChecked = true; Pump(1200);
            tiles.SelectedIndex = 0; Pump(600);
            Is("ghosts don't ask that", Named<FrameworkElement>(m, "OntoPart").Visibility != Visibility.Visible);
            tiles.SelectedItem = null;
            TilePanel.Find(tiles).SetVerticalOffset(1e9); Pump(1500);
            Is("scrolls to the end", TilePanel.Find(tiles).Children.Count > 0 && TilePanel.Find(tiles).Children.Count < 60);
            Shoot(m.Window, "8-end-dark");
            Theme.Use(false, Color.FromRgb(0, 103, 192));
            foreach (var d in new[] { Tuple.Create("9-folders", m.Folders()), Tuple.Create("10-hidden", m.HiddenList()),
                Tuple.Create("11-question", GhostLibrary.Main.Question(m.Window, "Install " + own.Name + "?", "It contains " + Text.Count(own.Versions[0].Programs.Count, "file") + " that can run as a program. Many old ghosts have harmless ones, but once it's open a ghost can run them. Only go on if you trust it.", own.Versions[0].Programs, "Install", "Cancel", x => { })) })
            { Aside(d.Item2); d.Item2.Show(); Pump(500); Shoot(d.Item2, d.Item1); d.Item2.Close(); }
            m.Window.Width = 860; m.Window.Height = 480; tiles.SelectedIndex = 3; Pump(1500); Shoot(m.Window, "12-small");
            Named<RadioButton>(m, "ShellTab").IsChecked = true; Pump(600); tiles.SelectedIndex = 3; Pump(1500); Shoot(m.Window, "14-small-free");
            m.Window.Close();
            Console.WriteLine(bad == 0 ? "all good" : bad + " failed");
            return bad;
        }
    }
}
