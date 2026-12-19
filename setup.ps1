<#
.SYNOPSIS
  Builds the Cursed Loot PC port from your own copy of the Xbox 360 game.

.DESCRIPTION
  This repository holds only the port's own work: tools, patches and build files.
  Everything that comes from the game (its code, art, music and sound) is made on your PC,
  in the game\ folder, from the package you supply. game\ is never committed.

  Steps: get the tools (.NET 8 SDK and ffmpeg; downloaded into tools-cache\ if they are not
  installed), extract the Xbox package, decompile the game with ILSpy, apply the port patches,
  convert the Xbox audio to PCM, then build a self-contained game into -OutDir.

.PARAMETER Package
  Your copy of the game: the .7z, the Xbox 360 package file inside it, or a folder that holds it.

.PARAMETER OutDir
  Where to put the playable game. Defaults to the CursedLoot-PC folder next to this script.

.PARAMETER FnaLibs
  FNA's native libraries: the fnalibs .zip or an unzipped folder (it needs x64\SDL3.dll, FNA3D.dll,
  FAudio.dll and libtheorafile.dll). Defaults to the fnalibs folder next to this script.

.PARAMETER Ffmpeg
  An ffmpeg.exe with the xma2 decoder. Defaults to an installed ffmpeg, or downloads one.

.PARAMETER Shortcut
  Also put a "Cursed Loot" shortcut on the desktop.

.PARAMETER PortableTools
  Always use downloaded tools and Windows' own .7z support, even when .NET, ffmpeg or 7-Zip are installed (used for testing).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File setup.ps1 -Package "D:\Cursed Loot (World) (XBLIG).7z"
#>
param(
    [Parameter(Mandatory)][string]$Package,
    [string]$OutDir,
    [string]$FnaLibs,
    [string]$Ffmpeg,
    [switch]$Shortcut,
    [switch]$PortableTools
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"   # Invoke-WebRequest is very slow with its progress bar
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
$Root = $PSScriptRoot
$Game = Join-Path $Root "game"
$Cache = Join-Path $Root "tools-cache"
if (-not $OutDir) { $OutDir = Join-Path $Root "CursedLoot-PC" }
# SHA-256 of the CursedLoot.exe the patches were made against.
$ExpectedExeHash = "35F2EA4514829E46AC710871EAA9FB103840BCBF3C3A019694CF8C46002B90BE"

# Downloads used when a tool is not installed. All are official sources.
$DotnetInstallUrl = "https://dot.net/v1/dotnet-install.ps1"
$FfmpegUrl = "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-lgpl.zip"

$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"

function Step($text) { Write-Host "`n== $text" }

function Invoke-Native {
    param([string]$Exe, [string[]]$Arguments)
    # Windows PowerShell turns anything a program writes to stderr into an error; go by the exit code.
    $ErrorActionPreference = "Continue"
    & $Exe @Arguments 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -ne 0) { throw "$(Split-Path -Leaf $Exe) failed (exit code $LASTEXITCODE)" }
}

function Get-File($url, $dest) {
    Write-Host "Downloading $url"
    New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
    Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $dest
}

function Test-Sdk8($dotnetExe) {
    if (-not $dotnetExe -or -not (Test-Path $dotnetExe)) { return $false }
    $ErrorActionPreference = "Continue"
    $sdks = & $dotnetExe --list-sdks 2>$null
    return [bool]($sdks -match '^8\.')
}

function Get-Dotnet {
    if (-not $PortableTools) {
        $candidates = @()
        $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
        if ($cmd) { $candidates += $cmd.Source }
        $candidates += (Join-Path $env:ProgramFiles "dotnet\dotnet.exe")
        foreach ($c in $candidates) { if (Test-Sdk8 $c) { return $c } }
    }
    $localDir = Join-Path $Cache "dotnet"
    $local = Join-Path $localDir "dotnet.exe"
    if (-not (Test-Sdk8 $local)) {
        Write-Host "The .NET 8 SDK isn't installed; downloading a private copy (about 200 MB, only this once)."
        $script = Join-Path $Cache "dotnet-install.ps1"
        Get-File $DotnetInstallUrl $script
        & $script -Channel 8.0 -InstallDir $localDir -NoPath
        if (-not (Test-Sdk8 $local)) { throw "Couldn't set up the .NET 8 SDK." }
    }
    # Make the private copy the one every dotnet command uses.
    $env:DOTNET_ROOT = $localDir
    $env:DOTNET_MULTILEVEL_LOOKUP = "0"
    $env:PATH = "$localDir;$env:PATH"
    return $local
}

