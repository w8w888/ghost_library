// Drawing the characters of a shell as they stand when nothing is happening: surfaces.txt elements,
// the clothes that are on by default, and animations that always show something.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace GhostLibrary
{
    class Shell
    {
        class Part { public string Method, File; public int Surface, X, Y; }
        class Motion { public string Interval = ""; public bool Behind; public readonly SortedDictionary<int, Part> Parts = new SortedDictionary<int, Part>(); }
        class Surface
        {
            public readonly SortedDictionary<int, Part> Elements = new SortedDictionary<int, Part>();
            public readonly SortedDictionary<int, Motion> Motions = new SortedDictionary<int, Motion>();
        }
        const RegexOptions Plain = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;
        static readonly Regex picture = new Regex(@"^surface0*([0-9]{1,9})\.(png|bmp|gif|jpg)$", Plain);
        static readonly Regex element = new Regex(@"^element([0-9]{1,6})\s*,\s*([^,]*),([^,]+),\s*([+-]?[0-9]+)?[^,]*,?\s*([+-]?[0-9]+)?", Plain);
        static readonly Regex interval = new Regex(@"^(?:animation)?([0-9]{1,6})\.?interval\s*,\s*(.+)$", Plain);
        static readonly Regex option = new Regex(@"^(?:animation)?([0-9]{1,6})\.?option\s*,\s*(.+)$", Plain);
        static readonly Regex newPattern = new Regex(@"^animation([0-9]{1,6})\.pattern([0-9]{1,6})\s*,\s*([a-z\-]+)\s*,\s*(.*)$", Plain);
        static readonly Regex oldPattern = new Regex(@"^(?:animation)?([0-9]{1,6})\.?pattern([0-9]{1,6})\s*,\s*(-?[0-9]+)\s*,\s*[^,]*,\s*([a-z\-]+)\s*(?:,\s*(.*))?$", Plain);

        readonly View v;
        readonly Dictionary<string, string> d;
        readonly bool ownAlpha;
        readonly Dictionary<int, string> files = new Dictionary<int, string>();
        readonly Dictionary<int, Surface> surfaces = new Dictionary<int, Surface>();
        readonly Dictionary<string, int> aliases = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<int, Pic> made = new Dictionary<int, Pic>();
        bool lowInFront;

        /// <summary>v: the shell's own folder.</summary>
        public Shell(View v)
        {
            this.v = v;
            d = v.Pairs("descript.txt");
            var own = d.Get("seriko.use_self_alpha").ToLowerInvariant();
            ownAlpha = own == "1" || own == "true" || own == "full";
            foreach (var n in v.Names) { var m = picture.Match(n); if (m.Success && !files.ContainsKey(Int(m.Groups[1].Value))) files[Int(m.Groups[1].Value)] = n; }
            foreach (var n in v.Names.Where(n => Regex.IsMatch(n, @"^(surfaces[^/]*|alias)\.txt$", Plain)).OrderBy(n => n.ToLowerInvariant() == "surfaces.txt" ? 0 : 1).ThenBy(n => n, StringComparer.OrdinalIgnoreCase)) Parse(Text.Decode(v.Read(n)));
        }
        static int Int(string s) { int n; return int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n) ? n : 0; }

        /// <summary>'surface0,surface5-8,!surface6' -> 0, 5, 7, 8.</summary>
        static HashSet<int> Numbers(string text)
        {
            HashSet<int> yes = new HashSet<int>(), no = new HashSet<int>();
            foreach (var part in text.Split(','))
            {
                var m = Regex.Match(part, @"^\s*(!?)\s*(?:surface(?:\.append)?)?\s*([0-9]{1,9})(?:\s*-\s*(?:surface)?([0-9]{1,9}))?\s*$", Plain);
                if (!m.Success) continue;
                int a = Int(m.Groups[2].Value), z = m.Groups[3].Success ? Int(m.Groups[3].Value) : a;
                (m.Groups[1].Value != "" ? no : yes).UnionWith(Enumerable.Range(Math.Min(a, z), Math.Min(Math.Abs(z - a), 9999) + 1));
            }
            yes.ExceptWith(no);
            return yes;
        }

        void Parse(string text)
        {
            var heading = "";
            List<Surface> block = null;
            string alias = null;
            bool inside = false, about = false;
            foreach (var raw in Text.Lines(text))
            {
                var line = Regex.Replace(raw, @"(^|\s)//.*$", "").Trim();
                if (line == "") continue;
                if (!inside)
                {
                    int brace = line.IndexOf('{');
                    if (brace < 0) { heading = heading.EndsWith(",", StringComparison.Ordinal) ? heading + line : line; continue; }
                    if (brace > 0) heading = heading.EndsWith(",", StringComparison.Ordinal) ? heading + line.Substring(0, brace) : line.Substring(0, brace);
                    heading = heading.Trim();
                    inside = true;
                    block = null; alias = null; about = heading.ToLowerInvariant() == "descript";
                    var a = Regex.Match(heading, @"^(sakura|kero|char([0-9]+))\.surface\.alias$", Plain);
                    if (a.Success) alias = Who(a.Groups[1].Value.ToLowerInvariant());
                    else if (Regex.IsMatch(heading, @"^surface(\.append)?\s*[0-9]", Plain))
                    {
                        bool append = heading.StartsWith("surface.append", StringComparison.OrdinalIgnoreCase);
                        block = new List<Surface>();
                        foreach (var n in Numbers(heading))
                        {
                            Surface s;
                            if (!surfaces.TryGetValue(n, out s))
                            {
                                if (append && !files.ContainsKey(n)) continue;      // it only adds to surfaces that exist
                                surfaces[n] = s = new Surface();
                            }
                            block.Add(s);
                        }
                    }
                    heading = "";
                    line = line.Substring(brace + 1).Trim();
                    if (line == "") continue;
                }
                if (line.StartsWith("}", StringComparison.Ordinal)) { inside = false; block = null; alias = null; about = false; continue; }
                if (about) { if (Regex.IsMatch(line, @"^animation-sort\s*,\s*ascend", Plain)) lowInFront = true; }
                else if (alias != null)
                {
                    var m = Regex.Match(line, @"^(.+?)\s*,\s*\[\s*([0-9]{1,9})", Plain);
                    if (m.Success && !aliases.ContainsKey(alias + m.Groups[1].Value)) aliases[alias + m.Groups[1].Value] = Int(m.Groups[2].Value);
                }
                else if (block != null) foreach (var s in block) Line(s, line);
            }
        }

        static Motion In(Surface s, string id) { Motion m; if (!s.Motions.TryGetValue(Int(id), out m)) s.Motions[Int(id)] = m = new Motion(); return m; }
        static void Line(Surface s, string line)
        {
            Match m;
            if ((m = element.Match(line)).Success)
                s.Elements[Int(m.Groups[1].Value)] = new Part { Method = m.Groups[2].Value.Trim().ToLowerInvariant(), File = m.Groups[3].Value.Trim().Trim('"').Replace('\\', '/'), X = Int(m.Groups[4].Value), Y = Int(m.Groups[5].Value) };
            else if ((m = interval.Match(line)).Success) In(s, m.Groups[1].Value).Interval = m.Groups[2].Value.Trim().ToLowerInvariant();
            else if ((m = option.Match(line)).Success) In(s, m.Groups[1].Value).Behind = m.Groups[2].Value.ToLowerInvariant().Contains("background");
            else if ((m = newPattern.Match(line)).Success)
            {
                var a = m.Groups[4].Value.Split(',').Select(x => x.Trim()).ToArray();
                In(s, m.Groups[1].Value).Parts[Int(m.Groups[2].Value)] = new Part { Method = m.Groups[3].Value.ToLowerInvariant(), Surface = Int(a[0]), X = a.Length > 2 ? Int(a[2]) : 0, Y = a.Length > 3 ? Int(a[3]) : 0 };
            }
            else if ((m = oldPattern.Match(line)).Success)
            {
                var a = m.Groups[5].Value.Split(',').Select(x => x.Trim()).ToArray();
                In(s, m.Groups[1].Value).Parts[Int(m.Groups[2].Value)] = new Part { Method = m.Groups[4].Value.ToLowerInvariant(), Surface = Int(m.Groups[3].Value), X = Int(a[0]), Y = a.Length > 1 ? Int(a[1]) : 0 };
            }
        }

        Pic File(string name)
        {
            if (!v.Has(name))
            {
                var found = new[] { ".png", ".bmp", ".gif", ".jpg" }.Select(e => name + e).FirstOrDefault(v.Has);
                if (found == null) return null;
                name = found;
            }
            int dot = name.LastIndexOf('.');
            return Pic.Load(v.Read(name), ownAlpha || dot < 0 ? null : v.Read(name.Substring(0, dot) + ".pna"), ownAlpha);
        }

        /// <summary>A surface without its animations.</summary>
        Pic Base(int n)
        {
            Pic p;
            if (made.TryGetValue(n, out p)) return p;
            Surface s;
            surfaces.TryGetValue(n, out s);
            string file;
            if ((s == null || !s.Elements.ContainsKey(0)) && files.TryGetValue(n, out file)) p = File(file);
            if (s != null)
                foreach (var e in s.Elements.Values)
                {
                    var part = File(e.File);
                    if (part == null) continue;
                    if (p == null && e.X == 0 && e.Y == 0) { p = part; continue; }
                    p = p == null ? new Pic(Math.Max(1, part.W + Math.Max(0, e.X)), Math.Max(1, part.H + Math.Max(0, e.Y))) : p.Room(part.W + e.X, part.H + e.Y).Copy();
                    p.Put(part, e.X, e.Y, Method(e.Method));
                }
            return made[n] = p;
        }
        static string Method(string m)
        {
            m = m.Replace("-", "");
            return m == "overlayfast" || m == "replace" || m == "interpolate" || m == "reduce" || m == "overlaymultiply" ? m : m == "blendmultiply" ? "overlaymultiply" : "overlay";
        }

        static string Who(string name) { return name == "char0" ? "sakura" : name == "char1" ? "kero" : name; }

        /// <summary>The numbers of the clothes and accessories that are on when the ghost starts.</summary>
        HashSet<int> Worn(string who)
        {
            var names = new[] { who, who == "sakura" ? "char0" : "char1" };
            var on = new HashSet<int>();
            var first = new SortedDictionary<int, string>();       // the category of each part
            var must = new HashSet<string>();
            foreach (var p in d)
            {
                var m = Regex.Match(p.Key, @"^(sakura|kero|char[01])\.bind(group|option)([0-9]{1,6})\.(\w+)$", Plain);
                if (!m.Success || !names.Contains(m.Groups[1].Value.ToLowerInvariant())) continue;
                int id = Int(m.Groups[3].Value);
                var what = m.Groups[4].Value.ToLowerInvariant();
                if (m.Groups[2].Value.ToLowerInvariant() == "option") { var a = p.Value.Split(','); if (what == "group" && a.Length > 1 && a[1].ToLowerInvariant().Contains("mustselect")) must.Add(a[0].Trim()); }
                else if (what == "name") first[id] = p.Value.Split(',')[0].Trim();
                else if (what == "default" && Int(p.Value) == 1) on.Add(id);
            }
            foreach (var c in must) if (!first.Any(f => f.Value == c && on.Contains(f.Key)) && first.Any(f => f.Value == c)) on.Add(first.First(f => f.Value == c).Key);
            foreach (var id in on.ToArray())
                foreach (var name in names) foreach (var more in d.Get(name + ".bindgroup" + id + ".addid").Split(',')) if (more.Trim() != "") on.Add(Int(more));
            return on;
        }

        Pic Dressed(int n, string who)
        {
            var p = Base(n);
            Surface s;
            if (!surfaces.TryGetValue(n, out s) || s.Motions.Count == 0) return p;
            var on = Worn(who);
            Pic behind = null;
            var order = lowInFront ? s.Motions.Reverse() : s.Motions;       // later ones are drawn on top
            foreach (var m in order)
            {
                var kinds = m.Value.Interval.Split('+').Select(k => k.Split(',')[0].Trim()).ToArray();
                if (kinds.Contains("bind") && !on.Contains(m.Key)) continue;
                var parts = m.Value.Parts.Values.ToList();
                if (parts.Count == 0) continue;
                // Clothes show all their parts at once. Others show the picture they start with or stop on.
                if (kinds.Length == 1 && kinds[0] == "bind") { }
                else if (kinds.Contains("always")) parts = parts.Take(1).ToList();
                else if (kinds.Contains("runonce")) parts = parts.Skip(parts.Count - 1).ToList();
                else continue;
                foreach (var a in parts) Add(ref p, ref behind, a, m.Value.Behind, s, on, 0);
            }
            if (behind == null) return p;
            if (p != null) { behind = behind.Room(p.W, p.H); behind.Put(p, 0, 0, "overlay"); }
            return behind;
        }
        void Add(ref Pic p, ref Pic behind, Part a, bool back, Surface s, HashSet<int> on, int deep)
        {
            if (a.Method == "insert")
            {
                Motion other;
                if (deep < 4 && on.Contains(a.Surface) && s.Motions.TryGetValue(a.Surface, out other)) foreach (var b in other.Parts.Values) Add(ref p, ref behind, b, back, s, on, deep + 1);
                return;
            }
            if (a.Surface < 0 || a.Method == "move" || a.Method.StartsWith("start", StringComparison.Ordinal) || a.Method.StartsWith("stop", StringComparison.Ordinal) || a.Method.StartsWith("alternative", StringComparison.Ordinal)) return;
            var pic = Base(a.Surface);
            if (pic == null) return;
            if (a.Method == "base" && !back) { p = pic; return; }
            var under = back ? behind : p;
            under = (under ?? new Pic(1, 1)).Room(pic.W + a.X, pic.H + a.Y).Copy();
            under.Put(pic, a.X, a.Y, Method(a.Method));
            if (back) behind = under; else p = under;
        }

        /// <summary>who: "sakura" or "kero". Null if that side has nothing to show.</summary>
        public Pic Character(string who)
        {
            int usual = who == "sakura" ? 0 : 10, n = d.Number(who + ".seriko.defaultsurface", d.Number(who == "sakura" ? "char0.seriko.defaultsurface" : "char1.seriko.defaultsurface", usual)), to;
            if (n < 0) return null;
            if (aliases.TryGetValue(who + n, out to)) n = to;
            var p = Dressed(n, who);
            if (p != null) p = p.Trim();
            if (p != null || who != "sakura") return p;
            // Some shells have no surface 0, or keep it empty until the ghost picks another
            foreach (var other in files.Keys.Union(surfaces.Keys).Where(x => x != n && x != 10 && x != 11).OrderBy(x => x).Take(12))
            {
                p = Dressed(other, who);
                if (p != null && (p = p.Trim()) != null && p.W >= 24 && p.H >= 24) return p;
            }
            return null;
        }

        /// <summary>The partner on the left and the main character on the right, as SSP places them.</summary>
        public Pic[] Characters() { return new[] { Character("kero"), Character("sakura") }; }
    }
}
