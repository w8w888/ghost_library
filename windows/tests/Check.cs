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

        /// <summary>Picks every way to sort on every tab, both ways, and compares neighbours by the values themselves.</summary>
        static void Sorts(Main m)
        {
            var by = Named<ComboBox>(m, "SortBy"); var turn = Named<Button>(m, "Direction"); var tiles = Named<ListBox>(m, "Tiles");
            Func<DateTime, double> day = d => d.Year > 1997 ? d.ToUniversalTime().Ticks : 0;
            var number = new System.Collections.Generic.Dictionary<string, Func<Card, double>> { { "date published", c => day(c.Released.Day) }, { "date added", c => day(c.Added) }, { "last used", c => day(c.Used) }, { "times opened", c => c.Times }, { "size", c => c.Size }, { "outfits", c => c.Outfits }, { "poses", c => c.Poses }, { "amount of dialogue", c => c.Script } };
            foreach (var tab in new[] { "GhostTab", "BalloonTab", "ShellTab" })
            {
                Named<RadioButton>(m, tab).IsChecked = true; Pump(300);
                int all = tiles.Items.Count;
                for (int i = 0; i < by.Items.Count; i++)
                {
                    by.SelectedIndex = i; Pump(60);
                    var what = by.Items[i].ToString().Substring("Sort by ".Length);
                    var ok = true; var said = "";
                    foreach (var back in new[] { false, true })
                    {
                        if (back) { turn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Pump(60); }
                        said += (back ? " / " : "") + turn.Content;
                        var l = tiles.Items.Cast<Card>().ToList();
                        ok &= l.Count == all;
                        Func<Card, double> v;
                        if (number.TryGetValue(what, out v))
                        {
                            var known = l.TakeWhile(c => v(c) != 0).Select(v).ToList();
                            ok &= l.Skip(known.Count).All(c => v(c) == 0);
                            for (int k = 1; k < known.Count; k++) ok &= back ? known[k - 1] <= known[k] : known[k - 1] >= known[k];
                            if (!back) said += ", " + known.Count + " known, first: " + (l.Count > 0 ? l[0].Name + " " + l[0].Line : "");
                        }
                        else if (what != "favorites")
                        {
                            Func<Card, string> t = c => what == "author" ? Text.Fold(c.Author) : Text.Fold(c.Name);
                            var known = l.TakeWhile(c => t(c) != "").Select(t).ToList();
                            ok &= l.Skip(known.Count).All(c => t(c) == "");
                            for (int k = 1; k < known.Count; k++) ok &= (back ? -1 : 1) * StringComparer.CurrentCulture.Compare(known[k - 1], known[k]) <= 0;
                        }
                    }
                    Is(tab + " by " + what + " (" + said + ")", ok);
                    if (tab == "GhostTab" && what == "size") { by.SelectedIndex = 0; by.SelectedIndex = i; Pump(1200); tiles.SelectedIndex = 1; Pump(1500); Shoot(m.Window, "15-by-size"); }
                }
                by.SelectedIndex = 0; Pump(60);
            }
            Named<RadioButton>(m, "GhostTab").IsChecked = true; Pump(300);
        }
        static T Inside<T>(DependencyObject o, Func<T, bool> test) where T : class
        {
            var t = o as T;
            if (t != null && test(t)) return t;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { t = Inside(VisualTreeHelper.GetChild(o, i), test); if (t != null) return t; }
            return null;
        }
        /// <summary>Stars, use, and whether both and the order are still there the next time.</summary>
        static Main Stars(Main m, string[] a)
        {
            var tiles = Named<ListBox>(m, "Tiles"); var show = Named<ComboBox>(m, "Filter"); var by = Named<ComboBox>(m, "SortBy");
            show.SelectedItem = "Favorites"; Pump(300);
            Is("says how to add a favorite", tiles.Items.Count == 0 && Named<TextBlock>(m, "NothingTitle").Text == "No favorites yet");
            Shoot(m.Window, "16-no-favorites");
            show.SelectedItem = "All"; Pump(800);
            TilePanel.Find(tiles).SetVerticalOffset(0); Pump(500);
            Func<int, Button> star = i => Inside<Button>(tiles.ItemContainerGenerator.ContainerFromIndex(i), b => "star".Equals(b.Tag));
            Card one = (Card)tiles.Items[1], two = (Card)tiles.Items[4];
            tiles.SelectedItem = null; Pump(100);
            foreach (var i in new[] { 1, 4 }) star(i).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Pump(300);
            Is("a star marks a favorite without choosing it", one.Loved && two.Loved && tiles.SelectedItem == null && star(1).Visibility == Visibility.Visible && star(2).Visibility != Visibility.Visible);
            tiles.SelectedItem = one; Pump(500);
            Shoot(m.Window, "17-favorites");
            by.SelectedItem = "Sort by favorites"; Pump(300);
            Is("favorites come first", tiles.Items.Cast<Card>().Take(2).All(c => c.Loved) && !((Card)tiles.Items[2]).Loved);
            Named<Button>(m, "Love").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Pump(300);
            Is("the button in the details removes one", !one.Loved && ((Card)tiles.Items[0]) == two && tiles.SelectedItem == one);
            m.Opened(two.Versions[0]); m.Opened(two.Versions[0]); m.Opened(one.Versions[0]);
            Pump(1500);
            by.SelectedItem = "Sort by times opened"; Pump(400);
            Is("counts what was opened", ((Card)tiles.Items[0]).Key == two.Key && two.Times == 2 && two.Line == "Opened 2 times" && ((Card)tiles.Items[1]).Key == one.Key);
            by.SelectedItem = "Sort by last used"; Pump(400);
            Is("knows when", (DateTime.UtcNow - one.Used).TotalMinutes < 5 && tiles.Items.Cast<Card>().ToList().FindIndex(c => c.Key == one.Key) < tiles.Items.Cast<Card>().ToList().FindIndex(c => c.Key == two.Key));
            Named<Button>(m, "Direction").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Pump(200);
            m.Window.Close();
            m = new Main(Store.Load<Settings>("settings.json"));
            Aside(m.Window); m.Window.Show();
            Until(() => !m.Library.Busy, 120); Pump(2000);
            tiles = Named<ListBox>(m, "Tiles");
            var again = tiles.Items.Cast<Card>().ToList();
            Is("remembers favorites and use", again.Single(c => c.Loved).Key == two.Key && again.First(c => c.Key == two.Key).Times == 2);
            Is("remembers the order", (string)Named<ComboBox>(m, "SortBy").SelectedItem == "Sort by last used" && (string)Named<Button>(m, "Direction").Content == "Oldest first" && again.Last(c => c.Used.Year > 1997 && (DateTime.UtcNow - c.Used).TotalSeconds > 3).Key == one.Key);      // one that's open in SSP is later still
            Named<ComboBox>(m, "Filter").SelectedItem = "Favorites"; Pump(500);
            Is("shows only favorites", tiles.Items.Count == 1 && ((Card)tiles.Items[0]).Key == two.Key);
            Named<ComboBox>(m, "Filter").SelectedItem = "All"; Pump(300);
            return m;
        }

        /// <summary>Folder names old ghosts can open, and what's packed for SSP when one is changed.</summary>
        /// <summary>A small ghost package: the engine under a name, its descript.txt and one dictionary.</summary>
        static string Old(string file, string engine, string dll, byte[] descript, byte[] words)
        {
            var nar = Path.Combine(Store.Work, file);
            File.Delete(nar);
            using (var z = new System.IO.Compression.ZipArchive(File.Create(nar), System.IO.Compression.ZipArchiveMode.Create))
                foreach (var f in new[] { Tuple.Create("install.txt", Text.Sjis.GetBytes("type,ghost\r\nname,Old\r\ndirectory,old\r\n")), Tuple.Create("ghost/master/descript.txt", descript), Tuple.Create("ghost/master/words.txt", words),
                    Tuple.Create("ghost/master/" + engine, File.ReadAllBytes(Path.Combine(here, dll))), Tuple.Create("shell/master/descript.txt", Text.Sjis.GetBytes("type,shell\r\nname,master\r\n")) })
                    using (var to = z.CreateEntry(f.Item1).Open()) to.Write(f.Item2, 0, f.Item2.Length);
            return nar;
        }
        static readonly string here = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);

        /// <summary>Looking through a folder opens packages another way than installing does. Both must see the same.</summary>
        static void Glances()
        {
            Store.Home = Path.Combine(pictures, "glances");
            var from = Path.Combine(Store.Home, "みぃ & 100% (x)");           // the kind of name tar.exe can't be given
            Directory.CreateDirectory(from); Directory.CreateDirectory(Store.Work);
            Func<Box, string> all = b => { using (b) return string.Join("|", b.Names.OrderBy(n => n, StringComparer.Ordinal).Select(n => { var d = b.Read(n); return n + (d == null ? "?" : BitConverter.ToString(System.Security.Cryptography.MD5.Create().ComputeHash(d))); })); };
            var random = new Random(1);
            Func<string, int, string[], string> zip = (name, size, names) =>
            {
                var path = Path.Combine(from, name);
                File.Delete(path);
                using (var z = new System.IO.Compression.ZipArchive(File.Create(path), System.IO.Compression.ZipArchiveMode.Create))
                    foreach (var n in names) { var d = new byte[size]; random.NextBytes(d); using (var to = z.CreateEntry(n).Open()) to.Write(d, 0, d.Length); }
                return path;
            };
            var small = zip("小.zip", 5000, new[] { "install.txt", "a/ghost/master/x.txt", "b.png" });
            var large = zip("大.nar", 3 << 20, new[] { "1.bin", "2.bin", "3.bin", "4.bin", "install.txt" });
            Is("a small and a large package read the same both ways", all(Box.Glance(small, Store.Work)) == all(Box.Open(small, Store.Work)) && new FileInfo(large).Length > 12 << 20 && all(Box.Glance(large, Store.Work)) == all(Box.Open(large, Store.Work)));
            // A program with a zip on its end, as self-unpacking ones are
            Func<string, string, string> exe = (name, inside) => { var p = Path.Combine(from, name); File.WriteAllBytes(p, File.ReadAllBytes(Path.Combine(here, "shift_jis_check.exe")).Concat(inside == null ? new byte[0] : File.ReadAllBytes(inside)).ToArray()); return p; };
            var useful = exe("自己.exe", small); var other = exe("別.exe", zip("other.zip", 900, new[] { "readme.txt", "setup/app.dat" })); var bare = exe("裸.exe", null);
            Is("a self-unpacking ghost is unpacked", all(Box.Glance(useful, Store.Work)) == all(Box.Open(small, Store.Work)));
            using (var b = Box.Glance(other, Store.Work)) Is("one with nothing of use is only listed", b.Names.OrderBy(n => n).SequenceEqual(new[] { "readme.txt", "setup/app.dat" }) && b.Read("readme.txt") == null);
            Func<string, string> why = f => { var s = ""; try { Finder.Look(f, Store.Work, (x, v) => s += "found", x => s += x); } catch (Unusable e) { s += e.Message; } return s; };
            Is("each gets its own reason", why(other) == "No ghost, balloon or shell inside" && why(bare) == "A program with no readable files inside. It wasn't run");
            File.WriteAllBytes(Path.Combine(from, "cut.zip"), File.ReadAllBytes(large).Take(5 << 20).ToArray());
            Is("a damaged package is told apart", why(Path.Combine(from, "cut.zip")) != "" && !why(Path.Combine(from, "cut.zip")).Contains("found"));
            Is("nothing is left behind, and no file stays open", !Directory.EnumerateFileSystemEntries(Store.Work).Any() && new Func<bool>(() => { Directory.Delete(from, true); return !Directory.Exists(from); })());
        }

        static void Charsets()
        {
            Store.Home = Path.Combine(pictures, "charsets");
            Directory.CreateDirectory(Store.Work);
            var english = System.Text.Encoding.GetEncoding(1252);
            byte[] plain = Text.Sjis.GetBytes("type,ghost\r\nname,古い\r\nsakura.name,そうですね"), words = Text.Sjis.GetBytes("こんにちは、そうですね");
            Func<string, byte[], byte[], System.Text.Encoding, Charset> test = (dll, d, w, e) => { using (var box = Box.Open(Old("a.nar", "shiori.dll", dll, d, w), Store.Work)) return Charset.For(new View(box, ""), e); };
            var c = test("old_shiori.dll", plain, words, english);
            Is("an old engine that names no charset gets the helper", c != null && c.Dll.SequenceEqual(File.ReadAllBytes(Path.Combine(here, "shift_jis.dll"))) && Text.Decode(c.List).StartsWith("shiori.dll\r\n"));
            Is("descript.txt gets one line and keeps the rest", c != null && c.Descript.SequenceEqual(plain.Concat(Text.Sjis.GetBytes("\r\nshiori,shift_jis.dll\r\n"))));
            c = test("old_shiori_version.dll", plain, words, english);
            Is("one with getversion gets the helper that has it", c != null && c.Dll.SequenceEqual(File.ReadAllBytes(Path.Combine(here, "shift_jis_version.dll"))));
            Is("nothing is added on a Japanese Windows", test("old_shiori.dll", plain, words, Text.Sjis) == null);
            Is("an engine that names a charset is left alone", test("shift_jis.dll", plain, words, english) == null);
            Is("a program that isn't an engine is left alone", test("ghost_library.dll", plain, words, english) == null);
            byte[] kr = System.Text.Encoding.GetEncoding(949).GetBytes("type,ghost\r\nname,안녕하세요"), fr = english.GetBytes("type,ghost\r\nname,Été à la plage"), cn = System.Text.Encoding.GetEncoding(936).GetBytes("type,ghost\r\nname,你好我是中文"), u = System.Text.Encoding.UTF8.GetBytes("type,ghost\r\nname,そうですね");
            Is("Korean, Chinese, French and UTF-8 ghosts are left alone", new[] { kr, fr, cn, u }.All(d => test("old_shiori.dll", d, d, english) == null));
            var named = Text.Sjis.GetString(Charset.Named(Text.Sjis.GetBytes("name,みぃ\r\nShiori , own.dll\r\nshiori.version,2.5\r\n")));
            Is("an engine named in descript.txt is replaced there", named == "name,みぃ\r\nshiori,shift_jis.dll\r\nshiori.version,2.5\r\n");
            if (System.Text.Encoding.Default.CodePage == 932) return;
            var nar = Old("b.nar", "own.dll", "old_shiori.dll", Text.Sjis.GetBytes("type,ghost\r\nname,古い\r\nshiori,own.dll\r\n"), words);
            Item i = null; bool right = false;
            Finder.Look(nar, Store.Work, (x, v) => i = x, s => { });
            var made = Ssp.Prepare(i, null);
            using (var box = Box.Open(made, Store.Work))
            {
                var v = new View(box, "");
                right = i.AsIs && v.Pairs("ghost/master/descript.txt").Get("shiori") == Charset.Helper && Text.Decode(v.Read("ghost/master/" + Charset.ListFile)).StartsWith("own.dll\r\n") && v.Has("ghost/master/" + Charset.Helper) && v.Names.Count == 7;
            }
            Is("the package SSP gets has the helper in it", right);
            var other = Old("c.nar", "shiori.dll", "shift_jis.dll", plain, words);
            Finder.Look(other, Store.Work, (x, v) => i = x, s => { });
            var copy = Ssp.Prepare(i, null);
            Is("a package that needs nothing is copied as it is", File.ReadAllBytes(copy).SequenceEqual(File.ReadAllBytes(other)));
            File.Delete(made); File.Delete(copy);
        }

        static void Folders(string library)
        {
            Func<string, string, bool> gives = (from, to) => { var n = Plain.Name(from); if (n == to) return true; Console.WriteLine("      " + from + " gave " + n); return false; };
            Is("kana folders are written as they sound", gives("みぃ", "mii") & gives("りゅうこうご", "ryuukougo") & gives("あ～ちゅ＆タマ", "a_chu_tama") & gives("ファッション", "fasshon") & gives("マッチャ", "matcha") & gives("ティー", "ti") & gives("Miku ミク 2", "Miku_miku_2"));
            var odd = new[] { "橘花2修改增强版(CH_JP)", "⊂⌒~⊃｡Д｡）⊃", "○○", "...", "ｃｏｎ", new string('あ', 200) };
            foreach (var s in odd) Console.WriteLine("      " + Text.Cut(s, 30) + " -> " + Plain.Name(s));
            Is("other names stay apart", Plain.Name("橘花") != Plain.Name("屍") && Plain.Name("橘花") == Plain.Name("橘花") && odd.All(s => System.Text.RegularExpressions.Regex.IsMatch(Plain.Name(s), "^[A-Za-z0-9][A-Za-z0-9_.-]{1,45}$") && Box.SafeName(Plain.Name(s) + "/x")));
            Is("a name Windows can write is kept", Plain.Fits("みぃ", Text.Sjis) && !Plain.Fits("みぃ", System.Text.Encoding.GetEncoding(1252)) && Plain.For("emily4") == "emily4" && Plain.For("a b (c)") == "a b (c)");
            Is("only ghosts that aren't installed get another", new Item { Kind = "balloon", Folder = "みぃ" }.Into == "みぃ" && new Item { Kind = "ghost", Folder = "みぃ", Installed = true }.Into == "みぃ");
            if (System.Text.Encoding.Default.CodePage != 1252 || !Directory.Exists(library)) return;
            Store.Home = Path.Combine(pictures, "folders");
            Directory.CreateDirectory(Store.Work);
            foreach (var file in Directory.GetFiles(library, "みぃ*.lzh", SearchOption.AllDirectories))
            {
                Item i = null, j = null;
                Finder.Look(file, Store.Work, (x, v) => { if (x.Kind == "ghost") i = x; }, s => { });
                var nar = Ssp.Prepare(i, null);
                bool same = true, helped = false; string note = ""; int extra = 0;
                Finder.Look(nar, Store.Work, (x, v) =>
                {
                    j = x;
                    using (var box = Finder.Open(i, Store.Work))
                    {
                        var old = new View(box, i.Root);
                        same = old.Names.Where(n => n.ToLowerInvariant() != "install.txt" && n.ToLowerInvariant() != "ghost/master/descript.txt").All(n => old.Read(n).SequenceEqual(v.Read(n) ?? new byte[0]));
                        extra = v.Names.Count() - old.Names.Count();
                    }
                    note = Text.Decode(v.Read(Plain.NoteFile));
                    helped = v.Pairs("ghost/master/descript.txt").Get("shiori") == Charset.Helper && Text.Decode(v.Read("ghost/master/" + Charset.ListFile)).StartsWith("shiori.dll\r\n")
                        && Charset.Exports(v.Read("ghost/master/" + Charset.Helper)).Contains("getversion");
                }, s => { });
                Is("packs " + Path.GetFileName(file) + " for " + i.Into + " with a note and the helper for her Japanese, and every other file the same", i.Folder == "みぃ" && i.Into == "mii" && j.Folder == "mii" && j.Name == i.Name && same && extra == 3 && helped && note.Contains("Original folder:  みぃ") && note.Contains("This folder:      mii") && note.Contains(Path.GetFileName(file)));
                File.WriteAllText(Path.Combine(pictures, "note.txt"), note);
                File.Delete(nar);
            }
        }

        [STAThread]
        static int Main(string[] a)
        {
            Store.Home = a[0]; pictures = a[1]; Directory.CreateDirectory(pictures);
            Func<string, bool> refused = x => { try { Text.Argument(x); return false; } catch (Unusable) { return true; } };
            Is("names are written the way SSP reads them", Text.Argument("a[b]\\50%m\r\n,c") == "\"a[b]\\50%m,c\"" && Text.Argument("say \"hi\"") == "\"say \"\"hi\"\"\"");
            Is("names can't act as script", refused("a\"]\\![x]") && refused("a\" ]\\![x]"));
            Is("unsafe names are noticed", !Box.SafeName("../x") && !Box.SafeName("a/../../x") && !Box.SafeName("C:/x") && !Box.SafeName("/x") && !Box.SafeName("a/nul.txt") && Box.SafeName("a/b..c.png"));
            Charsets();
            Glances();
            Folders(a.Length > 2 ? a[2] : "");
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
            // A package that's slow to unpack mustn't leave the next ones without a picture
            Func<Card, bool> packed = x => { var e = Path.GetExtension(x.Versions[0].Path).ToLowerInvariant(); return !x.Versions[0].Installed && x.Versions[0].Thumb != "" && (e == ".rar" || e == ".7z" || e == ".lzh"); };
            var heavy = cards.Where(packed).OrderByDescending(x => new FileInfo(x.Versions[0].Path).Length).Take(4).ToList();
            var light = cards.First(x => !packed(x) && x.Versions[0].Thumb != "" && x.Versions[0].Outfits.Count > 2 && x.Versions[0].Size < 10 << 20);
            foreach (var x in heavy) { tiles.SelectedItem = x; Pump(150); Is("a picture at once: " + x.Name, Named<Image>(m, "Big").Source != null); }
            tiles.SelectedItem = light;
            var wearing = Named<ListBox>(m, "Outfits");
            Is("the next one isn't held up by them", Until(() => !Named<TextBlock>(m, "OutfitTitle").Text.Contains("Loading") && wearing.Items.Cast<Wearable>().Where(x => x.Pack == null).All(x => x.Thumb != null), 5));
            wearing.SelectedIndex = 1; Pump(1000);
            Is("shows a chosen outfit large", Named<Image>(m, "Big").Source != null);
            Console.WriteLine("      " + m.Library.Dates.Count + " dates in the database, " + cards.Count(x => x.Released.Day.Year > 1997) + " ghosts with one");
            Is("the day something was installed isn't its date", m.Library.Items.Where(i => i.Installed).All(i => i.Date.Year < 1998 || i.Date.ToUniversalTime() <= i.Added.AddDays(-1)));
            Is("the details say when it was published", Named<TextBox>(m, "Facts").Text.StartsWith("Published: ") && cards.Count(x => x.Released.Day.Year > 1997) > cards.Count * 9 / 10);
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
            var clear = Named<Button>(m, "ClearSearch");
            bool offered = clear.IsVisible;
            clear.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Pump(600);
            Is("the x clears the search", offered && !clear.IsVisible && search.Text == "" && tiles.Items.Count == cards.Count && System.Windows.Input.FocusManager.GetFocusedElement(m.Window) == search);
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
            Sorts(m);
            m = Stars(m, a);
            tiles = Named<ListBox>(m, "Tiles");
            foreach (var d in new[] { Tuple.Create("9-folders", m.Folders()), Tuple.Create("10-hidden", m.HiddenList()),
                Tuple.Create("11-question", GhostLibrary.Main.Question(m.Window, "Install " + own.Name + "?", "It contains " + Text.Count(own.Versions[0].Programs.Count, "file") + " that can run as a program. Many old ghosts have harmless ones, but once it's open a ghost can run them. Only go on if you trust it.", own.Versions[0].Programs, "Install", "Cancel", x => { })) })
            { Aside(d.Item2); d.Item2.Show(); Pump(500); Shoot(d.Item2, d.Item1); d.Item2.Close(); }
            m.Window.Width = 880; m.Window.Height = 480; tiles.SelectedIndex = 3; Pump(1500); Shoot(m.Window, "12-small");
            Named<RadioButton>(m, "ShellTab").IsChecked = true; Pump(600); tiles.SelectedIndex = 3; Pump(1500); Shoot(m.Window, "14-small-free");
            m.Window.Close();
            Console.WriteLine(bad == 0 ? "all good" : bad + " failed");
            return bad;
        }
    }
}
