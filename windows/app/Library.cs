// Everything the menu can show: what's installed in SSP and what's in the folders the user added.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Media.Imaging;

namespace GhostLibrary
{
    /// <summary>How one tab is sorted.</summary>
    public class Sorting { public string By { get; set; } public bool Back { get; set; } public Sorting() { By = "name"; } }

    public class Settings
    {
        public List<string> Folders { get; set; }
        public bool OwnBalloon { get; set; }
        public string Ssp { get; set; }
        public Dictionary<string, Sorting> Sort { get; set; }      // for each tab
        public Settings() { Sort = new Dictionary<string, Sorting>(); Folders = new List<string>(); OwnBalloon = true; Ssp = ""; }
    }

    /// <summary>What was found in one file, kept so it's only opened again if it changes.</summary>
    public class Entry
    {
        public long Size { get; set; }
        public long Ticks { get; set; }
        public List<Item> Items { get; set; }
        public List<Skip> Skips { get; set; }
        public Entry() { Items = new List<Item>(); Skips = new List<Skip>(); }
    }
    public class Index { public int Version { get; set; } public Dictionary<string, Entry> Files { get; set; } }

    /// <summary>The menu's own files, in the user's local app data.</summary>
    static class Store
    {
        public static string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GhostLibrary");
        public static string Thumbs { get { return Path.Combine(Home, "previews"); } }
        public static string Work { get { return Path.Combine(Home, "work"); } }
        static JavaScriptSerializer Json { get { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; } }

