using System;
using System.Collections.Generic;
using System.Globalization;

namespace MartianGothicHD
{
    static class Version
    {
        public const string Text = "1.3.2";
    }

    static class T
    {
        public static bool IsGerman { get; private set; }
        public static string Lang { get { return IsGerman ? "de" : "en"; } }

        static T()
        {
            SetLanguage("auto");
        }

        public static void SetLanguage(string code)
        {
            if (string.Equals(code, "de", StringComparison.OrdinalIgnoreCase))
                IsGerman = true;
            else if (string.Equals(code, "en", StringComparison.OrdinalIgnoreCase))
                IsGerman = false;
            else
                IsGerman = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("de", StringComparison.OrdinalIgnoreCase);
        }

        static readonly Dictionary<string, string> De = new Dictionary<string, string>
        {
            { "title", "Martian Gothic: Unification – HD Launcher" },
            { "banner_title", "MARTIAN GOTHIC: UNIFICATION" },
            { "banner_sub", "HD EDITION" },
            { "banner_ver", "HD LAUNCHER · v" + Version.Text },
            { "motto", "„Stay alone, stay alive.“" },

            { "nav_graphics", "Grafik" },
            { "nav_controller", "Steuerung" },
            { "nav_bindings", "Belegung" },
            { "nav_game", "Spiel" },
            { "nav_cheats", "Cheats" },
            { "s_quicksave", "Schnellspeichern (F5 / F9)" },
            { "s_subtitles", "Untertitel" },
            { "ch_god", "Unverwundbar" },
            { "ch_poison", "Immun gegen Gift" },
            { "ch_items", "Unbegrenzte Munition & Gegenstände" },
            { "ch_unsupported", "Diese Spielversion enthält keine Cheats – sie benötigen den offiziellen Patch 2.0 (spielt das Setup bei unveränderten Originaldateien automatisch ein)." },
            { "ch_info", "Die Cheats nutzen die offiziellen Patch-2.0-Codes und wirken während des Spiels dauerhaft, auch nach dem Laden.\n\nWeitere Codes zum Eintippen (im Inventar das Buch „Hints for Videogames“ auswählen):\n  ILOVETHISGAMEWHOMADEIT – Abspann\n  JENNIFER, PATRICKMARLEY – Easter Eggs der Entwickler" },
            { "nav_info", "Info" },

            { "btn_close", "Schließen" },
            { "btn_apply", "Übernehmen" },
            { "btn_play", "SPIELEN" },
            { "btn_open_dir", "Spielordner öffnen" },
            { "btn_uninstall", "HD-Patch entfernen …" },
            { "btn_check_upd", "Jetzt suchen" },
            { "btn_install_upd", "Update {0} installieren" },
            { "btn_open_rel", "Seite öffnen" },

            { "on", "An" },
            { "off", "Aus" },

            // Graphics
            { "g_mode", "Anzeigemodus" },
            { "g_mode_borderless", "Randloses Vollbild" },
            { "g_mode_fullscreen", "Vollbild" },
            { "g_mode_windowed", "Fenster" },
            { "g_aspect", "Seitenverhältnis" },
            { "g_aspect_43", "4:3 Original (korrekt)" },
            { "g_aspect_stretch", "Bildschirm füllen" },
            { "g_3d_scale", "3D-Auflösung" },
            { "g_scale_1x", "1× Original (640 × 480)" },
            { "g_scale_2x", "2× HD (1280 × 960)" },
            { "g_scale_3x", "3× HD (1920 × 1440)" },
            { "g_scale_4x", "4× HD (2560 × 1920)" },
            { "g_vsync", "VSync" },
            { "g_gamma", "Gamma" },
            { "g_monitor", "Bildschirm" },
            { "g_monitor_primary", "Hauptbildschirm ({0} × {1})" },

            // Controller
            { "c_enable", "Controller-Support" },
            { "c_none", "Kein Controller verbunden." },
            { "c_xbox", "Xbox-Controller verbunden." },
            { "c_ps", "PlayStation-Controller verbunden." },
            { "c_deadzone", "Totzone" },
            { "c_modern_pad", "Moderne Steuerung: Gamepad" },
            { "c_modern_kb", "Moderne Steuerung: Tastatur" },
            { "nav_start", "Start" },
            { "o_title", "HD-Patch auf einen Blick" },
            { "o_modern_hint", "Moderne Steuerung: Die Figur läuft in die gedrückte Richtung, bezogen auf die Kamera. Aus: Original-Panzersteuerung (links/rechts drehen, hoch = vorwärts)." },
            { "c_hold_aim", "Zielen gedrückt halten" },
            { "c_charswap", "Charakterwechsel" },
            { "c_charswap_lr", "LB / RB (direkt)" },
            { "c_charswap_select", "Back / Select" },
            { "c_glyphs", "Tastensymbole" },
            { "c_glyphs_auto", "Automatisch" },
            { "c_glyphs_xbox", "Xbox" },
            { "c_glyphs_ps", "PlayStation" },

            // Bindings
            { "b_use", "Benutzen / Bestätigen" },
            { "b_kick", "Treten" },
            { "b_aim", "Kampfmodus (Waffe ziehen)" },
            { "b_fire", "Schießen · sonst Rennen" },
            { "b_rstick", "Kampfmodus: drehen · nach unten zielen" },
            { "b_inv", "Inventar" },
            { "b_swap", "Charakter wechseln" },
            { "b_menu", "Karte / Menü" },
            { "b_use_btn", "A / Kreuz" },
            { "b_kick_btn", "B / Kreis (Menü: Zurück)" },
            { "b_aim_btn", "LT / L2" },
            { "b_fire_btn", "RT / R2 · X / Quadrat" },
            { "b_rstick_btn", "Rechter Stick" },
            { "b_inv_btn", "View / Share" },
            { "b_inv_btn_sel", "Y / Dreieck" },
            { "b_swap_btn", "LB / RB" },
            { "b_swap_btn_sel", "View / Share" },
            { "b_menu_btn", "Start / Options" },

            // Game
            { "s_saves", "Speicherungen pro Terminal" },
            { "s_saves_orig", "Original" },
            { "s_saves_unlim", "Unbegrenzt" },
            { "s_freesave", "Freies Speichern im Menü" },
            { "s_skip_intro", "Intro-Videos überspringen" },
            { "s_nocd", "Ohne CD spielen" },
            { "s_adpcm", "ADPCM-Ton-Fix" },
            { "s_lang", "Sprache des Launchers" },
            { "s_lang_auto", "Automatisch" },

            // Info
            { "i_patch", "Martian Gothic HD von BockwurstWilly – Vollbild, HD-3D, Audio- & Save-Fixes, Controller" },
            { "i_thirdparty", "dgVoodoo 2 von Dege (Freeware)" },
            { "i_upd_auto", "Beim Start nach Updates suchen" },
            { "i_license", "Lizenz: PolyForm Noncommercial 1.0.0" },
            { "s_sounds", "Menütöne" },
            { "act_open", "Öffnen" },
            { "act_uninstall", "Entfernen …" },
            { "btn_uninstall_row", "HD-Patch entfernen" },
            { "st_found", "Spiel gefunden" },
            { "st_folder", "Spielordner:" },
            { "st_latest", "Version aktuell" },
            { "pad_close", "Schließen" },
            { "i_upd_row", "Updates" },
            { "i_upd_idle", "Version " + Version.Text },
            { "i_upd_checking", "Suche nach Updates …" },
            { "i_upd_latest", "Aktuell (v" + Version.Text + ")" },
            { "i_upd_avail", "Update v{0} verfügbar" },
            { "i_upd_err", "Prüfung fehlgeschlagen" },
            { "i_upd_downloading", "Lade Update herunter …" },

            // Pad bar & status
            { "pad_page", "Seite" },
            { "pad_select", "Wählen" },
            { "pad_apply", "Übernehmen" },
            { "pad_play", "Spielen" },
            { "status_saved", "Einstellungen gespeichert." },
            { "err_nogame", "Martian Gothic: Unification wurde nicht gefunden." },
            { "err_launch", "Spiel konnte nicht gestartet werden:\n{0}" },
            { "upd_noasset", "Kein Setup-Asset im Release gefunden." },
            { "upd_nosha", "Keine SHA-256-Prüfsumme im Release gefunden." },
            { "upd_badsha", "SHA-256-Prüfsumme stimmt nicht überein." },
            { "upd_confirm", "Update v{0} herunterladen und installieren?" },
            { "credits", "Made by BockwurstWilly using generative AI" },

            // Setup
            { "su_title", "Martian Gothic: Unification – HD Patch Setup" },
            { "su_dir", "Spielordner" },
            { "su_browse", "Durchsuchen …" },
            { "su_desktop", "Desktop-Verknüpfung" },
            { "su_startmenu", "Startmenü-Verknüpfung" },
            { "su_install", "Installieren" },
            { "su_update", "Aktualisieren" },
            { "su_uninstall", "Entfernen" },
            { "su_success", "Martian Gothic HD Patch wurde installiert." },
            { "su_removed", "HD-Patch wurde vollständig entfernt. Der Spielordner ist wieder im Originalzustand." },
            { "su_uninstall_confirm", "Martian Gothic HD Patch entfernen und den Spielordner wiederherstellen?" },
            { "err_running", "Bitte beende zuerst Martian Gothic: Unification." },
            { "err_check", "Ungültiger Spielordner:" },
            { "err_nobackup", "Keine HD-Patch-Installation in diesem Ordner gefunden." },
            { "lnk_uninstall", "Martian Gothic – HD-Patch entfernen" },
            { "err_launcher_running", "Bitte schließe zuerst den HD Launcher." },
            { "su_page", "Setup" },
            { "su_log", "Protokoll" },
            { "su_log_empty", "Noch keine Aktion." },
            { "su_change", "Ändern …" },
            { "su_title_done", "Fertig" },
            { "su_title_removed", "Entfernt" },
            { "su_title_failed", "Fehlgeschlagen" },
            { "su_done_install", "Martian Gothic HD {0} ist installiert." },
            { "su_done_update", "Martian Gothic HD {0} ist aktualisiert." },
            { "su_done_play", "Gespielt wird über den HD Launcher." },
            { "su_open_launcher", "LAUNCHER ÖFFNEN" },
            { "su_back", "ZURÜCK" },
            { "su_st_nogame", "Kein Spielordner gewählt" },
            { "su_st_invalid", "Kein Martian-Gothic-Ordner" },
            { "su_st_update", "HD-Patch {0} installiert → Update auf {1}" },
            { "su_st_same", "HD-Patch {0} ist installiert" },
            { "su_st_patch2", "Offizieller Patch 2.0 wird mit eingespielt" },
            { "su_step_check", "Spielordner prüfen …" },
            { "su_step_patch2", "Offiziellen Patch 2.0 einspielen …" },
            { "su_step_files", "Dateien kopieren …" },
            { "su_step_settings", "Einstellungen anwenden …" },
            { "su_step_links", "Verknüpfungen anlegen …" },
            { "su_step_remove", "Dateien entfernen …" },
            { "su_step_restore", "Originale zurücklegen …" },
            { "su_step_done", "Fertig" },
            { "su_source", "Spiel-CD" },
            { "su_choose", "Wählen …" },
            { "su_source_filter", "Martian-Gothic-CD (data1.hdr, ISO, CUE/BIN)|data1.hdr;*.iso;*.cue;*.bin|Alle Dateien|*.*" },
            { "su_st_newgame", "Neuer Spielordner" },
            { "su_st_nodisc", "CD einlegen oder ISO/CUE wählen" },
            { "su_st_notempty", "Ordner ist nicht leer" },
            { "su_st_disc", "Spiel wird installiert von {0}" },
            { "su_step_game", "Spiel von CD installieren …" },
            { "err_nodisc", "Das ist nicht die Martian-Gothic-CD (data1.hdr, data2.cab und martian gothic.exe fehlen)." },
            { "err_notempty", "Der Zielordner ist nicht leer. Bitte einen neuen oder leeren Ordner wählen." },
            { "err_space", "Zu wenig Speicherplatz: benötigt {0} MB, frei {1} MB." },
            { "err_disc_file", "CD-Datei fehlt oder ist beschädigt: {0}" },
        };

