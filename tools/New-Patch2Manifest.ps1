<#
.SYNOPSIS
    Generates src\setup\patch2-manifest.txt for the bundled TalonSoft Patch 2.0 (mgpatch2.dat).

.DESCRIPTION
    Applies every entry of mgpatch2.dat in memory to a pristine Retail 1.0 file set (exactly like
    Installer.ApplyOfficialPatch2 does) and writes one line per entry:

        <SHA-256 before | "-" for new files>|<SHA-256 after>|<relative path>

    The installer only applies Patch 2.0 when every file in the game folder matches the "before"
    (or already the "after") hash, and verifies the "after" hash before writing anything.
    The manifest contains hashes and file names only - no game data.

.EXAMPLE
    .\tools\New-Patch2Manifest.ps1 -OriginalDir .\testgame\_HDPatch\backup
#>
param(
    [Parameter(Mandatory = $true)] [string] $OriginalDir,
    [string] $Dat = (Join-Path $PSScriptRoot "..\payload\mgpatch2.dat"),
    [string] $Out = (Join-Path $PSScriptRoot "..\src\setup\patch2-manifest.txt")
)
$ErrorActionPreference = "Stop"
# .NET resolves relative paths against the process directory, not the PowerShell location
$OriginalDir = (Resolve-Path -LiteralPath $OriginalDir).Path
$Dat = (Resolve-Path -LiteralPath $Dat).Path
$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)

function Get-Sha256Hex([byte[]] $bytes) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($bytes)) -replace "-", "").ToLowerInvariant() }
    finally { $sha.Dispose() }
}

$enc = [System.Text.Encoding]::GetEncoding(1252)
$br = New-Object System.IO.BinaryReader([System.IO.File]::OpenRead($Dat), $enc)
$lines = New-Object System.Collections.Generic.List[string]
try {
    $count = $br.ReadInt32()
    for ($i = 0; $i -lt $count; $i++) {
        $rel = $enc.GetString($br.ReadBytes($br.ReadInt32())).Replace('/', '\')
        $nchunks = $br.ReadInt32()
        $chunks = @()
        for ($c = 0; $c -lt $nchunks; $c++) {
            $off = $br.ReadInt32()
            $chunks += , @($off, $br.ReadBytes($br.ReadInt32()))
        }

        $origPath = Join-Path $OriginalDir $rel
        if (Test-Path -LiteralPath $origPath) {
            $orig = [System.IO.File]::ReadAllBytes($origPath)
            $pre = Get-Sha256Hex $orig
            if ($nchunks -eq 1 -and $chunks[0][0] -eq 0) {
                $result = $chunks[0][1]
            } else {
                $buf = New-Object System.IO.MemoryStream
                $buf.Write($orig, 0, $orig.Length)
                foreach ($ch in $chunks) {
                    $buf.Position = $ch[0]
                    $buf.Write($ch[1], 0, $ch[1].Length)
                }
                $result = $buf.ToArray()
            }
        } else {
            if ($nchunks -ne 1 -or $chunks[0][0] -ne 0) { throw "New file '$rel' is not a single full chunk" }
            $pre = "-"
            $result = $chunks[0][1]
        }
        $lines.Add("$pre|$(Get-Sha256Hex $result)|$rel")
    }
    if ($br.BaseStream.Position -ne $br.BaseStream.Length) { throw "Trailing bytes in $Dat" }
} finally {
    $br.Dispose()
}

[System.IO.File]::WriteAllLines($Out, $lines, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "OK: $Out ($($lines.Count) entries)"
