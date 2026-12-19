CURSED LOOT RECOMP - SETUP KIT
==============================

A native Windows port of Cursed Loot, the Xbox Live Indie Game, built on FNA.

THIS KIT CONTAINS NO PART OF THE GAME. You need your own copy of the Xbox 360 release.
The kit turns your copy into a PC game on your own computer.


WHAT YOU NEED
-------------
1. Your copy of Cursed Loot for Xbox 360: the .7z, or the Xbox package file inside it.
2. The .NET 8 SDK (free): https://dotnet.microsoft.com/download/dotnet/8.0
   Pick "SDK", not "Runtime".
3. ffmpeg (free), used to convert the Xbox audio. Any recent full Windows build works,
   for example from https://www.gyan.dev/ffmpeg/builds/ or https://github.com/BtbN/FFmpeg-Builds
   Copy ffmpeg.exe into this kit's "ffmpeg" folder (or have ffmpeg on your PATH).
4. 7-Zip, only if you give it the .7z: https://www.7-zip.org
5. An internet connection the first time, to download the ILSpy decompiler.


HOW TO BUILD
------------
1. Unzip this kit somewhere with about 200 MB free.
2. Drag your Cursed Loot .7z onto Setup.bat.
3. Wait a minute or two. When it says Done, your game is in the "CursedLoot-PC" folder.
   Run CursedLoot.exe from there.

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
- "dotnet not found": install the .NET 8 SDK (not just the runtime) and run Setup.bat again.
- "ffmpeg not found": put ffmpeg.exe in the ffmpeg folder.
- A warning that CursedLoot.exe is a different version: the port was made for one release
  of the game; other versions may not build.

Source and issues: https://github.com/Breakmirrors-sys/Cursed-Loot-Recomp
