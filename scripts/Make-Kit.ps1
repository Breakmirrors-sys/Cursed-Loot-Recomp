<#
.SYNOPSIS
  Builds the setup kit zip for a GitHub Release. The kit holds no part of the game.

.DESCRIPTION
  The kit is this repository's port files plus things players would otherwise have to fetch:
  FNA built ahead of time (lib\FNA.dll), FNA.NetStub's source, and FNA's native libraries.
  Players supply only their own copy of the game; setup downloads .NET and ffmpeg if needed.
  Also builds CursedLootSetup-v<version>.exe, the kit inside a one-file installer.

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
foreach ($f in @("setup.ps1", "Setup.bat", "tools\Decompile\Program.cs", "tools\Decompile\Decompile.csproj", "patches\game.patch", "patches\fna-netstub.patch",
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
if ($LASTEXITCODE -ne 0) { throw "git archive of FNA.NetStub failed" }
& (Join-Path $env:SystemRoot "System32\tar.exe") -xf $tar -C $stub
if ($LASTEXITCODE -ne 0 -or -not (Test-Path (Join-Path $stub "src\GamerServices\Guide.cs"))) { throw "Unpacking FNA.NetStub failed" }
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

Copy-Item (Join-Path $Root "scripts\kit\README.txt") (Join-Path $kit "README.txt")
Copy-Item (Join-Path $Root "scripts\kit\THIRD-PARTY.txt") (Join-Path $kit "THIRD-PARTY.txt")

$zip = Join-Path $dist "$name.zip"
if (Test-Path $zip) { Remove-Item -Force $zip }
Compress-Archive -Path $kit -DestinationPath $zip
Write-Host "Kit: $zip"

# The one-file installer: the kit zip packed inside a small window program.
$setupOut = Join-Path $dist "setup-build"
if (Test-Path $setupOut) { Remove-Item -Recurse -Force $setupOut }
& $dotnet build -c Release -nologo -v q (Join-Path $Root "installer\CursedLootSetup.csproj") "-p:KitZip=$zip" "-p:KitVersion=$Version" -o $setupOut
if ($LASTEXITCODE -ne 0) { throw "Installer build failed" }
$exe = Join-Path $dist "CursedLootSetup-v$Version.exe"
Copy-Item -Force (Join-Path $setupOut "CursedLootSetup.exe") $exe
Remove-Item -Recurse -Force $setupOut
Write-Host "Installer: $exe"
