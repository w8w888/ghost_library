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
        public static Box Open(string path, string work, Func<bool> stop = null, bool glance = false)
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
            return Unpack(() => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), kind, work, stop, glance);
        }

        /// <summary>Opens a package that was inside another one.</summary>
        public static Box Open(byte[] b, string work, Func<bool> stop = null)
        {
            if (b == null) throw new Unusable("The package inside is too large");
            var kind = KindOf(b.Take(8).ToArray());
            if (kind == "") throw new Unusable("The package inside isn't an archive");
            return (kind == "zip" ? Zip(new MemoryStream(b, false)) : null) ?? Unpack(() => new MemoryStream(b, false), kind, work, stop, false);
        }

        /// <summary>Null if .NET refuses it, for an odd name or a damaged index. tar.exe copes with more.</summary>
        static Box Zip(Stream s)
        {
            try { return new ZipBox(s); }
            catch (InvalidDataException) { s.Dispose(); return null; }
            catch (ArgumentException) { s.Dispose(); return null; }
            catch { s.Dispose(); throw; }
        }


        /// <summary>
        /// Opens a file or folder to see what's in it. On a hard drive, going back and forth between files takes most of the time, so each is read
        /// in large pieces and one after another, however many threads want one. If nothing inside is of use, the box has only the names.
        /// </summary>
        public static Box Glance(string path, string work)
        {
            if (Directory.Exists(path)) return new FolderBox(path);
            var s = new Pieces(path);
            var head = new byte[8];
            int n;
            try { n = s.Read(head, 0, 8); } catch { s.Dispose(); throw; }
            if (KindOf(head.Take(n).ToArray()) == "zip") { var zip = Zip(s); if (zip != null) return zip; }
            else s.Dispose();
            return Open(path, work, null, true);        // Windows still has what was just read in memory
        }

        // Names that Finder.Look can do something with
        static readonly Regex useful = new Regex(@"install\.txt$|ghost/master/|balloon[sk][0-9]+\.(png|bmp|gif|jpg)$|\.(nar|zip|lzh|rar|7z)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Unpacks with the tar.exe that comes with Windows, into a folder that's deleted afterwards.</summary>
        /// <param name="glance">Look at the names first, and don't unpack it if none is useful.</param>
        static Box Unpack(Func<Stream> open, string kind, string work, Func<bool> stop, bool glance)
        {
            var home = Path.Combine(work, Guid.NewGuid().ToString("N"));
            var to = Path.Combine(home, "out");
            Directory.CreateDirectory(to);
            var began = DateTime.Now.AddSeconds(-2);
            const string Old = "--options hdrcharset=CP932 ";
            Stream s = null;
            try
            {
                s = open();
                var file = s as FileStream ?? Copy(ref s, home, false, stop);
                if (glance)
                {
                    bool good;
                    var names = Names_(home, Old, file, stop, out good);
                    if (names.Count == 0) names = Names_(home, "", file, stop, out good);       // 7z doesn't take the option
                    if ((good || kind == "exe") && !names.Any(n => useful.IsMatch(n)))
                    {
                        if (names.Count == 0 && kind == "exe") throw new Unusable("A program with no readable files inside. It wasn't run");
                        if (names.Count > 0) { s.Dispose(); s = null; Discard(home); return new NamesBox(names); }
                    }
                }
                if (kind == "lzh") file = Copy(ref s, home, true, stop);
                bool whole = Run(home, Old + "-xf - -C out", file, null, to, stop);
                if (!whole && !Directory.EnumerateFileSystemEntries(to).Any()) whole = Run(home, "-xf - -C out", file, null, to, stop);
                s.Dispose(); s = null;
                File.Delete(Path.Combine(home, "in.bin"));
                if (!Directory.EnumerateFileSystemEntries(to).Any())
                    throw new Unusable(kind == "exe" ? "A program with no readable files inside. It wasn't run" : "The archive is damaged, or is locked with a password");
                return new FolderBox(to, began) { Trash = home, Damaged = !whole && kind != "exe" };
            }
            catch { if (s != null) s.Dispose(); Discard(home); throw; }
        }

        /// <summary>A copy for tar.exe, of what isn't a file yet or needs an end mark, which old lzh packers often left out. It takes the place of s.</summary>
        static FileStream Copy(ref Stream s, string home, bool end, Func<bool> stop)
        {
            var f = new FileStream(Path.Combine(home, end ? "end.bin" : "in.bin"), FileMode.Create, FileAccess.ReadWrite);
            try
            {
                s.Position = 0;
                var part = new byte[1 << 20];
                int n;
                while ((n = s.Read(part, 0, part.Length)) > 0) { f.Write(part, 0, n); if (stop != null && stop()) throw new Unusable("Given up"); }
                if (end) f.WriteByte(0);
                f.Flush();
            }
            catch { f.Dispose(); throw; }
            s.Dispose();
            s = f;
            return f;
        }

        static List<string> Names_(string home, string options, FileStream package, Func<bool> stop, out bool good)
        {
            var list = Path.Combine(home, "names.txt");
            good = Run(home, options + "-tf -", package, list, home, stop);
            // Letters outside ASCII come as codes, which doesn't matter: only the names useful looks for do
            return File.ReadAllLines(list, Encoding.GetEncoding(28591)).Select(n => n.Replace("\\\\", "/").TrimEnd('\r')).Where(n => n != "" && !n.EndsWith("/", StringComparison.Ordinal)).Take(MostFiles).ToList();
        }

        static bool Run(string home, string arguments, FileStream package, string answer, string to, Func<bool> stop)
        {
            var clock = Stopwatch.StartNew();
            int i = 0;
            return Tar.Run(home, arguments, package, answer, () =>
            {
                if (stop != null && stop()) throw new Unusable("Given up");
                if (++i % 5 == 0 && (clock.Elapsed.TotalSeconds > 120 || SizeOf(to) > LargestBox)) throw new Unusable("Took too long to unpack, or is unreasonably large");
            });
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

    /// <summary>
    /// A file on disk, read one piece at a time and one file at a time. A small file is one piece. Of a large one, only the pieces that are needed
    /// are read, and they're kept, because a package's list is at its end and its files are anywhere.
    /// </summary>
    sealed class Pieces : Stream
    {
        const int Small = 6 << 20, Large = 1 << 20;
        static readonly object disk = new object();
        readonly FileStream f;
        readonly long length;
        readonly int piece;
        readonly Dictionary<long, byte[]> got = new Dictionary<long, byte[]>();
        long at;
        public Pieces(string path)
        {
            f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);      // it needs no buffer of its own
            length = f.Length;
            piece = length <= Small ? Small : Large;
        }
        byte[] Get(long number)
        {
            byte[] b;
            if (got.TryGetValue(number, out b)) return b;
            b = new byte[Math.Min(piece, length - number * piece)];
            lock (disk)
            {
                f.Position = number * piece;
                int have = 0, n;
                while (have < b.Length && (n = f.Read(b, have, b.Length - have)) > 0) have += n;
                if (have < b.Length) throw new EndOfStreamException("It became shorter while it was read");
            }
            return got[number] = b;
        }
        public override int Read(byte[] to, int from, int count)
        {
            if (at >= length || count <= 0) return 0;
            var b = Get(at / piece);
            int skip = (int)(at % piece), n = Math.Min(count, b.Length - skip);
            Buffer.BlockCopy(b, skip, to, from, n);
            at += n;
            return n;
        }
        public override long Seek(long offset, SeekOrigin origin) { return Position = origin == SeekOrigin.Begin ? offset : origin == SeekOrigin.Current ? at + offset : length + offset; }
        public override long Position { get { return at; } set { if (value < 0) throw new IOException("Before the start"); at = value; } }
        public override long Length { get { return length; } }
        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return true; } }
        public override bool CanWrite { get { return false; } }
        public override void Flush() { }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] b, int from, int count) { throw new NotSupportedException(); }
        protected override void Dispose(bool all) { if (all) { f.Dispose(); got.Clear(); } base.Dispose(all); }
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

    /// <summary>Only the names: a package with nothing of use in it.</summary>
    sealed class NamesBox : Box
    {
        readonly HashSet<string> names;
        public NamesBox(IEnumerable<string> n) { names = new HashSet<string>(n, StringComparer.OrdinalIgnoreCase); }
        public override IEnumerable<string> Names { get { return names; } }
        public override bool Has(string name) { return names.Contains(name); }
        public override Stream Open(string name) { throw new FileNotFoundException("It wasn't unpacked", name); }
        public override byte[] Read(string name) { return null; }
    }

    sealed class FolderBox : Box
    {
        readonly Dictionary<string, string> files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string Trash;
        readonly DateTime until;
        /// <param name="unpacked">When it was unpacked, if it was. Files from then on got that date because the package has none.</param>
        public FolderBox(string folder, DateTime? unpacked = null)
        {
            until = unpacked ?? DateTime.MaxValue;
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
                else { files[before + i.Name] = i.FullName; Seen(before + i.Name, ((FileInfo)i).Length, i.LastWriteTime < until ? i.LastWriteTime : DateTime.MinValue); }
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
