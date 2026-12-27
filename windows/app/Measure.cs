// What a package is like inside: its size, its date, and how many poses and how much dialogue it has.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace GhostLibrary
{
    static class Measure
    {
        static readonly Regex picture = new Regex(@"^surface0*([0-9]+)\.(png|bmp|gif|jpg|dgp|ddp)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex defined = new Regex(@"^\s*surface0*([0-9]+)\s*(\{|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex script = new Regex(@"^ghost/master/.*\.(txt|dic|kis|ayc|lua)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex notScript = new Regex(@"(^|/)(descript|install|readme|updates2?|delete|thumbnail|license|surfaces?|profile/.*)[^/]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex drawn = new Regex(@"\.(png|bmp|gif|jpg|pna|dgp|ddp)$|(^|/)(descript|install|readme|surfaces?)[^/]*\.txt$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static void Fill(Item i, View v, bool unpacked)
        {
            i.Size = v.Names.Sum(n => v.Box.Weight(v.Root + n));
            // An unpacked ghost also has what it has saved since, which says nothing about when it was made
            var dates = v.Names.Where(n => !unpacked || drawn.IsMatch(n)).Select(n => v.Box.DateOf(v.Root + n)).ToList();
            i.Date = dates.DefaultIfEmpty().Max();
            // Midnight on one day for every file is when somebody packed it again, such as an archive rebuilt from a ghost's updates
            if (dates.Count > 3 && i.Date.TimeOfDay == TimeSpan.Zero && dates.All(d => d == i.Date)) i.Date = DateTime.MinValue;
            if (i.Date != DateTime.MinValue) i.Date = DateTime.SpecifyKind(i.Date, DateTimeKind.Local);
            if (i.Kind == "balloon") return;
            var at = i.Kind == "shell" ? v : v.In("shell/" + (i.Outfits.Count > 0 ? i.Outfits[0].Folder : "master"));
            var poses = new HashSet<string>(at.Names.Select(n => picture.Match(n)).Where(m => m.Success).Select(m => m.Groups[1].Value));
            foreach (var n in at.Names.Where(n => n.IndexOf('/') < 0 && n.StartsWith("surfaces", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)))
                foreach (var line in Text.Lines(Text.Decode(at.Read(n)))) { var m = defined.Match(line); if (m.Success) poses.Add(m.Groups[1].Value); }
            i.Poses = poses.Count;
            if (i.Kind == "ghost") i.Script = v.Names.Where(n => script.IsMatch(n) && !notScript.IsMatch(n)).Sum(n => v.Box.Weight(v.Root + n));
        }
    }
}
