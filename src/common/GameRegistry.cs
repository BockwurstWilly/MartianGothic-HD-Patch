using System;
using System.Globalization;
using System.IO;
using Microsoft.Win32;

namespace MartianGothicHD
{
    /// <summary>
    /// Records the original values of HKCU\Software\Martian Gothic that the HD patch overwrites
    /// (in _HDPatch\install.ini, section [Registry]) and restores them on uninstall, or when
    /// "Play without CD" is switched off in the launcher.
    /// Encoding per value: "-" = value did not exist, "s:text" = REG_SZ, "d:123" = REG_DWORD,
    /// "?" = other type (never touched on restore).
    /// </summary>
    static class GameRegistry
    {
        public static readonly string[] Values = { "InstallPath", "SourceDir", "InstallType", "Language", "Gamma", "UseSubtitles" };
        public static readonly string[] CdValues = { "SourceDir", "InstallType" };

        const string Section = "Registry";
        const string CapturedKey = "_captured";
        const string KeyExisted = "_key_existed";

        public static string StatePath(string dir)
        {
            return Path.Combine(dir, Game.PatchDir, "install.ini");
        }

        public static bool HasSnapshot(IniDoc state)
        {
            return state.GetBool(Section, CapturedKey, false);
        }

        /// <summary>Takes the snapshot once; later calls keep the first one.</summary>
        public static void Capture(IniDoc state)
        {
            if (HasSnapshot(state)) return;
            using (var k = Registry.CurrentUser.OpenSubKey(Game.RegSubKey))
            {
                state.Set(Section, KeyExisted, k != null);
                foreach (var name in Values)
                    state.Set(Section, name, Encode(k, name));
            }
            state.Set(Section, CapturedKey, true);
        }

        /// <summary>Restores the given values from the snapshot. Returns false if there is no snapshot.</summary>
        public static bool Restore(IniDoc state, string[] names)
        {
            if (!HasSnapshot(state)) return false;
            using (var k = Registry.CurrentUser.OpenSubKey(Game.RegSubKey, true))
            {
                if (k == null) return true;
                foreach (var name in names)
                {
                    var enc = state.Get(Section, name, "?");
                    if (enc == "-")
                        k.DeleteValue(name, false);
                    else if (enc.StartsWith("s:", StringComparison.Ordinal))
                        k.SetValue(name, enc.Substring(2), RegistryValueKind.String);
                    else if (enc.StartsWith("d:", StringComparison.Ordinal))
                    {
                        int v;
                        if (int.TryParse(enc.Substring(2), NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                            k.SetValue(name, v, RegistryValueKind.DWord);
                    }
                }
            }
            // The key did not exist before the patch and nothing else lives in it: remove it again.
            if (names.Length == Values.Length && !state.GetBool(Section, KeyExisted, true))
            {
                bool empty;
                using (var k = Registry.CurrentUser.OpenSubKey(Game.RegSubKey))
                    empty = k != null && k.ValueCount == 0 && k.SubKeyCount == 0;
                if (empty)
                    Registry.CurrentUser.DeleteSubKey(Game.RegSubKey, false);
            }
            return true;
        }

        static string Encode(RegistryKey k, string name)
        {
            if (k == null) return "-";
            var v = k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (v == null) return "-";
            switch (k.GetValueKind(name))
            {
                case RegistryValueKind.String:
                    var s = (string)v;
                    // IniDoc trims values and is line based; such strings cannot be stored faithfully.
                    return (s.Trim() == s && s.IndexOfAny(new[] { '\r', '\n' }) < 0) ? "s:" + s : "?";
                case RegistryValueKind.DWord:
                    return "d:" + ((int)v).ToString(CultureInfo.InvariantCulture);
                default:
                    return "?";
            }
        }
    }
}