        static readonly Dictionary<string, string> En = new Dictionary<string, string>
        {
            { "title", "Martian Gothic: Unification – HD Launcher" },
            { "banner_title", "MARTIAN GOTHIC: UNIFICATION" },
            { "banner_sub", "HD EDITION" },
            { "banner_ver", "HD LAUNCHER · v" + Version.Text },
            { "motto", "\"Stay alone, stay alive.\"" },

            { "nav_graphics", "Graphics" },
            { "nav_controller", "Controls" },
            { "nav_bindings", "Bindings" },
            { "nav_game", "Game" },
            { "nav_cheats", "Cheats" },
            { "s_quicksave", "Quicksave (F5 / F9)" },
            { "s_subtitles", "Subtitles" },
            { "ch_god", "Invulnerable" },
            { "ch_poison", "Immune to poison" },
            { "ch_items", "Unlimited ammo & items" },
            { "ch_unsupported", "This game version has no cheats – they require the official Patch 2.0 (installed automatically by the setup if the original files are unmodified)." },
            { "ch_info", "The cheats use the official Patch 2.0 codes and stay active during play, also after loading.\n\nMore codes to type (select the book \"Hints for Videogames\" in the inventory):\n  ILOVETHISGAMEWHOMADEIT – credits\n  JENNIFER, PATRICKMARLEY – developer easter eggs" },
            { "nav_info", "Info" },

            { "btn_close", "Close" },
            { "btn_apply", "Apply" },
            { "btn_play", "PLAY" },
            { "btn_open_dir", "Open game folder" },
            { "btn_uninstall", "Uninstall HD patch …" },
            { "btn_check_upd", "Check now" },
            { "btn_install_upd", "Install update {0}" },
            { "btn_open_rel", "Open page" },

            { "on", "On" },
            { "off", "Off" },

            // Graphics
            { "g_mode", "Display mode" },
            { "g_mode_borderless", "Borderless fullscreen" },
            { "g_mode_fullscreen", "Fullscreen" },
            { "g_mode_windowed", "Windowed" },
            { "g_aspect", "Aspect ratio" },
            { "g_aspect_43", "4:3 Original (correct)" },
            { "g_aspect_stretch", "Fill screen" },
            { "g_3d_scale", "3D resolution" },
            { "g_scale_1x", "1× Original (640 × 480)" },
            { "g_scale_2x", "2× HD (1280 × 960)" },
            { "g_scale_3x", "3× HD (1920 × 1440)" },
            { "g_scale_4x", "4× HD (2560 × 1920)" },
            { "g_vsync", "VSync" },
            { "g_gamma", "Gamma" },
            { "g_monitor", "Display" },
            { "g_monitor_primary", "Primary display ({0} × {1})" },

            // Controller
            { "c_enable", "Controller support" },
            { "c_none", "No controller connected." },
            { "c_xbox", "Xbox controller connected." },
            { "c_ps", "PlayStation controller connected." },
            { "c_deadzone", "Deadzone" },
            { "c_modern_pad", "Modern controls: gamepad" },
            { "c_modern_kb", "Modern controls: keyboard" },
            { "nav_start", "Home" },
            { "o_title", "HD patch at a glance" },
            { "o_modern_hint", "Modern controls: the character walks in the pressed direction, relative to the camera. Off: original tank controls (left/right turn, up = forward)." },
            { "c_hold_aim", "Hold to aim" },
            { "c_charswap", "Character switch" },
            { "c_charswap_lr", "LB / RB (direct)" },
            { "c_charswap_select", "Back / Select" },
            { "c_glyphs", "Button prompts" },
            { "c_glyphs_auto", "Automatic" },
            { "c_glyphs_xbox", "Xbox" },
            { "c_glyphs_ps", "PlayStation" },

            // Bindings
            { "b_use", "Use / Confirm" },
            { "b_kick", "Kick" },
            { "b_aim", "Combat mode (draw weapon)" },
            { "b_fire", "Fire · otherwise run" },
            { "b_rstick", "Combat mode: turn · aim down" },
            { "b_inv", "Inventory" },
            { "b_swap", "Switch character" },
            { "b_menu", "Map / Menu" },
            { "b_use_btn", "A / Cross" },
            { "b_kick_btn", "B / Circle (menus: back)" },
            { "b_aim_btn", "LT / L2" },
            { "b_fire_btn", "RT / R2 · X / Square" },
            { "b_rstick_btn", "Right stick" },
            { "b_inv_btn", "View / Share" },
            { "b_inv_btn_sel", "Y / Triangle" },
            { "b_swap_btn", "LB / RB" },
            { "b_swap_btn_sel", "View / Share" },
            { "b_menu_btn", "Start / Options" },

            // Game
            { "s_saves", "Saves per terminal" },
            { "s_saves_orig", "Original" },
            { "s_saves_unlim", "Unlimited" },
            { "s_freesave", "Free save in pause menu" },
            { "s_skip_intro", "Skip intro videos" },
            { "s_nocd", "Play without CD" },
            { "s_adpcm", "ADPCM audio fix" },
            { "s_lang", "Launcher language" },
            { "s_lang_auto", "Automatic" },

            // Info
            { "i_patch", "Martian Gothic HD by BockwurstWilly – fullscreen, HD 3D, audio & save fixes, controller" },
            { "i_thirdparty", "dgVoodoo 2 by Dege (Freeware)" },
            { "i_upd_auto", "Check for updates at startup" },
            { "i_license", "Licence: PolyForm Noncommercial 1.0.0" },
            { "s_sounds", "Menu sounds" },
            { "act_open", "Open" },
            { "act_uninstall", "Remove …" },
            { "btn_uninstall_row", "Uninstall HD patch" },
            { "st_found", "Game found" },
            { "st_folder", "Game folder:" },
            { "st_latest", "Up to date" },
            { "pad_close", "Close" },
            { "i_upd_row", "Updates" },
            { "i_upd_idle", "Version " + Version.Text },
            { "i_upd_checking", "Checking for updates …" },
            { "i_upd_latest", "Up to date (v" + Version.Text + ")" },
            { "i_upd_avail", "Update v{0} available" },
            { "i_upd_err", "Check failed" },
            { "i_upd_downloading", "Downloading update …" },

            // Pad bar & status
            { "pad_page", "Page" },
            { "pad_select", "Select" },
            { "pad_apply", "Apply" },
            { "pad_play", "Play" },
            { "status_saved", "Settings saved." },
            { "err_nogame", "Martian Gothic: Unification could not be found." },
            { "err_launch", "Could not start the game:\n{0}" },
            { "upd_noasset", "No setup asset found in release." },
            { "upd_nosha", "No SHA-256 checksum found in release." },
            { "upd_badsha", "SHA-256 checksum mismatch." },
            { "upd_confirm", "Download and install update v{0}?" },
            { "credits", "Made by BockwurstWilly using generative AI" },

            // Setup
            { "su_title", "Martian Gothic: Unification – HD Patch Setup" },
            { "su_dir", "Game folder" },
            { "su_browse", "Browse …" },
            { "su_desktop", "Desktop shortcut" },
            { "su_startmenu", "Start Menu shortcut" },
            { "su_install", "Install" },
            { "su_update", "Update" },
            { "su_uninstall", "Uninstall" },
            { "su_success", "Martian Gothic HD Patch has been installed." },
            { "su_removed", "HD patch removed. The game folder has been restored byte for byte." },
            { "su_uninstall_confirm", "Remove Martian Gothic HD Patch and restore the game folder?" },
            { "err_running", "Please close Martian Gothic: Unification first." },
            { "err_check", "Invalid game folder:" },
            { "err_nobackup", "No HD patch installation found in this folder." },
            { "lnk_uninstall", "Martian Gothic - Remove HD Patch" },
            { "err_launcher_running", "Please close the HD Launcher first." },
            { "su_page", "Setup" },
            { "su_log", "Log" },
            { "su_log_empty", "Nothing done yet." },
            { "su_change", "Change …" },
            { "su_title_done", "Done" },
            { "su_title_removed", "Removed" },
            { "su_title_failed", "Failed" },
            { "su_done_install", "Martian Gothic HD {0} is installed." },
            { "su_done_update", "Martian Gothic HD {0} is updated." },
            { "su_done_play", "Play via the HD Launcher." },
            { "su_open_launcher", "OPEN LAUNCHER" },
            { "su_back", "BACK" },
            { "su_st_nogame", "No game folder selected" },
            { "su_st_invalid", "Not a Martian Gothic folder" },
            { "su_st_update", "HD patch {0} installed → update to {1}" },
            { "su_st_same", "HD patch {0} is installed" },
            { "su_st_patch2", "The official Patch 2.0 is applied as well" },
            { "su_step_check", "Checking game folder …" },
            { "su_step_patch2", "Applying official Patch 2.0 …" },
            { "su_step_files", "Copying files …" },
            { "su_step_settings", "Applying settings …" },
            { "su_step_links", "Creating shortcuts …" },
            { "su_step_remove", "Removing files …" },
            { "su_step_restore", "Restoring originals …" },
            { "su_step_done", "Done" },
            { "su_source", "Game CD" },
            { "su_choose", "Choose …" },
            { "su_source_filter", "Martian Gothic CD (data1.hdr, ISO, CUE/BIN)|data1.hdr;*.iso;*.cue;*.bin|All files|*.*" },
            { "su_st_newgame", "New game folder" },
            { "su_st_nodisc", "Insert the CD or choose an ISO/CUE" },
            { "su_st_notempty", "Folder is not empty" },
            { "su_st_disc", "Installing the game from {0}" },
            { "su_step_game", "Installing the game from CD …" },
            { "err_nodisc", "This is not the Martian Gothic CD (data1.hdr, data2.cab and martian gothic.exe are missing)." },
            { "err_notempty", "The target folder is not empty. Please choose a new or empty folder." },
            { "err_space", "Not enough disk space: {0} MB needed, {1} MB free." },
            { "err_disc_file", "CD file missing or damaged: {0}" },
        };

        public static string Get(string key)
        {
            string val;
            var dict = IsGerman ? De : En;
            if (dict.TryGetValue(key, out val))
                return val;
            return En.TryGetValue(key, out val) ? val : key;
        }

        public static string Format(string key, params object[] args)
        {
            return string.Format(Get(key), args);
        }
    }
}
