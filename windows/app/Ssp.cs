// Talking to SSP: which ghosts are open, installing a package, and changing the ghost, balloon or shell.
// Messages go straight to SSP's window (Direct SSTP), so nothing uses the network.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Forms = System.Windows.Forms;

namespace GhostLibrary
{
    /// <summary>A ghost that's open now.</summary>
    class Open { public IntPtr Window; public string Id = "", Name = "", Sakura = "", Path = "", Root = ""; }

    class Ssp
    {
        [StructLayout(LayoutKind.Sequential)] struct Copy { public IntPtr What; public int Size; public IntPtr Data; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeoutW(IntPtr w, int m, IntPtr a, ref Copy b, int how, int wait, out IntPtr result);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr w);
        delegate bool Each(IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int process);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr w, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr w, StringBuilder s, int n);
        const int CopyData = 0x4A, Sstp = 9801;

        public readonly string Root;                // the folder with ssp.exe, or ""
        public readonly string PluginFolder;
        public Ssp(Settings s)
        {
            PluginFolder = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            var open = Now().FirstOrDefault();
            Root = new[] { Up(Up(PluginFolder)), open != null ? open.Root : "", s.Ssp }.Select(p => (p ?? "").TrimEnd('\\')).FirstOrDefault(Is) ?? "";
        }
        static string Up(string p) { return p == null || p == "" ? "" : System.IO.Path.GetDirectoryName(p) ?? ""; }
        public static bool Is(string folder) { return folder != "" && File.Exists(System.IO.Path.Combine(folder, "ssp.exe")); }

        // ---- folders ----

