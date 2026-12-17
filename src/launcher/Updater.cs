using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MartianGothicHD
{
    class UpdateInfo
    {
        public System.Version Version;
        public string Tag, PageUrl, SetupUrl, ShaUrl, Sha256;
    }

    static class Updater
    {
        public const string Repo = "BockwurstWilly/MartianGothic-HD-Patch";
        public const string SetupAsset = "MartianGothicHD_Setup.exe";
        public static string ReleasesPage { get { return "https://github.com/" + Repo + "/releases"; } }

        static string ApiUrl
        {
            get
            {
#if DEBUG
                // Test hook for local update servers; only present in dev builds (build.ps1 -Dev)
                var env = Environment.GetEnvironmentVariable("MARTIANGOTHICHD_UPDATE_URL");
                if (!string.IsNullOrEmpty(env)) return env;
#endif
                return "https://api.github.com/repos/" + Repo + "/releases/latest";
            }
        }

        public static System.Version Current { get { return Parse(Version.Text) ?? new System.Version(0, 0, 0); } }

        static System.Version Parse(string s)
        {
            System.Version v;
            s = (s ?? "").Trim().TrimStart('v', 'V');
            if (!System.Version.TryParse(s, out v)) return null;
            return new System.Version(v.Major, v.Minor, Math.Max(v.Build, 0));
        }

        public static bool CanInstall(string dir)
        {
            return File.Exists(Path.Combine(dir, @"_HDPatch\files.txt")) &&
                   File.Exists(Path.Combine(dir, @"_HDPatch\MartianGothicHD_Setup.exe"));
        }

        static WebClient Client()
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            var c = new WebClient();
            c.Headers[HttpRequestHeader.UserAgent] = "MartianGothicHD-Launcher/" + Version.Text;
            c.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
            return c;
        }

        public static UpdateInfo Check()
        {
            string json;
            using (var c = Client())
                json = c.DownloadString(ApiUrl);
            var root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) throw new InvalidDataException("no release information");
            if (Str(root, "draft") == "True" || Str(root, "prerelease") == "True") return null;
            var tag = Str(root, "tag_name");
            var v = Parse(tag);
            if (v == null || v <= Current) return null;
            var info = new UpdateInfo { Version = v, Tag = tag, PageUrl = Str(root, "html_url") ?? ReleasesPage };
            var assets = root.ContainsKey("assets") ? root["assets"] as IEnumerable : null;
            if (assets != null)
                foreach (var o in assets)
                {
                    var a = o as Dictionary<string, object>;
                    if (a == null) continue;
                    var name = Str(a, "name");
                    if (string.Equals(name, SetupAsset, StringComparison.OrdinalIgnoreCase)) info.SetupUrl = Str(a, "browser_download_url");
                    if (string.Equals(name, SetupAsset + ".sha256", StringComparison.OrdinalIgnoreCase)) info.ShaUrl = Str(a, "browser_download_url");
                }
            var m = Regex.Match(Str(root, "body") ?? "", @"SHA-?256[^\n]*?\b([0-9A-Fa-f]{64})\b");
            if (m.Success) info.Sha256 = m.Groups[1].Value.ToUpperInvariant();
            return info;
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object o;
            return d.TryGetValue(key, out o) && o != null ? Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture) : null;
        }

        public static string Download(UpdateInfo info)
        {
            if (string.IsNullOrEmpty(info.SetupUrl)) throw new InvalidDataException(T.Get("upd_noasset"));
            var folder = Path.Combine(Path.GetTempPath(), "MartianGothicHD_Update");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, SetupAsset);
            if (File.Exists(path)) File.Delete(path);
            string expected = null;
            using (var c = Client())
            {
                if (!string.IsNullOrEmpty(info.ShaUrl))
                {
                    var m = Regex.Match(c.DownloadString(info.ShaUrl), @"\b([0-9A-Fa-f]{64})\b");
                    if (m.Success) expected = m.Groups[1].Value.ToUpperInvariant();
                }
                if (expected == null) expected = info.Sha256;
                if (expected == null) throw new InvalidDataException(T.Get("upd_nosha"));
                c.DownloadFile(new Uri(info.SetupUrl), path);
            }
            string actual;
            using (var sha = SHA256.Create())
            using (var f = File.OpenRead(path))
                actual = BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "");
            if (actual != expected)
            {
                File.Delete(path);
                throw new InvalidDataException(T.Get("upd_badsha"));
            }
            return path;
        }

        public static void StartSetup(string setup, string dir, string lang)
        {
            var args = "/install /silent /restart /dir=\"" + dir.TrimEnd('\\') + "\" /waitpid=" + Process.GetCurrentProcess().Id;
            if (lang == "de" || lang == "en") args += " /lang=" + lang;
            Process.Start(new ProcessStartInfo(setup, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(setup) });
        }

        public static void OpenPage(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
        }
    }
}
