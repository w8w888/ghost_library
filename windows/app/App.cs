// Starts the menu. Only one is open at a time: starting it again brings it to the front.
using System;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("Ghost Library")]
[assembly: AssemblyProduct("Ghost Library")]
[assembly: AssemblyDescription("Shows your ghosts and balloons as pictures, and opens the one you pick in SSP")]
[assembly: AssemblyVersion(GhostLibrary.Edition.Version + ".0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace GhostLibrary
{
    static class App
    {
        [STAThread]
        static void Main()
        {
            bool first;
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, "GhostLibrary.Show", out first))
            {
                if (!first) { show.Set(); return; }
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                Theme.Load();
                if (System.IO.Directory.Exists(Store.Work))
                {
                    var left = System.IO.Directory.GetFileSystemEntries(Store.Work);        // from when it was closed while unpacking. Listed first, so nothing the new scan makes is taken
                    new Thread(() => { foreach (var f in left) Box.Discard(f); }) { IsBackground = true }.Start();
                }
                var w = new Main(Store.Load<Settings>("settings.json"));
                app.DispatcherUnhandledException += (o, e) =>
                {
                    e.Handled = true;
                    w.Say("Something went wrong: " + e.Exception.Message);
                };
                var wait = ThreadPool.RegisterWaitForSingleObject(show, (o, late) => app.Dispatcher.BeginInvoke((Action)w.Front), null, -1, false);
                app.Run(w.Window);
                wait.Unregister(null);
            }
        }
    }
}
