// Working out what a package really holds. Its name and folder aren't trusted: the kind comes from install.txt
// and has to match the files that are actually there.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace GhostLibrary
{
    /// <summary>A shell that comes with a ghost.</summary>
    public class Outfit { public string Name { get; set; } public string Folder { get; set; } }

    /// <summary>One ghost, balloon or shell that was found. This is what the index file keeps.</summary>
    public class Item
    {
        public string Kind { get; set; }            // ghost, balloon, shell
        public string Name { get; set; }
        public string Sakura { get; set; }
        public string Kero { get; set; }
        public string Author { get; set; }
        public string Folder { get; set; }          // the folder its author chose, or the one it's in
        public string Path { get; set; }            // the file or folder on disk
        public string Inner { get; set; }           // the package inside that file, or ""
        public string Root { get; set; }            // where in the package it starts
        public List<string> Accepts { get; set; }   // ghosts: names it answers to. Shells: the ghost they're for, if they name one
        public List<string> Programs { get; set; }  // programs and scripts inside
        public List<Outfit> Outfits { get; set; }
        public List<string> Balloons { get; set; }  // folders of the balloons that come with it; the first is its own
        public List<string> Promised { get; set; }  // balloon folders it installs, whether or not they're in the package
        public string BalloonAt { get; set; }       // where in the package that first balloon is
        public string BalloonTitle { get; set; }    // that balloon's own name
        public string BalloonName { get; set; }     // the balloon it asks for by name
        public string BalloonFolder { get; set; }   // the balloon it asks for by folder
        public string Blocked { get; set; }         // why it can't be installed, or ""
        public string Thumb { get; set; }
        public bool AsIs { get; set; }              // SSP can take the file without repacking
        public bool Installed { get; set; }
        public bool Careful { get; set; }
        public DateTime Date { get; set; }          // when it was made: the newest file its author packed
        public DateTime Added { get; set; }         // when its file or folder appeared on this computer
        public DateTime Used { get; set; }          // installed ghosts: when SSP last closed it
        public long Size { get; set; }              // unpacked
        public int Poses { get; set; }              // surfaces in its usual shell
        public long Script { get; set; }            // size of its dictionaries, a rough guide to how much it says
        public Item()
        {
            Kind = Name = Sakura = Kero = Author = Folder = Path = Inner = Root = BalloonAt = BalloonTitle = BalloonName = BalloonFolder = Blocked = Thumb = "";
            Accepts = new List<string>(); Programs = new List<string>(); Outfits = new List<Outfit>(); Balloons = new List<string>(); Promised = new List<string>();
        }
        /// <summary>A shell that names no ghost, so it can go on any of them.</summary>
        public bool Free { get { return Kind == "shell" && Accepts.Count == 0; } }
        /// <summary>The folder it installs to. Only a ghost's own DLLs have trouble with names, so only ghosts get another.</summary>
        public string Into { get { return Kind == "ghost" && !Installed ? Plain.For(Folder) : Folder; } }
        public bool OwnBalloon { get { return Balloons.Count > 0 || BalloonName != "" || BalloonFolder != ""; } }
    }

    /// <summary>A package, or part of one, that isn't shown.</summary>
    public class Skip { public string Path { get; set; } public string Why { get; set; } }

    static class Finder
    {
        static readonly Regex program = new Regex(@"\.(exe|com|scr|bat|cmd|pif|vbs|vbe|js|jse|wsf|ps1|msi|reg|lnk)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex balloonPicture = new Regex(@"^balloon[sk][0-9]+\.(png|bmp|gif|jpg)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex surface = new Regex(@"^surface[^/]*\.(png|bmp|gif|jpg|dgp|ddp|txt)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex bundled = new Regex(@"^balloon([0-9]*)\.directory$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Opens the box an item came from.</summary>
        public static Box Open(Item i, string work, Func<bool> stop = null)
        {
            var box = Box.Open(i.Path, work, stop);
            if (i.Inner == "") return box;
            using (box) return Box.Open(box.Read(i.Inner), work, stop);
        }

        /// <summary>Finds everything in a file or folder. found gets each item while its box is open, so previews can be made.</summary>
        public static void Look(string path, string work, Action<Item, View> found, Action<string> skipped)
        {
            using (var box = Box.Glance(path, work)) Look(box, path, "", work, found, skipped);
        }

        static string Parent(string n) { int i = n.LastIndexOf('/'); return i < 0 ? "" : n.Substring(0, i + 1); }

        static void Look(Box box, string path, string inner, string work, Action<Item, View> found, Action<string> skipped)
        {
            var names = box.Names.Where(n => !n.StartsWith("__MACOSX/", StringComparison.Ordinal)).ToList();      // copies that Macs add
            var installs = new HashSet<string>(names.Where(n => Path_(n) == "install.txt").Select(Parent), StringComparer.OrdinalIgnoreCase);
            var roots = new HashSet<string>(installs, StringComparer.OrdinalIgnoreCase);
            foreach (var n in names)
            {
                var low = n.ToLowerInvariant();
                int g = low.StartsWith("ghost/master/", StringComparison.Ordinal) ? 0 : low.IndexOf("/ghost/master/", StringComparison.Ordinal) + 1;
                if (g > 0 || low.StartsWith("ghost/master/", StringComparison.Ordinal)) roots.Add(n.Substring(0, g));
                else if (balloonPicture.IsMatch(Path_(n)) && box.Has(Parent(n) + "descript.txt")) roots.Add(Parent(n));
            }
            // A package may hold several things side by side, but what's inside one of them belongs to it
            var kept = new List<string>();
            var kinds = new Dictionary<string, Dictionary<string, string>>();
            foreach (var r in roots.OrderBy(r => r.Count(c => c == '/')).ThenBy(r => r, StringComparer.Ordinal))
            {
                if (kept.Any(k => r.StartsWith(k, StringComparison.OrdinalIgnoreCase))) continue;
                var install = installs.Contains(r) ? Text.Pairs(box.Read(r + "install.txt")) : new Dictionary<string, string>();
                if (install.Get("type").ToLowerInvariant() == "package") continue;      // only a wrapper around others
                kept.Add(r);
                kinds[r] = install;
            }
            foreach (var r in kept)
            {
                var view = new View(box, r);
                string why;
                var item = Describe(view, kinds[r], out why);
                if (item == null) { skipped(why); continue; }
                item.Path = path;
                if (item.Name == "") item.Name = System.IO.Path.GetFileNameWithoutExtension(path);      // a blank template, for example
                item.Inner = inner;
                item.Root = r;
                item.AsIs = box.IsZip && inner == "" && r == "" && kinds[r].Get("type") != "" && kinds[r].Get("directory") != "" && kinds[r].Get("name") != "";
                if (!box.Safe) item.Blocked = "Its files have unsafe names that point outside its own folder.";
                if (box.Damaged) item.Blocked = "Its archive is damaged or incomplete.";
                found(item, view);
            }
            if (kept.Count > 0) return;
            var packs = names.Where(n => Regex.IsMatch(n, @"\.(nar|zip|lzh|rar|7z)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).Take(200).ToList();
            if (inner == "" && packs.Count > 0)
            {
                foreach (var p in packs)
                {
                    try { using (var b = Box.Open(box.Read(p), work)) Look(b, path, p, work, found, skipped); }
                    catch (Unusable e) { skipped(e.Message); }
                }
                return;
            }
            if (box.Damaged) skipped("The archive is damaged or incomplete");
            else if (names.Any(n => surface.IsMatch(Path_(n)))) skipped("Pictures for a shell, without the install.txt that says which ghost it's for");
            else skipped("No ghost, balloon or shell inside");
        }
        static string Path_(string n) { return n.Substring(n.LastIndexOf('/') + 1).ToLowerInvariant(); }

        /// <summary>A plain folder name, or "" if it's anything else.</summary>
        public static string FolderName(string s)
        {
            s = s.Trim().TrimEnd('/', '\\');
            return s == "" || s == "." || s == ".." || s.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 ? "" : s;
        }

        static Item Describe(View v, Dictionary<string, string> install, out string why)
        {
            why = "";
            var type = install.Get("type").ToLowerInvariant();
            bool ghost = v.HasFolder("ghost/master"), balloon = v.Names.Any(n => balloonPicture.IsMatch(n)), shell = v.Names.Any(n => surface.IsMatch(n));
            if (type == "")
            {
                type = ghost ? "ghost" : balloon ? "balloon" : "";
                if (type == "") { why = "Its install.txt doesn't say what it is"; return null; }
            }
            if (type == "ghost" && !ghost) { why = "Only part of a ghost, such as an update, or a ghost in a format older than SSP"; return null; }
            if (type == "balloon" && !balloon) { why = "Says it's a balloon, but has no balloon pictures"; return null; }
            if (type == "shell" && !shell) { why = "Says it's a shell, but has no surfaces"; return null; }
            if (type != "ghost" && type != "balloon" && type != "shell") { why = "Not a ghost, balloon or shell, but: " + Text.Cut(type, 40); return null; }

            var i = new Item { Kind = type };
            var d = v.Pairs(type == "ghost" ? "ghost/master/descript.txt" : "descript.txt");
            i.Name = d.Get("name");
            if (i.Name == "") i.Name = install.Get("name");
            i.Author = d.Get("craftmanw", "craftman");
            i.Folder = FolderName(install.Get("directory"));
            i.Programs = v.Names.Where(n => program.IsMatch(n)).Take(50).ToList();
            if (type == "shell")
            {
                var accept = install.Get("accept");
                if (accept != "") i.Accepts.Add(accept);
                if (d.Get("name") == "" && install.Get("name") != "") i.Name = install.Get("name");
                if (i.Free && i.Name.ToLowerInvariant() == "master") i.Name = install.Get("name").ToLowerInvariant() != "master" && install.Get("name") != "" ? install.Get("name") : i.Folder;      // "master" says nothing about it
            }
            if (type == "ghost")
            {
                i.Sakura = d.Get("sakura.name", "char0.name");
                i.Kero = d.Get("kero.name", "char1.name");
                if (i.Name == "") i.Name = i.Sakura;
                i.Accepts = new[] { i.Sakura, i.Name, install.Get("name") }.Concat(d.Get("install.accept").Split(',')).Select(Text.Clean).Where(s => s != "").Distinct().ToList();
                foreach (var s in v.Folders("shell").OrderBy(s => s.ToLowerInvariant() == "master" ? 0 : 1).ThenBy(s => s, StringComparer.OrdinalIgnoreCase))
                {
                    var sd = v.Pairs("shell/" + s + "/descript.txt");
                    if (!v.In("shell/" + s).Names.Any(n => surface.IsMatch(n))) continue;
                    i.Outfits.Add(new Outfit { Folder = s, Name = sd.Get("name") != "" ? sd.Get("name") : s });
                }
                Balloon(i, v, d, install);
            }
            if (i.Name == "") i.Name = i.Folder != "" ? i.Folder : v.Root.TrimEnd('/').Split('/').Last();
            if (i.Folder == "")
            {
                // Without an install.txt, the folder it was in is the best name there is
                i.Folder = FolderName(v.Root.TrimEnd('/').Split('/').Last());
                if (i.Folder == "" || i.Folder.ToLowerInvariant() == type) i.Folder = FolderName(Regex.Replace(i.Name, "[\\\\/:*?\"<>|,]", "_"));
            }
            return i;
        }

        /// <summary>Finds the ghost's own balloon: the one it asks for, or else the first one that comes with it.</summary>
        static void Balloon(Item i, View v, Dictionary<string, string> d, Dictionary<string, string> install)
        {
            foreach (var key in install.Keys.Where(k => bundled.IsMatch(k)).OrderBy(k => { var n = bundled.Match(k).Groups[1].Value; int x; return n == "" ? -1 : int.TryParse(n, out x) ? x : int.MaxValue; }))
            {
                var to = FolderName(install[key]);
                if (to == "") continue;
                i.Promised.Add(to);
                var from = install.Get(key.Substring(0, key.Length - "directory".Length) + "source.directory").Replace('\\', '/').Trim('/');
                if (from == "") from = to;
                if (!v.HasFolder(from)) continue;               // promised, but not in the package
                i.Balloons.Add(to);
                if (i.BalloonAt == "") { i.BalloonAt = from; i.BalloonTitle = v.Pairs(from + "/descript.txt").Get("name"); }
            }
            var shell = v.Pairs("shell/master/descript.txt");
            i.BalloonName = shell.Get("balloon");
            if (i.BalloonName == "") i.BalloonName = d.Get("balloon");
            var at = shell.Get("default.balloon.path");
            if (at == "") at = d.Get("default.balloon.path");
            if (i.BalloonName == "" && at == "") { i.BalloonName = d.Get("recommended.balloon"); at = d.Get("recommended.balloon.path"); }
            i.BalloonFolder = FolderName(at.Replace('\\', '/').TrimEnd('/').Split('/').Last());
        }
    }
}
