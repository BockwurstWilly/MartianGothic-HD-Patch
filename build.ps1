param(
    # Dev build: defines DEBUG for the C# tools (enables the MARTIANGOTHICHD_UPDATE_URL / _FAKEPAD test hooks)
    [switch] $Dev
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$outDir = Join-Path $root "out"
$relDir = Join-Path $outDir "release"
New-Item -ItemType Directory -Force -Path $outDir, $relDir | Out-Null

$version = "1.3.2"
$csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }

# 1. Build MartianGothicHD_Launcher.exe
$launcherOut = Join-Path $outDir "MartianGothicHD_Launcher.exe"
$commonSources = @(
    "src\common\Files.cs",
    "src\common\GameRegistry.cs",
    "src\common\Text.cs",
    "src\common\Game.cs",
    "src\common\IconArt.cs",
    "src\common\Settings.cs",
    "src\common\Theme.cs"
) | ForEach-Object { Join-Path $root $_ }

$launcherSources = $commonSources + (@(
    "src\ui\BladeUi.cs",
    "src\ui\GlyphIcon.cs",
    "src\ui\MenuSounds.cs",
    "src\ui\Pad.cs",
    "src\launcher\Updater.cs",
    "src\launcher\LauncherForm.cs",
    "src\launcher\Program.cs"
) | ForEach-Object { Join-Path $root $_ })

$cscCommon = @(
    "/nologo",
    "/target:winexe",
    "/platform:x86",
    "/optimize+",
    "/warnaserror+",
    "/codepage:65001",
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll"
)
if ($Dev) { $cscCommon += "/define:DEBUG" }

Write-Host "Building MartianGothicHD_Launcher.exe ..."
& $csc @cscCommon "/r:System.Web.Extensions.dll" `
    "/win32icon:$(Join-Path $root "src\launcher\res\mg-hd.ico")" `
    "/resource:$(Join-Path $root "src\launcher\res\mg-hd.ico"),mg-hd.ico" `
    "/resource:$(Join-Path $root "src\launcher\res\labs.png"),labs.png" `
    "/out:$launcherOut" @launcherSources
if ($LASTEXITCODE -ne 0) { throw "Launcher build failed ($LASTEXITCODE)" }
Write-Host "OK: $launcherOut"