        public static T Load<T>(string name) where T : class, new()
        {
            try { return Json.Deserialize<T>(File.ReadAllText(Path.Combine(Home, name))) ?? new T(); }
            catch (Exception e) { if (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is InvalidOperationException) return new T(); throw; }
        }
        public static bool Save(string name, object what)
        {
            var path = Path.Combine(Home, name);
            try
            {
                Directory.CreateDirectory(Home);
                File.WriteAllText(path + ".part", Json.Serialize(what), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(path + ".part", path, null); else File.Move(path + ".part", path);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }

    class Library
    {
        const int IndexVersion = 3;
        public const int ThumbSize = 320;
        readonly object door = new object();
        readonly Dictionary<string, Entry> index;           // what earlier scans found
        Dictionary<string, Entry> shown = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        List<Skip> trouble = new List<Skip>();
        int scan;
        public int Total, Done;
        public bool Busy;
        /// <summary>Raised on a background thread whenever there's something new to show.</summary>
        public event Action Changed = () => { };

        public Library()
        {
            var i = Store.Load<Index>("index.json");
            index = new Dictionary<string, Entry>(i.Version == IndexVersion && i.Files != null ? i.Files : new Dictionary<string, Entry>(), StringComparer.OrdinalIgnoreCase);
        }

        public List<Item> Items { get { lock (door) return shown.Values.SelectMany(e => e.Items).ToList(); } }
        public List<Skip> Skips { get { lock (door) return trouble.Concat(shown.Values.SelectMany(e => e.Skips)).ToList(); } }

        class Job { public string Path; public bool Folder, Installed; public long Size, Ticks; }

        /// <summary>Looks through SSP's folders and the added ones. A new call replaces one that's still running.</summary>
        public void Scan(IEnumerable<string> ghosts, IEnumerable<string> balloons, IEnumerable<string> added)
        {
            int mine = Interlocked.Increment(ref scan);
            Busy = true;
            Done = Total = 0;
            string[] g = ghosts.ToArray(), b = balloons.ToArray(), a = added.ToArray();
            new Thread(() => Run(mine, g, b, a)) { IsBackground = true, Name = "scan" }.Start();
        }
        public void Stop() { Interlocked.Increment(ref scan); }

        void Run(int mine, string[] ghosts, string[] balloons, string[] added)
        {
            var jobs = new List<Job>();
            var bad = new List<Skip>();
            foreach (var f in ghosts.Concat(balloons)) foreach (var d in Folders(f)) jobs.Add(new Job { Path = d, Folder = true, Installed = true });
            var own = ghosts.Concat(balloons).Select(Same).ToArray();
            foreach (var f in added)
            {
                if (Directory.Exists(f)) Walk(f, own, jobs, bad, 0);
                else bad.Add(new Skip { Path = f, Why = "This folder isn't there now" });
            }
            jobs = jobs.GroupBy(j => j.Path, StringComparer.OrdinalIgnoreCase).Select(x => x.First()).ToList();
            var there = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            var todo = new Queue<Job>();
            lock (door)
            {
                if (mine != scan) return;
                foreach (var j in jobs)
                {
                    Entry e;
                    if (!j.Folder && index.TryGetValue(j.Path, out e) && e.Size == j.Size && e.Ticks == j.Ticks) { there[j.Path] = e; continue; }
                    if (shown.TryGetValue(j.Path, out e)) there[j.Path] = e;        // until it has been looked at again
                    todo.Enqueue(j);
                }
                shown = there;
                trouble = bad;
                Total = jobs.Count;
                Done = jobs.Count - todo.Count;
            }
            Changed();
            Directory.CreateDirectory(Store.Thumbs);
            Directory.CreateDirectory(Store.Work);
            var threads = Enumerable.Range(0, Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2))).Select(n =>
            {
                var t = new Thread(() => Work(mine, todo)) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "look " + n };
                t.SetApartmentState(ApartmentState.STA);        // drawing text needs it
                t.Start();
                return t;
            }).ToList();
            foreach (var t in threads) t.Join();
            lock (door)
            {
                if (mine != scan) return;
                Busy = false;
                // Forget files that are gone, but not those on a drive that's only unplugged
                foreach (var k in index.Keys.Where(k => !shown.ContainsKey(k) && !added.Any(f => !Directory.Exists(f) && Under(k, f))).ToList()) index.Remove(k);
                foreach (var s in shown) if (s.Value.Size >= 0) index[s.Key] = s.Value;
                Store.Save("index.json", new Index { Version = IndexVersion, Files = index });
                var used = new HashSet<string>(index.Values.Concat(shown.Values).SelectMany(e => e.Items).Select(i => i.Thumb), StringComparer.OrdinalIgnoreCase);
                foreach (var f in Directory.EnumerateFiles(Store.Thumbs, "*.png").Where(f => !used.Contains(Path.GetFileName(f))).ToList())
                    try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            Changed();
        }

        static string Same(string p) { return p.TrimEnd('\\', '/').ToLowerInvariant(); }
        static bool Under(string p, string folder) { return (Same(p) + "\\").StartsWith(Same(folder) + "\\", StringComparison.Ordinal); }
        static IEnumerable<string> Folders(string f)
        {
            try { return Directory.Exists(f) ? Directory.GetDirectories(f) : new string[0]; }
            catch (IOException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
        }

        /// <summary>Lists the packages under an added folder. An unpacked ghost or balloon counts as one package.</summary>
        static void Walk(string folder, string[] own, List<Job> jobs, List<Skip> bad, int deep)
        {
            if (deep > 30 || own.Contains(Same(folder))) return;            // SSP's own folders are already covered
            try
            {
                var d = new DirectoryInfo(folder);
                var files = d.GetFiles();
                if (files.Any(f => f.Name.ToLowerInvariant() == "install.txt") || Directory.Exists(Path.Combine(folder, "ghost", "master"))
                    || files.Any(f => f.Name.ToLowerInvariant() == "balloons0.png"))
                { jobs.Add(new Job { Path = folder, Folder = true }); return; }
                foreach (var f in files)
                    if (Box.Endings.Contains(f.Extension.ToLowerInvariant())) jobs.Add(new Job { Path = f.FullName, Size = f.Length, Ticks = f.LastWriteTimeUtc.Ticks });
                foreach (var s in d.GetDirectories()) if ((s.Attributes & FileAttributes.ReparsePoint) == 0) Walk(s.FullName, own, jobs, bad, deep + 1);
            }
            catch (IOException e) { bad.Add(new Skip { Path = folder, Why = "Couldn't be opened: " + e.Message }); }
            catch (UnauthorizedAccessException) { bad.Add(new Skip { Path = folder, Why = "Windows doesn't allow opening this folder" }); }
        }

        void Work(int mine, Queue<Job> todo)
        {
            while (true)
            {
                Job j;
                lock (door) { if (mine != scan || todo.Count == 0) return; j = todo.Dequeue(); }
                var e = LookAt(j);
                lock (door)
                {
                    if (mine != scan) return;
                    shown[j.Path] = e;
                    if (e.Size >= 0) index[j.Path] = e;     // kept even if the scan is stopped half way
                    Done++;
                    if (Done % 400 == 0) Store.Save("index.json", new Index { Version = IndexVersion, Files = index });
                }
                Changed();
            }
        }

        static Entry LookAt(Job j)
        {
            var e = new Entry { Size = j.Folder ? -1 : j.Size, Ticks = j.Ticks };
            Action<string> skip = why => e.Skips.Add(new Skip { Path = j.Path, Why = why });
            try
            {
                Finder.Look(j.Path, Store.Work, (i, v) =>
                {
                    i.Installed = j.Installed;
                    Measure.Fill(i, v, j.Folder);
                    i.Added = j.Folder ? Directory.GetCreationTimeUtc(j.Path) : File.GetCreationTimeUtc(j.Path);
                    if (j.Installed && i.Kind == "ghost")
                    {
                        var saved = Path.Combine(j.Path, "ghost", "master", "profile", "ghost.dat");       // SSP writes it when the ghost closes
                        if (File.Exists(saved)) i.Used = File.GetLastWriteTimeUtc(saved);
                    }
                    if (j.Installed) i.Folder = Path.GetFileName(j.Path);
                    i.Careful = !j.Installed && j.Path.Split('\\').Any(p => p.Equals("Careful", StringComparison.OrdinalIgnoreCase));
                    i.Thumb = Name(j.Path + "|" + i.Inner + "|" + i.Root + "|" + j.Size + "|" + (j.Folder ? v.Box.Newest.Ticks : j.Ticks)) + ".png";
                    var file = Path.Combine(Store.Thumbs, i.Thumb);
                    if (!File.Exists(file) && !Save(Preview(i, v, "", ThumbSize), file)) i.Thumb = "";
                    e.Items.Add(i);
                }, skip);
            }
            catch (Unusable x) { skip(x.Message); }
            catch (IOException x) { e.Size = -1; skip("Couldn't be read: " + x.Message); }      // -1: try again next time
            catch (UnauthorizedAccessException) { e.Size = -1; skip("Windows doesn't allow reading it"); }
            catch (InvalidDataException) { skip("The archive is damaged"); }
            catch (Exception x) { skip("Couldn't be read (" + x.GetType().Name + ")"); }        // one odd file must never stop the rest
            if (j.Installed) e.Skips.Clear();       // SSP's own folders may hold other things, and that's fine
            return e;
        }
        static string Name(string s) { using (var h = SHA1.Create()) return string.Concat(h.ComputeHash(Encoding.UTF8.GetBytes(s)).Take(12).Select(b => b.ToString("x2"))); }

        static bool Save(BitmapSource b, string file)
        {
            if (b == null) return false;
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(b));
            using (var f = File.Create(file)) png.Save(f);
            return true;
        }

        /// <summary>A picture of the item. outfit: which of a ghost's own shells, or "" for the usual one.</summary>
        public static BitmapSource Preview(Item i, View v, string outfit, int most)
        {
            if (i.Kind == "balloon") return Balloon.Pair(v, most, most > ThumbSize);
            var at = v;
            if (i.Kind == "ghost")
            {
                if (outfit == "")
                {
                    var usual = v.Pairs("ghost/master/descript.txt").Get("seriko.defaultsurfacedirectoryname");
                    outfit = usual != "" && i.Outfits.Any(o => o.Folder.Equals(usual, StringComparison.OrdinalIgnoreCase)) ? usual : i.Outfits.Count > 0 ? i.Outfits[0].Folder : "master";
                }
                at = v.In("shell/" + outfit);
            }
            var b = Pic.Stand(new Shell(at).Characters(), most);
            if (b != null) return b;
            foreach (var n in new[] { "thumbnail.png", "thumbnail.pnr" })
            {
                var p = Pic.Load(at.Read(n) ?? v.Read(n), null, false);
                if (p != null) return Pic.Stand(new[] { p.Trim() }, most);
            }
            return null;
        }
        /// <summary>The same, straight from the file, for showing one item large. Null if it can't be drawn.</summary>
        public static BitmapSource Preview(Item i, string outfit, int most, out BitmapSource balloon)
        {
            balloon = null;
            try
            {
                using (var box = Finder.Open(i, Store.Work))
                {
                    var v = new View(box, i.Root);
                    if (i.Kind == "ghost" && i.BalloonAt != "") balloon = Balloon.Pair(v.In(i.BalloonAt), most, false);
                    return Preview(i, v, outfit, most);
                }
            }
            catch (Unusable) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
    }
}