        /// <summary>The References in a request the plugin saved.</summary>
        string[] Saved(string name)
        {
            try
            {
                var b = File.ReadAllBytes(System.IO.Path.Combine(PluginFolder, name));
                var m = Regex.Match(Encoding.ASCII.GetString(b), @"^Charset:\s*([\w\-]+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
                var s = (m.Success && m.Groups[1].Value.ToLowerInvariant() == "utf-8" ? Encoding.UTF8 : Text.Sjis).GetString(b);
                return Regex.Matches(s, @"^Reference[0-9]+:[ ]?([^\r\n]*)", RegexOptions.Multiline).Cast<Match>().SelectMany(x => x.Groups[1].Value.Split('\u0001')).Where(x => x != "").ToArray();
            }
            catch (IOException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
        }
        string[] FoldersOf(string saved, string usual)
        {
            var all = Saved(saved).ToList();
            if (Root != "") all.Add(System.IO.Path.Combine(Root, usual));
            return all.Select(p => p.TrimEnd('\\', '/')).Where(p => p.Length > 3 && Directory.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        public string[] GhostFolders { get { return FoldersOf("ssp_ghosts.txt", "ghost"); } }
        public string[] BalloonFolders { get { return FoldersOf("ssp_balloons.txt", "balloon"); } }
        /// <summary>Where a ghost or balloon with this folder name is installed, or null.</summary>
        public string Where(string kind, string folder)
        {
            if (folder == "") return null;
            return (kind == "balloon" ? BalloonFolders : GhostFolders).Select(f => System.IO.Path.Combine(f, folder)).FirstOrDefault(Directory.Exists);
        }

        // ---- the list of open ghosts, which SSP shares with other programs ----

        /// <summary>One of SSP's shared lists as text, or null. SakuraUnicode is SSP's own; Sakura can only hold what fits the PC's old code page.</summary>
        static string Shared(string name, Encoding e)
        {
            try
            {
                using (var map = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read))
                using (var s = map.CreateViewStream(0, 0, MemoryMappedFileAccess.Read))
                using (var r = new BinaryReader(s))
                {
                    r.ReadInt32();                                  // the list's size
                    var b = r.ReadBytes((int)Math.Min(1 << 20, s.Length - 4));
                    int end = Array.IndexOf(b, (byte)0);
                    return e.GetString(b, 0, end < 0 ? b.Length : end);
                }
            }
            catch (IOException) { return null; }                    // includes: nothing is running
            catch (UnauthorizedAccessException) { return null; }
        }

        public static List<Open> Now()
        {
            var all = new Dictionary<string, Open>();
            foreach (var line in (Shared("SakuraUnicode", Encoding.UTF8) ?? Shared("Sakura", Encoding.Default) ?? "").Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                int one = line.IndexOf('\u0001'), dot = line.IndexOf('.');
                if (one < 0 || dot < 0 || dot > one) continue;
                Open o;
                if (!all.TryGetValue(line.Substring(0, dot), out o)) all[line.Substring(0, dot)] = o = new Open { Id = line.Substring(0, dot) };
                var value = line.Substring(one + 1);
                switch (line.Substring(dot + 1, one - dot - 1).ToLowerInvariant())
                {
                    case "hwnd": long h; if (long.TryParse(value, out h)) o.Window = (IntPtr)h; break;
                    case "name": o.Sakura = value; break;
                    case "fullname": o.Name = value; break;
                    case "path": o.Root = value.TrimEnd('\\'); break;
                    case "ghostpath": o.Path = value.TrimEnd('\\'); break;
                }
            }
            return all.Values.Where(o => o.Window != IntPtr.Zero && IsWindow(o.Window)).ToList();
        }

        // ---- messages ----

        sealed class Ear : Forms.NativeWindow, IDisposable
        {
            public string Heard;
            public Ear() { CreateHandle(new Forms.CreateParams { Parent = (IntPtr)(-3) }); }
            protected override void WndProc(ref Forms.Message m)
            {
                if (m.Msg != CopyData) { base.WndProc(ref m); return; }
                var c = (Copy)Marshal.PtrToStructure(m.LParam, typeof(Copy));
                if (c.Size > 0 && c.Size < 1 << 20) { var b = new byte[c.Size]; Marshal.Copy(c.Data, b, 0, c.Size); Heard = Encoding.UTF8.GetString(b).TrimEnd('\0'); }
                m.Result = (IntPtr)1;
            }
            public void Dispose() { DestroyHandle(); }
        }

        /// <summary>Sends an SSTP request to a ghost and returns the answer, or "" if there was none.</summary>
        static string Send(IntPtr window, string request)
        {
            using (var ear = new Ear())
            {
                var b = Encoding.UTF8.GetBytes(request + "\r\nSender: Ghost Library\r\nHWnd: " + ear.Handle.ToInt64() + "\r\nCharset: UTF-8\r\n\r\n");
                var data = Marshal.AllocHGlobal(b.Length);
                try
                {
                    Marshal.Copy(b, 0, data, b.Length);
                    var c = new Copy { What = (IntPtr)Sstp, Size = b.Length, Data = data };
                    IntPtr result;
                    SendMessageTimeoutW(window, CopyData, ear.Handle, ref c, 2, 10000, out result);
                    for (int i = 0; i < 40 && ear.Heard == null; i++) { Forms.Application.DoEvents(); Thread.Sleep(25); }
                }
                finally { Marshal.FreeHGlobal(data); }
                return ear.Heard ?? "";
            }
        }
        static int Code(string answer) { var m = Regex.Match(answer, @"^SSTP/[0-9.]+ ([0-9]{3})"); return m.Success ? int.Parse(m.Groups[1].Value) : 0; }

        /// <summary>Has a ghost perform a script, waiting while it's busy talking.</summary>
        void Perform(Func<Open> who, string script, bool patient)
        {
            int code = 0;
            for (int i = 0; i < 40; i++)
            {
                var o = who();
                if (o != null)
                {
                    var answer = Send(o.Window, "SEND SSTP/1.4\r\nScript: " + script + "\\e\r\nOption: notranslate" + (patient ? ",nobreak" : "") + "\r\nID: " + o.Id);     // with the ID, SSP trusts it like the ghost's own script
                    code = Code(answer);
                    if (code >= 200 && code < 300) return;
                    if (code != 0 && code != 409 && code != 503 && code != 512) break;
                }
                StillThere();
                Thread.Sleep(1500);
            }
            throw new Unusable(code == 409 ? "The ghost is still busy. Try again when it has finished talking."
                : code == 512 ? "The ghost is minimized. Bring it back on screen and try again."
                : code == 0 ? "SSP didn't answer. If it's showing a message, close that and try again."
                : "SSP refused the request (code " + code + ").");
        }
        static string Property(IntPtr window, string name)
        {
            var a = Send(window, "EXECUTE SSTP/1.3\r\nCommand: GetProperty[" + name + "]");
            int gap = a.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            return Code(a) == 200 && gap >= 0 ? a.Substring(gap).Trim().Split('\r')[0].Trim() : "";
        }

        /// <summary>For the tests.</summary>
        public static string Raw(Open o, string request) { return Send(o.Window, request + "\r\nID: " + o.Id); }
        public string Ask(Open o, string name) { return Property(o.Window, name); }

        // ---- what the menu asks for ----

        static bool SamePath(string a, string b) { return a.TrimEnd('\\', '/').Equals(b.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase); }
        string from;            // the folder of the ghost to replace or give a balloon
        /// <summary>The ghost the menu was opened from, or any other that's open in this SSP.</summary>
        Open Anyone()
        {
            var all = Now().Where(o => Root == "" || SamePath(o.Root, Root)).ToList();
            var f = from ?? Saved("ssp_from.txt").LastOrDefault() ?? "";
            return all.FirstOrDefault(o => SamePath(o.Path, f)) ?? all.FirstOrDefault();
        }
        /// <summary>Makes the menu act on this ghost from now on.</summary>
        void Follow(string folder)
        {
            from = folder;
            try { File.WriteAllText(System.IO.Path.Combine(PluginFolder, "ssp_from.txt"), "Charset: UTF-8\r\nReference0: " + folder + "\r\n\r\n", new UTF8Encoding(false)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        public Open Current { get { return Anyone(); } }

        List<int> started = new List<int>();        // the SSP this is working with
        string doing = "";
        /// <summary>Stops waiting if SSP has gone. A ghost's own DLLs run inside SSP, so a faulty one takes SSP down with it.</summary>
        void StillThere()
        {
            if (started.Count == 0 || Running().Intersect(started).Any()) return;
            started.Clear();
            throw new Unusable("SSP crashed or was closed" + doing + ". If it crashed, one of this ghost's own files probably caused it. Another version of the ghost may work, if there's one in the list. Opening any ghost from here starts SSP again.");
        }

        Open Start(Action<string> say)
        {
            var o = Begin(say);
            started = Running();
            doing = "";
            return o;
        }
        Open Begin(Action<string> say)
        {
            var o = Anyone();
            if (o != null) return o;
            if (Root == "") throw new Unusable("SSP wasn't found. Put this menu in SSP's plugin folder, or choose SSP's folder under Folders.");
            if (Running().Count > 0) say("Waiting for SSP to show a ghost…");       // it may be busy opening one
            else
            {
                say("Starting SSP…");
                Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Root, "ssp.exe")) { WorkingDirectory = Root, UseShellExecute = false }).Dispose();
            }
            Until(() => (o = Anyone()) != null, 90, "SSP is running, but no ghost has appeared.", say);
            Thread.Sleep(2000);
            return o;
        }
        /// <summary>The processes of this SSP.</summary>
        List<int> Running()
        {
            var all = new List<int>();
            foreach (var p in Process.GetProcessesByName("ssp"))
                using (p)
                    try { if (SamePath(System.IO.Path.GetDirectoryName(p.MainModule.FileName), Root)) all.Add(p.Id); }
                    catch (System.ComponentModel.Win32Exception) { }       // someone else's, or run as administrator
                    catch (InvalidOperationException) { }                  // it has just closed
            return all;
        }
        /// <summary>The titles of message boxes SSP or a ghost has open. Many stop everything until they're answered.</summary>
        Dictionary<IntPtr, string> Messages()
        {
            var ours = Running();
            var found = new Dictionary<IntPtr, string>();
            EnumWindows((w, l) =>
            {
                int p;
                GetWindowThreadProcessId(w, out p);
                if (!ours.Contains(p) || !IsWindowVisible(w)) return true;
                var c = new StringBuilder(64);
                GetClassNameW(w, c, 64);
                if (c.ToString() != "#32770") return true;
                var t = new StringBuilder(200);
                GetWindowTextW(w, t, 200);
                found[w] = Text.Clean(t.ToString());
                return true;
            }, IntPtr.Zero);
            return found;
        }

        /// <summary>Waits for something SSP does. If a message box is holding it up, says so and gives the user time to answer.</summary>
        void Until(Func<bool> test, int seconds, string otherwise, Action<string> say)
        {
            var c = Stopwatch.StartNew();
            bool told = false;
            while (!test())
            {
                StillThere();
                // SSP shows the details of what it installed in a window like "ghost : Name", which doesn't stop anything
                var open = c.Elapsed.TotalSeconds < 6 ? null : Messages().Values.FirstOrDefault(t => !Regex.IsMatch(t, @"^(ghost|shell|balloon|plugin|ゴースト|シェル|バルーン) : "));
                if (open != null && !told) { say("SSP is showing a message" + (open != "" ? ", “" + Text.Cut(open, 60) + "”" : "") + ". Answer it to go on."); told = true; }
                if (c.Elapsed.TotalSeconds > (open != null ? seconds * 5 : seconds)) throw new Unusable(otherwise);
                Thread.Sleep(300);
            }
        }

        /// <summary>A copy SSP can install. Unusual packages are repacked as a normal .nar, with nothing in them changed except the folder name if old ghosts can't open it, the script engine's text format if it doesn't say (Charset.cs) and, for a free shell, a name like "master" or one the ghost already uses.</summary>
        public static string Prepare(Item i, string into)
        {
            Directory.CreateDirectory(Store.Work);
            var nar = System.IO.Path.Combine(Store.Work, Guid.NewGuid().ToString("N") + ".nar");
            bool moved = i.Into != i.Folder;
            Func<string> same = () => { File.Copy(i.Path, nar); File.SetAttributes(nar, FileAttributes.Normal); return nar; };
            if (i.AsIs && !moved && i.Kind != "ghost") return same();
            using (var box = Finder.Open(i, Store.Work))
            {
                var charset = i.Kind == "ghost" && box.Safe ? Charset.For(new View(box, i.Root), Encoding.Default) : null;
                if (i.AsIs && !moved && charset == null) return same();
                if (!box.Safe) throw new Unusable("Its files have unsafe names.");
                var v = new View(box, i.Root);
                bool sjis = v.Names.All(n => Text.Sjis.GetString(Text.Sjis.GetBytes(n)) == n);
                using (var z = new ZipArchive(File.Create(nar), ZipArchiveMode.Create, false, sjis ? Text.Sjis : Encoding.UTF8))
                {
                    var install = v.Pairs("install.txt");
                    bool ready = install.Get("type") != "" && install.Get("name") != "" && install.Get("directory") != "" && Finder.FolderName(install.Get("directory")) == i.Into
                        && (i.Kind != "shell" || install.Get("accept") == i.Accepts.FirstOrDefault());
                    if (!ready)
                    {
                        // It never had a complete install.txt, it needs another folder, or it's a free shell going on a ghost, so write one that fits
                        var lines = new List<string> { "charset,UTF-8", "type," + i.Kind, "name," + (moved && install.Get("name") != "" ? install.Get("name") : i.Name), "directory," + i.Into };
                        if (i.Kind == "shell") lines.Add("accept," + i.Accepts[0]);
                        lines.AddRange(install.Where(p => !new[] { "charset", "type", "name", "directory", "accept" }.Contains(p.Key.ToLowerInvariant())).Select(p => p.Key + "," + p.Value));
                        using (var w = new StreamWriter(z.CreateEntry("install.txt").Open(), new UTF8Encoding(false))) w.Write(string.Join("\r\n", lines) + "\r\n");
                    }
                    if (moved)
                        using (var w = new StreamWriter(z.CreateEntry(Plain.NoteFile).Open(), new UTF8Encoding(true)))
                            w.Write(Plain.Note(i.Name, i.Folder, i.Into, System.IO.Path.GetFileName(i.Path) + (i.Inner != "" ? " > " + i.Inner : "")));
                    var called = Text.Fold(v.Pairs("descript.txt").Get("name"));
                    bool taken = into != null && !ready && called != "" && (called == "master" || Directory.GetDirectories(System.IO.Path.Combine(into, "shell")).Any(d => !SamePath(d, System.IO.Path.Combine(into, "shell", i.Folder)) && Text.Fold(NameIn(d, "descript.txt")) == called));
                    const string master = "ghost/master/";
                    if (charset != null)
                        foreach (var f in new[] { Tuple.Create(Charset.Helper, charset.Dll), Tuple.Create(Charset.ListFile, charset.List) })
                            using (var to = z.CreateEntry(master + f.Item1).Open()) to.Write(f.Item2, 0, f.Item2.Length);
                    foreach (var n in v.Names)
                    {
                        if (charset != null && n.ToLowerInvariant() == master + "descript.txt") { using (var to = z.CreateEntry(n).Open()) to.Write(charset.Descript, 0, charset.Descript.Length); continue; }
                        if (!ready && n.ToLowerInvariant() == "install.txt" || moved && n.ToLowerInvariant() == Plain.NoteFile) continue;
                        if (taken && n.ToLowerInvariant() == "descript.txt") { using (var to = z.CreateEntry(n).Open()) { var d = Renamed(v.Read(n), i.Folder); to.Write(d, 0, d.Length); } continue; }
                        using (var from = box.Open(i.Root + n))
                        using (var to = z.CreateEntry(n, CompressionLevel.Fastest).Open()) from.CopyTo(to);
                    }
                }
            }
            return nar;
        }

        /// <summary>Has SSP install a package and returns the folder it went to.</summary>
        string Install(Item i, string into, Action<string> say)
        {
            if (i.Blocked != "") throw new Unusable(i.Blocked);
            if (i.Careful) throw new Unusable("It's in a folder named Careful, so the menu only shows it.");
            say("Getting " + i.Name + " ready…");
            string nar;
            try { nar = Prepare(i, into); }
            catch (IOException e) { throw new Unusable("Its file couldn't be read: " + e.Message); }
            catch (UnauthorizedAccessException) { throw new Unusable("Windows doesn't allow reading its file."); }
            try
            {
                var note = System.IO.Path.Combine(PluginFolder, "ssp_installed.txt");
                var before = File.GetLastWriteTimeUtc(note);
                Func<string> place = () => i.Kind == "shell" ? (Directory.Exists(System.IO.Path.Combine(into, "shell", i.Folder)) ? System.IO.Path.Combine(into, "shell", i.Folder) : null) : Where(i.Kind, i.Into);
                bool fresh = place() == null;
                say("SSP is installing " + i.Name + "…");
                doing = " while installing " + i.Name;
                Perform(into != null ? (Func<Open>)(() => Now().FirstOrDefault(o => SamePath(o.Path, into)) ?? Anyone()) : Anyone, "\\![execute,install,path," + Text.Argument(nar) + "]", false);
                // The plugin notes when SSP has finished. If the plugin isn't there, a new folder that has stopped growing is the sign.
                var last = -1L;
                int still = 0;
                Until(() =>
                {
                    if (File.GetLastWriteTimeUtc(note) > before && place() != null) return true;
                    if (!fresh || place() == null) return false;
                    var size = Files(place());
                    still = size == last && size > 0 ? still + 1 : 0;
                    last = size;
                    return still >= 8;
                }, 240, "SSP hasn't finished installing " + i.Name + ". If it's showing a question or an error, answer that first.", say);
                return place();
            }
            finally { try { File.Delete(nar); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        static long Files(string folder)
        {
            try { return new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length + 1); }
            catch (IOException) { return -1; }
            catch (UnauthorizedAccessException) { return -1; }
        }

        static string NameIn(string folder, string file)
        {
            try { return Text.Pairs(File.ReadAllBytes(System.IO.Path.Combine(folder, file))).Get("name"); }
            catch (IOException) { return ""; }
            catch (UnauthorizedAccessException) { return ""; }
        }
        /// <summary>The name of the ghost already in the folder this one would be installed to, or null if it's free.</summary>
        public string Occupant(Item i)
        {
            var at = Where(i.Kind, i.Into);
            return at == null ? null : NameIn(at, i.Kind == "ghost" ? "ghost/master/descript.txt" : "descript.txt");
        }

        /// <summary>The installed balloon that belongs to a ghost: its name, or "" if there's none.</summary>
        public string OwnBalloon(Item i)
        {
            if (i.BalloonName != "")
            {
                foreach (var f in BalloonFolders.SelectMany(Directory.GetDirectories)) if (Text.Fold(NameIn(f, "descript.txt")) == Text.Fold(i.BalloonName)) return NameIn(f, "descript.txt");
            }
            foreach (var folder in new[] { i.BalloonFolder }.Concat(i.Promised))
            {
                var at = Where("balloon", folder);
                if (at != null && NameIn(at, "descript.txt") != "") return NameIn(at, "descript.txt");
            }
            return "";
        }

        /// <summary>
        /// Opens a ghost, installing it first if needed, and gives it its own balloon.
        /// spare: balloons from the library, for a ghost whose balloon came as a separate file.
        /// </summary>
        public string Load(Item i, bool beside, bool ownBalloon, IEnumerable<Item> spare, Action<string> say)
        {
            Start(say);
            var folder = i.Installed ? i.Path : Install(i, null, say);
            var name = NameIn(folder, "ghost/master/descript.txt");
            if (name == "") name = i.Name;
            var open = Now().FirstOrDefault(o => SamePath(o.Path, folder));
            if (open == null)
            {
                doing = " while opening " + name;
                say(beside ? "Calling " + name + "…" : "Changing to " + name + "…");
                Perform(Anyone, "\\![" + (beside ? "call" : "change") + ",ghost," + Text.Argument(name) + "]", false);
                Until(() => (open = Now().FirstOrDefault(o => SamePath(o.Path, folder))) != null, 90, name + " is installed, but hasn't appeared. If SSP is showing a message, close it and try again.", say);
            }
            if (!beside) Follow(folder);
            if (!ownBalloon || !i.OwnBalloon && i.Promised.Count == 0) return folder;
            var own = OwnBalloon(i);
            if (own == "" && i.BalloonName != "")
            {
                var b = spare.FirstOrDefault(x => !x.Installed && !x.Careful && x.Blocked == "" && x.Programs.Count == 0 && Text.Fold(x.Name) == Text.Fold(i.BalloonName) && Where("balloon", x.Folder) == null);
                if (b != null) { Install(b, null, say); own = OwnBalloon(i); }
            }
            if (own != "") Balloon(own, () => Now().FirstOrDefault(o => SamePath(o.Path, folder)), say);
            return folder;
        }

        /// <summary>Changes a balloon or shell and makes sure it happened. It lets the ghost finish talking first, but not forever.</summary>
        void Change(Func<Open> who, string what, string name, string property, Action<string> say)
        {
            Func<bool> done = () => { var o = who(); return o != null && Text.Fold(Property(o.Window, property)) == Text.Fold(name); };
            var script = "\\![change," + what + "," + Text.Argument(name) + "]";
            Perform(who, script, true);
            for (int i = 0; i < 20; i++) { if (done()) return; Thread.Sleep(500); }
            Perform(who, script, false);
            Until(done, 15, "SSP was asked to change the " + what + " to " + name + ", but hasn't.", say);
        }

        void Balloon(string name, Func<Open> who, Action<string> say)
        {
            var o = who();
            if (o != null && Text.Fold(Property(o.Window, "currentghost.balloon.name")) == Text.Fold(name)) return;     // already has it
            say("Changing the balloon to " + name + "…");
            Change(who, "balloon", name, "currentghost.balloon.name", say);
        }

        /// <summary>Gives the ghost on screen a balloon, installing it first if needed.</summary>
        public void Balloon(Item i, Action<string> say)
        {
            Start(say);
            var folder = i.Installed ? i.Path : Install(i, null, say);
            var name = NameIn(folder, "descript.txt");
            Balloon(name != "" ? name : i.Name, Anyone, say);
        }

        /// <summary>Adds a free shell to a ghost's outfits, never over one it has, and has the ghost wear it.</summary>
        public void PutOn(Item ghost, Item free, bool ownBalloon, IEnumerable<Item> spare, Action<string> say)
        {
            bool open = Now().Any(o => SamePath(o.Path, ghost.Path));
            var at = Load(ghost, false, ownBalloon && !open, spare, say);        // one that's already on screen keeps the balloon it has
            var shells = System.IO.Path.Combine(at, "shell");
            // Many are packed to go over "master", the ghost's usual look
            var folder = free.Folder.ToLowerInvariant() != "master" ? free.Folder : Finder.FolderName(Regex.Replace(free.Name, "[\\\\/:*?\"<>|,]", "_"));
            if (folder == "" || folder.ToLowerInvariant() == "master") folder = "free_shell";
            var to = folder;
            for (int n = 2; Directory.Exists(System.IO.Path.Combine(shells, to)) && !Holds(System.IO.Path.Combine(shells, to), free); n++) to = folder + "_" + n;
            var shell = System.IO.Path.Combine(shells, to);
            if (!Directory.Exists(shell))
            {
                var fitted = new Item { Kind = "shell", Name = free.Name, Folder = to, Path = free.Path, Inner = free.Inner, Root = free.Root, Blocked = free.Blocked, Careful = free.Careful };
                fitted.Accepts.Add(ghost.Sakura != "" ? ghost.Sakura : ghost.Name);
                shell = Install(fitted, at, say);
            }
            Dress(at, shell, say);
        }
        /// <summary>Whether this folder already has everything in a free shell. Its name isn't compared, because that may have been changed.</summary>
        static bool Holds(string folder, Item free)
        {
            using (var box = Finder.Open(free, Store.Work))
            {
                var v = new View(box, free.Root);
                return v.Names.Where(n => !new[] { "install.txt", "descript.txt", "delete.txt" }.Contains(n.ToLowerInvariant())).All(n =>
                {
                    var f = new FileInfo(System.IO.Path.Combine(folder, n.Replace('/', '\\')));
                    return f.Exists && f.Length == v.Read(n).Length;
                });
            }
        }
        /// <summary>SSP changes shells by name, so a name the ghost already has, or one that says nothing, gets its folder added.</summary>
        static byte[] Renamed(byte[] descript, string folder)
        {
            var one = Encoding.GetEncoding(28591);      // keeps every byte as it is, whatever the file's own encoding
            var end = folder.All(c => c < 128) ? " (" + folder + ")" : " 2";
            return one.GetBytes(new Regex(@"^((?:\xEF\xBB\xBF)?[ \t]*name[ \t]*,[^\r\n]*)", RegexOptions.Multiline | RegexOptions.IgnoreCase).Replace(one.GetString(descript), m => m.Value.TrimEnd() + end, 1));
        }

        /// <summary>Has an open ghost change into one of the shells in its folder.</summary>
        void Dress(string at, string shell, Action<string> say)
        {
            var name = NameIn(shell, "descript.txt");
            if (name == "") name = System.IO.Path.GetFileName(shell);
            say("Changing into " + name + "…");
            Change(() => Now().FirstOrDefault(o => SamePath(o.Path, at)), "shell", name, "currentghost.shelllist.current.name", say);
        }

        /// <summary>Opens a ghost in one of its outfits. pack: the outfit's own package, or null if it came with the ghost.</summary>
        public void Wear(Item ghost, string folderOrName, Item pack, bool ownBalloon, IEnumerable<Item> spare, Action<string> say)
        {
            var at = Load(ghost, false, ownBalloon, spare, say);
            Dress(at, pack != null ? Install(pack, at, say) : System.IO.Path.Combine(at, "shell", folderOrName), say);
        }
    }
}
