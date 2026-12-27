// Scans folders the way the menu does and writes what it found, for checking against the real library.
// Survey.exe <data folder> <result file> <folder>...
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Diagnostics;
namespace GhostLibrary
{
    static class Survey
    {
        static int Main(string[] a)
        {
            Store.Home = a[0];
            var l = new Library();
            var c = Stopwatch.StartNew();
            l.Scan(new string[0], new string[0], a.Skip(2));
            while (l.Busy) Thread.Sleep(200);
            var s = new StringBuilder();
            s.AppendLine("seconds " + c.Elapsed.TotalSeconds.ToString("0.0") + "  files " + l.Total);
            foreach (var g in l.Items.GroupBy(i => i.Kind)) s.AppendLine(g.Key + " " + g.Count() + ", without a preview " + g.Count(i => i.Thumb == "") + ", with programs " + g.Count(i => i.Programs.Count > 0) + ", repacked " + g.Count(i => !i.AsIs) + ", own balloon " + g.Count(i => i.OwnBalloon));
            foreach (var i in l.Items.OrderBy(i => i.Path, StringComparer.Ordinal)) s.AppendLine(string.Join("\t", "ITEM", i.Kind, i.Name, i.Sakura, i.Kero, i.Folder, i.Thumb, i.AsIs, i.Balloons.Count + "/" + i.BalloonName, i.Outfits.Count, i.Programs.Count, string.Join("|", i.Accepts), i.Blocked, i.Root, i.Inner, i.Path));
            foreach (var k in l.Skips) s.AppendLine("SKIP\t" + k.Why + "\t" + k.Path);
            File.WriteAllText(a[1], s.ToString(), new UTF8Encoding(false));
            return 0;
        }
    }
}
