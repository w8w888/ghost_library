// Opening packages, whatever they're called: zip (.nar and .zip), lzh, rar, 7z, cab, self-unpacking programs and plain folders.
// The kind is taken from the first bytes, not the name. Nothing found inside is ever run.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace GhostLibrary
{
    /// <summary>Why a file can't be used, in words for the user.</summary>
    class Unusable : Exception { public Unusable(string why) : base(why) { } }

    /// <summary>The files in a package, by their path inside it, with forward slashes. Case doesn't matter.</summary>
    abstract class Box : IDisposable
    {
        public const long LargestFile = 64L << 20, LargestBox = 2L << 30;
        public const int MostFiles = 60000;
        public static readonly string[] Endings = { ".nar", ".zip", ".lzh", ".lha", ".rar", ".7z", ".cab", ".exe" };
        public abstract IEnumerable<string> Names { get; }
        public abstract bool Has(string name);
        /// <summary>The file's bytes, or null if it isn't there or is unreasonably large.</summary>
        public abstract byte[] Read(string name);
        public abstract Stream Open(string name);
        /// <summary>When the newest file inside was last changed, for telling versions apart.</summary>
        public DateTime Newest { get; protected set; }
        readonly Dictionary<string, KeyValuePair<long, DateTime>> facts = new Dictionary<string, KeyValuePair<long, DateTime>>(StringComparer.OrdinalIgnoreCase);
        protected void Seen(string name, long size, DateTime t)
        {
            bool sensible = t.Year > 1997 && t < DateTime.Now;
            if (sensible && t > Newest) Newest = t;
            facts[name] = new KeyValuePair<long, DateTime>(size, sensible ? t : DateTime.MinValue);
        }
        /// <summary>A file's unpacked size.</summary>
        public long Weight(string name) { KeyValuePair<long, DateTime> f; return facts.TryGetValue(name, out f) ? f.Key : 0; }
        /// <summary>When a file was last changed, or MinValue if its date can't be right.</summary>
        public DateTime DateOf(string name) { KeyValuePair<long, DateTime> f; return facts.TryGetValue(name, out f) ? f.Value : DateTime.MinValue; }
        /// <summary>Some of it couldn't be unpacked, so it can be looked at but not installed.</summary>
        public bool Damaged;
        public virtual bool IsZip { get { return false; } }
        /// <summary>False if a name inside tries to get out of the folder it's unpacked to.</summary>
        public bool Safe { get { return Names.All(SafeName); } }
        public virtual void Dispose() { }

        static readonly Regex device = new Regex(@"^(con|prn|aux|nul|com[0-9]|lpt[0-9])\s*(\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        public static bool SafeName(string n)
        {
            return n != "" && n[0] != '/' && n.IndexOf(':') < 0 && n.IndexOf('\0') < 0 && n.Split('/').All(p => p != ".." && !device.IsMatch(p));
        }

        protected static byte[] ReadAll(Stream s, long most)
        {
            using (s)
            using (var m = new MemoryStream())
            {
                var part = new byte[65536];
                int n;
                while ((n = s.Read(part, 0, part.Length)) > 0) { m.Write(part, 0, n); if (m.Length > most) return null; }
                return m.ToArray();
            }
        }

        public static string KindOf(byte[] h)
        {
            Func<int, string, bool> at = (i, s) => h.Length >= i + s.Length && Enumerable.Range(0, s.Length).All(k => h[i + k] == (byte)s[k]);
            if (at(0, "PK")) return "zip";
            if (at(2, "-lh") || at(2, "-lz")) return "lzh";
            if (at(0, "Rar!")) return "rar";
            if (at(0, "7z\u00bc\u00af")) return "7z";
            if (at(0, "MSCF")) return "cab";
            if (at(0, "MZ")) return "exe";
            return "";
        }

        /// <summary>Opens a file or folder on disk.</summary>
        /// <param name="stop">Asked while it unpacks. When it says true, that's given up.</param>
        public static Box Open(string path, string work, Func<bool> stop = null)
        {
            if (Directory.Exists(path)) return new FolderBox(path);
            var head = new byte[8];
            long size;
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { size = f.Length; int n = f.Read(head, 0, 8); if (n < 8) Array.Resize(ref head, n); }
            if (size == 0) throw new Unusable("The file is empty");
            var kind = KindOf(head);
            if (kind == "") throw new Unusable("Not an archive, whatever its name says (or it's damaged)");
            if (kind == "zip")
            {
                var zip = Zip(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536));
                if (zip != null) return zip;
            }
            if (size > (kind == "exe" ? 200L << 20 : 1L << 30)) throw new Unusable("Too large to look inside");
            return Tar(() => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), kind, work, stop);
        }

        /// <summary>Opens a package that was inside another one.</summary>
        public static Box Open(byte[] b, string work, Func<bool> stop = null)
        {
            if (b == null) throw new Unusable("The package inside is too large");
            var kind = KindOf(b.Take(8).ToArray());
            if (kind == "") throw new Unusable("The package inside isn't an archive");
            return (kind == "zip" ? Zip(new MemoryStream(b, false)) : null) ?? Tar(() => new MemoryStream(b, false), kind, work, stop);
        }

        /// <summary>Null if .NET refuses it, for an odd name or a damaged index. tar.exe copes with more.</summary>
        static Box Zip(Stream s)
        {
            try { return new ZipBox(s); }
            catch (InvalidDataException) { s.Dispose(); return null; }
            catch (ArgumentException) { s.Dispose(); return null; }
            catch { s.Dispose(); throw; }
        }

        /// <summary>Unpacks with the tar.exe that comes with Windows, into a folder that's deleted afterwards.</summary>
        static Box Tar(Func<Stream> open, string kind, string work, Func<bool> stop)
        {
            var home = Path.Combine(work, Guid.NewGuid().ToString("N"));
            var to = Path.Combine(home, "out");
            Directory.CreateDirectory(to);
            try
            {
                var file = Path.Combine(home, "in.bin");    // a plain name, because tar.exe can't open Japanese ones
                using (var s = open())
                using (var f = File.Create(file))
                {
                    var part = new byte[1 << 20];
                    int n;
                    while ((n = s.Read(part, 0, part.Length)) > 0) { f.Write(part, 0, n); if (stop != null && stop()) throw new Unusable("Given up"); }
                }
                if (kind == "lzh") using (var f = new FileStream(file, FileMode.Append)) f.WriteByte(0);     // the end mark, which old packers often left out
                bool whole = Run(home, "--options hdrcharset=CP932 -xf in.bin -C out", to, stop);
                if (!whole && !Directory.EnumerateFileSystemEntries(to).Any()) whole = Run(home, "-xf in.bin -C out", to, stop);     // 7z doesn't take the option
                File.Delete(file);
                if (!Directory.EnumerateFileSystemEntries(to).Any())
                    throw new Unusable(kind == "exe" ? "A program with no readable files inside. It wasn't run" : "The archive is damaged, or is locked with a password");
                return new FolderBox(to) { Trash = home, Damaged = !whole && kind != "exe" };
            }
            catch { Discard(home); throw; }
        }
        static bool Run(string home, string arguments, string to, Func<bool> stop)
        {
            var tar = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess ? "Sysnative" : "System32", "tar.exe");
            if (!File.Exists(tar)) throw new Unusable("This Windows has no tar.exe, which is needed for lzh, rar, 7z, cab and exe files");
            using (var p = Process.Start(new ProcessStartInfo(tar, arguments) { WorkingDirectory = home, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true }))
            {
                p.ErrorDataReceived += (o, e) => { };
                p.BeginErrorReadLine();
                p.StandardInput.Close();                // so a password prompt can't wait forever
                var clock = Stopwatch.StartNew();
                for (int i = 1; !p.WaitForExit(100); i++)
                {
                    bool leave = stop != null && stop();
                    if (!leave && (i % 5 != 0 || clock.Elapsed.TotalSeconds < 120 && SizeOf(to) < LargestBox)) continue;
                    try { p.Kill(); p.WaitForExit(5000); } catch (InvalidOperationException) { }
                    if (leave) throw new Unusable("Given up");
                    throw new Unusable("Took too long to unpack, or is unreasonably large");
                }
                return p.ExitCode == 0;
            }
        }
        static long SizeOf(string folder)
        {
            try { return new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); }
            catch (IOException) { return 0; }
            catch (UnauthorizedAccessException) { return 0; }
        }
        public static void Discard(string folder)
        {
            for (int i = 0; i < 4; i++)
            {
                try
                {
                    if (!Directory.Exists(folder)) return;
                    foreach (var f in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)) if ((File.GetAttributes(f) & FileAttributes.ReadOnly) != 0) File.SetAttributes(f, FileAttributes.Normal);
                    Directory.Delete(folder, true);
                    return;
                }
                catch (IOException) { }                 // a virus checker may still be reading it
                catch (UnauthorizedAccessException) { }
                Thread.Sleep(200);
            }
        }
    }

    sealed class ZipBox : Box
    {
        readonly ZipArchive zip;
        readonly Stream under;
        readonly Dictionary<string, ZipArchiveEntry> files = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        public ZipBox(Stream s)
        {
            under = s;
            zip = new ZipArchive(s, ZipArchiveMode.Read, false, Text.Sjis);     // names marked as UTF-8 are still read as UTF-8
            if (zip.Entries.Count > MostFiles) throw new Unusable("Holds too many files");
            foreach (var e in zip.Entries)
            {
                var n = e.FullName.Replace('\\', '/');
                while (n.StartsWith("./", StringComparison.Ordinal)) n = n.Substring(2);
                if (n != "" && !n.EndsWith("/", StringComparison.Ordinal) && !files.ContainsKey(n)) { files[n] = e; Seen(n, e.Length, e.LastWriteTime.DateTime); }
            }
        }
        public override bool IsZip { get { return true; } }
        public override IEnumerable<string> Names { get { return files.Keys; } }
        public override bool Has(string name) { return files.ContainsKey(name); }
        public override Stream Open(string name)
        {
            try { return files[name].Open(); }
            catch (InvalidDataException) { throw new Unusable("Uses a password or a kind of compression that can't be read"); }
        }
        public override byte[] Read(string name)
        {
            ZipArchiveEntry e;
            if (!files.TryGetValue(name, out e) || e.Length > LargestFile) return null;
            try { return ReadAll(Open(name), LargestFile); }
            catch (InvalidDataException) { throw new Unusable("The archive is damaged, or is locked with a password"); }
        }
        public override void Dispose() { zip.Dispose(); under.Dispose(); }
    }

    sealed class FolderBox : Box
    {
        readonly Dictionary<string, string> files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string Trash;
        public FolderBox(string folder)
        {
            Add(new DirectoryInfo(folder), "", 0);
        }
        void Add(DirectoryInfo d, string before, int deep)
        {
            if (deep > 40) return;
            foreach (var i in d.EnumerateFileSystemInfos())
            {
                if ((i.Attributes & FileAttributes.ReparsePoint) != 0) continue;    // a link could lead anywhere
                var sub = i as DirectoryInfo;
                if (sub != null) Add(sub, before + i.Name + "/", deep + 1);
                else { files[before + i.Name] = i.FullName; Seen(before + i.Name, ((FileInfo)i).Length, i.LastWriteTime); }
                if (files.Count > MostFiles) throw new Unusable("Holds too many files");
            }
        }
        public override IEnumerable<string> Names { get { return files.Keys; } }
        public override bool Has(string name) { return files.ContainsKey(name); }
        public override Stream Open(string name) { return new FileStream(files[name], FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
        public override byte[] Read(string name) { return files.ContainsKey(name) ? ReadAll(Open(name), LargestFile) : null; }
        public override void Dispose() { if (Trash != null) Discard(Trash); }
    }

    /// <summary>One folder of a box, seen as if it were the whole box.</summary>
    class View
    {
        readonly Box box;
        readonly string root;
        List<string> names;
        public View(Box b, string root) { box = b; this.root = root; }
        /// <summary>root: "" or a path that ends in a slash.</summary>
        public string Root { get { return root; } }
        public Box Box { get { return box; } }
        public List<string> Names { get { return names ?? (names = box.Names.Where(n => n.StartsWith(root, StringComparison.OrdinalIgnoreCase)).Select(n => n.Substring(root.Length)).ToList()); } }
        public bool Has(string name) { return box.Has(root + name); }
        public bool HasFolder(string name) { return Names.Any(n => n.StartsWith(name + "/", StringComparison.OrdinalIgnoreCase)); }
        public byte[] Read(string name) { return box.Read(root + name); }
        public Dictionary<string, string> Pairs(string name) { return Text.Pairs(Read(name)); }
        public View In(string folder) { return new View(box, root + folder + "/"); }
        /// <summary>The folders directly inside this one.</summary>
        public IEnumerable<string> Folders(string inside)
        {
            var p = inside + "/";
            return Names.Where(n => n.StartsWith(p, StringComparison.OrdinalIgnoreCase) && n.IndexOf('/', p.Length) > 0)
                .Select(n => n.Substring(p.Length, n.IndexOf('/', p.Length) - p.Length)).Distinct(StringComparer.OrdinalIgnoreCase);
        }
    }
}
