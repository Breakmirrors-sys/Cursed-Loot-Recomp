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

## Easiest way: the installer

1. Download `CursedLootSetup-v*.exe` from [Releases](https://github.com/Breakmirrors-sys/Cursed-Loot-Recomp/releases).
2. Run it, choose your Cursed Loot `.7z` (or drag it onto the window), and click **Install**.

That's it. If the .NET 8 SDK or ffmpeg aren't on your PC, the installer downloads a private copy of each
(about 250 MB, only the first time). It installs to your own user folder, so no admin rights are needed,
and puts a shortcut on the desktop. The finished game carries its own .NET runtime, so it runs on any 64-bit Windows PC.

Windows may show a "Windows protected your PC" warning because the installer isn't signed: click
**More info**, then **Run anyway**.

If Windows can't open your `.7z`, unzip it with any zip program and choose the file inside it instead.

The same kit is also on the Releases page as a `.zip` for people who prefer a script: drag your `.7z` onto `Setup.bat`.

## Building from source

### What you need

- Your copy of Cursed Loot for Xbox 360: the `.7z`, or the package file inside it.
- [Git](https://git-scm.com/)
- FNA's native libraries (fnalibs): see [FNA's documentation](https://fna-xna.github.io/docs/1%3A-Setting-Up-FNA/) for where to download them.

The .NET 8 SDK and ffmpeg are used if installed, and downloaded into `tools-cache\` if not.

### Build

```powershell
git clone --recursive https://github.com/Breakmirrors-sys/Cursed-Loot-Recomp.git
cd Cursed-Loot-Recomp
powershell -ExecutionPolicy Bypass -File setup.ps1 -Package "D:\path\to\Cursed Loot (World) (XBLIG).7z" -FnaLibs "D:\path\to\fnalibs.zip"
```

The game is then in the `CursedLoot-PC` folder (or pass `-OutDir`).

To build the release files (the kit zip and the installer exe): `scripts\Make-Kit.ps1 -Version <version> -FnaLibs <fnalibs.zip>`.

The patches were made against one version of `CursedLoot.exe`. The setup warns you if your copy is a different version.

## How it works

1. `tools\StfsExtract` reads the Xbox 360 package (STFS) and extracts the game.
2. `tools\Decompile` decompiles `CursedLoot.exe` with ILSpy's engine (pinned to 9.1.0.7988), set up so the output is the same on every PC whatever is installed.
3. `scripts\Cleanup-Decompiled.ps1` fixes the decompiler output that doesn't compile.
4. `tools\PatchApply` applies `patches\game.patch` (the port's changes) and `patches\fna-netstub.patch` (the message boxes in FNA.NetStub). No Git needed.
5. `tools\WaveBankConvert` decodes the XMA audio with ffmpeg and writes a PC wave bank.
6. `src\CursedLootPC.csproj` builds it all against FNA, as a self-contained game.
7. `installer\` is the one-file installer: a small window that carries the kit and runs `setup.ps1`.

## Credits

Cursed Loot belongs to its developer. FNA and FNA.NetStub are by the FNA-XNA team, under their own licenses
(see `external\`).
