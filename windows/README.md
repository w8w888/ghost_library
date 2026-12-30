# Ghost Library for SSP (Windows)

How to use it: [plugin/readme.txt](plugin/readme.txt). This page is for working on the code.

## Build

`./build.sh` makes `build/ghost-library-windows.nar`; `./build.sh tests` makes the test programs. It needs WSL or Git Bash. The menu is compiled with the
C# compiler that comes with Windows, and the DLL with Zig (`python3 -m venv .tools && .tools/bin/pip install ziglang`).

## Parts

- `plugin/ghost_library.c`: the 32-bit DLL SSP loads. It opens the menu and saves what SSP reports about its folders.
- `app/Box.cs`: opens packages by content, never by name. `app/Tar.cs`: runs Windows' `tar.exe` for all but zip. `app/Finder.cs`: decides what's inside.
- `app/Plain.cs`: a folder name in plain letters for ghosts whose own can't be opened by old DLLs, and the note that explains it.
- `plugin/shift_jis.c`: goes between SSP and an old ghost's own script engine, and adds `Charset: Shift_JIS` to answers that name no charset. `app/Charset.cs` decides
  which ghosts get it when they're installed. Two builds are embedded in the menu: one with `getversion`, for engines that have it, and one without.
- `app/Shell.cs`, `app/Balloon.cs`, `app/Pic.cs`: draw the previews.
- `app/Measure.cs`: size, dates, poses and dialogue of a package. `app/Order.cs`: the ways to sort. Favorites and use are in `marks.json`.
- `app/Dates.cs`: when things were published, read from `ghost_database.xlsx` if it's next to the `ghost_library` folder or up to three folders above an added one. It's only read, never changed.
- `app/Library.cs`: scanning and its cache. `app/Ssp.cs`: installing and switching. `app/Window.cs`: the window.
- `tests/Check.cs` opens the window off screen and saves pictures of it. `tests/Drive.cs` works a running SSP: use a copy, not your own.

## Worth knowing

- SSP ignores install and change commands in ordinary SSTP messages. They need the ghost's ID from SSP's shared list (Owned SSTP).
- Inside quotes in a script tag, SSP takes `\`, `%` and `]` as they are, so don't escape them. `"]` still ends the tag, so a name with both is refused.
- Many free shells install to `master`, the ghost's usual look. They get a folder of their own instead (`PutOn` in `app/Ssp.cs`).
- SSP hands a ghost's DLLs their folder in Windows' old text encoding. If that can't write the name, such as `みぃ` on an English Windows, it becomes `??` and the ghost
  finds none of its files. Drives with short (8.3) names may hide this. SSP then still says the ghost is open, with surface -1.
- SSP 2.6.57 goes back to Windows' own text encoding before every SHIORI answer, and only a `Charset:` line in the answer changes it. AYA before 5, KAWARI 7 and
  Misaka may never send one, so their Japanese comes out as symbols on a PC that isn't set to Japanese, whatever is chosen under Options > Set default charset.
  About 1 in 6 ghosts in the library needs the helper. It does nothing to answers that have a charset, so giving it to a ghost that didn't need it is harmless.
- The helper is only for ghosts with Shift_JIS text. Korean, Chinese, Russian and UTF-8 ghosts must not get it.
- A ghost's network update can put its own `descript.txt` back. The helper is then no longer used, and the symbols return.
- SSP uses its own stand-in for a `makoto.dll` that calls itself "Reverse" Makoto, and reports `makoto-ghost:critical` although nothing is wrong.
- Read `SakuraUnicode`, not `Sakura`: the old list loses Japanese names when Windows isn't set to Japanese.
- Scanning is held back by the drive and the virus checker, not by the pictures. So `Box.Glance` reads one file at a time in large pieces, lists other archives before
  unpacking them, and hands `tar.exe` the open file. Don't copy an `.exe` to look inside: the virus checker takes about 0.4 s for each copy, and half of them hold nothing of use.
- What a scan found is saved every 30 seconds and when the window closes, so a scan that's cut short goes on from there.
- SSP runs only once. If another copy is open, commands go to that one, so `Drive.exe` stops when it finds one.
- "Last used" is the date of `ghost/master/profile/ghost.dat`, which SSP writes when a ghost closes, or when it was opened from here if that's later.
- Some packages take half a minute to unpack. The details show the saved small picture first, and three threads draw the large ones, giving up on what's no longer chosen.
- `shift_jis_check.exe` checks the helper without SSP: run it in a folder with `shift_jis.dll` and `old_shiori.dll`. For the `_version` ones, rename both DLLs to those names.
- Give `Check.exe` a copy of a filled data folder (`%LOCALAPPDATA%\GhostLibrary`). With an empty one it scans the whole library first.
- Run test programs from a Windows folder; they stall when started from a WSL one.
