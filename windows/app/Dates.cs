// When things were published, from ghost_database.xlsx if it's next to the library. Without it, the files inside give an estimate.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace GhostLibrary
{
    /// <summary>The earliest day that's known for something, and how it's known.</summary>
    public struct Release { public DateTime Day; public string Why; }

    class Dates
    {
        const string FileName = "ghost_database.xlsx", Beside = "ghost_library";      // its files are listed by their place in this folder
        const string Rebuilt = "_rebuilt_from_updates";         // the day such an archive was put together isn't when it came out
        class Row { public string Name, Author, Basis, Path; public DateTime Day, Saved; }
        class Pack { public string Name, Author; public DateTime Archived; }
        string from = "", folder = "";
        DateTime stamp;
        readonly Dictionary<string, Row> files = new Dictionary<string, Row>();
        readonly Dictionary<string, List<Row>> names = new Dictionary<string, List<Row>>();
        readonly Dictionary<string, Pack> packs = new Dictionary<string, Pack>();
        public int Count { get { return names.Values.Sum(l => l.Count); } }

        /// <summary>Reads the database that belongs to these folders. It gives back the one from before if nothing changed, or if the new one can't be read.</summary>
        public static Dates Find(IEnumerable<string> folders, Dates before)
        {
            foreach (var f in folders)
            {
                var d = new DirectoryInfo(f);
                for (int up = 0; d != null && up < 4; up++, d = d.Parent)
                {
                    var path = Path.Combine(d.FullName, FileName);
                    try
                    {
                        if (!File.Exists(path)) continue;
                        var t = File.GetLastWriteTimeUtc(path);
                        if (before.from == path && before.stamp == t) return before;
                        var r = new Dates { from = path, stamp = t, folder = Path.Combine(d.FullName, Beside) + "\\" };
                        r.Read(path);
                        return r;
                    }
                    catch (IOException) { return before; }
                    catch (UnauthorizedAccessException) { return before; }
                    catch (InvalidDataException) { return before; }
                    catch (XmlException) { return before; }
                }
            }
            return before.from == "" ? before : new Dates();
        }

        void Read(string path)
        {
            // Copied to memory at once, so the file is free again for whatever rebuilds it
            var all = new MemoryStream();
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) f.CopyTo(all);
            all.Position = 0;
            using (var zip = new ZipArchive(all, ZipArchiveMode.Read))
            {
                var words = Words(zip);
                Table(zip, words, "Ghosts", new[] { "Name", "Author", "Published (best known)", "What that date is", "Our file", "Downloaded on" }, c =>
                {
                    var r = new Row { Name = c[0], Author = c[1], Day = Day(c[2]), Basis = c[3], Path = Place(c[4]), Saved = Day(c[5]) };
                    if (r.Day == DateTime.MinValue) return;
                    if (r.Path != "") files[r.Path] = r;
                    var k = Text.Fold(r.Name);
                    List<Row> l;
                    if (k == "") return;
                    if (!names.TryGetValue(k, out l)) names[k] = l = new List<Row>();
                    l.Add(r);
                });
                Table(zip, words, "Packages we have", new[] { "Name", "Author", "Archive copy of", "File in ghost_library" }, c =>
                {
                    if (c[3] != "") packs[Place(c[3])] = new Pack { Name = c[0], Author = c[1], Archived = Day(c[2]) };
                });
            }
        }
        static string Place(string s) { return s.Replace('/', '\\').ToLowerInvariant(); }
        static DateTime Day(string s)
        {
            DateTime d;
            return DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out d) && d.Year > 1997 && d <= DateTime.Now ? d : DateTime.MinValue;
        }

        // ---- the spreadsheet ----

        static XmlReader Open(ZipArchive zip, string name)
        {
            var e = zip.GetEntry(name);
            if (e == null) throw new InvalidDataException(name);
            return XmlReader.Create(e.Open(), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CloseInput = true });
        }
        /// <summary>The list of texts that Excel makes when it saves a file. The project's own scripts write none.</summary>
        static List<string> Words(ZipArchive zip)
        {
            var l = new List<string>();
            if (zip.GetEntry("xl/sharedStrings.xml") == null) return l;
            using (var x = Open(zip, "xl/sharedStrings.xml"))
                while (x.Read()) if (x.NodeType == XmlNodeType.Element && x.LocalName == "si") using (var part = x.ReadSubtree()) l.Add(Said(part));
            return l;
        }
        static string Said(XmlReader x)
        {
            var s = new StringBuilder();
            bool on = false;
            while (x.Read())
            {
                if (x.NodeType == XmlNodeType.Element) on = (x.LocalName == "t" || x.LocalName == "v") && !x.IsEmptyElement;
                else if (x.NodeType == XmlNodeType.EndElement) on = false;
                else if (on && (x.NodeType == XmlNodeType.Text || x.NodeType == XmlNodeType.SignificantWhitespace || x.NodeType == XmlNodeType.Whitespace || x.NodeType == XmlNodeType.CDATA)) s.Append(x.Value);
            }
            return s.ToString();
        }
        static void Table(ZipArchive zip, List<string> words, string sheet, string[] columns, Action<string[]> row)
        {
            string id = null, at = null;
            using (var x = Open(zip, "xl/workbook.xml"))
                while (x.Read()) if (x.NodeType == XmlNodeType.Element && x.LocalName == "sheet" && x.GetAttribute("name") == sheet) id = x.GetAttribute("id", "http://schemas.openxmlformats.org/officeDocument/2006/relationships");
            using (var x = Open(zip, "xl/_rels/workbook.xml.rels"))
                while (x.Read()) if (x.NodeType == XmlNodeType.Element && x.LocalName == "Relationship" && x.GetAttribute("Id") == id) at = x.GetAttribute("Target");
            if (id == null || at == null) throw new InvalidDataException(sheet);
            int[] where = null;
            using (var x = Open(zip, at[0] == '/' ? at.Substring(1) : "xl/" + at))
                while (x.Read())
                {
                    if (x.NodeType != XmlNodeType.Element || x.LocalName != "row") continue;
                    var cells = new Dictionary<int, string>();
                    using (var part = x.ReadSubtree())
                        while (part.Read())
                        {
                            if (part.NodeType != XmlNodeType.Element || part.LocalName != "c") continue;
                            int n = 0;
                            foreach (var c in part.GetAttribute("r") ?? "") { if (c < 'A' || c > 'Z') break; n = n * 26 + c - 'A' + 1; }
                            var kind = part.GetAttribute("t");
                            string v;
                            using (var cell = part.ReadSubtree()) v = Said(cell);
                            int k;
                            if (kind == "s") v = int.TryParse(v, out k) && k >= 0 && k < words.Count ? words[k] : "";
                            cells[n] = v;
                        }
                    if (where == null)
                    {
                        where = columns.Select(c => cells.Where(p => p.Value == c).Select(p => p.Key).FirstOrDefault()).ToArray();
                        if (where.Contains(0)) throw new InvalidDataException(sheet + ": " + columns[Array.IndexOf(where, 0)]);
                    }
                    else row(where.Select(n => { string v; return cells.TryGetValue(n, out v) ? v.Trim() : ""; }).ToArray());
                }
        }

        // ---- looking something up ----

        /// <summary>The earliest day known for these versions of one thing. crowded: the files with several ghosts, whose rows can't say which one is meant.</summary>
        public Release Of(List<Item> versions, HashSet<string> crowded)
        {
            var best = new Release { Why = "" };
            if (versions[0].Kind == "ghost")
            {
                var rows = versions.Select(i => { Row r; return !crowded.Contains(i.Path) && files.TryGetValue(Key(i), out r) ? r : null; }).Where(r => r != null).ToList();
                if (rows.Count == 0) rows = versions.Select(i => Named(i, crowded)).Where(r => r != null).Take(1).ToList();
                var one = rows.Where(r => !(r.Path.Contains(Rebuilt) && r.Basis.StartsWith("Estimate", StringComparison.Ordinal) && r.Day >= r.Saved)).OrderBy(r => r.Day).FirstOrDefault();
                if (one != null) best = new Release { Day = one.Day, Why = Say(one.Basis) };
            }
            if (best.Day == DateTime.MinValue)
            {
                var own = versions.Where(i => !i.Installed).DefaultIfEmpty(versions[0]).Select(i => i.Date).Where(d => d.Year > 1997).ToList();      // installing can change the dates
                if (own.Count > 0) best = new Release { Day = own.Min().ToLocalTime(), Why = Say("Estimate") };
            }
            // It was out by the day archive.org saved it, whatever the files say
            var saved = versions.Select(i => { Pack p; return packs.TryGetValue(Key(i), out p) ? p.Archived : DateTime.MinValue; }).Where(d => d != DateTime.MinValue).DefaultIfEmpty().Min();
            if (saved != DateTime.MinValue && (best.Day == DateTime.MinValue || saved < best.Day.Date)) best = new Release { Day = saved, Why = "the day archive.org saved it, so it's at least this old" };
            return best;
        }
        string Key(Item i) { return folder != "" && i.Path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) ? Place(i.Path.Substring(folder.Length)) : ""; }

        /// <summary>The one row with this ghost's name, unless its author is somebody else.</summary>
        Row Named(Item i, HashSet<string> crowded)
        {
            Pack p;
            var r = Named(i.Name, i.Author);
            return r == null && !crowded.Contains(i.Path) && packs.TryGetValue(Key(i), out p) ? Named(p.Name, p.Author) : r;
        }
        Row Named(string name, string author)
        {
            List<Row> l;
            if (!names.TryGetValue(Text.Fold(name), out l)) return null;
            string a = Text.Fold(author);
            var fits = l.Where(r => { var b = Text.Fold(r.Author); return a == "" || b == "" || a.Contains(b) || b.Contains(a); }).ToList();
            return fits.Count == 1 ? fits[0] : null;
        }
        static readonly Regex listed = new Regex(@"^Date of the version listed by (.+?); may have come out earlier$", RegexOptions.CultureInvariant);
        static string Say(string basis)
        {
            if (basis.StartsWith("Estimate", StringComparison.Ordinal)) return "estimated from the files inside";
            var m = listed.Match(basis);
            return m.Success ? "or earlier: the version " + m.Groups[1].Value + " listed" : Text.Cut(basis, 90);
        }
    }
}
