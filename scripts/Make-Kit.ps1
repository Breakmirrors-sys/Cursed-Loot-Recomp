<#
.SYNOPSIS
  Builds the setup kit zip for a GitHub Release. The kit holds no part of the game.

.DESCRIPTION
  The kit is this repository's port files plus things players would otherwise have to fetch:
  FNA built ahead of time (lib\FNA.dll), FNA.NetStub's source, and FNA's native libraries.
  Players still supply their own copy of the game, the .NET 8 SDK and ffmpeg.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\Make-Kit.ps1 -Version 1.0.0 -FnaLibs "$HOME\Downloads\fnalibs.zip"
#>
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$FnaLibs
)

$ErrorActionPreference = "Stop"
$Root = Split-Path $PSScriptRoot
$name = "CursedLoot-Recomp-v$Version"
$dist = Join-Path $Root "dist"
$kit = Join-Path $dist $name
if (Test-Path $kit) { Remove-Item -Recurse -Force $kit }
New-Item -ItemType Directory -Force $kit | Out-Null

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = Join-Path $env:ProgramFiles "dotnet\dotnet.exe" }

# Port files, straight from the repository.
foreach ($f in @("setup.ps1", "Setup.bat", ".config\dotnet-tools.json", "patches\game.patch", "patches\fna-netstub.patch",
                 "scripts\Cleanup-Decompiled.ps1", "src\CursedLootPC.csproj",
                 "tools\StfsExtract\StfsExtract.cs", "tools\PatchApply\PatchApply.cs",
                 "tools\WaveBankConvert\Program.cs", "tools\WaveBankConvert\WaveBankConvert.csproj")) {
    $dest = Join-Path $kit $f
    New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
    Copy-Item (Join-Path $Root $f) $dest
}
Copy-Item (Join-Path $Root "README.md") (Join-Path $kit "README-source.md")

# FNA, built ahead of time so players don't need its source or Git.
& $dotnet build -c Release -nologo -v q (Join-Path $Root "external\FNA\FNA.Core.csproj")
if ($LASTEXITCODE -ne 0) { throw "FNA build failed" }
New-Item -ItemType Directory -Force (Join-Path $kit "lib") | Out-Null
Copy-Item (Join-Path $Root "external\FNA\bin\Release\net8.0\FNA.dll") (Join-Path $kit "lib")
Copy-Item -Recurse (Join-Path $Root "external\FNA\licenses") (Join-Path $kit "lib\FNA-licenses")

# FNA.NetStub source as released (setup.ps1 applies the port's patch to it).
$stub = Join-Path $kit "external\FNA.NetStub"
New-Item -ItemType Directory -Force $stub | Out-Null
$tar = Join-Path $dist "netstub.tar"
git -C (Join-Path $Root "external\FNA.NetStub") archive --format=tar -o $tar HEAD src LICENSE
tar -xf $tar -C $stub
Remove-Item $tar

# FNA's native libraries (64-bit Windows).
$libsOut = Join-Path $kit "fnalibs\x64"
New-Item -ItemType Directory -Force $libsOut | Out-Null
$tmp = Join-Path $dist "fnalibs-tmp"
if (Test-Path $tmp) { Remove-Item -Recurse -Force $tmp }
Expand-Archive -LiteralPath $FnaLibs -DestinationPath $tmp
Copy-Item (Join-Path $tmp "x64\*.dll") $libsOut
Copy-Item (Join-Path $tmp "README.txt") (Join-Path $kit "fnalibs\README.txt")
Remove-Item -Recurse -Force $tmp

New-Item -ItemType Directory -Force (Join-Path $kit "ffmpeg") | Out-Null
Set-Content -Encoding ascii (Join-Path $kit "ffmpeg\PUT-FFMPEG-HERE.txt") "Put ffmpeg.exe in this folder (or have ffmpeg on your PATH). See README.txt."

Copy-Item (Join-Path $Root "scripts\kit\README.txt") (Join-Path $kit "README.txt")
Copy-Item (Join-Path $Root "scripts\kit\THIRD-PARTY.txt") (Join-Path $kit "THIRD-PARTY.txt")

$zip = Join-Path $dist "$name.zip"
if (Test-Path $zip) { Remove-Item -Force $zip }
Compress-Archive -Path $kit -DestinationPath $zip
Write-Host "Kit: $zip"
