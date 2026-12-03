# ListPad — build the release assets with CrimsonInstall.
#
# Produces, in -OutDir:
#   ListPad-v<Version>-x64-Setup.exe        (CrimsonInstall pack)
#   ListPad-v<Version>-x64-Portable.zip     (exe + portable.txt)
#   SHA256SUMS.txt                          (covers both)
#
# The packager is the pinned CrimsonInstall release exe: it is both the
# pack tool and the stub it stamps + appends the bundle to. The pin is
# verified against the hardcoded SHA256 below. Bump both together to
# move packager versions.
#
# A PortableApps.com (.paf.exe) asset was dropped from v0.1.1: the
# official PortableApps.com Installer is an interactive wizard, and
# invoking it from CI hung the release run (it waits for clicks that
# never come on a headless runner). The [paf] section stays in
# installer.toml for a future build on an interactive machine.
#
# Every packager CLI call that returns JSON goes through
# Invoke-CrimsonJson (Start-Process with output redirected to a file):
# plain pipe capture of the pack tool broke a release before, when the
# pipe closed early and the JSON was lost.
#
# Usage:
#   pwsh -File packaging/build-setup.ps1 -PayloadDir payload
#       [-Version 0.1.1] [-PackagerExe <path>] [-OutDir dist-installer]
# -Version defaults to src/ListPad/ListPad.csproj (the repo's one
# version source) and is passed to pack as an override, so the
# manifest's copy can never drift the shipped version.
[CmdletBinding()]
param(
    [string]$PayloadDir,
    [string]$Version,
    [string]$PackagerExe,
    [string]$OutDir = "dist-installer"
)

$ErrorActionPreference = "Stop"

function Invoke-CrimsonJson([string[]]$Arguments) {
    $tag = [guid]::NewGuid().ToString('N')
    $stdoutPath = Join-Path ([IO.Path]::GetTempPath()) "crimson-$tag.out"
    $stderrPath = Join-Path ([IO.Path]::GetTempPath()) "crimson-$tag.err"
    try {
        $argLine = ($Arguments | ForEach-Object { '"' + $_ + '"' }) -join ' '
        $proc = Start-Process -FilePath $PackagerExe -ArgumentList $argLine -Wait -PassThru -NoNewWindow -RedirectStandardOutput $stdoutPath -RedirectStandardError $stderrPath
        $raw = Get-Content -LiteralPath $stdoutPath -Raw
        if ($proc.ExitCode -ne 0) {
            $errText = Get-Content -LiteralPath $stderrPath -Raw
            throw "CrimsonInstall $($Arguments[0]) failed (exit $($proc.ExitCode)): $errText $raw"
        }
        if (-not $raw) { throw "CrimsonInstall $($Arguments[0]) produced no output" }
        return ($raw | ConvertFrom-Json)
    } finally {
        Remove-Item -LiteralPath $stdoutPath, $stderrPath -Force -ErrorAction SilentlyContinue
    }
}

$repo = Split-Path -Parent $PSScriptRoot

$CrimsonVersion = "0.7.1"
$CrimsonSha256  = "65447b55ee85c68d9d1434c7f5619b5049abce296b16745693bea05ed0f81d2a"
$CrimsonAsset   = "CrimsonInstall-v$CrimsonVersion-x64-Setup.exe"
$CrimsonUrl     = "https://github.com/SeanShaffer88/CrimsonInstall/releases/download/v$CrimsonVersion/$CrimsonAsset"

