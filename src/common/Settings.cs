using System;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MartianGothicHD
{
    class HdSettings
    {
        public string DisplayMode = "borderless"; // borderless | fullscreen | windowed
        public string AspectRatio = "4:3";        // 4:3 | stretch
        public int Scale3D = 4;                   // 1 | 2 | 3 | 4
        public bool VSync = true;
        public int Gamma = 100;                   // game scale 50..150 (100 = neutral), registry "Gamma"
        public bool Subtitles = false;            // registry "UseSubtitles" (Y/N)
        public int Monitor = 0;                   // 0 = primary display, n = dgVoodoo FullScreenOutput ordinal (n-th output)

        public bool ControllerEnabled = true;
        public int Deadzone = 20;                 // 5..50
        public bool ModernPad = true;             // camera-relative movement with gamepad
        public bool ModernKeyboard = false;       // camera-relative movement with keyboard (original: tank controls)
        public bool HoldToAim = true;
        public string CharSwap = "lbrb";          // lbrb | select
        public string GlyphStyle = "auto";        // auto | xbox | ps

        public bool UnlimitedSaves = true;
        public bool FreeSaveMenu = true;
        public bool SkipIntro = false;
        public bool QuickSave = true;             // F5 / F9 with exclusive quicksave

        // Cheats (official Patch 2.0 cheat flags; no effect on Retail 1.0)
        public bool CheatGodMode = false;         // YOULOOKINATME
        public bool CheatNoPoison = false;        // QUICKSUCKITOUT
        public bool CheatInfiniteItems = false;   // IFEELUNUSUAL
        public bool NoCd = true;
        public bool AdpcmFix = true;
        public string UiLanguage = "auto";        // auto | de | en

        public bool UpdateCheck = true;
        public string UpdateLast = "";            // unused since 1.2 (updates are checked at every launcher start)
        public bool Sounds = true;                // launcher menu sounds

        public static string IniPath(string dir) { return Path.Combine(dir, "MartianGothicHD.ini"); }

        public static HdSettings Load(string dir)
        {
            var s = new HdSettings();
            var ini = IniDoc.Load(IniPath(dir));
            s.DisplayMode = OneOf(ini.Get("graphics", "display_mode", s.DisplayMode), s.DisplayMode, "borderless", "fullscreen", "windowed");
            s.AspectRatio = OneOf(ini.Get("graphics", "aspect_ratio", s.AspectRatio), s.AspectRatio, "4:3", "stretch");
            s.Scale3D = Math.Max(1, Math.Min(4, ini.GetInt("graphics", "scale_3d", s.Scale3D)));
            s.VSync = ini.GetBool("graphics", "vsync", s.VSync);
            // 1.0.x stored a 0..100 launcher value (50 = default) and wrote it 1:1 into the registry, although
            // the game uses 50..150 with 100 = neutral. Old values are shifted once (50 -> 100).
            // A fresh install has no gamma value yet: keep the default, never shift it.
            int gamma = ini.GetInt("graphics", "gamma", s.Gamma);
            if (ini.Get("graphics", "gamma") != null && ini.Get("graphics", "gamma_scale") != "game") gamma += 50;
            s.Gamma = ClampGamma(gamma);
            s.Subtitles = ini.GetBool("game", "subtitles", s.Subtitles);
            s.Monitor = Math.Max(0, Math.Min(16, ini.GetInt("graphics", "monitor", s.Monitor)));

            s.ControllerEnabled = ini.GetBool("controller", "enabled", s.ControllerEnabled);
            s.Deadzone = Math.Max(5, Math.Min(50, ini.GetInt("controller", "deadzone", s.Deadzone)));
            // 1.0.x: one switch for gamepad and keyboard -> seeds the gamepad switch, keyboard back to original
            s.ModernPad = ini.GetBool("controller", "modern_pad", ini.GetBool("controller", "modern_movement", s.ModernPad));
            s.ModernKeyboard = ini.GetBool("controller", "modern_keyboard", s.ModernKeyboard);
            s.HoldToAim = ini.GetBool("controller", "hold_to_aim", s.HoldToAim);
            s.CharSwap = OneOf(ini.Get("controller", "char_swap", s.CharSwap), s.CharSwap, "lbrb", "select");
            s.GlyphStyle = OneOf(ini.Get("controller", "glyphs", s.GlyphStyle), s.GlyphStyle, "auto", "xbox", "ps");

            s.UnlimitedSaves = ini.GetBool("game", "unlimited_saves", s.UnlimitedSaves);
            s.FreeSaveMenu = ini.GetBool("game", "free_save_menu", s.FreeSaveMenu);
            s.SkipIntro = ini.GetBool("game", "skip_intro", s.SkipIntro);
            s.QuickSave = ini.GetBool("game", "quicksave", s.QuickSave);
            s.CheatGodMode = ini.GetBool("cheats", "god_mode", s.CheatGodMode);
            s.CheatNoPoison = ini.GetBool("cheats", "no_poison", s.CheatNoPoison);
            s.CheatInfiniteItems = ini.GetBool("cheats", "infinite_items", s.CheatInfiniteItems);
            s.NoCd = ini.GetBool("game", "no_cd", s.NoCd);
            s.AdpcmFix = ini.GetBool("game", "adpcm_fix", s.AdpcmFix);
            s.UiLanguage = OneOf(ini.Get("launcher", "language", s.UiLanguage), s.UiLanguage, "auto", "de", "en");

            s.UpdateCheck = ini.GetBool("launcher", "update_check", s.UpdateCheck);
            s.UpdateLast = ini.Get("launcher", "update_last", s.UpdateLast);
            s.Sounds = ini.GetBool("launcher", "sounds", s.Sounds);

            // Gamma and subtitles can also be changed in the game's own options menu; the game writes them
            // back to the registry on exit. The registry is therefore the source of truth once the launcher
            // has written the game scale (gamma_scale=game), so in-game changes are never overwritten.
            // UseSubtitles was never touched by 1.0.x, so the registry value is always trusted.
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Game.RegSubKey))
                {
                    if (k != null)
                    {
                        var g = k.GetValue("Gamma");
                        if (g is int && ini.Get("graphics", "gamma_scale") == "game")
                            s.Gamma = ClampGamma((int)g & 0xFF);   // the game reads the low byte only
                        var sub = k.GetValue("UseSubtitles") as string;
                        if (!string.IsNullOrEmpty(sub)) s.Subtitles = sub.StartsWith("Y", StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
            catch (Exception) { }
            return s;
        }

        public static int ClampGamma(int v) { return Math.Max(50, Math.Min(150, v)); }

        static string OneOf(string value, string fallback, params string[] allowed)
        {
            foreach (var a in allowed)
                if (string.Equals(value, a, StringComparison.OrdinalIgnoreCase))
                    return a;
            return fallback;
        }

        public void Save(string dir)
        {
            var ini = IniDoc.Load(IniPath(dir));
            ini.Set("graphics", "display_mode", DisplayMode);
            ini.Set("graphics", "aspect_ratio", AspectRatio);
            ini.Set("graphics", "scale_3d", Scale3D);
            ini.Set("graphics", "vsync", VSync);
            ini.Set("graphics", "gamma", Gamma);
            ini.Set("graphics", "gamma_scale", "game");
            ini.Set("game", "subtitles", Subtitles);
            ini.Set("graphics", "monitor", Monitor);
            // Options of 1.0.0 that never had an effect
            ini.Remove("graphics", "resolution");
            ini.Remove("graphics", "fps");

            ini.Set("controller", "enabled", ControllerEnabled);
            ini.Set("controller", "deadzone", Deadzone);
            ini.Set("controller", "modern_pad", ModernPad);
            ini.Set("controller", "modern_keyboard", ModernKeyboard);
            ini.Remove("controller", "modern_movement");
            ini.Set("controller", "hold_to_aim", HoldToAim);
            ini.Remove("controller", "auto_aim");   // aim assist removed in 1.2.1
            ini.Set("controller", "char_swap", CharSwap);
            ini.Set("controller", "glyphs", GlyphStyle);

            ini.Set("game", "unlimited_saves", UnlimitedSaves);
            ini.Set("game", "free_save_menu", FreeSaveMenu);
            ini.Set("game", "skip_intro", SkipIntro);
            ini.Set("game", "quicksave", QuickSave);
            ini.Set("cheats", "god_mode", CheatGodMode);
            ini.Set("cheats", "no_poison", CheatNoPoison);
            ini.Set("cheats", "infinite_items", CheatInfiniteItems);
            ini.Set("game", "no_cd", NoCd);
            ini.Set("game", "adpcm_fix", AdpcmFix);
            ini.Set("launcher", "language", UiLanguage);

            ini.Set("launcher", "update_check", UpdateCheck);
            ini.Remove("launcher", "update_last");
            ini.Set("launcher", "sounds", Sounds);
            ini.Save();
        }

        public void Apply(string dir)
        {
            // 1. Sync HKCU\Software\Martian Gothic (no admin required)
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Game.RegSubKey))
                {
                    if (k != null)
                    {
                        var normDir = dir.TrimEnd('\\') + "\\";
                        k.SetValue("InstallPath", normDir);
                        if (NoCd)
                        {
                            k.SetValue("SourceDir", normDir);
                            k.SetValue("InstallType", "FULL");
                        }
                        else
                        {
                            // Back to the original CD settings recorded before installation
                            GameRegistry.Restore(IniDoc.Load(GameRegistry.StatePath(dir)), GameRegistry.CdValues);
                        }
                        if (File.Exists(Path.Combine(dir, @"speech\ger_inc.ath")))
                            k.SetValue("Language", "ger");
                        k.SetValue("Gamma", ClampGamma(Gamma), RegistryValueKind.DWord);
                        k.SetValue("UseSubtitles", Subtitles ? "Y" : "N", RegistryValueKind.String);
                    }
                }
            }
            catch (Exception) { }

            // 2. Write dgVoodoo.conf for DirectDraw 4 / Direct3D 6 scaling
            var dg = IniDoc.Load(Path.Combine(dir, "dgVoodoo.conf"));
            dg.Set("General", "FullScreenOutput", Monitor > 0 ? Monitor.ToString(CultureInfo.InvariantCulture) : "default");
            dg.Set("General", "FullScreenMode", DisplayMode == "fullscreen" ? "true" : "false");
            dg.Set("General", "ScalingMode", AspectRatio == "4:3" ? "stretched_ar" : "stretched");
            dg.Set("General", "KeepWindowAspectRatio", AspectRatio == "4:3" ? "true" : "false");
            dg.Set("General", "CaptureMouse", "true");
            dg.Set("GeneralExt", "DesktopResolution", "");
            dg.Set("GeneralExt", "WindowedAttributes", DisplayMode == "borderless" ? "borderless, fullscreensize" : "");
            dg.Set("DirectX", "AppControlledScreenMode", "false");
            dg.Set("DirectX", "DisableAltEnterToToggleScreenMode", "true");
            dg.Set("DirectX", "dgVoodooWatermark", "false");
            dg.Set("DirectX", "ForceVerticalSync", VSync ? "true" : "false");
            dg.Set("DirectX", "Resolution", Scale3D <= 1 ? "unforced" : (Scale3D + "x"));
            dg.Set("DirectX", "Filtering", "appdriven");
            dg.Set("DirectX", "DisableAndPassThru", "false");
            dg.Save();
        }
    }
}
