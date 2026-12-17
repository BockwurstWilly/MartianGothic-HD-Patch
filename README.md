# Martian Gothic: Unification – HD Patch & Launcher

*Deutsch weiter unten.*

An unofficial HD patch for **Martian Gothic: Unification** (Creative Reality / TalonSoft, 2000). One setup makes the
PC version run well on Windows 10 and 11: it can install the game straight from the CD or a disc image, borderless fullscreen in the correct 4:3 picture, up to 4× HD 3D resolution,
the official Patch 2.0 built in, native Xbox and PlayStation controller support with modern controls, quicksave, and a
clean, byte-exact uninstall.

You need your own copy of the game: the original CD or an image of it (ISO or CUE/BIN), or a game folder already
installed from it. No game files are part of this repository.

![The HD launcher, graphics page](docs/screens/launcher-graphics.jpg)

## What it does

| Area | Solution |
| --- | --- |
| Install from CD | The setup installs the game itself from the CD, a folder with its contents or an ISO / CUE/BIN image (read directly, no mounting): a full install with German speech, every file checked against the MD5 stored in the InstallShield header. The old 1999 installer and DirectX 7 are not needed |
| Start on Windows 10/11 | Own `d3drm.dll` (the system no longer ships one), fixes the 160-line backbuffer crash at start, the ADPCM codec check that needed admin rights, DirectInput errors and the process that kept running after quitting |
| Picture | Borderless fullscreen that survives Alt+Tab, correct 4:3 with black bars, up to 4× HD 3D resolution, VSync (dgVoodoo 2) |
| Official Patch 2.0 | TalonSoft's multilingual Patch 2.0 (280 file fixes, e.g. Necropolis and laser scalpel crashes, the extrude and spider bugs, TriMorph AI) is applied with a full backup – only if every affected file is the known retail 1.0 version (SHA-256), otherwise skipped |
| Controller | Xbox (XInput), DualShock 4 and DualSense, no extra software. Modern camera-relative movement (switchable for gamepad and keyboard separately) and a modern combat layout |
| Saving | Quicksave F5 / quickload F9 in a slot of its own, optional "Save game" entry in the pause menu, optional unlimited saves at the terminals |
| Uncut | Red blood also with the German language (the German release shows green blood) |
| Extras | Subtitles on/off, gamma on the game's own scale, skip intro videos, play without the CD, the official cheats as switches |
| Uninstall | Restores the game folder byte for byte and the game's registry settings; savegames always stay |

## Install

1. Download `MartianGothicHD_Setup.exe` from [Releases](../../releases). The release notes list its SHA-256 checksum.
2. Run it and choose your Martian Gothic folder. If the game is not installed yet, choose a new, empty folder and insert
   the CD, or pick an ISO or CUE/BIN image under **Game CD**.
3. Click **Install**. The setup installs the game first if needed, then the patch.
4. Start **Martian Gothic – HD Launcher** from the desktop, choose your settings and press **PLAY**.

The launcher looks for a new version at every start (can be switched off) and installs it on request; your settings
stay. Updates are only installed when their SHA-256 checksum matches.

**Uninstall:** in the launcher on the *Info* page or in *Apps & Features*.

**Windows blocks the setup ("An Application Control policy has blocked this file"):** that is *Smart App Control* on
Windows 11. It blocks programs without a digital signature – the setup, but also the game itself. Turn it off under
Windows Security → App & browser control → Smart App Control settings. Microsoft Defender keeps running.

## Controller layout

| Button | In the game |
| --- | --- |
| Left stick / D-pad | Move (camera-relative with modern controls) · menus |
| A / Cross | Use · confirm |
| B / Circle | Kick (also from walking) · back in menus and the inventory |
| LT / L2 | Combat mode: hold = weapon drawn, release = weapon away (can be set to toggle) |
| RT / R2 · X / Square | Fire with the weapon drawn, otherwise run |
| Right stick | With the weapon drawn: turn left/right (slight tilt = fine), down = aim down; the left stick then only walks forward and back |
| LB / RB | Switch character |
| View / Share | Inventory |
| Start / Options | Pause menu |

With *Character switch: Back / Select* in the launcher, View / Share switches the character and Y / Triangle opens
the inventory. The keyboard keeps the original tank controls unless modern controls are switched on for it.

## Building