if (-not $Version) {
    $proj = [xml](Get-Content (Join-Path $repo "src/ListPad/ListPad.csproj"))
    $Version = ($proj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
    if (-not $Version) { throw "Could not read <Version> from src/ListPad/ListPad.csproj." }
}
if (-not $PayloadDir) {
    throw "Pass -PayloadDir <folder containing the published ListPad.exe> (dotnet publish src/ListPad/ListPad.csproj -c Release -r win-x64 --self-contained true -o payload)."
}
$payloadPath = Join-Path $repo $PayloadDir
if (-not (Test-Path (Join-Path $payloadPath "ListPad.exe"))) {
    throw "Payload '$payloadPath' has no ListPad.exe at its root — publish the app first (dotnet publish src/ListPad/ListPad.csproj -c Release -r win-x64 --self-contained true -o payload)."
}

# --- Packager: supplied, cached, or downloaded (hash-pinned) ---
if (-not $PackagerExe) {
    $cacheDir = Join-Path $repo "packaging/.tools"
    $PackagerExe = Join-Path $cacheDir $CrimsonAsset
    if (-not (Test-Path $PackagerExe)) {
        New-Item -ItemType Directory -Force $cacheDir | Out-Null
        Write-Host "Downloading CrimsonInstall v$CrimsonVersion packager..."
        Invoke-WebRequest -Uri $CrimsonUrl -OutFile $PackagerExe
    }
}
$hash = (Get-FileHash $PackagerExe -Algorithm SHA256).Hash.ToLower()
if ($hash -ne $CrimsonSha256) { throw "CrimsonInstall packager SHA256 mismatch: got $hash, pin says $CrimsonSha256." }

# Pack from a copy: the tool and the stub are the same file, and pack
# must never read a file it might also be treated as output for.
$work = Join-Path ([System.IO.Path]::GetTempPath()) ("listpad-pack-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force $work | Out-Null
try {
    $stub = Join-Path $work "stub.exe"
    Copy-Item $PackagerExe $stub

    $stubInfo = Invoke-CrimsonJson @('inspect', $stub, '--json')
    if ($stubInfo.bundle) { throw "Packager exe already carries a bundle — it is not a clean stub." }

    $outDirPath = Join-Path $repo $OutDir
    New-Item -ItemType Directory -Force $outDirPath | Out-Null
    $manifest = Join-Path $repo "packaging/installer.toml"
    $sourceExe = Join-Path $payloadPath "ListPad.exe"

    function Stage-Payload([string]$Name, [bool]$Portable) {
        $dir = Join-Path $work $Name
        New-Item -ItemType Directory -Force $dir | Out-Null
        Copy-Item $sourceExe (Join-Path $dir "ListPad.exe")
        if ($Portable) { [IO.File]::WriteAllText((Join-Path $dir "portable.txt"), "") }
        return $dir
    }

    # --- Setup.exe: payload is ONLY ListPad.exe (no portable.txt) ---
    $setupPayload = Stage-Payload "setup-payload" $false
    $setupName = "ListPad-v$Version-x64-Setup.exe"
    $setupPath = Join-Path $outDirPath $setupName

    $pack = Invoke-CrimsonJson @('pack',
        '--manifest', $manifest,
        '--payload', $setupPayload,
        '--stub', $stub,
        '--out', $setupPath,
        '--version', $Version,
        '--json')
    if ($pack.PSObject.Properties['ok'] -and -not $pack.ok) { throw "CrimsonInstall pack failed." }
    if (-not $pack.stamped.version -or -not $pack.stamped.icon) {
        throw "Pack did not stamp version info and icon (stamped: $($pack.stamped | ConvertTo-Json -Compress))."
    }

    # --- Verify the packed installer against the manifest ---
    $insp = Invoke-CrimsonJson @('inspect', $setupPath, '--json')
    $problems = @()
    if (-not $insp.bundle)                          { $problems += "bundle missing" }
    if (-not $insp.crc_ok)                          { $problems += "bundle CRC not ok" }
    if ($insp.program_name -ne "ListPad")           { $problems += "program_name is '$($insp.program_name)'" }
    if ($insp.version -ne $Version)                 { $problems += "version is '$($insp.version)', expected '$Version'" }
    if ($insp.exe_name -ne "ListPad.exe")           { $problems += "exe_name is '$($insp.exe_name)'" }
    if ($insp.version_info.ProductName -ne "ListPad")      { $problems += "VERSIONINFO ProductName is '$($insp.version_info.ProductName)'" }
    if ($insp.version_info.FileVersion -ne $Version)       { $problems += "VERSIONINFO FileVersion is '$($insp.version_info.FileVersion)'" }
    if ($insp.version_info.CompanyName -ne "Sean Shaffer") { $problems += "VERSIONINFO CompanyName is '$($insp.version_info.CompanyName)'" }
    if ($insp.version_info.OriginalFilename -ne $setupName) { $problems += "VERSIONINFO OriginalFilename is '$($insp.version_info.OriginalFilename)'" }
    $payloadNames = @($insp.payload | ForEach-Object { $_.path })
    if ($payloadNames.Count -ne 1 -or $payloadNames[0] -ne "ListPad.exe") { $problems += "payload is not exactly ListPad.exe: $($payloadNames -join ', ')" }
    if ($problems.Count) { throw "Packed installer failed verification: $($problems -join '; ')." }
    Write-Host "Packed $setupName — $($pack.size) bytes, sha256 $($pack.sha256)"
    Write-Host "Verified: ListPad $Version, payload exactly ListPad.exe, stamped VERSIONINFO + icon, CRC ok."

    # --- Portable.zip: ListPad.exe + empty portable.txt ---
    $portablePayload = Stage-Payload "portable-payload" $true
    $zipName = "ListPad-v$Version-x64-Portable.zip"
    $zipPath = Join-Path $outDirPath $zipName
    if (Test-Path $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
    Compress-Archive -Path (Join-Path $portablePayload "ListPad.exe"), (Join-Path $portablePayload "portable.txt") -DestinationPath $zipPath
    Write-Host "Packed $zipName"

    # --- SHA256SUMS.txt covering both assets ---
    $assetNames = @($setupName, $zipName)
    $sumLines = foreach ($name in $assetNames) {
        $assetPath = Join-Path $outDirPath $name
        if (-not (Test-Path $assetPath)) { throw "Missing release asset: $assetPath" }
        $h = (Get-FileHash $assetPath -Algorithm SHA256).Hash.ToLower()
        "$h  $name"
    }
    $sumLines | Out-File -Encoding ascii (Join-Path $outDirPath "SHA256SUMS.txt")
    Write-Host "Wrote SHA256SUMS.txt covering $($assetNames.Count) assets."
    Write-Host "Done: $($assetNames -join ', ') + SHA256SUMS.txt in $outDirPath"
}
finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