function Test-Ffmpeg($exe) {
    if (-not $exe -or -not (Test-Path $exe)) { return $false }
    $ErrorActionPreference = "Continue"
    $decoders = & $exe -hide_banner -decoders 2>$null
    return [bool]($decoders -match '\sxma2\s')
}

function Get-Ffmpeg {
    if ($Ffmpeg) {
        $p = (Get-Command $Ffmpeg -ErrorAction SilentlyContinue).Source
        if (Test-Ffmpeg $p) { return $p }
        throw "$Ffmpeg isn't an ffmpeg with the xma2 decoder."
    }
    $bundled = Join-Path $Root "ffmpeg\ffmpeg.exe"
    if (Test-Ffmpeg $bundled) { return $bundled }
    if (-not $PortableTools) {
        $cmd = Get-Command ffmpeg -ErrorAction SilentlyContinue
        if ($cmd -and (Test-Ffmpeg $cmd.Source)) { return $cmd.Source }
    }
    $local = Join-Path $Cache "ffmpeg\ffmpeg.exe"
    if (-not (Test-Ffmpeg $local)) {
        Write-Host "ffmpeg isn't installed; downloading a private copy (only this once)."
        $zip = Join-Path $Cache "ffmpeg.zip"
        $tmp = Join-Path $Cache "ffmpeg-unzipped"
        Get-File $FfmpegUrl $zip
        if (Test-Path $tmp) { Remove-Item -Recurse -Force $tmp }
        Expand-Archive -LiteralPath $zip -DestinationPath $tmp
        $exe = Get-ChildItem -Recurse -LiteralPath $tmp -Filter ffmpeg.exe | Select-Object -First 1
        if (-not $exe) { throw "The ffmpeg download had no ffmpeg.exe." }
        New-Item -ItemType Directory -Force (Split-Path $local) | Out-Null
        Copy-Item $exe.FullName $local
        Remove-Item -Recurse -Force $tmp, $zip
        if (-not (Test-Ffmpeg $local)) { throw "The downloaded ffmpeg can't decode Xbox audio (xma2)." }
    }
    return $local
}

