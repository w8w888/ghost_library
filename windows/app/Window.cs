// The window: the grid of pictures, the details of the one that's chosen, and the dialogs.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace GhostLibrary
{
    /// <summary>A picture that's read from the previews folder when it's first needed.</summary>
    public class Pictured : INotifyPropertyChanged
    {
        static readonly LinkedList<Pictured> recent = new LinkedList<Pictured>();       // only the last few hundred stay in memory
        public event PropertyChangedEventHandler PropertyChanged = (o, e) => { };
        protected void Tell(string what) { PropertyChanged(this, new PropertyChangedEventArgs(what)); }
        ImageSource picture;
        bool asked;
        string file = "";
        public string File { get { return file; } set { if (file == value) return; file = value; picture = null; asked = false; Tell("Thumb"); Tell("NoThumb"); } }
        public bool NoThumb { get { return file == "" && picture == null; } }
        /// <summary>A picture from the previews folder, or null if it isn't there or can't be read.</summary>
        public static ImageSource Saved(string name)
        {
            if (name == "") return null;
            try
            {
                var b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.UriSource = new Uri(Path.Combine(Store.Thumbs, name));
                b.EndInit();
                b.Freeze();
                return b;
            }
            catch (IOException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
        public ImageSource Thumb
        {
            get
            {
                if (picture != null || asked || file == "") return picture;
                asked = true;
                var name = file;
                ThreadPool.QueueUserWorkItem(x =>
                {
                    var b = Saved(name);
                    if (b == null || Application.Current == null) return;
                    Application.Current.Dispatcher.BeginInvoke((Action)(() =>
                    {
                        if (file != name) return;
                        picture = b;
                        recent.AddLast(this);
                        if (recent.Count > 400) { var old = recent.First.Value; recent.RemoveFirst(); if (old != this) { old.picture = null; old.asked = false; } }
                        Tell("Thumb");
                    }), DispatcherPriority.Background);
                });
                return null;
            }
            set { picture = value; asked = true; Tell("Thumb"); Tell("NoThumb"); }
        }
    }

    /// <summary>One tile: a ghost, balloon or free shell, with every version of it that was found.</summary>
    public class Card : Pictured
    {
        public string Name { get; private set; }
        public string Sub { get; private set; }
        public string Spoken { get; private set; }
        public bool Installed { get; private set; }
        public string Warn { get; private set; }
        public string WarnTip { get; private set; }
        public bool HasWarn { get { return Warn != ""; } }
        /// <summary>The line under the name: the usual one, or what the list is sorted by.</summary>
        public string Line { get { return line ?? Sub; } set { if (line == value) return; line = value; Tell("Line"); } }
        string line;
        public bool Loved { get { return loved; } set { if (loved == value) return; loved = value; Tell("Loved"); } }
        bool loved;
        public string Find, Order, Key = "", Author = "";
        public Release Released;
        internal Dates Asked;             // the database that Released came from
        public DateTime Added, Used;
        public long Size, Script;
        public int Times, Outfits, Poses;
        public List<Item> Versions = new List<Item>();

        public void Set(IEnumerable<Item> all)
        {
            Versions = all.OrderByDescending(i => i.Installed).ThenBy(i => i.Careful).ThenByDescending(i => i.Date).ToList();
            var i0 = Versions[0];
            Name = i0.Name;
            Sub = i0.Kind != "ghost" ? i0.Author : i0.Kero != "" && i0.Sakura != "" ? (i0.Sakura == i0.Name ? "with " + i0.Kero : i0.Sakura + " & " + i0.Kero) : i0.Sakura != i0.Name ? i0.Sakura : i0.Author;
            Installed = i0.Installed;
            Warn = Versions.All(i => i.Careful) ? "Careful" : !Installed && i0.Programs.Count > 0 ? "⚠" : "";
            WarnTip = Warn == "Careful" ? "It's in a folder named Careful, so it can be looked at but not opened" : "There are programs inside. You'll be asked before it's opened";
            Spoken = Name + (Sub != "" ? ", " + Sub : "") + (Installed ? ", installed" : "") + (HasWarn ? ", " + WarnTip : "");
            Order = Text.Fold(Name);
            Author = Versions.Select(i => i.Author).FirstOrDefault(a => a != "") ?? "";
            Asked = null;
            Added = Versions.Max(i => i.Added);
            Size = i0.Size; Script = i0.Script; Poses = i0.Poses;
            Find = Text.Fold(string.Join("\n", Versions.SelectMany(i => new[] { i.Name, i.Sakura, i.Kero, i.Author, Path.GetFileName(i.Path), i.Folder }).Distinct()));
            File = Versions.Select(i => i.Thumb).FirstOrDefault(t => t != "") ?? "";
            Tell("");
        }
    }

    /// <summary>An outfit in the details: one that comes with the ghost, or a package of its own.</summary>
    public class Wearable : Pictured
    {
        public string Name { get; set; }
        public string Tip { get; set; }
        public string Spoken { get { return Name; } }
        public string Folder;
        public Item Pack;
    }

    class Main
    {
        public readonly Window Window;
        readonly Settings settings;
        readonly Library library = new Library();
        Ssp ssp;
        readonly Dictionary<string, Card> cards = new Dictionary<string, Card>();
        List<Card> ghosts = new List<Card>(), balloons = new List<Card>(), free = new List<Card>();
        Dictionary<string, List<Item>> shells = new Dictionary<string, List<Item>>();
        int orphans;
        Card shown;
        Item item;
        List<Item> wearers = new List<Item>();      // the installed ghosts a free shell can go on
        string wearer = "";                         // the folder of the one that was chosen last
        volatile bool dirty = true;
        readonly Marks marks = Store.Load<Marks>("marks.json");
        HashSet<string> open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);      // the folders of ghosts that are open
        string Kind { get { return ghostTab.IsChecked == true ? "ghost" : shellTab.IsChecked == true ? "shell" : "balloon"; } }
        Sorting Way { get { Sorting s; if (!settings.Sort.TryGetValue(Kind, out s) || s == null) settings.Sort[Kind] = s = new Sorting(); return s; } }
        bool working, filling;
        volatile int asked, showing;                // the newest large picture that was asked for, and the newest item in the details
        const int Painters = 3;                     // a package that's slow to unpack mustn't hold up the next one
        readonly object paintDoor = new object();
        readonly Queue<Action> paint = new Queue<Action>();

        readonly RadioButton ghostTab, balloonTab, shellTab;
        readonly TextBox search, title, about, place, facts;
        readonly ComboBox filter, version, onto, sortBy;
        readonly ListBox tiles, outfits;
        readonly FrameworkElement nothing, details, notice, versions, balloonPart, balloonBox, outfitPart, ontoPart;
        readonly TextBlock nothingTitle, nothingText, pick, doing, bigNone, noticeText, versionsTitle, balloonText, outfitTitle, ontoText, status;
        readonly Button nothingButton, go, beside, hidden, direction, love;
        readonly Image big, balloonPicture;
        readonly ProgressBar bar;
        readonly CheckBox own;

        public Main(Settings s)
        {
            settings = s;
            Window = new Window { Title = "Ghost Library", Width = 1180, Height = 780, MinWidth = 880, MinHeight = 480, WindowStartupLocation = WindowStartupLocation.CenterScreen, AllowDrop = true };
            Theme.Set(Window);
            FrameworkElement root;
            using (var x = Theme.Resource("Window.xaml")) root = (FrameworkElement)XamlReader.Load(x);
            Window.Content = root;
            Func<string, object> f = root.FindName;
            ghostTab = (RadioButton)f("GhostTab"); balloonTab = (RadioButton)f("BalloonTab"); shellTab = (RadioButton)f("ShellTab"); search = (TextBox)f("Search"); filter = (ComboBox)f("Filter");
            tiles = (ListBox)f("Tiles"); nothing = (FrameworkElement)f("Nothing"); nothingTitle = (TextBlock)f("NothingTitle"); nothingText = (TextBlock)f("NothingText"); nothingButton = (Button)f("NothingButton");
            pick = (TextBlock)f("Pick"); details = (FrameworkElement)f("Details"); doing = (TextBlock)f("Doing"); go = (Button)f("Go"); beside = (Button)f("Beside");
            big = (Image)f("Big"); bigNone = (TextBlock)f("BigNone"); title = (TextBox)f("Title"); about = (TextBox)f("About"); notice = (FrameworkElement)f("Notice"); noticeText = (TextBlock)f("NoticeText");
            versions = (FrameworkElement)f("Versions"); versionsTitle = (TextBlock)f("VersionsTitle"); version = (ComboBox)f("Version");
            balloonPart = (FrameworkElement)f("BalloonPart"); balloonText = (TextBlock)f("BalloonText"); balloonPicture = (Image)f("BalloonPicture"); balloonBox = (FrameworkElement)f("BalloonBox");
            outfitPart = (FrameworkElement)f("OutfitPart"); outfitTitle = (TextBlock)f("OutfitTitle"); outfits = (ListBox)f("Outfits"); place = (TextBox)f("Place");
            sortBy = (ComboBox)f("SortBy"); direction = (Button)f("Direction"); love = (Button)f("Love"); facts = (TextBox)f("Facts");
            ontoPart = (FrameworkElement)f("OntoPart"); onto = (ComboBox)f("Onto"); ontoText = (TextBlock)f("OntoText");
            status = (TextBlock)f("Status"); bar = (ProgressBar)f("Bar"); hidden = (Button)f("Hidden"); own = (CheckBox)f("Own");

            TilePanel.Use(tiles, 184, 226);
            TilePanel.Use(outfits, 106, 138);
            Choices();
            own.IsChecked = s.OwnBalloon;

            RoutedEventHandler tab = (o, e) => { tiles.SelectedItem = null; Choices(); Fill(true); };
            ghostTab.Checked += tab;
            balloonTab.Checked += tab;
            shellTab.Checked += tab;
            var typing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            typing.Tick += (o, e) => { typing.Stop(); Fill(true); };
            var clear = (Button)f("ClearSearch");
            search.TextChanged += (o, e) => { clear.Visibility = If(search.Text != ""); typing.Stop(); typing.Start(); };
            clear.Click += (o, e) => { search.Text = ""; search.Focus(); };
            filter.SelectionChanged += (o, e) => { if (!filling) Fill(true); };
            sortBy.SelectionChanged += (o, e) =>
            {
                if (filling || sortBy.SelectedIndex < 0) return;
                settings.Sort[Kind] = new Sorting { By = Order.For(Kind)[sortBy.SelectedIndex].Id };       // each one starts in its usual direction
                Save(); Turned(); Fill(true);
            };
            direction.Click += (o, e) => { Way.Back = !Way.Back; Save(); Turned(); Fill(true); };
            love.Click += (o, e) => Love(shown);
            tiles.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, (RoutedEventHandler)((o, e) => { var b = e.OriginalSource as Button; if (b != null && "star".Equals(b.Tag)) { e.Handled = true; Love(b.DataContext as Card); } }));
            tiles.SelectionChanged += (o, e) => { if (!filling) Show(tiles.SelectedItem as Card); };
            tiles.MouseDoubleClick += (o, e) => { var c = e.OriginalSource as FrameworkElement; if (c != null && c.DataContext is Card && !OnButton(c) && go.IsEnabled) Go(false); };
            tiles.KeyDown += (o, e) => { if (e.Key == Key.Enter && go.IsEnabled && item != null) { e.Handled = true; Go(false); } };
            version.SelectionChanged += (o, e) => { if (!filling && version.SelectedIndex >= 0) Show(shown.Versions[version.SelectedIndex]); };
            onto.SelectionChanged += (o, e) => { if (!filling && onto.SelectedIndex >= 0) { wearer = wearers[onto.SelectedIndex].Path; Buttons(); } };
            outfits.SelectionChanged += (o, e) => { if (!filling) Dress(outfits.SelectedItem as Wearable); };
            go.Click += (o, e) => Go(false);
            beside.Click += (o, e) => Go(true);
            own.Click += (o, e) => { settings.OwnBalloon = own.IsChecked == true; Save(); };
            hidden.Click += (o, e) => ShowHidden();
            nothingButton.Click += (o, e) => AddFolder(Window);
            ((Button)f("FoldersButton")).Click += (o, e) => ShowFolders();
            ((Button)f("ShowFile")).Click += (o, e) => { if (item != null) Process.Start("explorer.exe", "/select,\"" + item.Path + "\"").Dispose(); };
            Window.PreviewKeyDown += (o, e) =>
            {
                if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { search.Focus(); search.SelectAll(); e.Handled = true; }
                if (e.Key == Key.D && Keyboard.Modifiers == ModifierKeys.Control && shown != null) { Love(shown); e.Handled = true; }
                if (e.Key == Key.F5) { Rescan(); e.Handled = true; }
                if (e.Key == Key.Escape && search.IsKeyboardFocused && search.Text != "") { search.Text = ""; e.Handled = true; }
            };
            Window.DragOver += (o, e) => { e.Effects = Dropped(e).Any() ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; };
            Window.Drop += (o, e) => { var d = Dropped(e).ToList(); if (d.Count > 0) Add(d); };
            Window.Closing += (o, e) =>
            {
                if (working && !Ask(Window, "Close the menu?", "SSP is still opening something. It can finish by itself, but the menu won't be able to set the balloon.", null, "Close", "Keep open")) { e.Cancel = true; return; }
                library.Stop();
            };

            library.Changed += () => dirty = true;
            var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            var since = Stopwatch.StartNew();
            double took = 0;        // while a large library is scanned, showing it mustn't take the time the scan needs
            tick.Tick += (o, e) =>
            {
                if (!dirty || library.Busy && since.Elapsed.TotalSeconds < took * 12) return;
                dirty = false; since.Restart(); Refresh(); took = since.Elapsed.TotalSeconds; since.Restart();
            };
            tick.Start();
            for (int n = 0; n < Painters; n++)
            {
                var t = new Thread(Paint) { IsBackground = true, Name = "paint " + n };
                t.SetApartmentState(ApartmentState.STA);
                t.Start();
            }
            Rescan();
            Fill(true);
        }

        public Library Library { get { return library; } }
        void Save() { if (!Store.Save("settings.json", settings)) Say("Your settings couldn't be saved. Windows didn't allow writing to " + Store.Home); }
        public void Front()
        {
            if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal;
            Window.Activate();
            Rescan();
        }
        public void Rescan()
        {
            ssp = new Ssp(settings);
            open = new HashSet<string>(Ssp.Now().Select(x => x.Path.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);
            library.Scan(ssp.GhostFolders, ssp.BalloonFolders, settings.Folders);
            dirty = true;
        }

        // ---- favorites, use and order ----

        static bool OnButton(DependencyObject o)
        {
            for (; o != null && !(o is ListBoxItem); o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o)) if (o is System.Windows.Controls.Primitives.ButtonBase) return true;
            return false;
        }
        static string KeyOf(Item i) { return i.Kind + "|" + Text.Fold(i.Name) + "|" + Text.Fold(i.Kind == "ghost" ? i.Sakura : i.Free ? i.Folder + "|" + i.Author : ""); }
        void Keep() { if (!Store.Save("marks.json", marks)) Say("Your favorites couldn't be saved. Windows didn't allow writing to " + Store.Home); }
        public void Love(Card c)
        {
            if (c == null) return;
            c.Loved = !c.Loved;
            marks.Love(c.Key, c.Loved);
            Keep(); Starred(); Fill(false);
        }
        void Starred()
        {
            bool on = shown != null && shown.Loved;
            love.Content = on ? "\uE735" : "\uE734";
            if (on) love.Foreground = new SolidColorBrush(Color.FromRgb(0xD9, 0x90, 0)); else love.SetResourceReference(Control.ForegroundProperty, "Soft");
            love.ToolTip = (on ? "Remove from favorites" : "Add to favorites") + " (Ctrl+D)";
            System.Windows.Automation.AutomationProperties.SetName(love, on ? "Remove from favorites" : "Add to favorites");
        }
        /// <summary>Notes that these were opened from here.</summary>
        public void Opened(params Item[] items)
        {
            foreach (var i in items) if (i != null) marks.Opened(KeyOf(i));
            Keep();
            dirty = true;
        }
        /// <summary>Fills the two lists above the tiles with what this tab has.</summary>
        void Choices()
        {
            bool was = filling;
            filling = true;
            var show = filter.SelectedItem as string;
            filter.ItemsSource = Kind == "shell" ? new[] { "All", "Favorites" } : new[] { "All", "Favorites", "Installed in SSP", "Not installed yet" };     // a free shell is installed into a ghost, never by itself
            filter.SelectedItem = show;
            if (filter.SelectedIndex < 0) filter.SelectedIndex = 0;
            sortBy.ItemsSource = Order.For(Kind).Select(x => "Sort by " + x.Name).ToList();
            sortBy.SelectedIndex = Order.For(Kind).IndexOf(Order.Find(Way.By, Kind));
            filling = was;
            Turned();
        }
        void Turned() { var o = Order.Find(Way.By, Kind); direction.Content = Way.Back ? o.Last : o.First; }

        // ---- the grid ----

        static void Join(Dictionary<string, List<Item>> to, string key, Item i) { List<Item> l; if (!to.TryGetValue(key, out l)) to[key] = l = new List<Item>(); l.Add(i); }

        void Refresh()
        {
            var all = library.Items;
            var dates = library.Dates;
            var crowded = new HashSet<string>(all.Where(i => i.Kind == "ghost").GroupBy(i => i.Path).Where(g => g.Count() > 1).Select(g => g.Key));
            var groups = new Dictionary<string, List<Item>>();
            var worn = new Dictionary<string, List<Item>>();
            foreach (var i in all)
            {
                if (i.Kind == "shell" && !i.Free) foreach (var a in i.Accepts) Join(worn, Text.Fold(a), i);
                else Join(groups, KeyOf(i), i);
            }
            shells = worn;
            foreach (var k in cards.Keys.Where(k => !groups.ContainsKey(k)).ToList()) cards.Remove(k);
            foreach (var g in groups)
            {
                Card c;
                if (!cards.TryGetValue(g.Key, out c)) cards[g.Key] = c = new Card { Key = g.Key };
                if (c.Versions.Count != g.Value.Count || !g.Value.All(c.Versions.Contains)) c.Set(g.Value);
                if (c.Asked != dates) { c.Released = dates.Of(c.Versions, crowded); c.Asked = dates; }
                var u = marks.Of(g.Key);
                c.Loved = marks.Loved(g.Key);
                c.Times = u.Times;
                c.Used = c.Versions.Select(i => i.Used.ToUniversalTime()).Concat(new[] { u.Last.ToUniversalTime() }).Max();
                if (open.Count > 0 && c.Versions.Any(i => i.Installed && open.Contains(i.Path))) c.Used = DateTime.UtcNow;
                if (c.Versions[0].Kind == "ghost") c.Outfits = (c.Versions[0].Outfits.Count > 1 ? c.Versions[0].Outfits.Count : 0) + c.Versions[0].Accepts.Select(Text.Fold).Distinct().SelectMany(a => { List<Item> l; return worn.TryGetValue(a, out l) ? l : new List<Item>(); }).Distinct().Count();
            }
            ghosts = Sorted("ghost");
            balloons = Sorted("balloon");
            free = Sorted("shell");
            var known = new HashSet<string>(ghosts.SelectMany(c => c.Versions).SelectMany(i => i.Accepts).Select(Text.Fold));
            orphans = worn.Where(w => !known.Contains(w.Key)).Sum(w => w.Value.Count);
            ghostTab.Content = "Ghosts  " + ghosts.Count.ToString("N0");
            balloonTab.Content = "Balloons  " + balloons.Count.ToString("N0");
            shellTab.Content = "Free shells  " + free.Count.ToString("N0");
            bar.Visibility = library.Busy && library.Done < library.Total ? Visibility.Visible : Visibility.Collapsed;
            bar.Maximum = Math.Max(1, library.Total);
            bar.Value = library.Done;
            status.Text = library.Busy ? (library.Total == 0 ? "Looking through your folders…" : "Looking inside " + Text.Count(library.Total, "package") + ": " + library.Done.ToString("N0") + " done")
                : ssp.Root == "" ? "SSP wasn't found, so ghosts can only be looked at" : Text.Count(all.Count(i => i.Installed && i.Kind == "ghost"), "ghost") + " installed in SSP";
            int skipped = library.Skips.Count;
            hidden.Content = skipped + orphans == 0 ? "" : Text.Count(skipped + orphans, "package") + " not shown";
            hidden.Visibility = skipped + orphans == 0 || library.Busy ? Visibility.Collapsed : Visibility.Visible;
            Fill(false);
        }
        List<Card> Sorted(string kind) { return cards.Where(c => c.Key.StartsWith(kind, StringComparison.Ordinal)).Select(c => c.Value).ToList(); }

        /// <summary>Puts the right tiles in the grid. top: start again from the top.</summary>
        void Fill(bool top)
        {
            bool g = ghostTab.IsChecked == true, s = shellTab.IsChecked == true;
            var from = g ? ghosts : s ? free : balloons;
            var show = filter.SelectedItem as string;
            var way = Order.Find(Way.By, Kind);
            foreach (var c in from) c.Line = way.Show == null ? null : way.Show(c);
            var words = Text.Fold(search.Text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var list = way.Sort(from.Where(c => (show == "All" || (show == "Favorites" ? c.Loved : c.Installed == (show == "Installed in SSP"))) && words.All(c.Find.Contains)), Way.Back);
            var old = tiles.ItemsSource as List<Card>;
            var keep = shown;
            if (old == null || !old.SequenceEqual(list))
            {
                var panel = TilePanel.Find(tiles);
                double at = panel == null || top ? 0 : panel.VerticalOffset;
                filling = true;
                tiles.ItemsSource = list;
                if (keep != null && list.Contains(keep)) tiles.SelectedItem = keep;
                filling = false;
                tiles.UpdateLayout();
                panel = TilePanel.Find(tiles);
                if (panel != null) panel.SetVerticalOffset(at);
            }
            if (keep == null || !list.Contains(keep)) { if (keep != null || details.Visibility == Visibility.Visible) Show((Card)null); }
            else if (item != null && !keep.Versions.Contains(item) && !working) Show(keep);       // it changed on disk, or was just installed
            pick.Text = list.Count == 0 ? "" : "Pick a " + (g ? "ghost" : s ? "shell" : "balloon") + " to see more";
            nothing.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (list.Count > 0) return;
            bool searching = from.Count > 0;
            bool noneLoved = searching && show == "Favorites" && words.Length == 0;
            nothingTitle.Text = noneLoved ? "No favorites yet" : searching ? "Nothing matches" : library.Busy ? "Looking through your folders…" : g ? "No ghosts yet" : s ? "No free shells yet" : "No balloons yet";
            nothingText.Text = noneLoved ? "Point at a picture and press its star, or press Ctrl+D." : searching ? "Try fewer words, or choose All in the list above." : library.Busy ? "" : (s ? "These are shells that don't say which ghost they're for. " : "") + "Add the folder where you keep them. Subfolders are included, and nothing in it is changed.";
            nothingButton.Content = "Add a folder…";
            nothingButton.Visibility = searching || library.Busy ? Visibility.Collapsed : Visibility.Visible;
        }

        // ---- the details ----

        static Visibility If(bool b) { return b ? Visibility.Visible : Visibility.Collapsed; }

        public void Show(Card c)
        {
            shown = c;
            details.Visibility = If(c != null);
            pick.Visibility = If(c == null);
            if (c == null) { item = null; asked++; showing++; return; }
            filling = true;
            version.ItemsSource = c.Versions.Select(i => i.Installed ? "Installed in SSP" : (i.Date.Year > 1997 ? i.Date.ToString("yyyy-MM-dd") + "   " : "") + Path.GetFileName(i.Path) + (i.Root != "" || i.Inner != "" ? " › " + (i.Inner + " " + i.Root.TrimEnd('/')).Trim() : "")).ToList();
            version.SelectedIndex = 0;
            filling = false;
            versions.Visibility = If(c.Versions.Count > 1);
            versionsTitle.Text = Text.Count(c.Versions.Count, "version");
            Starred();
            if (!working) Say("");
            Show(c.Versions[0]);
        }

        void Show(Item i)
        {
            item = i;
            bool ghost = i.Kind == "ghost";
            title.Text = i.Name;
            about.Text = string.Join("\n", new[] { ghost && i.Sakura != "" ? i.Sakura + (i.Kero != "" ? " & " + i.Kero : "") : "", i.Author != "" ? "by " + i.Author : "" }.Where(x => x != ""));
            about.Visibility = If(about.Text != "");
            facts.Text = Order.Facts(shown, i);
            place.Text = i.Path + (i.Inner != "" ? "\n› " + i.Inner : "") + (i.Root != "" ? "\n› " + i.Root : "");
            var warn = i.Careful ? "This is in a folder named Careful, so it can be looked at here but not opened."
                : i.Blocked != "" ? "This can't be installed. " + i.Blocked
                : i.Programs.Count > 0 && !i.Installed ? "There " + (i.Programs.Count == 1 ? "is a program" : "are " + i.Programs.Count + " programs") + " inside. The menu never runs " + (i.Programs.Count == 1 ? "it" : "them") + ", but the ghost might. You'll be asked before it's installed." : "";
            noticeText.Text = warn;
            notice.Visibility = If(warn != "");
            balloonPart.Visibility = If(ghost);
            if (ghost)
            {
                var name = i.Installed && ssp.OwnBalloon(i) != "" ? ssp.OwnBalloon(i) : i.BalloonTitle != "" ? i.BalloonTitle : i.BalloonName;
                balloonText.Text = i.Installed ? (ssp.OwnBalloon(i) != "" ? "Its own: " + name : i.BalloonName != "" ? "Asks for " + i.BalloonName + ", which isn't installed" : "None of its own. SSP uses the one you had last")
                    : i.Balloons.Count > 0 ? "Comes with its own" + (name != "" ? ": " + name : "") + (i.Balloons.Count > 1 ? ", and " + Text.Count(i.Balloons.Count - 1, "other") : "")
                    : i.BalloonName != "" ? "Asks for " + i.BalloonName + (Separate(i) != null ? ", which is in your folders and will be installed too" : ssp.OwnBalloon(i) != "" ? ", which is installed" : ", which wasn't found")
                    : "None of its own. SSP uses the one you had last";
            }
            balloonPicture.Source = null;
            balloonBox.Visibility = Visibility.Collapsed;
            ontoPart.Visibility = If(i.Free);
            if (i.Free) Wearers();

            var wear = new List<Wearable>();
            if (ghost)
            {
                if (i.Outfits.Count > 1) wear.AddRange(i.Outfits.Select(o => new Wearable { Name = o.Name, Folder = o.Folder, Tip = o.Name + "\nComes with this ghost" }));
                var packs = i.Accepts.Select(Text.Fold).Distinct().SelectMany(a => { List<Item> l; return shells.TryGetValue(a, out l) ? l : new List<Item>(); }).Distinct();
                wear.AddRange(packs.OrderBy(p => Text.Fold(p.Name), StringComparer.CurrentCulture).ThenByDescending(p => p.Date).Select(p => new Wearable { Name = p.Name, Pack = p, File = p.Thumb, Tip = p.Name + (p.Author != "" ? "\nby " + p.Author : "") + "\n" + Path.GetFileName(p.Path) }));
            }
            filling = true;
            outfits.ItemsSource = wear;
            outfits.SelectedIndex = -1;
            filling = false;
            outfitPart.Visibility = If(wear.Count > 0);
            Buttons();
            Draw(i, "", Pictured.Saved(i.Thumb), true, wear.Where(w => w.Pack == null).Take(40).ToList(), wear.Count);
        }

        /// <summary>Lists the installed ghosts. It starts at the last choice, or else the ghost on screen.</summary>
        void Wearers()
        {
            wearers = ghosts.SelectMany(c => c.Versions).Where(i => i.Installed).ToList();
            var now = wearer == "" ? ssp.Current : null;
            var at = now != null ? now.Path : wearer;
            filling = true;
            onto.ItemsSource = wearers.Select(i => i.Name + (i.Sakura != "" && i.Sakura != i.Name ? "  (" + i.Sakura + ")" : "")).ToList();
            onto.SelectedIndex = wearers.Count == 0 ? -1 : Math.Max(0, wearers.FindIndex(i => i.Path.TrimEnd('\\').Equals(at.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)));
            filling = false;
            onto.Visibility = If(wearers.Count > 0);
            ontoText.Text = wearers.Count == 0 ? "No ghost is installed in SSP yet. Install one from the Ghosts tab first."
                : "It doesn't say which ghost it's for, so you choose. It's added to that ghost's outfits, and the ones it has are kept. Some poses may be missing, because it wasn't drawn for that ghost.";
        }

        void Dress(Wearable w)
        {
            Buttons();
            if (item == null) return;
            if (w == null) Draw(item, "", Pictured.Saved(item.Thumb), false, null, 0);
            else if (w.Pack != null) Draw(w.Pack, "", w.Thumb ?? Pictured.Saved(w.Pack.Thumb), false, null, 0);
            else Draw(item, w.Folder, w.Thumb, false, null, 0);
        }

        void Buttons()
        {
            if (item == null) return;
            var w = outfits.SelectedItem as Wearable;
            bool ghost = item.Kind == "ghost", can = !working && ssp.Root != "" && !item.Careful && item.Blocked == "" && (w == null || w.Pack == null || !w.Pack.Careful && w.Pack.Blocked == "") && (!item.Free || onto.SelectedIndex >= 0);
            go.IsEnabled = beside.IsEnabled = can;
            go.Content = item.Free ? "Install and put it on this ghost"
                : !ghost ? (item.Installed ? "Use this balloon" : "Install and use this balloon")
                : w != null ? (item.Installed ? "Switch, in this outfit" : "Install and switch, in this outfit")
                : item.Installed ? "Switch to this ghost" : "Install and switch to this ghost";
            beside.Visibility = If(ghost && w == null);
        }

        /// <summary>
        /// Shows one item large. The small picture that was made earlier comes first, and a sharper one replaces it once it's drawn.
        /// all: it's the item in the details, so its balloon and own outfits are drawn as well.
        /// </summary>
        void Draw(Item i, string outfit, ImageSource small, bool all, List<Wearable> wear, int outfitCount)
        {
            int mine = ++asked, turn = all ? ++showing : showing;
            big.Source = small;
            bigNone.Text = "Loading…";
            bigNone.Visibility = If(small == null);
            var title = "Outfits  " + outfitCount;
            if (all) outfitTitle.Text = title + (wear.Count > 0 ? "   Loading…" : "");
            var at = all && i.Installed && i.Kind == "ghost" ? InstalledBalloon(i) : null;
            Func<bool> stop = () => all ? turn != showing : mine != asked;
            Action<Func<bool>, Action> tell = (still, what) => Window.Dispatcher.BeginInvoke((Action)(() => { if (still()) what(); }));
            Action job = () =>
            {
                if (stop()) return;         // something else was chosen while this waited
                bool drawn = false;
                Action<BitmapSource> done = p =>
                {
                    drawn = true;
                    tell(() => mine == asked, () =>
                    {
                        if (p != null) big.Source = p;
                        bigNone.Text = i.Kind == "ghost" && i.Outfits.Count == 0 ? "This ghost has no shell of its own, so SSP may not be able to show it" : "No preview: its pictures couldn't be drawn";
                        bigNone.Visibility = If(big.Source == null);
                    });
                };
                try
                {
                    using (var box = Finder.Open(i, Store.Work, stop))
                    {
                        var v = new View(box, i.Root);
                        if (mine == asked) done(Library.Preview(i, v, outfit, 700));
                        if (!all) return;
                        BitmapSource b = null;
                        if (at != null) using (var other = Box.Open(at, Store.Work, stop)) b = Balloon.Pair(new View(other, ""), Library.ThumbSize, false);
                        else if (i.Kind == "ghost" && i.BalloonAt != "") b = Balloon.Pair(v.In(i.BalloonAt), 700, false);
                        tell(() => turn == showing, () => { balloonPicture.Source = b; balloonBox.Visibility = If(b != null); });
                        foreach (var w in wear)
                        {
                            if (stop()) return;
                            var to = w;
                            var s = Library.Preview(i, v, w.Folder, 200);
                            if (s != null) tell(() => true, () => to.Thumb = s);
                        }
                    }
                }
                catch (Unusable) { }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                finally
                {
                    if (!drawn) done(null);
                    if (all) tell(() => turn == showing, () => outfitTitle.Text = title);
                }
            };
            lock (paintDoor) { paint.Enqueue(job); Monitor.Pulse(paintDoor); }
        }
        void Paint()
        {
            while (true)
            {
                Action a;
                lock (paintDoor) { while (paint.Count == 0) Monitor.Wait(paintDoor); a = paint.Dequeue(); }
                try { a(); }
                catch (Exception e) { Trace.WriteLine(e); }       // one picture that can't be drawn mustn't stop the others
            }
        }
        string InstalledBalloon(Item i)
        {
            var name = ssp.OwnBalloon(i);
            if (name == "") return null;
            var c = balloons.SelectMany(b => b.Versions).FirstOrDefault(b => b.Installed && b.Name == name);
            return c == null ? null : c.Path;
        }
        /// <summary>The balloon a ghost asks for, if it's in the user's folders as a package of its own.</summary>
        Item Separate(Item i) { return i.BalloonName == "" ? null : balloons.SelectMany(b => b.Versions).FirstOrDefault(b => !b.Installed && !b.Careful && b.Programs.Count == 0 && Text.Fold(b.Name) == Text.Fold(i.BalloonName)); }

        // ---- opening ----

        public void Say(string s, bool bad = true)
        {
            doing.Text = s;
            doing.Visibility = If(s != "");
            doing.SetResourceReference(TextBlock.ForegroundProperty, bad ? "Red" : "Soft");
        }

        void Go(bool besides)
        {
            var i = item;
            var w = outfits.SelectedItem as Wearable;
            if (i == null || working) return;
            var pack = w == null ? null : w.Pack;
            if (i.Free && onto.SelectedIndex < 0) return;
            var on = i.Free ? wearers[onto.SelectedIndex] : null;
            foreach (var x in new[] { i, pack }) if (x != null && !x.Installed && !Agreed(x)) return;
            bool ownBalloon = settings.OwnBalloon;
            var spare = balloons.SelectMany(b => b.Versions).ToList();
            var with = ssp;
            Action<string> say = s => Window.Dispatcher.BeginInvoke((Action)(() => Say(s, false)));
            working = true;
            Buttons();
            var t = new Thread(() =>
            {
                string wrong = "";
                try
                {
                    if (i.Kind == "balloon") with.Balloon(i, say);
                    else if (on != null) with.PutOn(on, i, ownBalloon, spare, say);
                    else if (w != null) with.Wear(i, w.Folder, pack, ownBalloon, spare, say);
                    else with.Load(i, besides, ownBalloon, spare, say);
                }
                catch (Unusable e) { wrong = e.Message; }
                catch (Exception e) { wrong = "Something went wrong: " + e.Message; }
                Window.Dispatcher.BeginInvoke((Action)(() =>
                {
                    working = false;
                    if (wrong == "") Opened(i, on);
                    Say(wrong != "" ? wrong : on != null ? on.Name + " is wearing " + i.Name + "." : i.Name + (i.Kind == "balloon" ? " is in use." : " is on screen."), wrong != "");
                    Buttons();
                    Rescan();
                }));
            }) { IsBackground = true, Name = "open" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        /// <summary>Asks about anything the user should know before a package is installed.</summary>
        bool Agreed(Item i)
        {
            if (i.Programs.Count > 0 && !Ask(Window, "Install " + Text.Cut(i.Name, 60) + "?",
                "It contains " + Text.Count(i.Programs.Count, "file") + " that can run as a program. Many old ghosts have harmless ones, but once it's open a ghost can run them. Only go on if you trust it.",
                i.Programs, "Install", "Cancel")) return false;
            if (i.Kind == "shell") return true;
            var there = ssp.Occupant(i);
            if (there != null)
            {
                bool same = Text.Fold(there) == Text.Fold(i.Name);
                if (!Ask(Window, same ? "Replace the installed version?" : "Overwrite another " + i.Kind + "?",
                    same ? i.Name + " is already installed. This version would go over it, and what the ghost remembers may be lost."
                         : "This installs to the folder “" + i.Into + "”, which already holds " + (there == "" ? "something else" : there) + ". Installing would overwrite it.",
                    null, same ? "Replace" : "Overwrite", "Cancel")) return false;
            }
            foreach (var b in i.Balloons)
            {
                var at = ssp.Occupant(new Item { Kind = "balloon", Folder = b });
                if (at != null && i.Balloons[0] == b && i.BalloonTitle != "" && Text.Fold(at) != Text.Fold(i.BalloonTitle)
                    && !Ask(Window, "Overwrite another balloon?", "Its balloon, " + i.BalloonTitle + ", installs to the folder “" + b + "”, which already holds " + (at == "" ? "another balloon" : at) + ".", null, "Overwrite", "Cancel")) return false;
            }
            return true;
        }

        // ---- dialogs ----

        static IEnumerable<string> Dropped(DragEventArgs e) { return ((e.Data.GetData(DataFormats.FileDrop) as string[]) ?? new string[0]).Where(Directory.Exists); }
        void AddFolder(Window over)
        {
            using (var d = new Forms.FolderBrowserDialog { Description = "Choose a folder with ghosts or balloons. Subfolders are included.", ShowNewFolderButton = false })
                if (d.ShowDialog(new Owner(over)) == Forms.DialogResult.OK) Add(new[] { d.SelectedPath });
        }
        sealed class Owner : Forms.IWin32Window { readonly IntPtr h; public Owner(Window w) { h = new System.Windows.Interop.WindowInteropHelper(w).Handle; } public IntPtr Handle { get { return h; } } }
        void Add(IEnumerable<string> folders)
        {
            foreach (var f in folders) if (!settings.Folders.Contains(f, StringComparer.OrdinalIgnoreCase)) settings.Folders.Add(f);
            Save();
            Rescan();
        }

        static Window Dialog(Window over, string title, double width)
        {
            var w = new Window { Title = title, Owner = over, Width = width, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false };
            Theme.Set(w);
            w.PreviewKeyDown += (o, e) => { if (e.Key == Key.Escape) w.Close(); };
            return w;
        }
        static TextBlock Words(string s, string color = "Text", double size = 13) { var t = new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap, FontSize = size }; t.SetResourceReference(TextBlock.ForegroundProperty, color); return t; }
        static Button Press(string s, Action a, bool main = false)
        {
            var b = new Button { Content = s, MinWidth = 92, Margin = new Thickness(8, 0, 0, 0) };
            if (main) b.SetResourceReference(FrameworkElement.StyleProperty, "Main");
            b.Click += (o, e) => a();
            return b;
        }

        public static Window Question(Window over, string title, string text, IEnumerable<string> list, string yes, string no, Action<bool> answer)
        {
            var w = Dialog(over, "Ghost Library", 460);
            var all = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };
            var head = Words(title, "Text", 17);
            head.FontWeight = FontWeights.SemiBold;
            all.Children.Add(head);
            var body = Words(text);
            body.Margin = new Thickness(0, 8, 0, 0);
            all.Children.Add(body);
            if (list != null)
            {
                var box = new TextBox { Text = string.Join("\n", list), IsReadOnly = true, MaxHeight = 150, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 12, 0, 0) };
                box.SetResourceReference(Control.FontFamilyProperty, "Code");
                all.Children.Add(box);
            }
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            row.Children.Add(Press(yes, () => { answer(true); w.Close(); }, true));
            var cancel = Press(no, w.Close);
            cancel.IsCancel = cancel.IsDefault = true;      // Enter must not agree by accident
            row.Children.Add(cancel);
            all.Children.Add(row);
            w.Content = all;
            w.Loaded += (o, e) => cancel.Focus();
            return w;
        }
        static bool Ask(Window over, string title, string text, IEnumerable<string> list, string yes, string no)
        {
            bool ok = false;
            Question(over, title, text, list, yes, no, a => ok = a).ShowDialog();
            return ok;
        }

        public Window Folders()
        {
            var w = Dialog(Window, "Folders", 560);
            var all = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };
            Action fill = null;
            fill = () =>
            {
                all.Children.Clear();
                Action<string, string> head = (a, b) =>
                {
                    var t = Words(a, "Text", 15); t.FontWeight = FontWeights.SemiBold;
                    if (all.Children.Count > 0) t.Margin = new Thickness(0, 20, 0, 0);
                    all.Children.Add(t);
                    var x = Words(b, "Soft"); x.Margin = new Thickness(0, 3, 0, 6);
                    all.Children.Add(x);
                };
                Func<string, Button, UIElement> row = (path, b) =>
                {
                    var d = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
                    if (b != null) { DockPanel.SetDock(b, Dock.Right); d.Children.Add(b); }
                    var t = Words(path); t.VerticalAlignment = VerticalAlignment.Center;
                    if (!Directory.Exists(path)) { t.Text += "  (not there now)"; t.SetResourceReference(TextBlock.ForegroundProperty, "Red"); }
                    d.Children.Add(t);
                    return d;
                };
                head("Your folders", "Subfolders are included. Nothing in them is ever changed: SSP installs from a copy.");
                if (settings.Folders.Count == 0) all.Children.Add(Words("None added yet. You can also drop a folder on the window.", "Faint"));
                foreach (var f in settings.Folders.ToArray())
                {
                    var path = f;
                    all.Children.Add(row(path, Press("Remove", () => { settings.Folders.Remove(path); Save(); Rescan(); fill(); })));
                }
                var add = Press("Add a folder…", () => { AddFolder(w); fill(); }, true);
                add.HorizontalAlignment = HorizontalAlignment.Left; add.Margin = new Thickness(0, 12, 0, 0);
                all.Children.Add(add);
                head("SSP", ssp.Root == "" ? "Choose the folder that has ssp.exe in it." : "Ghosts and balloons installed here are always shown.");
                bool inside = ssp.Root != "" && ssp.PluginFolder.StartsWith(ssp.Root + "\\", StringComparison.OrdinalIgnoreCase);
                var change = inside ? null : Press(ssp.Root == "" ? "Choose…" : "Change…", () =>
                {
                    using (var d = new Forms.FolderBrowserDialog { Description = "Choose the folder that has ssp.exe in it.", ShowNewFolderButton = false })
                    {
                        if (d.ShowDialog(new Owner(w)) != Forms.DialogResult.OK) return;
                        if (!Ssp.Is(d.SelectedPath)) { Ask(w, "SSP isn't in that folder", "There's no ssp.exe in " + d.SelectedPath + ".", null, "OK", "Close"); return; }
                        settings.Ssp = d.SelectedPath; Save(); Rescan(); fill();
                    }
                });
                if (ssp.Root != "") all.Children.Add(row(ssp.Root, change)); else if (change != null) { change.HorizontalAlignment = HorizontalAlignment.Left; change.Margin = new Thickness(0, 4, 0, 0); all.Children.Add(change); }
                var close = Press("Close", w.Close); close.HorizontalAlignment = HorizontalAlignment.Right; close.Margin = new Thickness(0, 18, 0, 0); close.IsCancel = true;
                all.Children.Add(close);
            };
            fill();
            w.Content = new ScrollViewer { Content = all, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 620 };
            return w;
        }
        void ShowFolders() { Folders().ShowDialog(); }

        public Window HiddenList()
        {
            var w = Dialog(Window, "Packages that aren't shown", 760);
            w.ResizeMode = ResizeMode.CanResize; w.SizeToContent = SizeToContent.Manual; w.Height = 560;
            var known = new HashSet<string>(ghosts.SelectMany(c => c.Versions).SelectMany(i => i.Accepts).Select(Text.Fold));
            var why = library.Skips.Select(s => new { s.Why, s.Path })
                .Concat(shells.Where(x => !known.Contains(x.Key)).SelectMany(x => x.Value).Select(i => new { Why = "Outfits whose ghost isn't in your folders", Path = i.Path + "   (for " + i.Accepts[0] + ")" }));
            var text = string.Join("\n\n", why.GroupBy(x => x.Why).OrderByDescending(g => g.Count()).Select(g => g.Key + "  (" + g.Count() + ")\n" + string.Join("\n", g.Select(x => "    " + x.Path).OrderBy(x => x, StringComparer.CurrentCulture))));
            var box = new TextBox { Text = text, IsReadOnly = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16) };
            w.Content = box;
            return w;
        }
        void ShowHidden() { HiddenList().ShowDialog(); }
    }
}
