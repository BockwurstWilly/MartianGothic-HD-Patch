using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace MartianGothicHD
{
    /// <summary>
    /// MartianGothicHD_Setup.exe [/install | /uninstall] [/dir="..."] [/source="CD drive, folder, .iso or .cue"] [/silent] [/nodesktop] [/nostartmenu] [/waitpid=N] [/restart] [/lang=de|en]
    /// </summary>
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                return Run(args);
            }
            finally
            {
                if (Has(args, "/fromtemp"))
                    Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 >nul & del \"" + Application.ExecutablePath + "\"")
                    {
                        CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden,
                        UseShellExecute = false,
                    });
            }
        }

        static int Run(string[] args)
        {
            // without this Windows renders at 96 dpi and stretches the bitmap (blurry at 150 / 200 %)
            BladeDpi.Enable();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            foreach (var a in args)
                if (a.StartsWith("/lang=", StringComparison.OrdinalIgnoreCase))
                    T.SetLanguage(a.Substring(6));

            var waitPidStr = Arg(args, "/waitpid=");
            int waitPid;
            if (!string.IsNullOrEmpty(waitPidStr) && int.TryParse(waitPidStr, out waitPid))
            {
                try
                {
                    using (var p = Process.GetProcessById(waitPid))
                        p.WaitForExit(60000);
                }
                catch (Exception) { }
            }

            bool silent = Has(args, "/silent");
            bool install = Has(args, "/install");
            bool uninstall = Has(args, "/uninstall");
            bool restart = Has(args, "/restart");
            var dir = Arg(args, "/dir=") ?? FindDir();

            // When uninstalling from inside _HDPatch, relaunch from a temp copy so _HDPatch can be deleted cleanly
            var exeDir = Path.GetDirectoryName(Application.ExecutablePath);
            if (uninstall && dir != null && !Has(args, "/fromtemp") &&
                string.Equals(Path.GetFileName(exeDir), Game.PatchDir, StringComparison.OrdinalIgnoreCase))
            {
                var tmp = Path.Combine(Path.GetTempPath(), "MartianGothicHD_Uninstall.exe");
                File.Copy(Application.ExecutablePath, tmp, true);
                var rest = string.Join(" ", args.Where(a => !a.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase)).Select(Quote))
                    + " /fromtemp /dir=\"" + dir + "\"";
                Process.Start(new ProcessStartInfo(tmp, rest) { UseShellExecute = false });
                return 0;
            }

            if (silent && (install || uninstall))
            {
                var logPath = Path.Combine(Path.GetTempPath(), "MartianGothicHD_Setup.log");
                using (var w = new StreamWriter(logPath, false, new System.Text.UTF8Encoding(true)))
                {
                    try
                    {
                        if (dir == null) throw new InvalidOperationException(T.Get("err_nogame"));
                        var inst = new Installer(line => { w.WriteLine(line); w.Flush(); });
                        var srcArg = Arg(args, "/source=");
                        if (install && srcArg != null && !Game.IsGameDir(dir))
                        {
                            using (var src = GameSource.TryOpen(srcArg))
                            {
                                if (src == null) throw new InvalidOperationException(T.Get("err_nodisc"));
                                inst.InstallFromDisc(src, dir, Options(args));
                            }
                        }
                        else if (install) inst.Install(dir, Options(args));
                        else inst.Uninstall(dir);
                        if (install && restart)
                        {
                            var launcher = Path.Combine(dir, Game.LauncherExe);
                            if (File.Exists(launcher))
                                Process.Start(new ProcessStartInfo(launcher) { WorkingDirectory = dir, UseShellExecute = false });
                        }
                        return 0;
                    }
                    catch (Exception ex)
                    {
                        w.WriteLine("!! " + ex);
                        if (restart)
                            MessageBox.Show(ex.Message + "\n\nLog: " + logPath, T.Get("su_title"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return 1;
                    }
                }
            }

            if (uninstall && dir != null)
            {
                if (MessageBox.Show(T.Get("su_uninstall_confirm"), T.Get("su_title"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return 0;
                try
                {
                    new Installer(_ => { }).Uninstall(dir);
                    MessageBox.Show(T.Get("su_removed"), T.Get("su_title"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, T.Get("su_title"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
            }

            var form = new SetupForm(dir, Arg(args, "/source="));
            var snap = Arg(args, "/snapshot=");
            if (snap != null)
            {
                // test switch: render every state of the setup window as PNG (folder) without showing it
                float sc;
                if (!float.TryParse(Arg(args, "/scale=") ?? "1", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out sc)) sc = 1;
                form.Opacity = 0;
                form.ShowInTaskbar = false;
                form.Shown += (o, e) => form.BeginInvoke(new Action(() => { form.SaveSnapshots(snap, Math.Max(0.5f, Math.Min(4f, sc))); form.Close(); }));
            }
            Application.Run(form);
            return 0;
        }

        static string FindDir()
        {
            var exeDir = Path.GetDirectoryName(Application.ExecutablePath);
            if (string.Equals(Path.GetFileName(exeDir), Game.PatchDir, StringComparison.OrdinalIgnoreCase))
            {
                var parent = Path.GetDirectoryName(exeDir);
                if (Game.IsGameDir(parent)) return parent;
            }
            return Game.FindInstallDir();
        }

        static InstallOptions Options(string[] args)
        {
            return new InstallOptions
            {
                DesktopShortcut = !Has(args, "/nodesktop"),
                StartMenuShortcut = !Has(args, "/nostartmenu"),
            };
        }

        static bool Has(string[] args, string flag)
        {
            return args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));
        }

        static string Arg(string[] args, string prefix)
        {
            var a = args.FirstOrDefault(x => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            return a == null ? null : a.Substring(prefix.Length).Trim('"');
        }

        static string Quote(string a)
        {
            return a.Contains(" ") ? "\"" + a + "\"" : a;
        }
    }
}
