# Cursed Loot Recomp

A native Windows port of **Cursed Loot**, the Xbox Live Indie Game, built on [FNA](https://fna-xna.github.io/).

**This repository contains no part of the game.** You need your own copy of the Xbox 360 release.
The setup script makes everything that comes from the game (code, art, music, sound) on your machine,
from your copy, in the `game\` folder. That folder is git-ignored. Don't commit it or share it.

## What the port changes

- Runs on PC through FNA (Vulkan, D3D12 or OpenGL via SDL3).
- Converts the Xbox wave bank (XMA) to PCM, so music and sound play on PC.
- Skips the Xbox-only ripple shader, which can't be loaded on PC. The screen transition still works, just without the ripple.
- Uses normal Windows dialogs in place of the Xbox Guide message boxes.
- Starts fullscreen. **F11** or **Alt+Enter** switches between fullscreen and a window.
- Saves go to FNA's standard save folder.

## Easiest way: the setup kit

Download `CursedLoot-Recomp-v*.zip` from [Releases](https://github.com/Breakmirrors-sys/Cursed-Loot-Recomp/releases).
It includes FNA and its native libraries, so you don't need Git. Install the .NET 8 SDK, put `ffmpeg.exe`
in the kit's `ffmpeg` folder, then drag your Cursed Loot `.7z` onto `Setup.bat`. The game ends up in `CursedLoot-PC\`.

## Building from source

### What you need

- Your copy of Cursed Loot for Xbox 360: the `.7z`, or the package file inside it.
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Git](https://git-scm.com/)
- [7-Zip](https://www.7-zip.org/), only if you give the setup a `.7z`
- FNA's native libraries (fnalibs): see [FNA's documentation](https://fna-xna.github.io/docs/1%3A-Setting-Up-FNA/) for where to download them.
- An `ffmpeg.exe` that has the `xma2` decoder (most full builds do).

### Build

```powershell
git clone --recursive https://github.com/Breakmirrors-sys/Cursed-Loot-Recomp.git
cd Cursed-Loot-Recomp
powershell -ExecutionPolicy Bypass -File setup.ps1 -Package "D:\path\to\Cursed Loot (World) (XBLIG).7z" -FnaLibs "D:\path\to\fnalibs.zip" -Ffmpeg "D:\path\to\ffmpeg.exe"
```

The game is then in the `CursedLoot-PC` folder. `-Ffmpeg` can be left out if ffmpeg is on your PATH.

The patches were made against one version of `CursedLoot.exe`. The setup warns you if your copy is a different version.

## How it works

1. `tools\StfsExtract` reads the Xbox 360 package (STFS) and extracts the game.
2. ILSpy (`ilspycmd`, pinned in `.config\dotnet-tools.json`) decompiles `CursedLoot.exe`.
3. `scripts\Cleanup-Decompiled.ps1` fixes the decompiler output that doesn't compile.
4. `tools\PatchApply` applies `patches\game.patch` (the port's changes) and `patches\fna-netstub.patch` (the message boxes in FNA.NetStub). No Git needed.
5. `tools\WaveBankConvert` decodes the XMA audio with ffmpeg and writes a PC wave bank.
6. `src\CursedLootPC.csproj` builds it all against FNA.

## Credits

Cursed Loot belongs to its developer. FNA and FNA.NetStub are by the FNA-XNA team, under their own licenses
(see `external\`).
