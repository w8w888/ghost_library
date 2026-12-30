// Runs the tar.exe that comes with Windows. It's handed the package already open, as its input. So there's no copy, which
// the virus checker would inspect for longer than everything else takes, and no file name, which it can't use if it's Japanese.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace GhostLibrary
{
    static class Tar
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Startup { public int Size; public IntPtr A, Desktop, Title; public int X, Y, W, H, Columns, Rows, Fill, Flags; public short Show, B; public IntPtr C, In, Out, Error; }
        [StructLayout(LayoutKind.Sequential)]
        struct Started { public IntPtr Process, Thread; public int Id, ThreadId; }
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CreateProcessW(string program, StringBuilder line, IntPtr a, IntPtr b, bool inherit, uint flags, IntPtr environment, string folder, ref Startup s, out Started p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
        [DllImport("kernel32.dll")] static extern bool SetHandleInformation(SafeHandle h, uint mask, uint flags);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out uint code);
        [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr h, uint code);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        static readonly object starting = new object();     // so one tar.exe doesn't inherit what's meant for another

        /// <summary>Runs it in a folder. True if all went well.</summary>
        /// <param name="answer">The file its answer goes to, or null.</param>
        /// <param name="wait">Asked every tenth of a second. It can throw to give up, which ends tar.exe.</param>
        public static bool Run(string folder, string arguments, FileStream package, string answer, Action wait)
        {
            var tar = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess ? "Sysnative" : "System32", "tar.exe");
            if (!File.Exists(tar)) throw new Unusable("This Windows has no tar.exe, which is needed for lzh, rar, 7z, cab and exe files");
            package.Seek(0, SeekOrigin.Begin);
            package.Flush();                                // tar.exe reads from where the file really is, not where .NET thinks
            Started p;
            using (var nothing = CreateFileW("NUL", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            using (var to = answer == null ? null : new FileStream(answer, FileMode.Create, FileAccess.Write))
            {
                var all = new SafeHandle[] { package.SafeFileHandle, to == null ? nothing : to.SafeFileHandle, nothing };
                var s = new Startup { Size = Marshal.SizeOf(typeof(Startup)), Flags = 0x100, In = all[0].DangerousGetHandle(), Out = all[1].DangerousGetHandle(), Error = all[2].DangerousGetHandle() };
                lock (starting)
                {
                    foreach (var h in all) SetHandleInformation(h, 1, 1);
                    bool ok = CreateProcessW(tar, new StringBuilder("tar.exe " + arguments), IntPtr.Zero, IntPtr.Zero, true, 0x08000000 | 0x4000, IntPtr.Zero, folder, ref s, out p);      // no window, below normal priority
                    int why = Marshal.GetLastWin32Error();
                    foreach (var h in all) SetHandleInformation(h, 1, 0);
                    if (!ok) throw new IOException("tar.exe didn't start (" + why + ")");
                }
            }
            CloseHandle(p.Thread);
            try
            {
                while (WaitForSingleObject(p.Process, 100) != 0) wait();
                uint code;
                return GetExitCodeProcess(p.Process, out code) && code == 0;
            }
            catch { TerminateProcess(p.Process, 1); WaitForSingleObject(p.Process, 5000); throw; }
            finally { CloseHandle(p.Process); }
        }
    }
}