- Windows 10/11, the .NET Framework 4.x C# compiler (`csc.exe`, part of Windows) and
  [llvm-mingw](https://github.com/mstorsjo/llvm-mingw) in `Werkzeuge\` for the 32-bit `d3drm.dll`.
- `payload\` (not in the repository) holds dgVoodoo 2.87.6 and the official Patch 2.0 data.
- `.\build.ps1` builds the launcher, `d3drm.dll`, the setup and the release ZIP into `out\`. `-Dev` adds test hooks.
- The version is set in `build.ps1` and `src/common/Text.cs`.
- Launcher pages as PNG without a window: `MartianGothicHD_Launcher.exe /dir=<game> /snapshot=<folder> [/lang=en] [/scale=2]`.
- Setup without a window: `MartianGothicHD_Setup.exe /install /silent /dir=<game> [/source=<CD drive, folder, .iso or .cue>]`.

## Layout

```
src/native/    d3drm.dll – D3DRM shim, in-memory patches, controller and modern controls
src/launcher/  HD launcher (blade menu, settings, update check)
src/setup/     setup and uninstall, Patch 2.0 with backup
src/common/    settings, texts (German/English), registry
src/ui/        blade look shared by launcher and setup (drawing, glyphs, menu sounds, gamepad)
tools/         helper scripts for the build
docs/          player readme, third-party licences, screenshots
```

Game files are not part of the repository.

## Technical notes

- Windows 10/11 no longer ship `d3drm.dll`. The game only needs `D3DRMMatrixFromQuaternion` from it, so the patch
  provides a small zero-CRT DLL with exactly that export, which also loads the in-memory patches. It recognises both
  the retail 1.0 and the Patch 2.0 executable.
- The game's own key options name the key slots: Space = combat mode (draw / put away, unarmed kick), Enter =
  action / fire, right Ctrl = shoot downwards, left Ctrl = run / kick. The game reads them only in certain character
  states (never while walking), and it has two aim poses (level and down). The gamepad layer turns stick and trigger
  input into exactly those keys at the right moment, so the game's own logic stays untouched.
- The CD holds an InstallShield 6 setup (32-bit, not 16-bit). `src/setup/IsCab.cs` reads its cabinets (v6 file
  descriptors, files split across `data1.cab`/`data2.cab`, chunked raw deflate) and `GameSource.cs` reads ISO 9660
  images including Joliet names and raw 2352-byte BIN sectors. The install copies the `willbecompressed` and
  `wontbecompressed` file groups plus the loose disc files (`oncdmustmove`, `oncdcanmove` = speech, `inventory.gfx`),
  as a full install of the original setup would.
- The game is not DPI aware. At 150 / 200 % display scaling Windows would virtualise its window and the borderless
  picture would land shifted to the bottom right, so `d3drm.dll` calls `SetProcessDPIAware` when it loads (same effect
  as the compatibility setting "Override high DPI scaling", for every install folder).
- The game's own `mg.ico` has a broken 48 px image (the 32 px picture pasted onto a cut-off logo), which Windows
  shows blurred on the desktop. At install time the setup builds `_HDPatch\mg-hd.ico` like the CD artwork: the Mars
  from the player's own `data\intro1.gfx` (640 × 480) with "MARTIAN GOTHIC", the rule and "UNIFICATION" drawn in
  light classical capitals and a small superscript "HD" (`src/common/IconArt.cs`); below 96 px only the planet. No game
  artwork ships with the patch. The EXEs carry a drawn fallback icon (`tools/MarsIcon.cs`).
- The launcher looks like the game's own menu: dark colours, the menu's Mars picture (`data\metal.gfx`, read from the
  player's game at run time) pale behind the pages, and the logo laid out like the CD artwork. While a page slides,
  the page and the strips are drawn from prepared pictures, so sliding stays smooth at 150 / 200 % (`/bench=<file>`
  measures it).
- Modern movement turns the character towards the stick direction relative to the live camera view matrix and only
  in idle, walk, run and turn states.

## Credits

- [dgVoodoo 2](https://github.com/dege-diosg/dgVoodoo2) by Dege (freeware), see [`docs/THIRD-PARTY.txt`](docs/THIRD-PARTY.txt).
- The official Patch 2.0 by TalonSoft.
- [unshield](https://github.com/twogood/unshield) (MIT) as the reference for the InstallShield cabinet layout; no code
  of it is included.

Martian Gothic: Unification is a trademark of its respective owners. This project is not affiliated with Creative
Reality, TalonSoft or Take-Two Interactive.

Made by BockwurstWilly using generative AI. Licence: [PolyForm Noncommercial 1.0.0](LICENSE).

---

## Deutsch (Kurzfassung)

Ein inoffizieller HD-Patch für **Martian Gothic: Unification** (PC, 2000). Ein Setup lässt das Spiel unter Windows 10
und 11 gut laufen: randloses Vollbild im richtigen 4:3-Bild, bis zu 4× HD-3D-Auflösung, der offizielle Patch 2.0
eingebaut, Xbox- und PlayStation-Controller mit moderner Steuerung, Schnellspeichern, ungeschnittenes rotes Blut und
eine byte-genaue Deinstallation. Du brauchst dein eigenes Spiel: die CD, ein Abbild davon (ISO oder CUE/BIN) oder einen
schon installierten Spielordner. Das Setup kann das Spiel selbst von CD oder Abbild installieren.

**Installation:** `MartianGothicHD_Setup.exe` unter [Releases](../../releases) laden, starten, Spielordner wählen (noch
nicht installiert: neuen leeren Ordner wählen und CD einlegen oder unter **Spiel-CD** ein Abbild wählen),
**Installieren** klicken und über den **HD-Launcher** spielen. Deinstallieren im Launcher unter *Info* oder unter
*Apps & Features*. Die ausführliche Spieler-Anleitung (deutsch/englisch) steht in
[`docs/README.txt`](docs/README.txt).
