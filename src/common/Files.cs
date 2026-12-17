using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace MartianGothicHD
{
    /// <summary>Minimal INI editor that preserves comments and key order.</summary>
    class IniDoc
    {
        readonly List<string> lines;
        readonly string path;

        IniDoc(string path, List<string> lines)
        {
            this.path = path;
            this.lines = lines;
        }

        public static IniDoc Load(string path)
        {
            var lines = File.Exists(path) ? new List<string>(File.ReadAllLines(path, Encoding.UTF8)) : new List<string>();
            return new IniDoc(path, lines);
        }

        public string Get(string section, string key, string fallback = null)
        {
            int i = Find(section, key);
            if (i < 0)
                return fallback;
            var line = lines[i];
            return line.Substring(line.IndexOf('=') + 1).Trim();
        }

        public int GetInt(string section, string key, int fallback)
        {
            int v;
            return int.TryParse(Get(section, key), out v) ? v : fallback;
        }

        public bool GetBool(string section, string key, bool fallback)
        {
            var v = Get(section, key);
            if (v == null) return fallback;
            // the launcher writes 1/0; hand-edited files may say false/no/off
            switch (v.Trim().ToLowerInvariant())
            {
                case "0": case "false": case "no": case "off": case "n": return false;
                default: return true;
            }
        }

        public void Set(string section, string key, string value)
        {
            int i = Find(section, key);
            if (i >= 0)
            {
                var line = lines[i];
                int eq = line.IndexOf('=');
                lines[i] = line.Substring(0, eq + 1) + value;
                return;
            }
            int sec = FindSection(section);
            if (sec < 0)
            {
                if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length > 0)
                    lines.Add("");
                lines.Add("[" + section + "]");
                lines.Add(key + "=" + value);
                return;
            }
            int insert = sec + 1;
            while (insert < lines.Count && !lines[insert].TrimStart().StartsWith("["))
                insert++;
            while (insert > sec + 1 && lines[insert - 1].Trim().Length == 0)
                insert--;
            lines.Insert(insert, key + "=" + value);
        }

        public void Remove(string section, string key)
        {
            int i = Find(section, key);
            if (i >= 0)
                lines.RemoveAt(i);
        }

        public void Set(string section, string key, int value) { Set(section, key, value.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
        public void Set(string section, string key, bool value) { Set(section, key, value ? "1" : "0"); }

        public void Save()
        {
            var text = string.Join("\r\n", lines) + "\r\n";
            FileUtil.WriteAtomic(path, new UTF8Encoding(false).GetBytes(text));
        }

        int FindSection(string section)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                var t = lines[i].Trim();
                if (t.StartsWith("[") && t.EndsWith("]") &&
                    string.Equals(t.Substring(1, t.Length - 2).Trim(), section, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        int Find(string section, string key)
        {
            int sec = FindSection(section);
            if (sec < 0)
                return -1;
            for (int i = sec + 1; i < lines.Count; i++)
            {
                var t = lines[i].Trim();
                if (t.StartsWith("["))
                    break;
                if (t.StartsWith(";") || t.StartsWith("#"))
                    continue;
                int eq = t.IndexOf('=');
                if (eq > 0 && string.Equals(t.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }
    }

    static class FileUtil
    {
        public static void WriteAtomic(string path, byte[] data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            var tmp = path + ".tmp";
            File.WriteAllBytes(tmp, data);
            if (File.Exists(path))
            {
                File.SetAttributes(path, FileAttributes.Normal);
                File.Replace(tmp, path, null);
                DeleteReplaceLeftovers(path);
            }
            else
            {
                File.Move(tmp, path);
            }
        }

        /// <summary>
        /// File.Replace on a file that is in use (e.g. a running launcher) renames the old file to
        /// "&lt;name&gt;~RF&lt;hex&gt;.TMP" instead of deleting it. Remove such leftovers (if no longer locked).
        /// </summary>
        public static void DeleteReplaceLeftovers(string path)
        {
            try
            {
                var dir = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!Directory.Exists(dir)) return;
                foreach (var f in Directory.GetFiles(dir, Path.GetFileName(path) + "~RF*.TMP"))
                {
                    try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); } catch (Exception) { }
                }
            }
            catch (Exception) { }
        }
    }
}
