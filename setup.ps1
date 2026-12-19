<#
.SYNOPSIS
  Builds the Cursed Loot PC port from your own copy of the Xbox 360 game.

.DESCRIPTION
  This repository holds only the port's own work: tools, patches and build files.
  Everything that comes from the game (its code, art, music and sound) is made here, in the
  game\ folder, from the package you supply. game\ is never committed.

  Steps: extract the Xbox package, decompile the game with ILSpy, apply the port patches,
  convert the Xbox audio to PCM, then build.

.PARAMETER Package
  Your copy of the game: the .7z, the Xbox 360 package file inside it, or a folder that holds it.

.PARAMETER FnaLibs
  FNA's native libraries: the fnalibs .zip or an unzipped folder (it needs x64\SDL3.dll, FNA3D.dll,
  FAudio.dll and libtheorafile.dll). The setup kit includes them, so this can be left out there.

.PARAMETER Ffmpeg
  An ffmpeg.exe built with the xma2 decoder. Defaults to ffmpeg\ffmpeg.exe next to this script,
  then ffmpeg on PATH.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File setup.ps1 -Package "D:\Cursed Loot (World) (XBLIG).7z" -FnaLibs "$HOME\Downloads\fnalibs.zip"
#>
param(
    [Parameter(Mandatory)][string]$Package,
    [string]$FnaLibs,
    [string]$Ffmpeg
)

$ErrorActionPreference = "Stop"
$Root = $PSScriptRoot
$Game = Join-Path $Root "game"
# SHA-256 of the CursedLoot.exe the patches were made against.
$ExpectedExeHash = "35F2EA4514829E46AC710871EAA9FB103840BCBF3C3A019694CF8C46002B90BE"

function Step($text) { Write-Host "`n== $text" -ForegroundColor Cyan }

function Invoke-Native {
    param([string]$Exe, [string[]]$Arguments)
    # Windows PowerShell turns anything a program writes to stderr into an error; go by the exit code.
    $ErrorActionPreference = "Continue"
    & $Exe @Arguments 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -ne 0) { throw "$Exe failed (exit code $LASTEXITCODE)" }
}

function Find-Dotnet {
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $default = Join-Path $env:ProgramFiles "dotnet\dotnet.exe"
    if (Test-Path $default) { return $default }
    throw "The .NET 8 SDK is needed: https://dotnet.microsoft.com/download/dotnet/8.0"
}

function Find-7Zip {
    $cmd = Get-Command 7z -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    foreach ($p in @("$env:ProgramFiles\7-Zip\7z.exe", "${env:ProgramFiles(x86)}\7-Zip\7z.exe")) {
        if (Test-Path $p) { return $p }
    }
    throw "7-Zip is needed to open the .7z (https://www.7-zip.org), or pass the package file inside it instead."
}

# An Xbox 360 package starts with "LIVE", "PIRS" or "CON ".
function Test-StfsFile($path) {
    $fs = [IO.File]::OpenRead($path)
    try {
        $b = New-Object byte[] 4
        if ($fs.Read($b, 0, 4) -lt 4) { return $false }
        $magic = [Text.Encoding]::ASCII.GetString($b)
        return $magic -in @("LIVE", "PIRS", "CON ")
    } finally { $fs.Dispose() }
}

$dotnet = Find-Dotnet
New-Item -ItemType Directory -Force $Game | Out-Null

Add-Type -Path (Join-Path $Root "tools\PatchApply\PatchApply.cs")

Step "Checking FNA"
# In a Git checkout FNA comes from submodules; the setup kit ships it ready to use instead.
if ((Test-Path (Join-Path $Root ".git")) -and (Get-Command git -ErrorAction SilentlyContinue)) {
    Invoke-Native git @("-C", $Root, "submodule", "update", "--init", "--recursive")
}
$netStub = Join-Path $Root "external\FNA.NetStub"
$guide = Join-Path $netStub "src\GamerServices\Guide.cs"
if (-not (Test-Path $guide)) { throw "FNA.NetStub is missing. In a Git checkout, run: git submodule update --init --recursive" }
if ((Get-Content -Raw $guide) -match 'MessageBoxW') {
    Write-Host "FNA.NetStub patch already applied"
} else {
    Write-Host ([PatchApply]::Apply((Join-Path $Root "patches\fna-netstub.patch"), $netStub))
}

Step "Copying FNA native libraries"
$libsDir = Join-Path $Game "fnalibs"
New-Item -ItemType Directory -Force $libsDir | Out-Null
if (-not $FnaLibs) {
    $FnaLibs = Join-Path $Root "fnalibs"
    if (-not (Test-Path $FnaLibs)) { throw "Pass -FnaLibs with FNA's native libraries (the fnalibs .zip or folder)." }
}
$libSource = $FnaLibs
if ((Test-Path $FnaLibs -PathType Leaf) -and $FnaLibs.EndsWith(".zip")) {
    $libSource = Join-Path $Game "fnalibs-unzipped"
    Expand-Archive -Force -LiteralPath $FnaLibs -DestinationPath $libSource
}
$found = 0
foreach ($name in @("SDL3.dll", "FNA3D.dll", "FAudio.dll", "libtheorafile.dll")) {
    $dll = Get-ChildItem -Recurse -LiteralPath $libSource -Filter $name | Where-Object { $_.DirectoryName -match '\\x64$' } | Select-Object -First 1
    if (-not $dll) { throw "x64\$name not found in $FnaLibs" }
    Copy-Item -Force $dll.FullName $libsDir
    $found++
}
Write-Host "Copied $found libraries"

