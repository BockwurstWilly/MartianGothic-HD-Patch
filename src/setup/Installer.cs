using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MartianGothicHD
{
    class InstallOptions
    {
        public bool DesktopShortcut = true;
        public bool StartMenuShortcut = true;
    }

    static class Shortcut
    {
        public static void Create(string lnkPath, string target, string workDir, string iconPath, string args = "", string desc = "")
        {
            try
            {
                var dir = Path.GetDirectoryName(lnkPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var t = Type.GetTypeFromProgID("WScript.Shell");
                var shell = Activator.CreateInstance(t);
                var sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                var st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir });
                if (!string.IsNullOrEmpty(iconPath))
                    st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { iconPath + ",0" });
                if (!string.IsNullOrEmpty(args))
                    st.InvokeMember("Arguments", BindingFlags.SetProperty, null, sc, new object[] { args });
                if (!string.IsNullOrEmpty(desc))
                    st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { desc });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
                Marshal.FinalReleaseComObject(sc);
                Marshal.FinalReleaseComObject(shell);
            }
            catch (Exception) { }
        }

        public static string Target(string lnkPath)
        {
            try
            {
                var t = Type.GetTypeFromProgID("WScript.Shell");
                var shell = Activator.CreateInstance(t);
                var sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                var res = sc.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null) as string;
                Marshal.FinalReleaseComObject(sc);
                Marshal.FinalReleaseComObject(shell);
                return res;
            }
            catch (Exception) { return null; }
        }
    }

    /// <summary>
    /// Install / Update / byte-exact Uninstall for Martian Gothic: Unification HD Patch.
    /// Every file written is recorded in _HDPatch\files.txt; every replaced original is backed up
    /// once in _HDPatch\backup. Save games (saves\) are never touched.
    /// </summary>
    class Installer
    {
        public const string SetupCopy = "MartianGothicHD_Setup.exe";
        const string StateIni = @"_HDPatch\install.ini";
        const string FileList = @"_HDPatch\files.txt";
        const string Patch2FileList = @"_HDPatch\patch2_files.txt";
        const string Patch2DirList = @"_HDPatch\patch2_dirs.txt";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MartianGothicHDPatch";
        public const string ShortcutName = "Martian Gothic - HD Launcher.lnk";
        static readonly string[] UninstallShortcuts = {
            "Martian Gothic – HD-Patch entfernen.lnk",
            "Martian Gothic - Remove HD Patch.lnk",
        };
        static readonly string[] RuntimeFiles = {
            "MartianGothicHD.ini",
            "dgVoodoo.conf",
            "ERROR.LOG",
        };

        readonly Action<string> log;
        public Installer(Action<string> log) { this.log = log ?? (_ => { }); }

        /// <summary>Optional progress for the setup window: step text (T key) and 0..1. Never changes what is installed.</summary>
        public Action<string, float> Progress;
        void Step(string key, float f) { if (Progress != null) Progress(key, Math.Max(0f, Math.Min(1f, f))); }

        public static bool IsInstalled(string dir)
        {
            return !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, StateIni));
        }

        /// <summary>Version recorded in _HDPatch\install.ini, or null.</summary>
        public static string InstalledVersion(string dir)
        {
            if (!IsInstalled(dir)) return null;
            return IniDoc.Load(Path.Combine(dir, StateIni)).Get("Install", "Version");
        }

        public static bool Patch2Applied(string dir)
        {
            return IsInstalled(dir) && IniDoc.Load(Path.Combine(dir, StateIni)).GetBool("Install", "AppliedOfficialPatch2", false);
        }

        public void Install(string dir, InstallOptions o)
        {
            Step("su_step_check", 0.02f);
            if (Game.IsRunning(dir))
                throw new InvalidOperationException(T.Get("err_running"));
            if (Game.IsLauncherRunning(dir, 8000))
                throw new InvalidOperationException(T.Get("err_launcher_running"));
            var problems = Game.Check(dir);
            if (problems.Count > 0)
                throw new InvalidOperationException(T.Get("err_check") + "\n" + string.Join("\n", problems));

            bool update = IsInstalled(dir);
            var backup = Path.Combine(dir, Game.BackupDir);
            var state = IniDoc.Load(Path.Combine(dir, StateIni));
            var files = new HashSet<string>(ReadList(dir), StringComparer.OrdinalIgnoreCase);

            // 0. Load existing settings BEFORE cleanup so updates never lose user choices
            var settings = HdSettings.Load(dir);

            if (!update)
            {
                foreach (var f in RuntimeFiles)
                    state.Set("Existed", f, File.Exists(Path.Combine(dir, f)));
            }
            else
            {
                log("Updating existing installation...");
            }
            state.Set("Install", "Version", Version.Text);
            state.Save();

            // Enumerate payload entries (normalize slashes; .NET 4 ZipFile uses backslashes on Windows)
            var payload = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
            using (var zip = new ZipArchive(s, ZipArchiveMode.Read))
                foreach (var e in zip.Entries)
                {
                    var norm = e.FullName.Replace('\\', '/');
                    if (!norm.EndsWith("/")
                        && !norm.StartsWith("doc/", StringComparison.OrdinalIgnoreCase)
                        && !norm.StartsWith("_patch2/", StringComparison.OrdinalIgnoreCase))
                        payload.Add(norm.Replace('/', '\\'));
                }

            // 0b. Snapshot HKCU\Software\Martian Gothic before the patch touches it (fresh installs only)
            if (!update)
            {
                GameRegistry.Capture(state);
                state.Save();
            }

            // 0c. All-in-One: apply Official TalonSoft Patch 2.0 (280 files: Necropolis/Laser-Scalpel/Extrude/TriMorph fixes)
            //     only when every affected file is byte-identical to the known Retail 1.0 original (SHA-256 manifest).
            //     Originals are backed up for byte-exact uninstall; newly added files are tracked in patch2_files.txt.
            if (!state.GetBool("Install", "AppliedOfficialPatch2", false))
            {
                Step("su_step_patch2", 0.08f);
                var patch2Files = new HashSet<string>(ReadList(dir, Patch2FileList), StringComparer.OrdinalIgnoreCase);
                var patch2Dirs = new HashSet<string>(ReadList(dir, Patch2DirList), StringComparer.OrdinalIgnoreCase);
                Action persist = () =>
                {
                    WriteList(dir, Patch2FileList, patch2Files);
                    WriteList(dir, Patch2DirList, patch2Dirs);
                };
                if (Patch2.TryApply(dir, backup, patch2Files, patch2Dirs, persist, log))
                {
                    state.Set("Install", "AppliedOfficialPatch2", true);
                    state.Save();
                }
            }

            if (update)
            {
                foreach (var rel in files.Where(f => !payload.Contains(f)).ToList())
                {
                    Delete(Path.Combine(dir, rel));
                    files.Remove(rel);
                    var orig = Path.Combine(backup, rel);
                    if (File.Exists(orig))
                    {
                        CopyRetrying(orig, Path.Combine(dir, rel));
                        File.Delete(orig);
                        log("Restored: " + rel);
                    }
                }
                var docDir = Path.Combine(dir, Game.PatchDir, "doc");
                if (Directory.Exists(docDir)) Directory.Delete(docDir, true);
            }

            // 1. Extract payload.zip atomically and unblock every file
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
            using (var zip = new ZipArchive(s, ZipArchiveMode.Read))
            {
                var ordered = zip.Entries.OrderBy(x => x.FullName).ToList();
                int done = 0;
                foreach (var e in ordered)
                {
                    Step("su_step_files", 0.55f + 0.33f * done++ / Math.Max(1, ordered.Count));
                    var norm = e.FullName.Replace('\\', '/');
                    if (norm.EndsWith("/")) continue;
                    if (norm.StartsWith("_patch2/", StringComparison.OrdinalIgnoreCase)) continue;
                    var rel = norm.Replace('/', '\\');
                    bool isDoc = rel.StartsWith(@"doc\", StringComparison.OrdinalIgnoreCase);
                    var relTarget = isDoc ? Path.Combine(Game.PatchDir, rel) : rel;
                    var target = Path.Combine(dir, relTarget);
                    if (!isDoc && !files.Contains(relTarget) && File.Exists(target))
                        BackUp(dir, backup, relTarget);
                    using (var es = e.Open())
                    using (var ms = new MemoryStream())
                    {
                        es.CopyTo(ms);
                        FileUtil.WriteAtomic(target, ms.ToArray());
                    }
                    Unblock(target);
                    if (!isDoc) files.Add(relTarget);
                    log("Installed: " + relTarget);
                }
            }
            WriteList(dir, files);

            // 2. Apply settings (defaults on fresh install, preserved on update)
            Step("su_step_settings", 0.9f);
            settings.Save(dir);
            settings.Apply(dir);

            // 3. Uninstaller copy, shortcuts, HKCU Apps & Features entry
            Step("su_step_links", 0.95f);
            var self = Assembly.GetExecutingAssembly().Location;
            var copy = Path.Combine(dir, Game.PatchDir, SetupCopy);
            if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(copy), StringComparison.OrdinalIgnoreCase))
                File.Copy(self, copy, true);

            var launcher = Path.Combine(dir, Game.LauncherExe);
            // HD icon built from the player's own game (Mars from data\intro1.gfx + drawn lettering), like the CD artwork.
            // The game's mg.ico has a broken 48 px image (blurry on the desktop); fallback is the launcher's own icon.
            var ico = launcher;
            try
            {
                var hdIco = Path.Combine(dir, Game.PatchDir, IconArt.IconFile);
                if (IconArt.CreateFromGame(dir, hdIco)) { ico = hdIco; log("Icon: " + Game.PatchDir + "\\" + IconArt.IconFile); }
            }
            catch (Exception ex) { log("Icon: " + ex.Message); }
            Shortcut.Create(Path.Combine(dir, ShortcutName), launcher, dir, ico);
            if (o.StartMenuShortcut)
            {
                Shortcut.Create(Path.Combine(StartMenuDir(), ShortcutName), launcher, dir, ico);
                Shortcut.Create(Path.Combine(StartMenuDir(), T.Get("lnk_uninstall") + ".lnk"), copy, dir, ico, "/uninstall");
            }
            if (o.DesktopShortcut)
                Shortcut.Create(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName), launcher, dir, ico);

            Register(dir, ico);
            Step("su_step_done", 1f);
            log("Done.");
        }

        /// <summary>Installs the game from the CD or a disc image into an empty folder, then the HD patch on top.</summary>
        public void InstallFromDisc(GameSource src, string dir, InstallOptions o)
        {
            Step("su_step_game", 0f);
            DiscInstall.Run(src, dir, f => Step("su_step_game", 0.8f * f), log);
            var outer = Progress;
            if (outer != null) Progress = (key, f) => outer(key, 0.8f + 0.2f * f);
            try { Install(dir, o); }
            finally { Progress = outer; }
        }

        public void Uninstall(string dir)
        {
            if (Game.IsRunning(dir))
                throw new InvalidOperationException(T.Get("err_running"));
            if (!IsInstalled(dir))
                throw new InvalidOperationException(T.Get("err_nobackup"));
            if (Game.IsLauncherRunning(dir, 8000))   // started from the launcher: it is closing itself right now
                throw new InvalidOperationException(T.Get("err_launcher_running"));

            var state = IniDoc.Load(Path.Combine(dir, StateIni));
            var backup = Path.Combine(dir, Game.BackupDir);

            // 1. Delete all files installed by the patch (and newly added Patch 2.0 files)
            Step("su_step_remove", 0.1f);
            foreach (var rel in ReadList(dir, FileList))
            {
                Delete(Path.Combine(dir, rel));
                FileUtil.DeleteReplaceLeftovers(Path.Combine(dir, rel));   // from updates of versions before 1.2.0
            }
            foreach (var rel in ReadList(dir, Patch2FileList))
                Delete(Path.Combine(dir, rel));

            // 2. Delete runtime files that did not exist before installation
            foreach (var f in RuntimeFiles)
                if (!state.GetBool("Existed", f, false))
                    Delete(Path.Combine(dir, f));

            // 3. Restore backed-up originals
            if (Directory.Exists(backup))
            {
                var backups = Directory.GetFiles(backup, "*", SearchOption.AllDirectories);
                int done = 0;
                foreach (var b in backups)
                {
                    Step("su_step_restore", 0.3f + 0.55f * done++ / Math.Max(1, backups.Length));
                    var rel = b.Substring(backup.Length + 1);
                    var target = Path.Combine(dir, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    CopyRetrying(b, target);
                    log("Restored: " + rel);
                }
            }

            // 3b. Remove directories that were created for newly added Patch 2.0 files (deepest first).
            //     Installs made by 1.0.0 have no patch2_dirs.txt; there the only created folder was mesh\psionbolt.
            var createdDirs = File.Exists(Path.Combine(dir, Patch2DirList))
                ? ReadList(dir, Patch2DirList)
                : (state.GetBool("Install", "AppliedOfficialPatch2", false) ? new[] { @"mesh\psionbolt" } : new string[0]);
            foreach (var rel in createdDirs.OrderByDescending(d => d.Length))
            {
                var full = Path.Combine(dir, rel);
                if (Directory.Exists(full) && !Directory.EnumerateFileSystemEntries(full).Any())
                    Directory.Delete(full);
            }

            // 3c. Restore HKCU\Software\Martian Gothic values captured before installation
            if (!GameRegistry.Restore(state, GameRegistry.Values))
                log("Registry: no pre-install snapshot found, values left unchanged.");

            // 4. Remove shortcuts belonging to this installation
            Delete(Path.Combine(dir, ShortcutName));
            DeleteShortcut(Path.Combine(StartMenuDir(), ShortcutName), dir);
            DeleteShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName), dir);
            foreach (var name in UninstallShortcuts)
                DeleteShortcut(Path.Combine(StartMenuDir(), name), dir);

            // 5. Remove _HDPatch folder & HKCU Apps & Features entry
            var patchDir = Path.Combine(dir, Game.PatchDir);
            if (Directory.Exists(patchDir))
                Directory.Delete(patchDir, true);

            if (RegisteredFor(dir))
                Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);

            Step("su_step_done", 1f);
            log("Uninstalled cleanly.");
        }

        internal static void BackUp(string dir, string backup, string rel)
        {
            var src = Path.Combine(dir, rel);
            var dst = Path.Combine(backup, rel);
            if (!File.Exists(src) || File.Exists(dst)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(src, dst, false);
        }

        static IEnumerable<string> ReadList(string dir, string relPath = FileList)
        {
            var p = Path.Combine(dir, relPath);
            return File.Exists(p) ? File.ReadAllLines(p).Where(l => l.Trim().Length > 0) : Enumerable.Empty<string>();
        }

        static void WriteList(string dir, IEnumerable<string> files)
        {
            WriteList(dir, FileList, files);
        }

        static void WriteList(string dir, string relPath, IEnumerable<string> files)
        {
            var p = Path.Combine(dir, relPath);
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllLines(p, files.OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
        }

        static string StartMenuDir() { return Environment.GetFolderPath(Environment.SpecialFolder.Programs); }

        static void Register(string dir, string ico)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", "Martian Gothic: Unification - HD Patch");
                k.SetValue("DisplayVersion", Version.Text);
                k.SetValue("Publisher", "BockwurstWilly");
                k.SetValue("InstallLocation", dir);
                k.SetValue("DisplayIcon", ico);
                k.SetValue("UninstallString", "\"" + Path.Combine(dir, Game.PatchDir, SetupCopy) + "\" /uninstall");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", 2048, RegistryValueKind.DWord);
            }
        }

        static void CopyRetrying(string from, string to)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (File.Exists(to)) File.SetAttributes(to, FileAttributes.Normal);
                    File.Copy(from, to, true);
                    return;
                }
                catch (IOException)
                {
                    if (attempt >= 25) throw;
                    System.Threading.Thread.Sleep(200);
                }
            }
        }

        void DeleteShortcut(string lnk, string dir)
        {
            try
            {
                if (File.Exists(lnk) && IsInside(Shortcut.Target(lnk), dir))
                    Delete(lnk);
            }
            catch (Exception) { }
        }

        static bool RegisteredFor(string dir)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey))
                return k != null && IsInside(k.GetValue("InstallLocation") as string, dir);
        }

        static bool IsInside(string path, string dir)
        {
            if (string.IsNullOrEmpty(path)) return false;
            var root = Path.GetFullPath(dir).TrimEnd('\\') + '\\';
            return (Path.GetFullPath(path).TrimEnd('\\') + '\\').StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }

        void Delete(string path)
        {
            for (int attempt = 0; File.Exists(path); attempt++)
            {
                try
                {
                    File.SetAttributes(path, FileAttributes.Normal);
                    File.Delete(path);
                    log("Deleted: " + Path.GetFileName(path));
                }
                catch (IOException)
                {
                    if (attempt >= 25) throw;
                    System.Threading.Thread.Sleep(200);
                }
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool DeleteFile(string path);

        static void Unblock(string path) { DeleteFile(path + ":Zone.Identifier"); }
    }
}