# 2. Build zero-CRT d3drm.dll
$dllOut = Join-Path $outDir "d3drm.dll"
$mingw = Get-ChildItem -Path (Join-Path $root "Werkzeuge") -Filter "i686-w64-mingw32-gcc.exe" -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $mingw) { throw "i686-w64-mingw32-gcc.exe not found in Werkzeuge\" }
Write-Host "Building d3drm.dll ..."
& $mingw.FullName -shared -O2 -nostdlib -Wall -Werror "-Wl,--entry,_DllMain@12" `
    (Join-Path $root "src\native\d3drm.c") `
    (Join-Path $root "src\native\d3drm.def") `
    -lkernel32 -luser32 -o $dllOut
if ($LASTEXITCODE -ne 0) { throw "d3drm.dll build failed ($LASTEXITCODE)" }
Write-Host "OK: $dllOut"

# 3. Verify dgVoodoo 2 archive SHA-256 and assemble payload.zip
$dgZip = Join-Path $root "payload\dgVoodoo2_87_6.zip"
$expectedDgSha = "9afa493396feec7108f42a2d97661eef96bbaac5addf0dfb5cfbc3001cd76a0a"
if (-not (Test-Path $dgZip)) { throw "Missing $dgZip" }
$actualDgSha = (Get-FileHash $dgZip -Algorithm SHA256).Hash.ToLower()
if ($actualDgSha -ne $expectedDgSha) { throw "dgVoodoo2 SHA-256 mismatch: $actualDgSha" }

$dgUnpacked = Join-Path $root "payload\dgvoodoo"
if (-not (Test-Path (Join-Path $dgUnpacked "MS\x86\DDraw.dll"))) {
    New-Item -ItemType Directory -Force -Path $dgUnpacked | Out-Null
    tar.exe -xf $dgZip -C $dgUnpacked
}

$stage = Join-Path $outDir "_payload_stage"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage, (Join-Path $stage "doc"), (Join-Path $stage "_patch2") | Out-Null

# Verify Official TalonSoft Patch 2.0 data archive SHA-256 (AiO bundle)
$p2Dat = Join-Path $root "payload\mgpatch2.dat"
$expectedP2Sha = "3868c2cba88f9b220b2b388b2cc05b7000885caa650503963e52d4470b4a180f"
if (-not (Test-Path $p2Dat)) { throw "Missing $p2Dat" }
$actualP2Sha = (Get-FileHash $p2Dat -Algorithm SHA256).Hash.ToLower()
if ($actualP2Sha -ne $expectedP2Sha) { throw "mgpatch2.dat SHA-256 mismatch: $actualP2Sha" }
Copy-Item $p2Dat -Destination (Join-Path $stage "_patch2\mgpatch2.dat") -Force

Copy-Item $launcherOut, $dllOut, `
    (Join-Path $dgUnpacked "MS\x86\DDraw.dll"), `
    (Join-Path $dgUnpacked "MS\x86\D3DImm.dll") -Destination $stage -Force
Copy-Item (Join-Path $root "docs\README.txt"), (Join-Path $root "docs\THIRD-PARTY.txt") `
    -Destination (Join-Path $stage "doc") -Force

$payloadZip = Join-Path $outDir "payload.zip"
if (Test-Path $payloadZip) { Remove-Item $payloadZip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $payloadZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
Remove-Item $stage -Recurse -Force

# 4. Build single-file MartianGothicHD_Setup.exe with embedded payload.zip
$setupOut = Join-Path $outDir "MartianGothicHD_Setup.exe"
$setupSources = $commonSources + (@(
    "src\ui\BladeUi.cs",
    "src\ui\GlyphIcon.cs",
    "src\ui\MenuSounds.cs",
    "src\ui\Pad.cs",
    "src\setup\Installer.cs",
    "src\setup\IsCab.cs",
    "src\setup\GameSource.cs",
    "src\setup\DiscInstall.cs",
    "src\setup\Patch2.cs",
    "src\setup\SetupForm.cs",
    "src\setup\Program.cs"
) | ForEach-Object { Join-Path $root $_ })

Write-Host "Building MartianGothicHD_Setup.exe ..."
& $csc @cscCommon `
    "/r:System.IO.Compression.dll" `
    "/r:System.IO.Compression.FileSystem.dll" `
    "/win32icon:$(Join-Path $root "src\launcher\res\mg-hd.ico")" `
    "/resource:$(Join-Path $root "src\launcher\res\mg-hd.ico"),mg-hd.ico" `
    "/resource:$payloadZip,payload.zip" `
    "/resource:$(Join-Path $root "src\setup\patch2-manifest.txt"),patch2-manifest.txt" `
    "/out:$setupOut" @setupSources
if ($LASTEXITCODE -ne 0) { throw "Setup build failed ($LASTEXITCODE)" }
Write-Host "OK: $setupOut"

# 5. Assemble Release ZIP & SHA-256
$setupSha = (Get-FileHash $setupOut -Algorithm SHA256).Hash.ToUpper()
$shaFile = Join-Path $relDir "MartianGothicHD_Setup.exe.sha256"
"$setupSha  MartianGothicHD_Setup.exe" | Set-Content $shaFile -Encoding ASCII

$relStage = Join-Path $outDir "_release_stage"
if (Test-Path $relStage) { Remove-Item $relStage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $relStage, (Join-Path $relStage "Lizenzen - Licenses") | Out-Null
Copy-Item $setupOut, $shaFile -Destination $relStage -Force
Copy-Item (Join-Path $root "docs\README.txt") -Destination (Join-Path $relStage "Liesmich - Readme.txt") -Force
Copy-Item (Join-Path $root "docs\THIRD-PARTY.txt") -Destination (Join-Path $relStage "Lizenzen - Licenses\THIRD-PARTY.txt") -Force

$relZip = Join-Path $relDir "MartianGothicHD_Patch_$version.zip"
if (Test-Path $relZip) { Remove-Item $relZip -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory($relStage, $relZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
Remove-Item $relStage -Recurse -Force
Write-Host "OK: $relZip"
Write-Host "SHA-256 of MartianGothicHD_Setup.exe: $setupSha"
