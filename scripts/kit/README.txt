CURSED LOOT RECOMP - SETUP KIT
==============================

A native Windows port of Cursed Loot, the Xbox Live Indie Game, built on FNA.

THIS KIT CONTAINS NO PART OF THE GAME. You need your own copy of the Xbox 360 release.
The kit turns your copy into a PC game on your own computer.

Most players should use CursedLootSetup.exe from the release page instead: it is this
same kit in one program with a window. This folder is for people who prefer a script.


WHAT YOU NEED
-------------
1. Your copy of Cursed Loot for Xbox 360: the .7z, or the Xbox package file inside it.
2. An internet connection the first time.

That's all. If the .NET 8 SDK or ffmpeg aren't installed, setup downloads a private copy
of each into the "tools-cache" folder (about 250 MB, only the first time). Nothing is
installed system-wide and no admin rights are needed.


HOW TO BUILD
------------
1. Unzip this kit somewhere with about 1 GB free.
2. Drag your Cursed Loot .7z onto Setup.bat.
3. Wait a few minutes. When it says Done, your game is in the "CursedLoot-PC" folder.
   Run CursedLoot.exe from there. It runs on any 64-bit Windows PC; nothing else is needed.

Controls: an Xbox controller works out of the box.
F11 or Alt+Enter switches between fullscreen and a window.

The CursedLoot-PC folder and the "game" folder contain the game's files.
Keep them for yourself; don't share them.


WHAT THE PORT CHANGES
---------------------
- Runs on PC through FNA (Vulkan, D3D12 or OpenGL).
- Converts the Xbox audio (XMA) so music and sound play on PC.
- Skips the Xbox-only ripple shader on screen transitions.
- Uses normal Windows dialogs in place of the Xbox Guide message boxes.
- Starts fullscreen.


IF SOMETHING GOES WRONG
-----------------------
- "Windows couldn't open the .7z": unzip it with your zip program, then drag the file
  inside it onto Setup.bat instead.
- A download failed: check your internet connection and run Setup.bat again.
- A warning that CursedLoot.exe is a different version: the port was made for one release
  of the game; other versions may not build.

Source and issues: https://github.com/Breakmirrors-sys/Cursed-Loot-Recomp