Step "Finding the Xbox 360 package"
$pkgFile = $null
if (Test-Path -LiteralPath $Package -PathType Leaf) {
    if ($Package.EndsWith(".7z")) {
        $raw = Join-Path $Game "raw"
        if (Test-Path $raw) { Remove-Item -Recurse -Force $raw }
        Invoke-Native (Find-7Zip) @("x", $Package, "-o$raw", "-y", "-bso0", "-bsp0")
        $searchDir = $raw
    } else {
        $pkgFile = (Resolve-Path -LiteralPath $Package).Path
    }
} else {
    $searchDir = $Package
}
if (-not $pkgFile) {
    $pkgFile = Get-ChildItem -Recurse -File -LiteralPath $searchDir | Where-Object { Test-StfsFile $_.FullName } | Sort-Object Length -Descending | Select-Object -First 1 -ExpandProperty FullName
    if (-not $pkgFile) { throw "No Xbox 360 package found in $Package" }
}
Write-Host $pkgFile

Step "Extracting the package"
$stfs = Join-Path $Game "stfs"
if (Test-Path $stfs) { Remove-Item -Recurse -Force $stfs }
Add-Type -Path (Join-Path $Root "tools\StfsExtract\StfsExtract.cs")
Write-Host ([StfsExtract]::Run($pkgFile, $stfs))
$exe = Join-Path $stfs "584E07D1\CursedLoot.exe"
if (-not (Test-Path $exe)) { throw "CursedLoot.exe not found in the package. Is this Cursed Loot?" }
$hash = (Get-FileHash $exe -Algorithm SHA256).Hash
if ($hash -ne $ExpectedExeHash) {
    Write-Warning "CursedLoot.exe is a different version from the one this port was made for ($hash). The patches may not apply."
}

Step "Decompiling the game"
Push-Location $Root
try { Invoke-Native $dotnet @("tool", "restore") } finally { Pop-Location }
$decompiled = Join-Path $Game "decompiled"
if (Test-Path $decompiled) { Remove-Item -Recurse -Force $decompiled }
Push-Location $Root
try {
    Invoke-Native $dotnet @("tool", "run", "ilspycmd", "--", "-p", "-o", $decompiled, "-r", (Split-Path $exe), $exe)
} finally { Pop-Location }

Step "Applying the port patches"
$src = Join-Path $Game "src"
if (Test-Path $src) { Remove-Item -Recurse -Force $src }
New-Item -ItemType Directory -Force $src | Out-Null
Get-ChildItem -LiteralPath $decompiled -Directory | Copy-Item -Recurse -Destination $src
& (Join-Path $Root "scripts\Cleanup-Decompiled.ps1") -Path $src
Write-Host ([PatchApply]::Apply((Join-Path $Root "patches\game.patch"), $src))

Step "Converting the Xbox audio (XMA) to PCM"
$audio = Join-Path $Game "audio"
New-Item -ItemType Directory -Force (Join-Path $audio "work") | Out-Null
if (-not $Ffmpeg) {
    $local = Join-Path $Root "ffmpeg\ffmpeg.exe"
    $Ffmpeg = if (Test-Path $local) { $local } else { "ffmpeg" }
}
$ffmpegPath = (Get-Command $Ffmpeg -ErrorAction SilentlyContinue).Source
if (-not $ffmpegPath) { throw "ffmpeg not found. Put ffmpeg.exe in the ffmpeg folder next to setup.ps1, or pass -Ffmpeg with its path." }
$decoders = & $ffmpegPath -hide_banner -decoders 2>$null
if (-not ($decoders -match '\sxma2\s')) { throw "$ffmpegPath has no xma2 decoder. Use a full ffmpeg build." }
$converter = Join-Path $Root "tools\WaveBankConvert\WaveBankConvert.csproj"
Invoke-Native $dotnet @("run", "-c", "Release", "--project", $converter, "--",
    (Join-Path $stfs "584E07D1\Content\Audio\Wave Bank.xwb"), (Join-Path $audio "Wave Bank.xwb"), $ffmpegPath, (Join-Path $audio "work"))
Remove-Item -Recurse -Force (Join-Path $audio "work")

Step "Building"
Invoke-Native $dotnet @("build", "-c", "Release", (Join-Path $Root "src\CursedLootPC.csproj"))

# Copy the finished game to one easy-to-find folder.
$built = Join-Path $Root "src\bin\Release\net8.0"
$final = Join-Path $Root "CursedLoot-PC"
if (Test-Path $final) { Remove-Item -Recurse -Force $final }
Copy-Item -Recurse $built $final
$out = Join-Path $final "CursedLoot.exe"
Write-Host "`nDone. Run: $out" -ForegroundColor Green
Write-Host "The CursedLoot-PC folder is your playable game. Keep it for yourself: it contains the game's files."
Write-Host "F11 or Alt+Enter switches between fullscreen and a window."
