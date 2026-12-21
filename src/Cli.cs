// Command line mode: handy for scripting and for testing the update engine without the window.
//   ClashPointGames-Launcher.exe --cli list | check | install <id> | uninstall <id> | self-check
using System;
using System.Linq;
using System.Runtime.InteropServices;

namespace ClashPoint
{
    public static class Cli
    {
        [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);

        public static int Run(string[] a)
        {
            try { AttachConsole(-1); } catch { }
            string cmd = a.Length > 1 ? a[1].ToLowerInvariant() : "list";
            Library lib = new Library();
            lib.LoadCatalog();
            Console.WriteLine("Catalog: " + lib.CatalogSource + (lib.CatalogError != null ? " (" + lib.CatalogError + ")" : ""));
            if (cmd == "self-check")
            {
                lib.CheckLauncher();
                Console.WriteLine("Launcher " + Const.Version + ", latest " + (lib.LauncherLatest != null ? lib.LauncherLatest.Tag : "?") +
                    (SelfUpdate.IsNewer(lib.LauncherLatest) ? " -> update available" : " -> up to date") + (lib.LauncherError != null ? " [" + lib.LauncherError + "]" : ""));
                return 0;
            }
            lib.CheckAll();
            if (cmd == "list" || cmd == "check")
            {
                foreach (Entry e in lib.Entries)
                {
                    string state = e.P.ComingSoon && e.Inst == null ? "coming soon" : e.Inst == null ? "not installed" : e.UpdateAvailable ? "update available" : "installed";
                    Console.WriteLine(string.Format("{0,-14} {1,-22} {2,-18} installed={3,-10} latest={4,-10} {5}", e.P.Id, e.P.Name, state,
                        e.Inst != null ? e.Inst.Version : "-", e.Latest != null ? e.Latest.Tag : "-", e.CheckError != null ? "[" + e.CheckError + "]" : ""));
                }
                return 0;
            }
            string id = a.Length > 2 ? a[2].ToLowerInvariant() : "";
            Entry en = lib.Find(id);
            if (en == null) { Console.WriteLine("Unknown project: " + id); return 2; }
            if (cmd == "install" || cmd == "update")
            {
                if (en.Latest == null) { Console.WriteLine("No release available: " + en.CheckError); return 3; }
                if (en.Inst != null && !en.UpdateAvailable && cmd == "update") { Console.WriteLine("Already up to date (" + en.Inst.Version + ")."); return 0; }
                lib.Install(en);
                while (en.Job == null || !en.Job.Finished)
                {
                    System.Threading.Thread.Sleep(200);
                    if (en.Job != null) Console.Write("\r" + en.Job.Phase + " " + Util.Bytes(en.Job.Done) + " / " + Util.Bytes(en.Job.Total) + "      ");
                }
                Console.WriteLine();
                if (en.LastError != null) { Console.WriteLine("FAILED: " + en.LastError); return 1; }
                Console.WriteLine("Installed " + en.P.Name + " " + en.Inst.Version + (en.Inst.Verified ? " (SHA-256 verified)" : " (no checksum published)") + " -> " + en.Inst.Dir);
                return 0;
            }
            if (cmd == "uninstall")
            {
                lib.Uninstall(en);
                Console.WriteLine("Removed " + en.P.Name);
                return 0;
            }
            Console.WriteLine("Usage: --cli list | check | install <id> | update <id> | uninstall <id> | self-check");
            return 2;
        }
    }
}
