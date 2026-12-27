// Tries the real thing with a running copy of SSP: installs and opens items by name.
// Drive.exe <data folder> <SSP folder> <library folder> load|beside|balloon|wear|puton|raw|to <file name part> [<outfit file part>]
using System;
using System.Linq;
using System.Threading;
namespace GhostLibrary
{
    static class Drive
    {
        [STAThread]
        static int Main(string[] a)
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            Store.Home = a[0];
            var ssp = new Ssp(new Settings { Ssp = a[1] });
            // SSP runs only once, so a copy that's already open would get the commands meant for this one
            var other = Ssp.Now().FirstOrDefault(o => !o.Root.TrimEnd('\\').Equals(a[1].TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
            if (other != null) { Console.WriteLine("STOPPED: another SSP is open, in " + other.Root); return 2; }
            if (a[3] == "to") { foreach (var o in Ssp.Now().Where(x => x.Path.TrimEnd('\\').EndsWith(a[4], StringComparison.OrdinalIgnoreCase))) Console.WriteLine(o.Name + "\n" + Ssp.Raw(o, a[5].Replace("~", "\r\n"))); return 0; }
            if (a[3] == "raw") { foreach (var o in Ssp.Now()) Console.WriteLine(o.Name + " hwnd " + o.Window + "\n" + Ssp.Raw(o, a[4].Replace("~", "\r\n"))); return 0; }
            var l = new Library();
            l.Scan(ssp.GhostFolders, ssp.BalloonFolders, new[] { a[2] });
            while (l.Busy) Thread.Sleep(100);
            Func<string, string, Item> find = (kind, part) => l.Items.OrderByDescending(x => x.Installed).First(x => x.Kind == kind && (x.Path + (x.Installed ? "" : "|new")).Contains(part));
            Action<string> say = s => Console.WriteLine("  " + s);
            try
            {
                if (a[3] == "balloon") ssp.Balloon(find("balloon", a[4]), say);
                else if (a[3] == "wear") ssp.Wear(find("ghost", a[4]), "", find("shell", a[5]), true, l.Items.Where(x => x.Kind == "balloon"), say);
                else if (a[3] == "puton") ssp.PutOn(find("ghost", a[4]), find("shell", a[5]), true, l.Items.Where(x => x.Kind == "balloon"), say);
                else ssp.Load(find("ghost", a[4]), a[3] == "beside", true, l.Items.Where(x => x.Kind == "balloon"), say);
                Console.WriteLine("done");
            }
            catch (Unusable e) { Console.WriteLine("REFUSED: " + e.Message); }
            Thread.Sleep(2500);
            foreach (var o in Ssp.Now()) Console.WriteLine("  open: " + o.Name + " | " + o.Path + " | balloon " + ssp.Ask(o, "currentghost.balloon.name") + " | shell " + ssp.Ask(o, "currentghost.shelllist.current.name"));
            return 0;
        }
    }
}