# Opens a .7z with 7-Zip if it's installed, otherwise with the tar.exe built into Windows 10/11.
function Expand-7z($archive, $dest) {
    New-Item -ItemType Directory -Force $dest | Out-Null
    if (-not $PortableTools) {
        $sevenZip = Get-Command 7z -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source
        if (-not $sevenZip) {
            $sevenZip = @("$env:ProgramFiles\7-Zip\7z.exe", "${env:ProgramFiles(x86)}\7-Zip\7z.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
        }
        if ($sevenZip) {
            Invoke-Native $sevenZip @("x", $archive, "-o$dest", "-y", "-bso0", "-bsp0")
            return
        }
    }
    $tar = Join-Path $env:SystemRoot "System32\tar.exe"
    $ok = $false
    if (Test-Path $tar) {
        $ErrorActionPreference = "Continue"
        & $tar -xf $archive -C $dest 2>&1 | ForEach-Object { "$_" }
        $ok = ($LASTEXITCODE -eq 0)
        $ErrorActionPreference = "Stop"
    }
    if (-not $ok) {
        throw "Windows couldn't open the .7z. Unzip it with your zip program (7-Zip, WinRAR...), then choose the file inside it instead."
    }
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

New-Item -ItemType Directory -Force $Game, $Cache | Out-Null
Add-Type -Path (Join-Path $Root "tools\PatchApply\PatchApply.cs")
Add-Type -Path (Join-Path $Root "tools\StfsExtract\StfsExtract.cs")

Step "Getting the tools"
$dotnet = Get-Dotnet
Write-Host ".NET SDK: $dotnet"
$ffmpegPath = Get-Ffmpeg
Write-Host "ffmpeg: $ffmpegPath"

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
foreach ($name in @("SDL3.dll", "FNA3D.dll", "FAudio.dll", "libtheorafile.dll")) {
    $dll = Get-ChildItem -Recurse -LiteralPath $libSource -Filter $name | Where-Object { $_.DirectoryName -match '\\x64$' } | Select-Object -First 1
    if (-not $dll) { throw "x64\$name not found in $FnaLibs" }
    Copy-Item -Force $dll.FullName $libsDir
}
Write-Host "FNA native libraries ready"

Step "Opening your copy of the game"
$pkgFile = $null
$raw = Join-Path $Game "raw"
if (Test-Path -LiteralPath $Package -PathType Leaf) {
    if ($Package.EndsWith(".7z")) {
        if (Test-Path $raw) { Remove-Item -Recurse -Force $raw }
        Expand-7z $Package $raw
        $searchDir = $raw
    } else {
        $pkgFile = (Resolve-Path -LiteralPath $Package).Path
    }
} elseif (Test-Path -LiteralPath $Package -PathType Container) {
    $searchDir = $Package
} else {
    throw "Can't find $Package"
}
if (-not $pkgFile) {
    $pkgFile = Get-ChildItem -Recurse -File -LiteralPath $searchDir | Where-Object { Test-StfsFile $_.FullName } | Sort-Object Length -Descending | Select-Object -First 1 -ExpandProperty FullName
    if (-not $pkgFile) { throw "No Xbox 360 package found in $Package" }
}
Write-Host $pkgFile

$stfs = Join-Path $Game "stfs"
if (Test-Path $stfs) { Remove-Item -Recurse -Force $stfs }
Write-Host ([StfsExtract]::Run($pkgFile, $stfs))
if (Test-Path $raw) { Remove-Item -Recurse -Force $raw }
$exe = Join-Path $stfs "584E07D1\CursedLoot.exe"
if (-not (Test-Path $exe)) { throw "CursedLoot.exe not found in the package. Is this Cursed Loot?" }
$hash = (Get-FileHash $exe -Algorithm SHA256).Hash
if ($hash -ne $ExpectedExeHash) {
    Write-Warning "CursedLoot.exe is a different version from the one this port was made for ($hash). The patches may not apply."
}
Step "Decompiling the game"
$decompiled = Join-Path $Game "decompiled"
if (Test-Path $decompiled) { Remove-Item -Recurse -Force $decompiled }
# tools\Decompile is ILSpy's engine set up so the result is the same on every PC (see its Program.cs).
Invoke-Native $dotnet @("run", "-c", "Release", "-p:UseSharedCompilation=false", "--project", (Join-Path $Root "tools\Decompile\Decompile.csproj"), "--",
    $exe, $decompiled, (Split-Path $exe))

Step "Applying the port patches"
$src = Join-Path $Game "src"
if (Test-Path $src) { Remove-Item -Recurse -Force $src }
New-Item -ItemType Directory -Force $src | Out-Null
Get-ChildItem -LiteralPath $decompiled -Directory | Copy-Item -Recurse -Destination $src
& (Join-Path $Root "scripts\Cleanup-Decompiled.ps1") -Path $src
Write-Host ([PatchApply]::Apply((Join-Path $Root "patches\game.patch"), $src))

Step "Converting the Xbox audio"
$audio = Join-Path $Game "audio"
New-Item -ItemType Directory -Force (Join-Path $audio "work") | Out-Null
$converter = Join-Path $Root "tools\WaveBankConvert\WaveBankConvert.csproj"
Invoke-Native $dotnet @("run", "-c", "Release", "-p:UseSharedCompilation=false", "--project", $converter, "--",
    (Join-Path $stfs "584E07D1\Content\Audio\Wave Bank.xwb"), (Join-Path $audio "Wave Bank.xwb"), $ffmpegPath, (Join-Path $audio "work"))
Remove-Item -Recurse -Force (Join-Path $audio "work")

Step "Building the game"
# Self-contained: the game carries its own .NET runtime, so it runs on any 64-bit Windows PC.
$staging = Join-Path $Game "publish"
if (Test-Path $staging) { Remove-Item -Recurse -Force $staging }
Invoke-Native $dotnet @("publish", (Join-Path $Root "src\CursedLootPC.csproj"), "-c", "Release", "-r", "win-x64",
    "--self-contained", "true", "-o", $staging, "-nodeReuse:false", "-p:UseSharedCompilation=false")
# Don't leave .NET build servers running in the background.
$ErrorActionPreference = "Continue"; & $dotnet build-server shutdown 2>&1 | Out-Null; $ErrorActionPreference = "Stop"

Step "Installing"
New-Item -ItemType Directory -Force $OutDir | Out-Null
Copy-Item -Recurse -Force (Join-Path $staging "*") $OutDir
Remove-Item -Recurse -Force $staging
$out = Join-Path $OutDir "CursedLoot.exe"
if (-not (Test-Path $out)) { throw "The build finished but CursedLoot.exe is missing." }
if ($Shortcut) {
    $desktop = [Environment]::GetFolderPath("Desktop")
    $shell = New-Object -ComObject WScript.Shell
    $lnk = $shell.CreateShortcut((Join-Path $desktop "Cursed Loot.lnk"))
    $lnk.TargetPath = $out
    $lnk.WorkingDirectory = $OutDir
    $lnk.Save()
    Write-Host "Added a Cursed Loot shortcut to the desktop"
}
Write-Host "`nDone. The game is installed at: $out"
Write-Host "The install folder contains the game's files. Keep it for yourself."
Write-Host "F11 or Alt+Enter switches between fullscreen and a window."
